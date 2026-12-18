using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Passives;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PassiveNodeTier
{
    Origin,
    Minor,
    Major,
    Crucial,
    Core
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PassiveTriggerType
{
    None,
    OnKill,
    OnAttack,
    OnHit,
    OnSkillUse,
    OnMoveDistance,
    OnCrit,
    OnHitTaken,
    OnBlock,
    OnEvade
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PassiveEffectKind
{
    StaticStat,
    TimedStatBuff,
    ZoneStackStatBuff,
    ReduceCooldownSeconds,
    RestoreHpPercent,
    RestoreVeilPercent,
    TimedHoTPercentMaxHp,
    ModifyBuffMaxStacks,
    ModifyBuffStatPerStack,
    ModifyBuffRefreshAllTimers,
    ModifyBuffHealSpeedPerStack,
    ModifyBuffSacrificeCostReductionPercent,
    ModifyBuffDurationMultiplier,
    ModifyBuffInstantMaxStacks,
    ModifyBuffTriggerOnHit,
    ModifyBuffConvertToMultiplier,
    ModifyBuffMoveDistanceOverride,
    MeleeBasicAttackSplash,
    SingleTargetAoeToMoreDamage,
    LinkMoveSpeedAndAoe,
    CritBypassesBlock,
    LifeLeechPercent,
    ModifyLifeLeechPercent,
    MaxHpPercentScaling,
    LinkDefenseAndMaxHp,
    MaxHpPercentAsRegen,
    RegenOvercapMaxHpMultiplier,
    InstantLeechAndBloodlust,
    FailedEvasionDamageReductionRatio,
    MoreGlobalDefensesWhileMoving,
    PeriodicGuardStacks,
    NoHitTakenStackBuff,
    ModifyBuffEffectPercent,
    ArmorGearDefenseMorePercent,
    LuckyEvasion,
    VeilRegenAppliesToHp,
    DamageTakenRecoupAsLifePercent,
    MovementSkillSpeedBonusPercent,
    ModifyBuffBaseValueOverride,
    ModifyBuffDurationOverride,
    MoreMoveSpeedWhenNoEnemyNearby,
    NoWindupAndCastWhileMoving,
    ProjectileSpeedFromMoveSpeedPercent
}

public sealed class PassiveOrbConfig
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "passive_orb";

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Talent Orb";

    [JsonPropertyName("shortLabel")]
    public string ShortLabel { get; set; } = "ORB";

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("colorHex")]
    public string ColorHex { get; set; } = "#C77DFF";

    [JsonPropertyName("maxStack")]
    public int MaxStack { get; set; } = 999;

    public Color GetColor() => Color.FromHtml(ColorHex);
}

public sealed class BossPassiveRewardConfig
{
    [JsonPropertyName("firstBossLevel")]
    public int FirstBossLevel { get; set; } = 5;

    [JsonPropertyName("firstBossAmount")]
    public int FirstBossAmount { get; set; } = 3;

    [JsonPropertyName("milestoneEveryLevels")]
    public int MilestoneEveryLevels { get; set; } = 5;

    [JsonPropertyName("milestoneAmount")]
    public int MilestoneAmount { get; set; } = 2;

    [JsonPropertyName("normalAmount")]
    public int NormalAmount { get; set; } = 1;
}

public sealed class PassiveTreeConfig
{
    [JsonPropertyName("originNodeId")]
    public string OriginNodeId { get; set; } = "origin";

    [JsonPropertyName("orbItem")]
    public PassiveOrbConfig OrbItem { get; set; } = new();

    [JsonPropertyName("bossRewards")]
    public BossPassiveRewardConfig BossRewards { get; set; } = new();

    [JsonPropertyName("respecGoldCostByTier")]
    public Dictionary<string, int> RespecGoldCostByTier { get; set; } = new();

    public int GetRespecGoldCost(PassiveNodeTier tier)
    {
        if (tier == PassiveNodeTier.Origin) return 0;
        if (RespecGoldCostByTier.TryGetValue(tier.ToString(), out int cost))
        {
            return Math.Max(0, cost);
        }
        return 25;
    }
}

public sealed class PassiveBranchDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("shortName")]
    public string ShortName { get; set; } = string.Empty;

    [JsonPropertyName("angleDeg")]
    public float AngleDeg { get; set; }

    [JsonPropertyName("colorHex")]
    public string ColorHex { get; set; } = "#FFFFFF";

    [JsonPropertyName("isPlaceholder")]
    public bool IsPlaceholder { get; set; }

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("minor")]
    public BranchTierSpec? Minor { get; set; }

    [JsonPropertyName("major")]
    public BranchTierSpec? Major { get; set; }

    [JsonPropertyName("crucial")]
    public BranchTierSpec? Crucial { get; set; }

    [JsonPropertyName("core")]
    public BranchTierSpec? Core { get; set; }

    public Color GetColor() => Color.FromHtml(ColorHex);
}

public sealed class PassiveEffectDefinition
{
    [JsonPropertyName("kind")]
    public PassiveEffectKind Kind { get; set; } = PassiveEffectKind.StaticStat;

    [JsonPropertyName("trigger")]
    public PassiveTriggerType Trigger { get; set; } = PassiveTriggerType.None;

    [JsonPropertyName("stat")]
    public StatType Stat { get; set; } = StatType.MoveSpeedPercent;

    [JsonPropertyName("op")]
    public ModifierOp Op { get; set; } = ModifierOp.PercentAdd;

    [JsonPropertyName("value")]
    public float Value { get; set; }

    [JsonPropertyName("durationSeconds")]
    public float DurationSeconds { get; set; }

    [JsonPropertyName("maxStacks")]
    public int MaxStacks { get; set; }

    [JsonPropertyName("buffLabel")]
    public string BuffLabel { get; set; } = string.Empty;

    // Optional canonical buff identifier (e.g. "carnage", "bloodlust") so other passives can modify it.
    [JsonPropertyName("buffId")]
    public string BuffId { get; set; } = string.Empty;

    // Optional % of player Max HP sacrificed when this buff triggers (e.g. Blood Sacrifice = 10%).
    [JsonPropertyName("sacrificeMaxHpPercent")]
    public float SacrificeMaxHpPercent { get; set; }

    // Optional distance threshold in meters for OnMoveDistance triggers.
    [JsonPropertyName("moveDistanceMeters")]
    public float MoveDistanceMeters { get; set; }

    public PassiveEffectDefinition Clone() => new()
    {
        Kind = Kind,
        Trigger = Trigger,
        Stat = Stat,
        Op = Op,
        Value = Value,
        DurationSeconds = DurationSeconds,
        MaxStacks = MaxStacks,
        BuffLabel = BuffLabel,
        BuffId = BuffId,
        SacrificeMaxHpPercent = SacrificeMaxHpPercent,
        MoveDistanceMeters = MoveDistanceMeters
    };
}

public sealed class BranchTierSpec
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("effects")]
    public List<PassiveEffectDefinition> Effects { get; set; } = new();
}

public sealed class NodeContentSpec
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("tier")]
    public PassiveNodeTier? Tier { get; set; }

    [JsonPropertyName("isPlaceholder")]
    public bool? IsPlaceholder { get; set; }

    [JsonPropertyName("angleDeg")]
    public float? AngleDeg { get; set; }

    [JsonPropertyName("radius")]
    public float? Radius { get; set; }

    [JsonPropertyName("effects")]
    public List<PassiveEffectDefinition>? Effects { get; set; }
}

public sealed class PassiveNodeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("branchId")]
    public string BranchId { get; set; } = string.Empty;

    [JsonPropertyName("secondaryBranchId")]
    public string SecondaryBranchId { get; set; } = string.Empty;

    [JsonPropertyName("tier")]
    public PassiveNodeTier Tier { get; set; } = PassiveNodeTier.Minor;

    [JsonPropertyName("name")]
    public string Name { get; set; } = "Node";

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("isPlaceholder")]
    public bool IsPlaceholder { get; set; }

    [JsonPropertyName("angleDeg")]
    public float AngleDeg { get; set; }

    [JsonPropertyName("radius")]
    public float Radius { get; set; }

    [JsonPropertyName("offsetX")]
    public float OffsetX { get; set; }

    [JsonPropertyName("offsetY")]
    public float OffsetY { get; set; }

    [JsonPropertyName("neighbors")]
    public List<string> Neighbors { get; set; } = new();

    [JsonPropertyName("effects")]
    public List<PassiveEffectDefinition> Effects { get; set; } = new();

    // Populated at index time for Core nodes: 1 branch for pure Cores, 2 branches for shared adjacent Cores.
    [JsonIgnore]
    public List<string> CoreBranches { get; set; } = new();

    public bool IsBridge => !string.IsNullOrWhiteSpace(SecondaryBranchId);

    // 0 deg = straight up (12 o'clock), clockwise positive.
    public Vector2 GetPosition()
    {
        float rad = Mathf.DegToRad(AngleDeg - 90.0f);
        return new Vector2(MathF.Cos(rad) * Radius + OffsetX, MathF.Sin(rad) * Radius + OffsetY);
    }
}

