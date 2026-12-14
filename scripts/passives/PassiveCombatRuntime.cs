using System;
using System.Collections.Generic;
using System.Text;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Passives;

public readonly record struct PassiveTriggerOutcome(
    float CooldownReductionSeconds,
    float RestoreHpPercent,
    float RestoreVeilPercent,
    bool BuffsChanged
);

// Per-zone dynamic combat state for Crucial (timed) and Core (zone-stacking) passive nodes.
public sealed class PassiveCombatRuntime
{
    private sealed class ActiveBuffEntry
    {
        public string Key { get; init; } = string.Empty;
        public string Label { get; init; } = string.Empty;
        public StatType Stat { get; init; }
        public ModifierOp Op { get; init; }
        public float ValuePerStack { get; init; }
        public int Stacks { get; set; }
        public int MaxStacks { get; init; }
        public bool IsTimed { get; init; }
        public float RemainingSeconds { get; set; }
    }

    private readonly Dictionary<string, ActiveBuffEntry> _buffs = new(StringComparer.Ordinal);
    private readonly List<StatModifier> _cachedModifiers = new();
    private readonly List<string> _expiredKeys = new();
    private bool _dirty = true;

    public IReadOnlyList<StatModifier> ActiveModifiers
    {
        get
        {
            if (_dirty) RebuildModifiers();
            return _cachedModifiers;
        }
    }

    public bool HasActiveBuffs => _buffs.Count > 0;

    public void ResetForNewZone()
    {
        _buffs.Clear();
        _cachedModifiers.Clear();
        _dirty = false;
    }

    public bool Tick(float dt)
    {
        if (_buffs.Count == 0) return false;

        _expiredKeys.Clear();
        foreach (var kv in _buffs)
        {
            ActiveBuffEntry entry = kv.Value;
            if (!entry.IsTimed) continue;

            entry.RemainingSeconds -= dt;
            if (entry.RemainingSeconds <= 0.0f)
            {
                _expiredKeys.Add(kv.Key);
            }
        }

        if (_expiredKeys.Count == 0) return false;

        for (int i = 0; i < _expiredKeys.Count; i++)
        {
            _buffs.Remove(_expiredKeys[i]);
        }

        _dirty = true;
        return true;
    }

    public PassiveTriggerOutcome HandleTrigger(PlayerProfile profile, PassiveTriggerType trigger)
    {
        if (trigger == PassiveTriggerType.None)
        {
            return default;
        }

        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();

        float cdrSeconds = 0.0f;
        float restoreHpPct = 0.0f;
        float restoreVeilPct = 0.0f;
        bool buffsChanged = false;

        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;
        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;

            for (int j = 0; j < node.Effects.Count; j++)
            {
                PassiveEffectDefinition eff = node.Effects[j];
                if (eff.Trigger != trigger) continue;

                switch (eff.Kind)
                {
                    case PassiveEffectKind.TimedStatBuff:
                        ApplyBuff(node, eff, isTimed: true);
                        buffsChanged = true;
                        break;

                    case PassiveEffectKind.ZoneStackStatBuff:
                        ApplyBuff(node, eff, isTimed: false);
                        buffsChanged = true;
                        break;

                    case PassiveEffectKind.ReduceCooldownSeconds:
                        cdrSeconds += MathF.Max(0.0f, eff.Value);
                        break;

                    case PassiveEffectKind.RestoreHpPercent:
                        restoreHpPct += MathF.Max(0.0f, eff.Value);
                        break;

                    case PassiveEffectKind.RestoreVeilPercent:
                        restoreVeilPct += MathF.Max(0.0f, eff.Value);
                        break;
                }
            }
        }

        if (buffsChanged)
        {
            _dirty = true;
        }

        return new PassiveTriggerOutcome(cdrSeconds, restoreHpPct, restoreVeilPct, buffsChanged);
    }

    public string FormatHudSummary()
    {
        if (_buffs.Count == 0) return string.Empty;

        var sb = new StringBuilder();
        bool first = true;
        foreach (ActiveBuffEntry entry in _buffs.Values)
        {
            if (!first) sb.Append(" | ");
            first = false;

            float total = entry.ValuePerStack * entry.Stacks;
            string suffix = entry.Op == ModifierOp.Flat ? string.Empty : "%";
            if (entry.IsTimed)
            {
                string stackTxt = entry.Stacks > 1 ? $" x{entry.Stacks}" : string.Empty;
                sb.Append($"{entry.Label} +{total:0.#}{suffix}{stackTxt} ({entry.RemainingSeconds:0.0}s)");
            }
            else
            {
                sb.Append($"{entry.Label} +{total:0.#}{suffix} ({entry.Stacks}x)");
            }
        }

        return sb.ToString();
    }

    private void ApplyBuff(PassiveNodeDefinition node, PassiveEffectDefinition eff, bool isTimed)
    {
        string label = string.IsNullOrWhiteSpace(eff.BuffLabel) ? node.Name : eff.BuffLabel;
        string key = $"{node.Id}:{eff.Stat}:{label}";

        if (_buffs.TryGetValue(key, out ActiveBuffEntry? existing))
        {
            int cap = existing.MaxStacks > 0 ? existing.MaxStacks : int.MaxValue;
            if (existing.Stacks < cap) existing.Stacks++;
            if (isTimed) existing.RemainingSeconds = MathF.Max(existing.RemainingSeconds, eff.DurationSeconds);
            return;
        }

        _buffs[key] = new ActiveBuffEntry
        {
            Key = key,
            Label = label,
            Stat = eff.Stat,
            Op = eff.Op,
            ValuePerStack = eff.Value,
            Stacks = 1,
            MaxStacks = eff.MaxStacks,
            IsTimed = isTimed,
            RemainingSeconds = isTimed ? MathF.Max(0.1f, eff.DurationSeconds) : 0.0f
        };
    }

    private void RebuildModifiers()
    {
        _cachedModifiers.Clear();
        foreach (ActiveBuffEntry entry in _buffs.Values)
        {
            float total = entry.ValuePerStack * entry.Stacks;
            if (total == 0.0f) continue;
            _cachedModifiers.Add(new StatModifier(entry.Stat, entry.Op, total, $"PassiveBuff:{entry.Key}"));
        }
        _dirty = false;
    }
}
