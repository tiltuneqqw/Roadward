using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Inventory;

public sealed class AffixSlotRule
{
    [JsonPropertyName("matchTag")]
    public string MatchTag { get; set; } = string.Empty;

    [JsonPropertyName("slotsByMaterial")]
    public Dictionary<string, int> SlotsByMaterial { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class AffixSlotConfig
{
    [JsonPropertyName("defaultByMaterial")]
    public Dictionary<string, int> DefaultByMaterial { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("rules")]
    public List<AffixSlotRule> Rules { get; set; } = new();

    public int ResolveSlotCount(EquipmentInstance item, string materialTierId)
    {
        for (int i = 0; i < Rules.Count; i++)
        {
            AffixSlotRule rule = Rules[i];
            if (!string.IsNullOrWhiteSpace(rule.MatchTag) && item.HasTag(rule.MatchTag))
            {
                if (TryGetIgnoreCase(rule.SlotsByMaterial, materialTierId, out int count))
                {
                    return Math.Max(0, count);
                }
            }
        }

        if (TryGetIgnoreCase(DefaultByMaterial, materialTierId, out int defaultCount))
        {
            return Math.Max(0, defaultCount);
        }

        return MaterialDataLoader.Get().GetOrDefault(materialTierId).AffixSlots;
    }

    private static bool TryGetIgnoreCase(Dictionary<string, int>? map, string key, out int value)
    {
        value = 0;
        if (map == null || string.IsNullOrWhiteSpace(key)) return false;
        if (map.TryGetValue(key, out value)) return true;

        foreach (var kv in map)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = kv.Value;
                return true;
            }
        }
        return false;
    }
}

public static class AffixSlotConfigLoader
{
    private const string ConfigPath = "res://data/affix_slots.json";
    private static AffixSlotConfig? _cached;

    public static AffixSlotConfig Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Affix slots config not found at '{ConfigPath}'.");
            _cached = new AffixSlotConfig();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new AffixSlotConfig();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<AffixSlotConfig>(file.GetAsText()) ?? new AffixSlotConfig();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new AffixSlotConfig();
        }

        return _cached;
    }
}
