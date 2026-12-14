using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Inventory;

public sealed class UpgradeCurrencyDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Upgrade Currency";

    [JsonPropertyName("shortLabel")]
    public string ShortLabel { get; set; } = "UPG";

    [JsonPropertyName("targetTierId")]
    public string TargetTierId { get; set; } = "copper";

    [JsonPropertyName("colorHex")]
    public string ColorHex { get; set; } = "#D9824B";

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("maxStack")]
    public int MaxStack { get; set; } = 999;

    [JsonPropertyName("minLevel")]
    public int MinLevel { get; set; } = 1;

    [JsonPropertyName("maxLevel")]
    public int MaxLevel { get; set; }

    [JsonPropertyName("minMobRarity")]
    public MobRarity MinMobRarity { get; set; } = MobRarity.Normal;

    [JsonPropertyName("baseDropChance")]
    public float BaseDropChance { get; set; } = 0.20f;

    public Color GetColor() => Color.FromHtml(ColorHex);
}

public sealed class UpgradeCurrencyDatabase
{
    [JsonPropertyName("currencies")]
    public List<UpgradeCurrencyDefinition> Currencies { get; set; } = new();

    public UpgradeCurrencyDefinition? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return Currencies.Find(c => string.Equals(c.Id, id, StringComparison.Ordinal));
    }
}

public static class UpgradeCurrencyDataLoader
{
    private const string ConfigPath = "res://data/upgrade_currencies.json";
    private static UpgradeCurrencyDatabase? _cached;

    public static UpgradeCurrencyDatabase Get()
    {
        if (_cached != null) return _cached;

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Upgrade currencies config not found at '{ConfigPath}'.");
            _cached = new UpgradeCurrencyDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new UpgradeCurrencyDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<UpgradeCurrencyDatabase>(file.GetAsText()) ?? new UpgradeCurrencyDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new UpgradeCurrencyDatabase();
        }

        return _cached;
    }
}
