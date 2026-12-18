using System;
using System.Collections.Generic;
using System.Text;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Passives;

public readonly record struct PassiveTriggerOutcome(
    float CooldownReductionSeconds,
    float RestoreHpPercent,
    float RestoreVeilPercent,
    bool BuffsChanged,
    float SacrificeHpPercent = 0.0f
);

// Per-zone dynamic combat state for Crucial (timed / HoT) and Core (zone-stacking / rule-changing) passive nodes.
public sealed class PassiveCombatRuntime
{
    private sealed class BuffModSummary
    {
        public int BonusMaxStacks;
        public bool RefreshAllTimers;
        public float HealSpeedBonusPctPerStack;
        public HashSet<string> HealSpeedSourceBuffIds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public float SacrificeCostReductionPct;
        public float DurationMultiplier = 1.0f;
        public bool InstantMaxStacks;
        public float OnHitIcdSeconds;
        public bool ConvertToMultiplier;
        public float MoveDistanceOverride;
        public float EffectScalePercent;
        public float BaseValueOverride;
        public float DurationOverride;
        public List<(StatType Stat, ModifierOp Op, float ValuePerStack)> BonusStats { get; } = new();
    }

    private sealed class ActiveBuffEntry
    {
        public string Key { get; init; } = string.Empty;
        public string BuffId { get; init; } = string.Empty;
        public string Label { get; init; } = string.Empty;
        public bool HasBaseStat { get; init; }
        public StatType Stat { get; init; }
        public ModifierOp Op { get; init; }
        public float ValuePerStack { get; init; }
        public float HealMaxHpPctPerSecPerStack { get; init; }
        public int BaseMaxStacks { get; init; }
        public bool IsTimed { get; init; }
        public float LastDurationSeconds { get; set; }
        public int ZoneStacks { get; set; }
        public List<float> StackTimers { get; } = new();

        public int ActiveStacks => IsTimed ? StackTimers.Count : ZoneStacks;
    }

    private struct LeechInstance
    {
        public float RemainingHp;
        public float RatePerSec;
    }

    private sealed class NoHitBuffState
    {
        public string BuffId { get; init; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public StatType Stat { get; set; } = StatType.VeilRegenPercent;
        public float ValuePerStack { get; set; }
        public float AccumSeconds { get; set; }
        public int Stacks { get; set; }
        public bool ActiveThisTick { get; set; }
    }

    private readonly Dictionary<string, ActiveBuffEntry> _buffs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BuffModSummary> _buffMods = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, float> _onHitIcdTimers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, float> _moveDistanceAccum = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, NoHitBuffState> _noHitBuffs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LeechInstance> _leechInstances = new();
    private readonly List<LeechInstance> _recoupInstances = new();
    private readonly List<string> _icdKeysBuffer = new();
    private readonly List<StatModifier> _cachedModifiers = new();
    private readonly List<string> _expiredKeys = new();
    private bool _dirty = true;
    private bool _isMoving;
    private float _movingMoreDefPct;
    private bool _noEnemyNearby;
    private float _noEnemyMoreMsPct;
    private float _guardAccumSeconds;
    private int _guardStacks;
    private float _guardLessDmgPerStack;
    private string _guardLabel = "Guard";

    public IReadOnlyList<StatModifier> ActiveModifiers
    {
        get
        {
            if (_dirty) RebuildModifiers();
            return _cachedModifiers;
        }
    }

    public bool HasActiveBuffs => _buffs.Count > 0 || _leechInstances.Count > 0 || _recoupInstances.Count > 0
        || (_isMoving && _movingMoreDefPct > 0.0f) || (_noEnemyNearby && _noEnemyMoreMsPct > 0.0f)
        || _guardStacks > 0 || HasActiveNoHitStacks();

    private bool HasActiveNoHitStacks()
    {
        foreach (NoHitBuffState state in _noHitBuffs.Values)
        {
            if (state.Stacks > 0) return true;
        }
        return false;
    }

    public void AddLeechPool(float totalHealHp, float durationSeconds = 2.0f) => AddHealPool(_leechInstances, totalHealHp, durationSeconds);

    public void AddRecoupPool(float totalHealHp, float durationSeconds = 4.0f) => AddHealPool(_recoupInstances, totalHealHp, durationSeconds);

    private static void AddHealPool(List<LeechInstance> pool, float totalHealHp, float durationSeconds)
    {
        if (totalHealHp <= 0.0f) return;
        float dur = MathF.Max(0.25f, durationSeconds);
        pool.Add(new LeechInstance
        {
            RemainingHp = totalHealHp,
            RatePerSec = totalHealHp / dur
        });
    }

    public bool SetMoving(PlayerProfile profile, bool isMoving)
    {
        float movingPct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.MoreGlobalDefensesWhileMoving);
        bool activeBefore = _isMoving && _movingMoreDefPct > 0.0f;
        bool activeAfter = isMoving && movingPct > 0.0f;
        float prevPct = _movingMoreDefPct;
        _isMoving = isMoving;
        _movingMoreDefPct = movingPct;
        if (activeBefore != activeAfter || (activeAfter && MathF.Abs(movingPct - prevPct) > 0.01f))
        {
            _dirty = true;
            return true;
        }
        return false;
    }

    public bool SetNoEnemyNearby(PlayerProfile profile, bool noEnemyNearby)
    {
        float moreMsPct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.MoreMoveSpeedWhenNoEnemyNearby);
        bool activeBefore = _noEnemyNearby && _noEnemyMoreMsPct > 0.0f;
        bool activeAfter = noEnemyNearby && moreMsPct > 0.0f;
        float prevPct = _noEnemyMoreMsPct;
        _noEnemyNearby = noEnemyNearby;
        _noEnemyMoreMsPct = moreMsPct;
        if (activeBefore != activeAfter || (activeAfter && MathF.Abs(moreMsPct - prevPct) > 0.01f))
        {
            _dirty = true;
            return true;
        }
        return false;
    }

    public float PeekGuardLessDamagePercent() => _guardStacks > 0 ? _guardStacks * _guardLessDmgPerStack : 0.0f;

    public bool ConsumeGuardStacks()
    {
        if (_guardStacks <= 0) return false;
        _guardStacks = 0;
        _guardAccumSeconds = 0.0f;
        _dirty = true;
        return true;
    }

    public void ResetForNewZone()
    {
        _buffs.Clear();
        _buffMods.Clear();
        _onHitIcdTimers.Clear();
        _moveDistanceAccum.Clear();
        _noHitBuffs.Clear();
        _leechInstances.Clear();
        _recoupInstances.Clear();
        _isMoving = false;
        _movingMoreDefPct = 0.0f;
        _noEnemyNearby = false;
        _noEnemyMoreMsPct = 0.0f;
        _guardAccumSeconds = 0.0f;
        _guardStacks = 0;
        _guardLessDmgPerStack = 0.0f;
        _cachedModifiers.Clear();
        _dirty = false;
    }

    public bool Tick(float dt, PlayerProfile profile, out float hotHealMaxHpPercent, out float leechHealFlat, float regenSpeedMult = 1.0f, float cdrPercent = 0.0f)
    {
        hotHealMaxHpPercent = 0.0f;
        leechHealFlat = 0.0f;
        float safeRegenMult = MathF.Max(0.25f, regenSpeedMult);
        leechHealFlat += DrainHealPool(_leechInstances, dt * safeRegenMult);
        leechHealFlat += DrainHealPool(_recoupInstances, dt * safeRegenMult);

        if (_onHitIcdTimers.Count > 0)
        {
            _icdKeysBuffer.Clear();
            foreach (string key in _onHitIcdTimers.Keys)
            {
                _icdKeysBuffer.Add(key);
            }
            for (int i = 0; i < _icdKeysBuffer.Count; i++)
            {
                string key = _icdKeysBuffer[i];
                float rem = _onHitIcdTimers[key] - dt;
                if (rem <= 0.0f)
                {
                    _onHitIcdTimers.Remove(key);
                }
                else
                {
                    _onHitIcdTimers[key] = rem;
                }
            }
        }

        bool changed = TickDefenseStacks(dt, profile, cdrPercent);

        if (_buffs.Count == 0)
        {
            if (changed) _dirty = true;
            return changed;
        }

        _expiredKeys.Clear();

        foreach (var kv in _buffs)
        {
            ActiveBuffEntry entry = kv.Value;
            int stacks = entry.ActiveStacks;
            float speedMult = 1.0f;

            if (stacks > 0 && entry.HealMaxHpPctPerSecPerStack > 0.0f)
            {
                BuffModSummary? mod = TryGetMod(entry.BuffId);
                float speedBonusPct = mod?.HealSpeedBonusPctPerStack ?? 0.0f;
                int sourceStacks = stacks;
                if (mod != null && mod.HealSpeedBonusPctPerStack > 0.0f && mod.HealSpeedSourceBuffIds.Count > 0)
                {
                    sourceStacks = 0;
                    foreach (string srcId in mod.HealSpeedSourceBuffIds)
                    {
                        if (_buffs.TryGetValue($"id:{srcId}", out ActiveBuffEntry? srcEntry))
                        {
                            sourceStacks += srcEntry.ActiveStacks;
                        }
                    }
                }
                speedMult = (1.0f + (speedBonusPct / 100.0f) * sourceStacks) * safeRegenMult;
            }

            if (!entry.IsTimed)
            {
                if (stacks > 0 && entry.HealMaxHpPctPerSecPerStack > 0.0f)
                {
                    hotHealMaxHpPercent += entry.HealMaxHpPctPerSecPerStack * stacks * speedMult * dt;
                }
                continue;
            }

            float effectiveDt = entry.HealMaxHpPctPerSecPerStack > 0.0f ? dt * speedMult : dt;
            for (int i = entry.StackTimers.Count - 1; i >= 0; i--)
            {
                float consumed = MathF.Min(entry.StackTimers[i], effectiveDt);
                if (entry.HealMaxHpPctPerSecPerStack > 0.0f && consumed > 0.0f)
                {
                    hotHealMaxHpPercent += entry.HealMaxHpPctPerSecPerStack * consumed;
                }
                entry.StackTimers[i] -= consumed;
                if (entry.StackTimers[i] <= 0.0001f)
                {
                    entry.StackTimers.RemoveAt(i);
                    changed = true;
                }
            }

            if (entry.StackTimers.Count == 0)
            {
                _expiredKeys.Add(kv.Key);
            }
        }

        for (int i = 0; i < _expiredKeys.Count; i++)
        {
            _buffs.Remove(_expiredKeys[i]);
            changed = true;
        }

        if (changed) _dirty = true;
        return changed;
    }

    public bool RecordMovementDistance(PlayerProfile profile, float metersMoved)
    {
        if (metersMoved <= 0.0001f) return false;

        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();
        RebuildBuffModifiers(db, profile);

        bool changed = false;
        float dummySac = 0.0f;
        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;
        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;

            for (int j = 0; j < node.Effects.Count; j++)
            {
                PassiveEffectDefinition eff = node.Effects[j];
                if (eff.Trigger != PassiveTriggerType.OnMoveDistance || eff.MoveDistanceMeters <= 0.0f) continue;

                string buffId = string.IsNullOrWhiteSpace(eff.BuffId) ? node.Id : eff.BuffId.Trim().ToLowerInvariant();
                BuffModSummary? mod = TryGetMod(buffId);
                float threshold = (mod != null && mod.MoveDistanceOverride > 0.0f)
                    ? mod.MoveDistanceOverride
                    : eff.MoveDistanceMeters;

                float accum = (_moveDistanceAccum.TryGetValue(buffId, out float prev) ? prev : 0.0f) + metersMoved;
                while (accum >= threshold)
                {
                    accum -= threshold;
                    ApplyBuff(node, eff, PassiveTriggerType.OnMoveDistance, isTimed: true, isHot: false, ref dummySac);
                    changed = true;
                }
                _moveDistanceAccum[buffId] = accum;
            }
        }

        if (changed) _dirty = true;
        return changed;
    }

    public PassiveTriggerOutcome HandleTrigger(PlayerProfile profile, PassiveTriggerType trigger)
    {
        if (trigger == PassiveTriggerType.None) return default;

        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();
        RebuildBuffModifiers(db, profile);

        float cdrSeconds = 0.0f;
        float restoreHpPct = 0.0f;
        float restoreVeilPct = 0.0f;
        float sacrificeHpPct = 0.0f;
        bool buffsChanged = false;

        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;
        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;

            for (int j = 0; j < node.Effects.Count; j++)
            {
                PassiveEffectDefinition eff = node.Effects[j];
                string buffId = string.IsNullOrWhiteSpace(eff.BuffId) ? string.Empty : eff.BuffId.Trim().ToLowerInvariant();
                bool directMatch = eff.Trigger == trigger;
                bool onHitBridgeMatch = false;

                if (!directMatch && trigger == PassiveTriggerType.OnHit && eff.Trigger == PassiveTriggerType.OnKill && !string.IsNullOrEmpty(buffId))
                {
                    BuffModSummary? mod = TryGetMod(buffId);
                    if (mod != null && mod.OnHitIcdSeconds > 0.0f)
                    {
                        if (!_onHitIcdTimers.TryGetValue(buffId, out float rem) || rem <= 0.0f)
                        {
                            _onHitIcdTimers[buffId] = mod.OnHitIcdSeconds;
                            onHitBridgeMatch = true;
                        }
                    }
                }

                if (!directMatch && !onHitBridgeMatch) continue;

                switch (eff.Kind)
                {
                    case PassiveEffectKind.TimedStatBuff:
                        ApplyBuff(node, eff, trigger, isTimed: true, isHot: false, ref sacrificeHpPct);
                        buffsChanged = true;
                        break;

                    case PassiveEffectKind.TimedHoTPercentMaxHp:
                        if (PassiveTreeService.HasEffectKind(profile, PassiveEffectKind.InstantLeechAndBloodlust))
                        {
                            BuffModSummary? hotMod = TryGetMod(buffId);
                            int hotCap = eff.MaxStacks > 0 ? eff.MaxStacks + (hotMod?.BonusMaxStacks ?? 0) : 1;
                            int hotStacks = (eff.Trigger == PassiveTriggerType.OnKill && hotMod != null && hotMod.InstantMaxStacks && hotCap < int.MaxValue)
                                ? hotCap
                                : 1;
                            float hotDur = MathF.Max(0.1f, eff.DurationSeconds * (hotMod?.DurationMultiplier ?? 1.0f));
                            restoreHpPct += MathF.Max(0.0f, eff.Value) * hotDur * hotStacks;
                        }
                        else
                        {
                            ApplyBuff(node, eff, trigger, isTimed: true, isHot: true, ref sacrificeHpPct);
                            buffsChanged = true;
                        }
                        break;

                    case PassiveEffectKind.ZoneStackStatBuff:
                        ApplyBuff(node, eff, trigger, isTimed: false, isHot: false, ref sacrificeHpPct);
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

        if (trigger == PassiveTriggerType.OnHitTaken)
        {
            foreach (NoHitBuffState state in _noHitBuffs.Values)
            {
                state.AccumSeconds = 0.0f;
                if (state.Stacks > 0)
                {
                    state.Stacks = Math.Max(0, state.Stacks - 1);
                    buffsChanged = true;
                }
            }
        }

        if (trigger == PassiveTriggerType.OnKill)
        {
            foreach (ActiveBuffEntry entry in _buffs.Values)
            {
                if (!entry.IsTimed || entry.StackTimers.Count == 0) continue;
                BuffModSummary? mod = TryGetMod(entry.BuffId);
                if (mod == null || !mod.RefreshAllTimers) continue;

                float refreshDur = MathF.Max(0.1f, entry.LastDurationSeconds);
                for (int i = 0; i < entry.StackTimers.Count; i++)
                {
                    if (entry.StackTimers[i] < refreshDur)
                    {
                        entry.StackTimers[i] = refreshDur;
                        buffsChanged = true;
                    }
                }
            }
        }

        if (buffsChanged) _dirty = true;
        return new PassiveTriggerOutcome(cdrSeconds, restoreHpPct, restoreVeilPct, buffsChanged, sacrificeHpPct);
    }

    public string FormatHudSummary()
    {
        if (!HasActiveBuffs) return string.Empty;

        var sb = new StringBuilder();
        bool first = true;
        void AppendLine(string line)
        {
            if (!first) sb.Append('\n');
            first = false;
            sb.Append(line);
        }

        if (_isMoving && _movingMoreDefPct > 0.0f)
        {
            AppendLine($"Kinetic Bulwark (+{_movingMoreDefPct:0.#}% More Def)");
        }
        if (_noEnemyNearby && _noEnemyMoreMsPct > 0.0f)
        {
            AppendLine($"Open Horizon (+{_noEnemyMoreMsPct:0.#}% More MS)");
        }
        if (_guardStacks > 0)
        {
            AppendLine($"{_guardLabel} (-{_guardStacks * _guardLessDmgPerStack:0.#}% Hit Dmg, {_guardStacks}x)");
        }
        foreach (NoHitBuffState state in _noHitBuffs.Values)
        {
            if (state.Stacks <= 0) continue;
            string statTag = state.Stat == StatType.VeilRegenPercent ? "Veil Regen" : (state.Stat == StatType.MoveSpeedPercent ? "MS" : state.Stat.ToString());
            AppendLine($"{state.Label} (+{state.Stacks * state.ValuePerStack:0.#}% {statTag}, {state.Stacks}x)");
        }
        float leechRate = SumPoolRate(_leechInstances);
        if (leechRate > 0.05f) AppendLine($"Leech (+{leechRate:0.#} HP/s)");
        float recoupRate = SumPoolRate(_recoupInstances);
        if (recoupRate > 0.05f) AppendLine($"Recoup (+{recoupRate:0.#} HP/s)");
        foreach (ActiveBuffEntry entry in _buffs.Values)
        {
            int stacks = entry.ActiveStacks;
            if (stacks <= 0) continue;

            if (!first) sb.Append('\n');
            first = false;

            if (entry.HealMaxHpPctPerSecPerStack > 0.0f)
            {
                float maxRem = MaxTimer(entry.StackTimers);
                sb.Append($"{entry.Label} ({stacks}x, {maxRem:0.0}s)");
                continue;
            }

            BuffModSummary? mod = TryGetMod(entry.BuffId);
            float baseVal = (mod != null && mod.BaseValueOverride > 0.0f) ? mod.BaseValueOverride : entry.ValuePerStack;
            float effMult = 1.0f + (mod?.EffectScalePercent ?? 0.0f) / 100.0f;
            float perStack = baseVal * effMult;
            if (mod != null)
            {
                for (int i = 0; i < mod.BonusStats.Count; i++)
                {
                    if (mod.BonusStats[i].Stat == entry.Stat)
                    {
                        perStack += mod.BonusStats[i].ValuePerStack * effMult;
                    }
                }
            }

            float total = perStack * stacks;
            bool isPct = entry.Op != ModifierOp.Flat
                || entry.Stat is StatType.CritChanceFlat or StatType.CritDamageFlat or StatType.BlockChanceFlat;
            string suffix = isPct ? "%" : string.Empty;
            string modeTag = (mod != null && mod.ConvertToMultiplier) ? " More" : string.Empty;
            if (entry.IsTimed)
            {
                float maxRem = MaxTimer(entry.StackTimers);
                string stackTxt = stacks > 1 ? $" x{stacks}" : string.Empty;
                sb.Append($"{entry.Label} +{total:0.#}{suffix}{modeTag}{stackTxt} ({maxRem:0.0}s)");
            }
            else
            {
                sb.Append($"{entry.Label} +{total:0.#}{suffix}{modeTag} ({stacks}x)");
            }
        }

        return sb.ToString();
    }

    private void ApplyBuff(
        PassiveNodeDefinition node,
        PassiveEffectDefinition eff,
        PassiveTriggerType trigger,
        bool isTimed,
        bool isHot,
        ref float sacrificeHpPct)
    {
        string label = string.IsNullOrWhiteSpace(eff.BuffLabel) ? node.Name : eff.BuffLabel;
        string buffId = string.IsNullOrWhiteSpace(eff.BuffId) ? string.Empty : eff.BuffId.Trim().ToLowerInvariant();
        string key = !string.IsNullOrEmpty(buffId) ? $"id:{buffId}" : $"{node.Id}:{eff.Stat}:{label}";

        if (!_buffs.TryGetValue(key, out ActiveBuffEntry? entry))
        {
            entry = new ActiveBuffEntry
            {
                Key = key,
                BuffId = buffId,
                Label = label,
                HasBaseStat = !isHot,
                Stat = eff.Stat,
                Op = eff.Op,
                ValuePerStack = isHot ? 0.0f : eff.Value,
                HealMaxHpPctPerSecPerStack = isHot ? MathF.Max(0.0f, eff.Value) : 0.0f,
                BaseMaxStacks = eff.MaxStacks,
                IsTimed = isTimed
            };
            _buffs[key] = entry;
        }

        BuffModSummary? mod = TryGetMod(entry.BuffId);
        int effectiveCap = entry.BaseMaxStacks > 0
            ? entry.BaseMaxStacks + (mod?.BonusMaxStacks ?? 0)
            : int.MaxValue;

        if (eff.SacrificeMaxHpPercent > 0.0f)
        {
            float reduction = Math.Clamp(mod?.SacrificeCostReductionPct ?? 0.0f, 0.0f, 100.0f);
            sacrificeHpPct += eff.SacrificeMaxHpPercent * (1.0f - reduction / 100.0f);
        }

        if (!isTimed)
        {
            if (entry.ZoneStacks < effectiveCap) entry.ZoneStacks++;
            return;
        }

        float baseDur = (mod != null && mod.DurationOverride > 0.0f) ? mod.DurationOverride : eff.DurationSeconds;
        float dur = MathF.Max(0.1f, baseDur * (mod?.DurationMultiplier ?? 1.0f));
        entry.LastDurationSeconds = dur;
        int stacksToAdd = (eff.Trigger == PassiveTriggerType.OnKill && mod != null && mod.InstantMaxStacks && effectiveCap < int.MaxValue)
            ? effectiveCap
            : 1;

        for (int s = 0; s < stacksToAdd; s++)
        {
            if (entry.StackTimers.Count < effectiveCap)
            {
                entry.StackTimers.Add(dur);
            }
            else if (entry.StackTimers.Count > 0)
            {
                // At stack cap: refresh the shortest-remaining stack timer.
                int minIdx = 0;
                for (int i = 1; i < entry.StackTimers.Count; i++)
                {
                    if (entry.StackTimers[i] < entry.StackTimers[minIdx]) minIdx = i;
                }
                entry.StackTimers[minIdx] = dur;
            }
        }

        if (mod != null && mod.RefreshAllTimers)
        {
            for (int i = 0; i < entry.StackTimers.Count; i++)
            {
                entry.StackTimers[i] = MathF.Max(entry.StackTimers[i], dur);
            }
        }
    }

    private void RebuildBuffModifiers(PassiveTreeDatabase db, PlayerProfile profile)
    {
        _buffMods.Clear();
        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;

        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;

            for (int j = 0; j < node.Effects.Count; j++)
            {
                PassiveEffectDefinition eff = node.Effects[j];
                if (string.IsNullOrWhiteSpace(eff.BuffId)) continue;

                string[] targets = eff.BuffId.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (eff.Kind == PassiveEffectKind.ModifyBuffHealSpeedPerStack && targets.Length > 0)
                {
                    string targetId = targets[0].ToLowerInvariant();
                    if (!_buffMods.TryGetValue(targetId, out BuffModSummary? targetMod))
                    {
                        targetMod = new BuffModSummary();
                        _buffMods[targetId] = targetMod;
                    }
                    targetMod.HealSpeedBonusPctPerStack += eff.Value;
                    for (int t = 0; t < targets.Length; t++)
                    {
                        targetMod.HealSpeedSourceBuffIds.Add(targets[t].ToLowerInvariant());
                    }
                    continue;
                }

                for (int t = 0; t < targets.Length; t++)
                {
                    string id = targets[t].ToLowerInvariant();
                    if (!_buffMods.TryGetValue(id, out BuffModSummary? mod))
                    {
                        mod = new BuffModSummary();
                        _buffMods[id] = mod;
                    }

                    switch (eff.Kind)
                    {
                        case PassiveEffectKind.ModifyBuffMaxStacks:
                            mod.BonusMaxStacks += (int)MathF.Round(eff.Value);
                            break;
                        case PassiveEffectKind.ModifyBuffRefreshAllTimers:
                            if (eff.Value > 0.0f) mod.RefreshAllTimers = true;
                            break;
                        case PassiveEffectKind.ModifyBuffHealSpeedPerStack:
                            mod.HealSpeedBonusPctPerStack += eff.Value;
                            break;
                        case PassiveEffectKind.ModifyBuffSacrificeCostReductionPercent:
                            mod.SacrificeCostReductionPct += eff.Value;
                            break;
                        case PassiveEffectKind.ModifyBuffDurationMultiplier:
                            mod.DurationMultiplier *= MathF.Max(0.1f, eff.Value);
                            break;
                        case PassiveEffectKind.ModifyBuffInstantMaxStacks:
                            if (eff.Value > 0.0f) mod.InstantMaxStacks = true;
                            break;
                        case PassiveEffectKind.ModifyBuffTriggerOnHit:
                            if (eff.Value > 0.0f) mod.OnHitIcdSeconds = eff.Value;
                            break;
                        case PassiveEffectKind.ModifyBuffConvertToMultiplier:
                            if (eff.Value > 0.0f) mod.ConvertToMultiplier = true;
                            break;
                        case PassiveEffectKind.ModifyBuffMoveDistanceOverride:
                            if (eff.Value > 0.0f)
                            {
                                mod.MoveDistanceOverride = mod.MoveDistanceOverride > 0.0f
                                    ? MathF.Min(mod.MoveDistanceOverride, eff.Value)
                                    : eff.Value;
                            }
                            break;
                        case PassiveEffectKind.ModifyBuffStatPerStack:
                            mod.BonusStats.Add((eff.Stat, eff.Op, eff.Value));
                            break;
                        case PassiveEffectKind.ModifyBuffEffectPercent:
                            mod.EffectScalePercent += eff.Value;
                            break;
                        case PassiveEffectKind.ModifyBuffBaseValueOverride:
                            if (eff.Value > 0.0f) mod.BaseValueOverride = eff.Value;
                            break;
                        case PassiveEffectKind.ModifyBuffDurationOverride:
                            if (eff.Value > 0.0f) mod.DurationOverride = eff.Value;
                            break;
                    }
                }
            }
        }
    }

    private void RebuildModifiers()
    {
        _cachedModifiers.Clear();
        foreach (ActiveBuffEntry entry in _buffs.Values)
        {
            int stacks = entry.ActiveStacks;
            if (stacks <= 0) continue;

            BuffModSummary? mod = TryGetMod(entry.BuffId);
            bool asMult = mod != null && mod.ConvertToMultiplier;
            float baseVal = (mod != null && mod.BaseValueOverride > 0.0f) ? mod.BaseValueOverride : entry.ValuePerStack;
            float effMult = 1.0f + (mod?.EffectScalePercent ?? 0.0f) / 100.0f;
            float scaledBaseVal = entry.HasBaseStat ? baseVal * effMult : 0.0f;

            if (!asMult)
            {
                if (entry.HasBaseStat && scaledBaseVal != 0.0f)
                {
                    _cachedModifiers.Add(new StatModifier(entry.Stat, entry.Op, scaledBaseVal * stacks, $"PassiveBuff:{entry.Key}"));
                }

                if (mod != null)
                {
                    for (int i = 0; i < mod.BonusStats.Count; i++)
                    {
                        var bs = mod.BonusStats[i];
                        if (bs.ValuePerStack != 0.0f)
                        {
                            _cachedModifiers.Add(new StatModifier(bs.Stat, bs.Op, bs.ValuePerStack * effMult * stacks, $"PassiveBuffMod:{entry.Key}:{i}"));
                        }
                    }
                }
                continue;
            }

            float totalSameStat = scaledBaseVal;
            if (mod != null)
            {
                for (int i = 0; i < mod.BonusStats.Count; i++)
                {
                    var bs = mod.BonusStats[i];
                    if (bs.Stat == entry.Stat)
                    {
                        totalSameStat += bs.ValuePerStack * effMult;
                    }
                    else if (bs.ValuePerStack != 0.0f)
                    {
                        _cachedModifiers.Add(new StatModifier(bs.Stat, ModifierOp.PercentMult, bs.ValuePerStack * effMult * stacks, $"PassiveBuffMult:{entry.Key}:{i}"));
                    }
                }
            }

            if (totalSameStat != 0.0f)
            {
                _cachedModifiers.Add(new StatModifier(entry.Stat, ModifierOp.PercentMult, totalSameStat * stacks, $"PassiveBuffMult:{entry.Key}"));
            }
        }

        if (_isMoving && _movingMoreDefPct > 0.0f)
        {
            _cachedModifiers.Add(new StatModifier(StatType.ArmorPercent, ModifierOp.PercentMult, _movingMoreDefPct, "Passive:KineticBulwark:ARM"));
            _cachedModifiers.Add(new StatModifier(StatType.EvasionPercent, ModifierOp.PercentMult, _movingMoreDefPct, "Passive:KineticBulwark:EVA"));
            _cachedModifiers.Add(new StatModifier(StatType.PhantomVeilPercent, ModifierOp.PercentMult, _movingMoreDefPct, "Passive:KineticBulwark:Veil"));
        }

        if (_noEnemyNearby && _noEnemyMoreMsPct > 0.0f)
        {
            _cachedModifiers.Add(new StatModifier(StatType.MoveSpeedPercent, ModifierOp.PercentMult, _noEnemyMoreMsPct, "Passive:OpenHorizon"));
        }

        foreach (NoHitBuffState state in _noHitBuffs.Values)
        {
            if (state.Stacks > 0 && state.ValuePerStack > 0.0f)
            {
                _cachedModifiers.Add(new StatModifier(state.Stat, ModifierOp.PercentAdd, state.Stacks * state.ValuePerStack, $"Passive:NoHit:{state.BuffId}"));
            }
        }

        _dirty = false;
    }

    private static float DrainHealPool(List<LeechInstance> pool, float scaledDt)
    {
        float total = 0.0f;
        for (int i = pool.Count - 1; i >= 0; i--)
        {
            LeechInstance inst = pool[i];
            float consumed = MathF.Min(inst.RemainingHp, inst.RatePerSec * scaledDt);
            total += consumed;
            inst.RemainingHp -= consumed;
            if (inst.RemainingHp <= 0.01f) pool.RemoveAt(i);
            else pool[i] = inst;
        }
        return total;
    }

    private static float SumPoolRate(List<LeechInstance> pool)
    {
        float sum = 0.0f;
        for (int i = 0; i < pool.Count; i++) sum += pool[i].RatePerSec;
        return sum;
    }

    private bool TickDefenseStacks(float dt, PlayerProfile profile, float cdrPercent)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();
        RebuildBuffModifiers(db, profile);

        bool hasGuard = false;
        bool changed = false;
        foreach (NoHitBuffState state in _noHitBuffs.Values) state.ActiveThisTick = false;

        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;

        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;
            for (int j = 0; j < node.Effects.Count; j++)
            {
                PassiveEffectDefinition eff = node.Effects[j];
                string bId = string.IsNullOrWhiteSpace(eff.BuffId) ? string.Empty : eff.BuffId.Trim().ToLowerInvariant();
                BuffModSummary? mod = TryGetMod(bId);
                float effMult = 1.0f + (mod?.EffectScalePercent ?? 0.0f) / 100.0f;
                int cap = Math.Max(1, eff.MaxStacks + (mod?.BonusMaxStacks ?? 0));

                if (eff.Kind == PassiveEffectKind.PeriodicGuardStacks)
                {
                    hasGuard = true;
                    _guardLessDmgPerStack = eff.Value * effMult;
                    _guardLabel = string.IsNullOrWhiteSpace(eff.BuffLabel) ? node.Name : eff.BuffLabel;
                    float interval = MathF.Max(0.05f, eff.DurationSeconds / MathF.Max(0.25f, 1.0f + cdrPercent / 100.0f));
                    if (_guardStacks < cap)
                    {
                        _guardAccumSeconds += dt;
                        while (_guardAccumSeconds >= interval && _guardStacks < cap)
                        {
                            _guardAccumSeconds -= interval;
                            _guardStacks++;
                            changed = true;
                        }
                    }
                    else _guardAccumSeconds = 0.0f;
                }
                else if (eff.Kind == PassiveEffectKind.NoHitTakenStackBuff)
                {
                    string key = string.IsNullOrEmpty(bId) ? node.Id : bId;
                    if (!_noHitBuffs.TryGetValue(key, out NoHitBuffState? state))
                    {
                        state = new NoHitBuffState { BuffId = key };
                        _noHitBuffs[key] = state;
                    }
                    state.ActiveThisTick = true;
                    state.Stat = eff.Stat;
                    state.ValuePerStack = eff.Value * effMult;
                    state.Label = string.IsNullOrWhiteSpace(eff.BuffLabel) ? node.Name : eff.BuffLabel;
                    float baseInterval = (mod != null && mod.DurationOverride > 0.0f) ? mod.DurationOverride : eff.DurationSeconds;
                    float interval = MathF.Max(0.1f, baseInterval);
                    if (state.Stacks < cap)
                    {
                        state.AccumSeconds += dt;
                        while (state.AccumSeconds >= interval && state.Stacks < cap)
                        {
                            state.AccumSeconds -= interval;
                            state.Stacks++;
                            changed = true;
                        }
                    }
                    else state.AccumSeconds = 0.0f;
                }
            }
        }

        if (!hasGuard && _guardStacks > 0) { _guardStacks = 0; _guardAccumSeconds = 0.0f; changed = true; }
        _expiredKeys.Clear();
        foreach (var kv in _noHitBuffs)
        {
            if (!kv.Value.ActiveThisTick)
            {
                _expiredKeys.Add(kv.Key);
                if (kv.Value.Stacks > 0) changed = true;
            }
        }
        for (int i = 0; i < _expiredKeys.Count; i++) _noHitBuffs.Remove(_expiredKeys[i]);
        return changed;
    }

    private BuffModSummary? TryGetMod(string buffId)
    {
        if (string.IsNullOrEmpty(buffId)) return null;
        return _buffMods.TryGetValue(buffId, out BuffModSummary? mod) ? mod : null;
    }

    private static float MaxTimer(List<float> timers)
    {
        float max = 0.0f;
        for (int i = 0; i < timers.Count; i++)
        {
            if (timers[i] > max) max = timers[i];
        }
        return max;
    }
}
