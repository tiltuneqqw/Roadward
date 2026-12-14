using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Entities.Skills;

namespace LetTheDeadManTalk.Entities;

public sealed class SkillController
{
    private sealed class SkillSlotState
    {
        public SkillDefinition Def { get; init; } = null!;
        public float CooldownRemaining { get; set; }
    }

    private readonly List<SkillSlotState> _slots = new();
    private float _globalDelayDuration = 0.025f;
    private float _globalDelayRemaining;
    private ISkillExecution? _activeExecution;

    public bool IsBusy => _activeExecution != null;
    public bool CanAct => !IsBusy && _globalDelayRemaining <= 0.0f;

    public void TriggerGlobalDelay(float attackSpeed)
    {
        float scaledDelay = _globalDelayDuration / Mathf.Max(0.1f, attackSpeed);
        _globalDelayRemaining = Mathf.Max(_globalDelayRemaining, scaledDelay);
    }

    public void CancelActive(Player player)
    {
        _activeExecution?.Cancel(player);
        _activeExecution = null;
    }

    public void Initialize()
    {
        _slots.Clear();
        _activeExecution = null;
        SkillDatabase db = SkillDataLoader.Get();
        _globalDelayDuration = MathF.Max(0.0f, db.GlobalSkillDelaySeconds);

        foreach (SkillDefinition def in db.Skills)
        {
            _slots.Add(new SkillSlotState { Def = def, CooldownRemaining = 0.0f });
        }

        _slots.Sort((a, b) => a.Def.Priority.CompareTo(b.Def.Priority));
    }

    public void Tick(float dt, Player player, PlayerBalanceConfig balanceConfig)
    {
        if (_globalDelayRemaining > 0.0f)
        {
            _globalDelayRemaining = Mathf.Max(0.0f, _globalDelayRemaining - dt);
        }

        float cdrPct = player.Inventory.GetAggregatedStats(balanceConfig).CooldownRecoveryPercent;
        float cdStep = dt * MathF.Max(0.25f, 1.0f + cdrPct / 100.0f);

        for (int i = 0; i < _slots.Count; i++)
        {
            if (DebugTestState.NoCooldown)
            {
                _slots[i].CooldownRemaining = 0.0f;
            }
            else if (_slots[i].CooldownRemaining > 0.0f)
            {
                _slots[i].CooldownRemaining = Mathf.Max(0.0f, _slots[i].CooldownRemaining - cdStep);
            }
        }

        if (_activeExecution != null && !_activeExecution.Tick(dt, player, balanceConfig, this))
        {
            _activeExecution = null;
        }
    }

    public void ReduceAllCooldowns(float seconds)
    {
        if (seconds <= 0.0f) return;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i].CooldownRemaining > 0.0f)
            {
                _slots[i].CooldownRemaining = Mathf.Max(0.0f, _slots[i].CooldownRemaining - seconds);
            }
        }
    }

    public bool TryAutoCast(Player player, PlayerBalanceConfig balanceConfig, Enemy target, float distanceToTarget)
    {
        if (IsBusy || _globalDelayRemaining > 0.0f)
        {
            return false;
        }

        for (int i = 0; i < _slots.Count; i++)
        {
            SkillSlotState slot = _slots[i];
            if (slot.CooldownRemaining > 0.0f)
            {
                continue;
            }

            if (!IsSkillUsable(slot.Def, player.Inventory))
            {
                continue;
            }

            if (!SkillAreaHelper.AreActivationConditionsMet(slot.Def, player, target, distanceToTarget))
            {
                continue;
            }

            if (StartSkill(slot, player, balanceConfig, target))
            {
                return true;
            }
        }

        return false;
    }

    public void FillCooldowns(List<SkillCooldownInfo> output, PlayerInventory? inventory = null)
    {
        output.Clear();
        for (int i = 0; i < _slots.Count; i++)
        {
            SkillSlotState slot = _slots[i];
            bool available = inventory == null || IsSkillUsable(slot.Def, inventory);
            output.Add(new SkillCooldownInfo(slot.Def.Id, slot.Def.DisplayName, slot.CooldownRemaining, slot.Def.Cooldown, available));
        }
    }

    public void FillActiveScanSpecs(List<(SkillDefinition Def, bool IsReady)> output)
    {
        output.Clear();
        for (int i = 0; i < _slots.Count; i++)
        {
            SkillSlotState slot = _slots[i];
            if (!DebugTestState.IsHitboxObservedForSkill(slot.Def.Id))
            {
                continue;
            }
            output.Add((slot.Def, slot.CooldownRemaining <= 0.01f));
        }
    }

    private static bool IsSkillUsable(SkillDefinition def, PlayerInventory inventory)
    {
        if (DebugTestState.IgnoreWeaponRequirements)
        {
            return DebugTestState.IsSkillAllowedWhenIgnoringWeapons(def.Id);
        }

        return inventory.MeetsWeaponRequirements(def.WeaponRequirements);
    }

    private bool StartSkill(SkillSlotState slot, Player player, PlayerBalanceConfig balanceConfig, Enemy target)
    {
        float cd = DebugTestState.NoCooldown ? 0.0f : slot.Def.Cooldown;
        switch (slot.Def)
        {
            case LeapSkillDefinition leapDef:
                slot.CooldownRemaining = cd;
                _activeExecution = new LeapSkillExecution(leapDef, player, balanceConfig, target, this);
                return true;

            case ShieldAttackSkillDefinition shieldDef:
                slot.CooldownRemaining = cd;
                _activeExecution = new ShieldAttackSkillExecution(shieldDef, player, balanceConfig, target);
                return true;

            case ShieldBashSkillDefinition bashDef:
                slot.CooldownRemaining = cd;
                var bashExec = new ShieldBashSkillExecution(bashDef, player, balanceConfig, target.GlobalPosition, this, out bool bashDone);
                _activeExecution = bashDone ? null : bashExec;
                return true;

            case StabSkillDefinition stabDef:
                slot.CooldownRemaining = cd;
                _activeExecution = new StabSkillExecution(stabDef, player, balanceConfig, target);
                return true;

            case SpinSkillDefinition spinDef:
                slot.CooldownRemaining = cd;
                _activeExecution = new SpinSkillExecution(spinDef, player, balanceConfig, target.GlobalPosition);
                return true;

            case CleaveSkillDefinition cleaveDef:
                slot.CooldownRemaining = cd;
                var exec = new CleaveSkillExecution(cleaveDef, player, balanceConfig, target.GlobalPosition, this, out bool done);
                _activeExecution = done ? null : exec;
                return true;

            default:
                GD.PushWarning($"SkillController: no execution registered for skill '{slot.Def.Id}' ({slot.Def.GetType().Name}).");
                return false;
        }
    }
}
