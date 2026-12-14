using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DamageType
{
    Physical,
    Magical
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ArmorSlot
{
    Chest,
    Helmet,
    Pants,
    Gloves,
    Boots
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ArmorDefenseType
{
    Armor,
    Evasion,
    PhantomVeil
}

public sealed class ArmorDatabase
{
    [JsonPropertyName("formulas")]
    public DefenseFormulaConfig Formulas { get; set; } = new();

    [JsonPropertyName("startingArmor")]
    public StartingArmorConfig StartingArmor { get; set; } = new();

    [JsonPropertyName("armors")]
    public List<ArmorDefinition> Armors { get; set; } = new();

    public ArmorDefinition? FindById(string id)
    {
        return Armors.Find(a => string.Equals(a.Id, id, StringComparison.Ordinal));
    }
}

public sealed class DefenseFormulaConfig
{
    [JsonPropertyName("armorConstant")]
    public float ArmorConstant { get; set; } = 450.0f;

    [JsonPropertyName("evasionConstant")]
    public float EvasionConstant { get; set; } = 500.0f;

    [JsonPropertyName("armorExponent")]
    public float ArmorExponent { get; set; } = 1.0f;

    [JsonPropertyName("evasionExponent")]
    public float EvasionExponent { get; set; } = 1.0f;

    [JsonPropertyName("maxArmorReduction")]
    public float MaxArmorReduction { get; set; } = 0.90f;

    [JsonPropertyName("maxEvasionChance")]
    public float MaxEvasionChance { get; set; } = 0.90f;

    [JsonPropertyName("veilRechargeDelaySeconds")]
    public float VeilRechargeDelaySeconds { get; set; } = 2.0f;

    [JsonPropertyName("veilRechargeFlatPerSecond")]
    public float VeilRechargeFlatPerSecond { get; set; } = 5.0f;
}

public sealed class StartingArmorConfig
{
    [JsonPropertyName("chestId")]
    public string ChestId { get; set; } = string.Empty;

    [JsonPropertyName("helmetId")]
    public string HelmetId { get; set; } = string.Empty;

    [JsonPropertyName("pantsId")]
    public string PantsId { get; set; } = string.Empty;

    [JsonPropertyName("glovesId")]
    public string GlovesId { get; set; } = string.Empty;

    [JsonPropertyName("bootsId")]
    public string BootsId { get; set; } = string.Empty;
}

public sealed class ArmorDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Armor";

    [JsonPropertyName("craftableInForge")]
    public bool CraftableInForge { get; set; }

    [JsonPropertyName("slot")]
    public ArmorSlot Slot { get; set; } = ArmorSlot.Chest;

    [JsonPropertyName("defenseType")]
    public ArmorDefenseType DefenseType { get; set; } = ArmorDefenseType.Armor;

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

    [JsonPropertyName("flatArmor")]
    public int FlatArmor { get; set; }

    [JsonPropertyName("flatEvasion")]
    public int FlatEvasion { get; set; }

    [JsonPropertyName("flatPhantomVeil")]
    public int FlatPhantomVeil { get; set; }

    [JsonPropertyName("flatHp")]
    public int FlatHp { get; set; }

    [JsonPropertyName("flatVeilRegen")]
    public float FlatVeilRegen { get; set; }

    [JsonPropertyName("flatMoveSpeed")]
    public float FlatMoveSpeed { get; set; }

    [JsonPropertyName("flatTurnSpeed")]
    public float FlatTurnSpeed { get; set; }
}

public readonly record struct EffectiveDefenseStats(
    int TotalArmor,
    int TotalEvasion,
    int MaxPhantomVeil,
    float ArmorReductionPercent,
    float EvasionChancePercent
);

public static class ArmorDataLoader
{
    private const string ConfigPath = "res://data/armor.json";
    private static ArmorDatabase? _cached;

    public static ArmorDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Armor config not found at '{ConfigPath}'.");
            _cached = new ArmorDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new ArmorDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<ArmorDatabase>(file.GetAsText()) ?? new ArmorDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new ArmorDatabase();
        }

        return _cached;
    }
}
