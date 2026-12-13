using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Inventory;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StatType
{
    MaxHpFlat,
    PhysicalDamageFlat,
    PhysicalDamagePercent,
    AttackSpeedPercent,
    CritChanceFlat,
    CritDamageFlat,
    BlockChanceFlat,
    ArmorFlat,
    ArmorPercent,
    EvasionFlat,
    PhantomVeilFlat,
    MoveSpeedPercent
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ModifierOp
{
    Flat,
    PercentAdd,
    PercentMult
}

public sealed class AffixTierRange
{
    [JsonPropertyName("tier")]
    public int Tier { get; set; } = 1;

    [JsonPropertyName("minValue")]
    public float MinValue { get; set; }

    [JsonPropertyName("maxValue")]
    public float MaxValue { get; set; }
}

public sealed class AffixDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Affix";

    [JsonPropertyName("statType")]
    public StatType StatType { get; set; } = StatType.PhysicalDamageFlat;

    [JsonPropertyName("modifierOp")]
    public ModifierOp ModifierOp { get; set; } = ModifierOp.Flat;

    [JsonPropertyName("eligibleCategories")]
    public List<string> EligibleCategories { get; set; } = new();

    [JsonPropertyName("tiers")]
    public List<AffixTierRange> Tiers { get; set; } = new();
}

public sealed class AffixDatabase
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("rollingEnabled")]
    public bool RollingEnabled { get; set; }

    [JsonPropertyName("affixes")]
    public List<AffixDefinition> Affixes { get; set; } = new();

    public AffixDefinition? FindById(string id)
    {
        return Affixes.Find(a => string.Equals(a.Id, id, StringComparison.Ordinal));
    }
}

public sealed class AffixInstance
{
    [JsonPropertyName("affixId")]
    public string AffixId { get; set; } = string.Empty;

    [JsonPropertyName("tier")]
    public int Tier { get; set; } = 1;

    [JsonPropertyName("value")]
    public float Value { get; set; }

    public string FormatDisplay()
    {
        AffixDefinition? def = AffixDataLoader.Get().FindById(AffixId);
        string name = def?.DisplayName ?? AffixId;
        string suffix = def?.ModifierOp == ModifierOp.PercentAdd || def?.ModifierOp == ModifierOp.PercentMult ? "%" : string.Empty;
        return $"[T{Tier}] +{Value:0.#}{suffix} {name}";
    }
}

public static class AffixDataLoader
{
    private const string ConfigPath = "res://data/affixes.json";
    private static AffixDatabase? _cached;

    public static AffixDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Affixes config not found at '{ConfigPath}'.");
            _cached = new AffixDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new AffixDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<AffixDatabase>(file.GetAsText()) ?? new AffixDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new AffixDatabase();
        }

        return _cached;
    }
}
