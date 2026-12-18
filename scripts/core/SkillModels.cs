using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

[Flags]
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillType
{
    None = 0,
    Physical = 1 << 0,
    Magical = 1 << 1,
    Movement = 1 << 2,
    Summon = 1 << 3,
    Aura = 1 << 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WeaponRequirement
{
    OneHandSword,
    DualOneHandSword,
    TwoHandSword,
    OneHandAxe,
    TwoHandAxe,
    OneHandDagger,
    OneHandNoShield,
    Shield,
    Bow,
    OneHandStaff,
    TwoHandStaff,
    Spellbook,
    TwoHandTotem,
    Sword,
    Dagger,
    FireMagic,
    LightningMagic,
    EarthMagic
}

public sealed class SkillDatabase
{
    [JsonPropertyName("globalSkillDelaySeconds")]
    public float GlobalSkillDelaySeconds { get; set; } = 0.025f;

    [JsonPropertyName("skills")]
    public List<SkillDefinition> Skills { get; set; } = new();
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(CleaveSkillDefinition), "cleave")]
[JsonDerivedType(typeof(LeapSkillDefinition), "leap")]
[JsonDerivedType(typeof(SpinSkillDefinition), "spin")]
[JsonDerivedType(typeof(ShieldAttackSkillDefinition), "shield_charge")]
[JsonDerivedType(typeof(ShieldBashSkillDefinition), "shield_bash")]
[JsonDerivedType(typeof(StabSkillDefinition), "stab")]
[JsonDerivedType(typeof(RainOfArrowsSkillDefinition), "rain_of_arrows")]
[JsonDerivedType(typeof(ChargedShotSkillDefinition), "charged_shot")]
[JsonDerivedType(typeof(TotemAuraSkillDefinition), "totem_aura")]
[JsonDerivedType(typeof(ElementalProcSkillDefinition), "elemental_proc")]
public abstract class SkillDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Skill";

    [JsonPropertyName("priority")]
    public int Priority { get; set; } = 100;

    [JsonPropertyName("types")]
    public List<SkillType> Types { get; set; } = new();

    [JsonPropertyName("damageMultiplier")]
    public float DamageMultiplier { get; set; } = 1.0f;

    [JsonPropertyName("cooldown")]
    public float Cooldown { get; set; } = 5.0f;

    [JsonPropertyName("radius")]
    public float Radius { get; set; } = 3.0f;

    // Empty = usable with any gear; non-empty = usable if ANY listed requirement matches equipped gear.
    [JsonPropertyName("weaponRequirements")]
    public List<WeaponRequirement> WeaponRequirements { get; set; } = new();

    [JsonPropertyName("activationConditions")]
    public SkillActivationConditions ActivationConditions { get; set; } = new();

    [JsonIgnore]
    public virtual float ActivationConeAngleDeg => 360.0f;

    [JsonIgnore]
    public SkillType CombinedType
    {
        get
        {
            SkillType result = SkillType.None;
            for (int i = 0; i < Types.Count; i++)
            {
                result |= Types[i];
            }
            return result;
        }
    }
}

public sealed class CleaveSkillDefinition : SkillDefinition
{
    [JsonPropertyName("coneAngleDeg")]
    public float ConeAngleDeg { get; set; } = 180.0f;

    [JsonIgnore]
    public override float ActivationConeAngleDeg => ConeAngleDeg;
}

public sealed class LeapSkillDefinition : SkillDefinition
{
    [JsonPropertyName("leapDuration")]
    public float LeapDuration { get; set; } = 0.42f;

    [JsonPropertyName("leapArcHeight")]
    public float LeapArcHeight { get; set; } = 2.4f;
}

public sealed class SpinSkillDefinition : SkillDefinition
{
    [JsonPropertyName("spinCount")]
    public int SpinCount { get; set; } = 2;

    [JsonPropertyName("spinDuration")]
    public float SpinDuration { get; set; } = 0.34f;
}

public sealed class ShieldAttackSkillDefinition : SkillDefinition
{
    [JsonPropertyName("splashDamageMultiplier")]
    public float SplashDamageMultiplier { get; set; } = 1.5f;

    [JsonPropertyName("coneAngleDeg")]
    public float ConeAngleDeg { get; set; } = 180.0f;

    [JsonPropertyName("chargeSpeedMultiplier")]
    public float ChargeSpeedMultiplier { get; set; } = 2.4f;
}

public sealed class ShieldBashSkillDefinition : SkillDefinition
{
    [JsonPropertyName("coneAngleDeg")]
    public float ConeAngleDeg { get; set; } = 100.0f;

    [JsonIgnore]
    public override float ActivationConeAngleDeg => ConeAngleDeg;
}

public sealed class StabSkillDefinition : SkillDefinition
{
    [JsonPropertyName("windupSeconds")]
    public float WindupSeconds { get; set; } = 0.5f;

    [JsonPropertyName("dashDuration")]
    public float DashDuration { get; set; } = 0.5f;
}

public sealed class RainOfArrowsSkillDefinition : SkillDefinition
{
    [JsonPropertyName("arrowCount")]
    public int ArrowCount { get; set; } = 10;

    [JsonPropertyName("arrowImpactRadius")]
    public float ArrowImpactRadius { get; set; } = 0.85f;

    [JsonPropertyName("windupSeconds")]
    public float WindupSeconds { get; set; } = 0.35f;

    [JsonPropertyName("rainDuration")]
    public float RainDuration { get; set; } = 0.45f;

    [JsonPropertyName("dropHeight")]
    public float DropHeight { get; set; } = 9.5f;
}

public sealed class ChargedShotSkillDefinition : SkillDefinition
{
    [JsonPropertyName("chargeDuration")]
    public float ChargeDuration { get; set; } = 1.5f;

    [JsonPropertyName("projectileSpeedMultiplier")]
    public float ProjectileSpeedMultiplier { get; set; } = 2.0f;
}

public sealed class TotemAuraSkillDefinition : SkillDefinition
{
    [JsonPropertyName("tickIntervalSeconds")]
    public float TickIntervalSeconds { get; set; } = 1.0f;

    [JsonPropertyName("durationSeconds")]
    public float DurationSeconds { get; set; } = 8.0f;

    [JsonPropertyName("castWindupSeconds")]
    public float CastWindupSeconds { get; set; } = 0.25f;
}

public sealed class ElementalProcSkillDefinition : SkillDefinition
{
    [JsonPropertyName("triggerElement")]
    public WeaponElement TriggerElement { get; set; } = WeaponElement.Fire;

    [JsonPropertyName("dropHeight")]
    public float DropHeight { get; set; } = 0.0f;

    [JsonPropertyName("fallSpeed")]
    public float FallSpeed { get; set; } = 0.0f;

    [JsonPropertyName("scaleFallSpeedWithAttackSpeed")]
    public bool ScaleFallSpeedWithAttackSpeed { get; set; }

    [JsonPropertyName("stunDurationSeconds")]
    public float StunDurationSeconds { get; set; } = 0.0f;
}

public sealed class SkillActivationConditions
{
    [JsonPropertyName("minRange")]
    public float MinRange { get; set; }

    [JsonPropertyName("maxRange")]
    public float MaxRange { get; set; } = 3.0f;

    // Optional override: null = true for non-Movement skills, false for Movement gap-closers.
    [JsonPropertyName("scaleRangeWithAoe")]
    public bool? ScaleRangeWithAoe { get; set; }

    // Weighted thresholds per rarity (e.g. Normal=3 -> 1/3 weight each; triggers when sum >= 1.0).
    [JsonPropertyName("minTargetsByRarity")]
    public Dictionary<string, int> MinTargetsByRarity { get; set; } = new();
}

public readonly record struct SkillCooldownInfo(
    string Id,
    string DisplayName,
    float RemainingCooldown,
    float MaxCooldown,
    bool IsWeaponAvailable
);

public static class SkillDataLoader
{
    private const string ConfigPath = "res://data/skills.json";
    private static SkillDatabase? _cached;

    public static SkillDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Skills config not found at '{ConfigPath}'.");
            _cached = new SkillDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new SkillDatabase();
            return _cached;
        }

        try
        {
            var options = new JsonSerializerOptions
            {
                AllowTrailingCommas = true,
                ReadCommentHandling = JsonCommentHandling.Skip
            };
            _cached = JsonSerializer.Deserialize<SkillDatabase>(file.GetAsText(), options) ?? new SkillDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new SkillDatabase();
        }

        return _cached;
    }
}
