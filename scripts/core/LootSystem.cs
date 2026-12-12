using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

public sealed class LootTableConfig
{
    [JsonPropertyName("rarityModifiers")]
    public Dictionary<string, RarityLootModifier> RarityModifiers { get; set; } = new();

    [JsonPropertyName("items")]
    public List<LootItemDefinition> Items { get; set; } = new();
}

public sealed class RarityLootModifier
{
    [JsonPropertyName("chanceMultiplier")]
    public float ChanceMultiplier { get; set; } = 1.0f;

    [JsonPropertyName("quantityMultiplier")]
    public float QuantityMultiplier { get; set; } = 1.0f;

    [JsonPropertyName("bonusRolls")]
    public int BonusRolls { get; set; }
}

public sealed class LootItemDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Item";

    [JsonPropertyName("colorHex")]
    public string ColorHex { get; set; } = "#FFFFFF";

    [JsonPropertyName("minLevel")]
    public int MinLevel { get; set; } = 1;

    // 0 means no upper level cap.
    [JsonPropertyName("maxLevel")]
    public int MaxLevel { get; set; }

    [JsonPropertyName("minRarity")]
    public MobRarity MinRarity { get; set; } = MobRarity.Normal;

    [JsonPropertyName("baseDropChance")]
    public float BaseDropChance { get; set; } = 0.25f;

    // 0 means quantity is dynamically computed from difficulty, level, and rarity.
    [JsonPropertyName("minQuantity")]
    public int MinQuantity { get; set; }

    // 0 means quantity is dynamically computed from difficulty, level, and rarity.
    [JsonPropertyName("maxQuantity")]
    public int MaxQuantity { get; set; }

    [JsonPropertyName("dynamicQuantityBase")]
    public float DynamicQuantityBase { get; set; } = 1.0f;
}

public readonly record struct LootDropResult(
    string ItemId,
    string DisplayName,
    int Quantity,
    Color Color
);

public static class LootResolver
{
    private const string ConfigPath = "res://data/loot_table.json";
    private static LootTableConfig? _cached;

    public static LootTableConfig GetTable()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Loot table not found at '{ConfigPath}'.");
            _cached = new LootTableConfig();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new LootTableConfig();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<LootTableConfig>(file.GetAsText()) ?? new LootTableConfig();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new LootTableConfig();
        }

        return _cached;
    }

    public static List<LootDropResult> RollDrops(MapRunContext runContext, int mobLevel, MobRarity mobRarity)
    {
        LootTableConfig table = GetTable();
        RarityLootModifier modifier = GetModifier(table, mobRarity);

        int effectiveLevel = Math.Max(runContext.MapLevel, mobLevel);
        float difficulty = MathF.Max(0.25f, runContext.Difficulty);
        int totalRolls = 1 + Math.Max(0, modifier.BonusRolls);

        var aggregated = new Dictionary<string, (LootItemDefinition Def, int Qty)>();

        for (int roll = 0; roll < totalRolls; roll++)
        {
            foreach (LootItemDefinition item in table.Items)
            {
                if (!CanDrop(item, effectiveLevel, mobRarity))
                {
                    continue;
                }

                float difficultyBonus = 1.0f + (difficulty - 1.0f) * 0.25f;
                float chance = Math.Clamp(item.BaseDropChance * modifier.ChanceMultiplier * difficultyBonus, 0.0f, 1.0f);
                if (GD.Randf() > chance)
                {
                    continue;
                }

                int quantity = ComputeQuantity(item, effectiveLevel, difficulty, modifier.QuantityMultiplier);
                if (quantity <= 0)
                {
                    continue;
                }

                if (aggregated.TryGetValue(item.Id, out var existing))
                {
                    aggregated[item.Id] = (existing.Def, existing.Qty + quantity);
                }
                else
                {
                    aggregated[item.Id] = (item, quantity);
                }
            }
        }

        var results = new List<LootDropResult>(aggregated.Count);
        foreach (var entry in aggregated.Values)
        {
            results.Add(new LootDropResult(
                entry.Def.Id,
                entry.Def.DisplayName,
                entry.Qty,
                Color.FromHtml(entry.Def.ColorHex)
            ));
        }

        return results;
    }

    private static bool CanDrop(LootItemDefinition item, int effectiveLevel, MobRarity mobRarity)
    {
        if (effectiveLevel < item.MinLevel)
        {
            return false;
        }

        if (item.MaxLevel > 0 && effectiveLevel > item.MaxLevel)
        {
            return false;
        }

        return mobRarity >= item.MinRarity;
    }

    private static int ComputeQuantity(
        LootItemDefinition item,
        int effectiveLevel,
        float difficulty,
        float rarityQuantityMultiplier)
    {
        // Quantity 0 is a sentinel meaning "calculate dynamically from difficulty, level, and mob rarity".
        if (item.MinQuantity == 0 && item.MaxQuantity == 0)
        {
            float levelFactor = 1.0f + (effectiveLevel - 1) * 0.2f;
            float variance = (float)GD.RandRange(0.8, 1.25);
            float raw = item.DynamicQuantityBase * difficulty * levelFactor * rarityQuantityMultiplier * variance;
            return Math.Max(1, Mathf.RoundToInt(raw));
        }

        int minQty = Math.Max(1, item.MinQuantity);
        int maxQty = Math.Max(minQty, item.MaxQuantity);
        int baseRoll = GD.RandRange(minQty, maxQty);
        float scaled = baseRoll * (1.0f + MathF.Max(0.0f, difficulty - 1.0f) * 0.35f);
        return Math.Max(1, Mathf.RoundToInt(scaled));
    }

    private static RarityLootModifier GetModifier(LootTableConfig table, MobRarity rarity)
    {
        if (table.RarityModifiers.TryGetValue(rarity.ToString(), out RarityLootModifier? mod) && mod != null)
        {
            return mod;
        }

        return new RarityLootModifier();
    }
}
