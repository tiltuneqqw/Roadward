using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WeaponType
{
    OneHandSword,
    TwoHandSword,
    OneHandAxe,
    TwoHandAxe,
    Shield,
    Bow,
    Quiver,
    OneHandStaff,
    TwoHandStaff,
    TwoHandQuarterstaff,
    OneHandDagger,
    Spellbook,
    TwoHandTotem
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WeaponElement
{
    None,
    Fire,
    Lightning,
    Earth
}

public enum EquipmentSlot
{
    MainHand,
    OffHand
}

public sealed class WeaponDatabase
{
    [JsonPropertyName("startingEquipment")]
    public StartingEquipmentConfig StartingEquipment { get; set; } = new();

    [JsonPropertyName("weapons")]
    public List<WeaponDefinition> Weapons { get; set; } = new();

    public WeaponDefinition? FindById(string id)
    {
        return Weapons.Find(w => string.Equals(w.Id, id, StringComparison.Ordinal));
    }
}

public sealed class StartingEquipmentConfig
{
    [JsonPropertyName("mainHandId")]
    public string MainHandId { get; set; } = "shortsword";

    [JsonPropertyName("offHandId")]
    public string OffHandId { get; set; } = "buckler";
}

public sealed class WeaponDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Weapon";

    [JsonPropertyName("craftableInForge")]
    public bool CraftableInForge { get; set; }

    [JsonPropertyName("type")]
    public WeaponType Type { get; set; } = WeaponType.OneHandSword;

    [JsonPropertyName("damageType")]
    public DamageType DamageType { get; set; } = DamageType.Physical;

    [JsonPropertyName("element")]
    public WeaponElement Element { get; set; } = WeaponElement.None;

    [JsonPropertyName("tags")]
    public List<string> Tags { get; set; } = new();

    public bool HasTag(string tag)
    {
        for (int i = 0; i < Tags.Count; i++)
        {
            if (string.Equals(Tags[i], tag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    [JsonPropertyName("baseMinDamage")]
    public int BaseMinDamage { get; set; } = 1;

    [JsonPropertyName("baseMaxDamage")]
    public int BaseMaxDamage { get; set; } = 2;

    [JsonPropertyName("attackSpeedBase")]
    public float AttackSpeedBase { get; set; } = 1.0f;

    // Percentage, e.g. 6.0 = 6% crit chance.
    [JsonPropertyName("baseCritChance")]
    public float BaseCritChance { get; set; } = 5.0f;

    // Percentage, e.g. 150.0 = 150% (1.5x damage on crit).
    [JsonPropertyName("baseCritDamage")]
    public float BaseCritDamage { get; set; } = 150.0f;

    // Percentage, e.g. 20.0 = 20% chance to block Physical melee/ranged hits.
    [JsonPropertyName("blockChancePercent")]
    public float BlockChancePercent { get; set; }

    // Multiplier when striking an enemy from behind (1.1 default for weapons, 1.2 for daggers).
    [JsonPropertyName("backAttackDamageMultiplier")]
    public float BackAttackDamageMultiplier { get; set; } = 1.1f;

    public bool IsTwoHanded => Type is WeaponType.TwoHandSword
        or WeaponType.TwoHandAxe
        or WeaponType.TwoHandStaff
        or WeaponType.TwoHandQuarterstaff
        or WeaponType.Bow
        or WeaponType.TwoHandTotem;

    public bool IsOffHandOnly => Type is WeaponType.Shield or WeaponType.Quiver or WeaponType.Spellbook;
}

public readonly record struct EffectiveWeaponStats(
    int MinDamage,
    int MaxDamage,
    float AttackSpeed,
    float CritChancePercent,
    float CritDamagePercent,
    float BlockChancePercent,
    float BackAttackDamageMultiplier,
    DamageType PrimaryDamageType = DamageType.Physical,
    int ElementalMinDamage = 0,
    int ElementalMaxDamage = 0
);

public static class WeaponDataLoader
{
    private const string ConfigPath = "res://data/weapons.json";
    private static WeaponDatabase? _cached;

    public static WeaponDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Weapons config not found at '{ConfigPath}'.");
            _cached = new WeaponDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new WeaponDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<WeaponDatabase>(file.GetAsText()) ?? new WeaponDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new WeaponDatabase();
        }

        return _cached;
    }
}
