using System;
using System.Collections.Generic;
using System.Globalization;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Passives;

public static class PassiveDescriptionFormatter
{
    public static string ResolveDescription(string? explicitDescription, List<PassiveEffectDefinition> effects, string fallback = "")
    {
        if (!string.IsNullOrWhiteSpace(explicitDescription))
        {
            return explicitDescription.Contains('{') && effects.Count > 0
                ? ApplyPlaceholders(explicitDescription, effects)
                : explicitDescription;
        }

        return effects.Count > 0 ? BuildAutoDescription(effects) : fallback;
    }

    private static string ApplyPlaceholders(string template, List<PassiveEffectDefinition> effects)
    {
        PassiveEffectDefinition e = effects[0];
        string result = template
            .Replace("{value}", Fmt(e.Value))
            .Replace("{duration}", Fmt(e.DurationSeconds))
            .Replace("{maxStacks}", e.MaxStacks.ToString(CultureInfo.InvariantCulture))
            .Replace("{sacrifice}", Fmt(e.SacrificeMaxHpPercent))
            .Replace("{moveDist}", Fmt(e.MoveDistanceMeters));

        for (int i = 0; i < effects.Count; i++)
        {
            result = result.Replace($"{{value{i + 1}}}", Fmt(effects[i].Value));
        }
        return result;
    }

    public static string BuildAutoDescription(List<PassiveEffectDefinition> effects)
    {
        if (effects.Count == 0) return string.Empty;

        bool allPlainStatic = true;
        for (int i = 0; i < effects.Count; i++)
        {
            PassiveEffectDefinition e = effects[i];
            if (e.Kind != PassiveEffectKind.StaticStat || e.Stat is StatType.CritDamageMultiplierPercent
                or StatType.CritChanceMultiplierPercent or StatType.ProjectileChainChancePercent
                or StatType.ProjectileChainBonusJumpsFlat or StatType.ProjectileCountFlat
                or StatType.AreaOfEffectMorePercent or StatType.HealEffectivenessPercent)
            {
                allPlainStatic = false;
                break;
            }
        }

        var parts = new List<string>(effects.Count);
        for (int i = 0; i < effects.Count; i++)
        {
            parts.Add(FormatEffect(effects[i]));
        }

        string separator = allPlainStatic ? ", " : "; ";
        return string.Join(separator, parts) + ".";
    }

    private static string FormatEffect(PassiveEffectDefinition e)
    {
        string v = Fmt(e.Value);
        string signed = e.Value >= 0f ? $"+{v}" : v;
        string suffix = IsPercentStat(e) ? "%" : string.Empty;
        string statName = FormatStatName(e.Stat);
        string trig = FormatTrigger(e.Trigger, e.MoveDistanceMeters);
        string buffs = FormatBuffIds(e.BuffId);

        return e.Kind switch
        {
            PassiveEffectKind.StaticStat => FormatStaticStat(e, v, signed, suffix, statName),
            PassiveEffectKind.TimedStatBuff => FormatTimedBuff(e, signed, suffix, statName, trig),
            PassiveEffectKind.ZoneStackStatBuff => $"{signed}{suffix} {statName} {trig}. Stackable until zone reset",
            PassiveEffectKind.TimedHoTPercentMaxHp => $"Regenerate {v}% Max HP/s for {Fmt(e.DurationSeconds)}s {trig}{FormatStacks(e.MaxStacks)}",
            PassiveEffectKind.ReduceCooldownSeconds => $"Reduce all active skill cooldowns by {v}s {trig}",
            PassiveEffectKind.RestoreHpPercent => $"Restore {v}% of Max HP {trig}",
            PassiveEffectKind.RestoreVeilPercent => $"Restore {v}% of Max Phantom Veil {trig}",
            PassiveEffectKind.ModifyBuffMaxStacks => $"+{v} Maximum Stacks for {buffs}",
            PassiveEffectKind.ModifyBuffStatPerStack => $"{buffs} grants {signed}{suffix} {statName} per stack",
            PassiveEffectKind.ModifyBuffRefreshAllTimers => $"Kills refresh the duration of all active {buffs} stacks",
            PassiveEffectKind.ModifyBuffHealSpeedPerStack => $"Each active {buffs} stack accelerates Bloodlust healing speed by +{v}%",
            PassiveEffectKind.ModifyBuffSacrificeCostReductionPercent => $"Reduces {buffs} HP sacrifice cost by {v}%",
            PassiveEffectKind.ModifyBuffDurationMultiplier => $"{buffs} stack duration x{v}",
            PassiveEffectKind.ModifyBuffInstantMaxStacks => $"A single kill immediately grants maximum stacks of {buffs}",
            PassiveEffectKind.ModifyBuffTriggerOnHit => $"{buffs} also triggers On Hit ({v}s ICD), including On-Kill modifiers",
            PassiveEffectKind.ModifyBuffConvertToMultiplier => $"{buffs} total stack bonuses apply as separate More multipliers",
            PassiveEffectKind.ModifyBuffMoveDistanceOverride => $"Reduces {buffs} movement threshold to {v}m",
            PassiveEffectKind.MeleeBasicAttackSplash => $"Melee basic attacks deal {v}% Splash Damage in an area (scaled by AoE)",
            PassiveEffectKind.SingleTargetAoeToMoreDamage => $"If a skill hits only 1 target, {v}% of your total Area of Effect bonus is added as More Damage",
            PassiveEffectKind.LinkMoveSpeedAndAoe => $"{v}% of Movement Speed % bonuses also apply to Area of Effect %, and {v}% of Area of Effect % bonuses also apply to Movement Speed %",
            PassiveEffectKind.CritBypassesBlock => "Critical Strikes bypass enemy Shield Block",
            PassiveEffectKind.LifeLeechPercent => $"Leech {v}% of damage dealt as Health over 2s",
            PassiveEffectKind.ModifyLifeLeechPercent => $"+{v}% additional Life Leech",
            PassiveEffectKind.MaxHpPercentScaling => $"All % Max HP increases are multiplied by x{Fmt(1.0f + e.Value / 100.0f)}",
            PassiveEffectKind.LinkDefenseAndMaxHp => $"{v}% of Defense % increases also apply to Max HP %, and {v}% of Max HP % increases also apply to Defense %",
            PassiveEffectKind.MaxHpPercentAsRegen => $"Adds {v}% of your Max HP as HP/s regeneration",
            PassiveEffectKind.RegenOvercapMaxHpMultiplier => $"Health regeneration can overcap up to {v}x your Max HP",
            PassiveEffectKind.InstantLeechAndBloodlust => "Life Leech and Bloodlust healing effects apply instantly",
            PassiveEffectKind.FailedEvasionDamageReductionRatio => e.Value >= 99.9f
                ? "When Evasion fails, reduce incoming hit damage by 100% of your Evasion chance"
                : Math.Abs(e.Value - 33.33f) < 0.1f
                    ? "When Evasion fails, reduce incoming hit damage by 1/3 of your Evasion chance"
                    : $"When Evasion fails, reduce incoming hit damage by {v}% of your Evasion chance",
            PassiveEffectKind.MoreGlobalDefensesWhileMoving => $"+{v}% More Global Defences (Armor, Evasion, Phantom Veil) while moving",
            PassiveEffectKind.PeriodicGuardStacks => $"Gain 1 Guard stack every {Fmt(e.DurationSeconds)}s (scales with CDR, max {e.MaxStacks}); on hit taken, consume stacks for {v}% Less damage taken per stack",
            PassiveEffectKind.NoHitTakenStackBuff => $"Gain +{v}% {statName} every {Fmt(e.DurationSeconds)}s without taking a hit (max {e.MaxStacks} stacks; loses 1 stack on hit taken)",
            PassiveEffectKind.ModifyBuffEffectPercent => $"+{v}% increased effect of {buffs}",
            PassiveEffectKind.ArmorGearDefenseMorePercent => $"+{v}% More Armor, Evasion, and Phantom Veil from equipped armor",
            PassiveEffectKind.LuckyEvasion => "Evasion chance is Lucky (rolled twice, best result chosen)",
            PassiveEffectKind.VeilRegenAppliesToHp => "All Phantom Veil regeneration also applies to Health regeneration",
            PassiveEffectKind.DamageTakenRecoupAsLifePercent => $"Recoup {v}% of hit damage taken as Health over 4s",
            PassiveEffectKind.MovementSkillSpeedBonusPercent => $"Movement skills gain +{v}% increased speed",
            PassiveEffectKind.ModifyBuffBaseValueOverride => $"Sets {buffs} base value to {v}% per stack",
            PassiveEffectKind.ModifyBuffDurationOverride => $"Sets {buffs} base duration/interval to {v}s",
            PassiveEffectKind.MoreMoveSpeedWhenNoEnemyNearby => $"+{v}% More Movement Speed when no enemies are within {Fmt(e.MoveDistanceMeters)}m",
            PassiveEffectKind.NoWindupAndCastWhileMoving => "Skills and basic attacks have no windup and can be cast while moving",
            PassiveEffectKind.ProjectileSpeedFromMoveSpeedPercent => $"Projectile Speed also scales with {v}% of your Movement Speed bonuses",
            _ => $"{signed}{suffix} {statName}"
        };
    }

    private static string FormatStaticStat(PassiveEffectDefinition e, string v, string signed, string suffix, string statName)
    {
        return e.Stat switch
        {
            StatType.CritDamageMultiplierPercent => Math.Abs(e.Value - 100f) < 0.01f
                ? "Critical Damage is doubled (x2)"
                : $"{signed}% More Critical Damage",
            StatType.CritChanceMultiplierPercent => Math.Abs(e.Value + 50f) < 0.01f
                ? "Critical Chance is halved (-50% Less)"
                : $"{signed}% {(e.Value < 0f ? "Less" : "More")} Critical Chance",
            StatType.ProjectileChainChancePercent => $"Projectiles have +{v}% chance to Chain 1 time",
            StatType.ProjectileChainBonusJumpsFlat => $"When a projectile Chains on your first hit, it attempts +{v} additional jumps",
            StatType.ProjectileCountFlat => $"Ranged weapons fire +{v} additional projectiles",
            StatType.AreaOfEffectMorePercent => $"+{v}% More Area of Effect (separate multiplier)",
            StatType.HealEffectivenessPercent => $"+{v}% increased Health Restored",
            _ => $"{signed}{suffix} {statName}"
        };
    }

    private static string FormatTimedBuff(PassiveEffectDefinition e, string signed, string suffix, string statName, string trig)
    {
        string dur = Fmt(e.DurationSeconds);
        string stacks = FormatStacks(e.MaxStacks);
        if (e.SacrificeMaxHpPercent > 0f)
        {
            return $"Sacrifice {Fmt(e.SacrificeMaxHpPercent)}% Max HP {trig} for {signed}{suffix} {statName} for {dur}s{stacks}";
        }
        return $"{signed}{suffix} {statName} for {dur}s {trig}{stacks}";
    }

    private static string FormatStacks(int maxStacks) => maxStacks switch
    {
        > 1 => $" (max {maxStacks} stacks, independent timers)",
        1 => " (max 1 stack)",
        _ => string.Empty
    };

    private static bool IsPercentStat(PassiveEffectDefinition e) =>
        e.Op != ModifierOp.Flat || e.Stat is StatType.CritChanceFlat or StatType.CritDamageFlat
            or StatType.BlockChanceFlat or StatType.CritDamageMultiplierPercent or StatType.CritChanceMultiplierPercent;

    private static string FormatTrigger(PassiveTriggerType trigger, float moveDistanceMeters) => trigger switch
    {
        PassiveTriggerType.OnKill => "on kill",
        PassiveTriggerType.OnAttack => "on attack",
        PassiveTriggerType.OnHit => "on hit",
        PassiveTriggerType.OnSkillUse => "on skill use",
        PassiveTriggerType.OnMoveDistance => $"after moving {Fmt(moveDistanceMeters)}m",
        PassiveTriggerType.OnCrit => "on critical strike",
        PassiveTriggerType.OnHitTaken => "on hit taken",
        PassiveTriggerType.OnBlock => "on block",
        PassiveTriggerType.OnEvade => "on evade",
        _ => string.Empty
    };

    private static string FormatBuffIds(string buffIds)
    {
        if (string.IsNullOrWhiteSpace(buffIds)) return "buffs";
        string[] raw = buffIds.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var names = new List<string>(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            string[] words = raw[i].Split('_', StringSplitOptions.RemoveEmptyEntries);
            for (int w = 0; w < words.Length; w++)
            {
                words[w] = char.ToUpperInvariant(words[w][0]) + words[w][1..];
            }
            names.Add(string.Join(" ", words));
        }

        return names.Count switch
        {
            0 => "buffs",
            1 => names[0],
            2 => $"{names[0]} and {names[1]}",
            _ => $"{string.Join(", ", names[..^1])}, and {names[^1]}"
        };
    }

    private static string Fmt(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string FormatStatName(StatType stat) => stat switch
    {
        StatType.PhysicalDamagePercent => "Physical Damage",
        StatType.PhysicalDamageFlat => "Flat Physical Damage",
        StatType.PhysicalSkillMoreDamagePercent => "Physical Skill Damage",
        StatType.AttackSpeedPercent => "Attack & Cast Speed",
        StatType.CooldownRecoveryPercent => "Cooldown Recovery Rate",
        StatType.CritChanceFlat => "Critical Strike Chance",
        StatType.CritDamageFlat => "Critical Damage",
        StatType.ElementalDamageFlat => "Flat Elemental Damage",
        StatType.ElementalDamagePercent => "Elemental Damage",
        StatType.AreaOfEffectPercent => "Area of Effect",
        StatType.MoveSpeedPercent => "Movement Speed",
        StatType.MoveSpeedFlat => "Flat Movement Speed",
        StatType.MaxHpPercent => "Max HP",
        StatType.MaxHpFlat => "Flat Max HP",
        StatType.HpRegenFlat => "HP/s Regen",
        StatType.HpRegenSpeedPercent => "HP Regen Speed",
        StatType.ArmorPercent => "Armor",
        StatType.ArmorFlat => "Flat Armor",
        StatType.BlockChanceFlat => "Block Chance",
        StatType.EvasionPercent => "Evasion",
        StatType.EvasionFlat => "Flat Evasion",
        StatType.PhantomVeilPercent => "Phantom Veil",
        StatType.PhantomVeilFlat => "Flat Phantom Veil",
        StatType.VeilRegenPercent => "Veil Recharge Rate",
        _ => stat.ToString()
    };
}
