using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.Core;

public enum LootDropKind
{
    Currency,
    CraftStone,
    UpgradeCurrency,
    PassiveOrb
}

public sealed class LootFormulaConfig
{
    [JsonPropertyName("quantityLevelWeight")]
    public float QuantityLevelWeight { get; set; } = 0.25f;

    [JsonPropertyName("chanceLevelWeight")]
    public float ChanceLevelWeight { get; set; } = 0.04f;

    [JsonPropertyName("difficultyWeight")]
    public float DifficultyWeight { get; set; } = 0.50f;
}

public sealed class LootTableConfig
{
    [JsonPropertyName("formula")]
    public LootFormulaConfig Formula { get; set; } = new();

    [JsonPropertyName("rarityModifiers")]
    public Dictionary<string, RarityLootModifier> RarityModifiers { get; set; } = new();

    [JsonPropertyName("items")]
    public List<LootItemDefinition> Items { get; set; } = new();
}

public sealed class RarityLootModifier
{
    [JsonPropertyName("rarityBonus")]
    public float RarityBonus { get; set; }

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

    // 0 means quantity is dynamically computed via the unified loot formula.
    [JsonPropertyName("minQuantity")]
    public int MinQuantity { get; set; }

    [JsonPropertyName("maxQuantity")]
    public int MaxQuantity { get; set; }

    [JsonPropertyName("dynamicQuantityBase")]
    public float DynamicQuantityBase { get; set; } = 1.0f;
}

public readonly record struct LootDropResult(
    string ItemId,
    string DisplayName,
    int Quantity,
    Color Color,
    LootDropKind Kind = LootDropKind.Currency
);

public static class LootResolver
{
    private const string ConfigPath = "res://data/loot_table.json";
    private static LootTableConfig? _cached;

    public static LootTableConfig GetTable()
    {
        if (_cached != null) return _cached;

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

    // Unified formula: base * (1 + area_lvl * weight) * (1 + monster_rarity) * (1 + area_diff)
    public static List<LootDropResult> RollDrops(MapRunContext runContext, int mobLevel, MobRarity mobRarity)
    {
        LootTableConfig table = GetTable();
        LootFormulaConfig formula = table.Formula ?? new LootFormulaConfig();
        RarityLootModifier modifier = GetModifier(table, mobRarity);

        int areaLevel = Math.Max(1, Math.Max(runContext.MapLevel, mobLevel));
        float areaDiffBonus = MathF.Max(0.0f, runContext.Difficulty - 1.0f) * MathF.Max(0.0f, formula.DifficultyWeight);

        float rarityMult = 1.0f + MathF.Max(0.0f, modifier.RarityBonus);
        float diffMult = 1.0f + areaDiffBonus;
        float chanceMult = (1.0f + areaLevel * MathF.Max(0.0f, formula.ChanceLevelWeight)) * rarityMult * diffMult;
        float qtyMult = (1.0f + areaLevel * MathF.Max(0.0f, formula.QuantityLevelWeight)) * rarityMult * diffMult;

        int totalRolls = 1 + Math.Max(0, modifier.BonusRolls);
        var aggregated = new Dictionary<string, (LootItemDefinition Def, int Qty)>();

        for (int roll = 0; roll < totalRolls; roll++)
        {
            foreach (LootItemDefinition item in table.Items)
            {
                if (!CanDrop(item.MinLevel, item.MaxLevel, item.MinRarity, areaLevel, mobRarity)) continue;

                float chance = Math.Clamp(item.BaseDropChance * chanceMult, 0.0f, 0.95f);
                if (Random.Shared.NextSingle() > chance) continue;

                int quantity = ComputeQuantity(item, qtyMult);
                if (quantity <= 0) continue;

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
                Color.FromHtml(entry.Def.ColorHex),
                LootDropKind.Currency));
        }

        RollUpgradeCurrencyDrops(results, areaLevel, mobRarity, chanceMult);
        RollCraftStoneDrops(results, areaLevel, mobRarity, chanceMult);
        RollBossPassiveOrbDrop(results, areaLevel, mobRarity);
        return results;
    }

    private static void RollBossPassiveOrbDrop(List<LootDropResult> results, int areaLevel, MobRarity mobRarity)
    {
        if (mobRarity != MobRarity.Boss) return;

        int rewardQty = PassiveTreeService.ComputeBossFirstKillOrbReward(areaLevel, PlayerProfileService.Profile);
        if (rewardQty <= 0) return;

        PassiveOrbConfig orb = PassiveTreeDataLoader.Get().Config.OrbItem;
        results.Add(new LootDropResult(orb.Id, orb.DisplayName, rewardQty, orb.GetColor(), LootDropKind.PassiveOrb));
    }

    private static void RollUpgradeCurrencyDrops(
        List<LootDropResult> results,
        int areaLevel,
        MobRarity mobRarity,
        float chanceMult)
    {
        UpgradeCurrencyDatabase db = UpgradeCurrencyDataLoader.Get();
        for (int i = 0; i < db.Currencies.Count; i++)
        {
            UpgradeCurrencyDefinition cur = db.Currencies[i];
            if (!CanDrop(cur.MinLevel, cur.MaxLevel, cur.MinMobRarity, areaLevel, mobRarity)) continue;

            float chance = Math.Clamp(cur.BaseDropChance * chanceMult, 0.0f, 0.90f);
            if (Random.Shared.NextSingle() > chance) continue;

            results.Add(new LootDropResult(cur.Id, cur.DisplayName, 1, cur.GetColor(), LootDropKind.UpgradeCurrency));
        }
    }

    private static void RollCraftStoneDrops(
        List<LootDropResult> results,
        int areaLevel,
        MobRarity mobRarity,
        float chanceMult)
    {
        CraftStoneDatabase db = CraftStoneDataLoader.Get();
        for (int i = 0; i < db.Stones.Count; i++)
        {
            CraftStoneDefinition stone = db.Stones[i];
            if (!CanDrop(stone.MinLevel, stone.MaxLevel, stone.MinMobRarity, areaLevel, mobRarity)) continue;

            float chance = Math.Clamp(stone.BaseDropChance * chanceMult, 0.0f, 0.90f);
            if (Random.Shared.NextSingle() > chance) continue;

            results.Add(new LootDropResult(stone.Id, stone.DisplayName, 1, stone.GetColor(), LootDropKind.CraftStone));
        }
    }

    private static bool CanDrop(int minLevel, int maxLevel, MobRarity minRarity, int areaLevel, MobRarity mobRarity)
    {
        if (areaLevel < minLevel) return false;
        if (maxLevel > 0 && areaLevel > maxLevel) return false;
        return mobRarity >= minRarity;
    }

    private static int ComputeQuantity(LootItemDefinition item, float qtyMult)
    {
        if (item.MinQuantity == 0 && item.MaxQuantity == 0)
        {
            float variance = 0.85f + Random.Shared.NextSingle() * 0.35f;
            return Math.Max(1, Mathf.RoundToInt(item.DynamicQuantityBase * qtyMult * variance));
        }

        int minQty = Math.Max(1, item.MinQuantity);
        int maxQty = Math.Max(minQty, item.MaxQuantity);
        int baseRoll = Random.Shared.Next(minQty, maxQty + 1);
        return Math.Max(1, Mathf.RoundToInt(baseRoll * qtyMult));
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
