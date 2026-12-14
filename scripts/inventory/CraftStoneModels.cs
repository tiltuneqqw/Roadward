using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Inventory;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CraftStoneRarity
{
    Common,
    Magic,
    Rare,
    Mythic
}

public sealed class CraftStoneDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Reroll Stone";

    [JsonPropertyName("rarity")]
    public CraftStoneRarity Rarity { get; set; } = CraftStoneRarity.Common;

    [JsonPropertyName("stoneTier")]
    public int StoneTier { get; set; } = 1;

    [JsonPropertyName("colorHex")]
    public string ColorHex { get; set; } = "#C8D2DC";

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    // 0 = all available affix tiers [1..maxAffixTier]; N > 0 = strictly top N tiers [max(1, maxTier-N+1)..maxTier].
    [JsonPropertyName("topTiersOnly")]
    public int TopTiersOnly { get; set; }

    [JsonPropertyName("maxStack")]
    public int MaxStack { get; set; } = 99;

    [JsonPropertyName("minLevel")]
    public int MinLevel { get; set; } = 1;

    [JsonPropertyName("maxLevel")]
    public int MaxLevel { get; set; }

    [JsonPropertyName("minMobRarity")]
    public MobRarity MinMobRarity { get; set; } = MobRarity.Normal;

    [JsonPropertyName("baseDropChance")]
    public float BaseDropChance { get; set; } = 0.08f;

    public Color GetColor() => Color.FromHtml(ColorHex);

    public (int MinTier, int MaxTier) ResolveAllowedTierRange(int itemMaxAffixTier)
    {
        if (itemMaxAffixTier <= 0)
        {
            return (0, 0);
        }

        if (TopTiersOnly <= 0)
        {
            return (1, itemMaxAffixTier);
        }

        int minTier = Math.Max(1, itemMaxAffixTier - TopTiersOnly + 1);
        return (minTier, itemMaxAffixTier);
    }
}

public sealed class CraftStoneDatabase
{
    [JsonPropertyName("stones")]
    public List<CraftStoneDefinition> Stones { get; set; } = new();

    public CraftStoneDefinition? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return Stones.Find(s => string.Equals(s.Id, id, StringComparison.Ordinal));
    }
}

public static class CraftStoneDataLoader
{
    private const string ConfigPath = "res://data/craft_stones.json";
    private static CraftStoneDatabase? _cached;

    public static CraftStoneDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Craft stones config not found at '{ConfigPath}'.");
            _cached = new CraftStoneDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new CraftStoneDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<CraftStoneDatabase>(file.GetAsText()) ?? new CraftStoneDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new CraftStoneDatabase();
        }

        return _cached;
    }
}
