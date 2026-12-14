using System;
using System.Collections.Generic;

namespace LetTheDeadManTalk.Inventory;

public readonly record struct OwnedRerollStone(
    CraftStoneDefinition Stone,
    int Count
);

public readonly record struct RerollPreview(
    bool CanReroll,
    bool HasEmptySlots,
    int UnlockedSlots,
    int FilledSlots,
    int EligiblePoolSize,
    string? BlockReason
);

public static class AffixRollService
{
    public static int ResolveSlotCount(EquipmentInstance item, string? materialTierId = null)
    {
        string tierId = string.IsNullOrWhiteSpace(materialTierId) ? item.MaterialTierId : materialTierId;
        return AffixSlotConfigLoader.Get().ResolveSlotCount(item, tierId);
    }

    public static void SyncUnlockedSlots(EquipmentInstance item)
    {
        int expected = ResolveSlotCount(item);
        if (expected > item.UnlockedAffixSlots)
        {
            item.UnlockedAffixSlots = expected;
        }
    }

    public static List<AffixDefinition> GetEligibleAffixes(EquipmentInstance item)
    {
        AffixDatabase db = AffixDataLoader.Get();
        var result = new List<AffixDefinition>();
        for (int i = 0; i < db.Affixes.Count; i++)
        {
            AffixDefinition def = db.Affixes[i];
            if (def.Tiers.Count > 0 && def.IsEligibleFor(item))
            {
                result.Add(def);
            }
        }
        return result;
    }

    // Single lookup point for owned reroll stones (currently Backpack; future Stash plugs in right here).
    public static List<OwnedRerollStone> GetOwnedRerollStones(PlayerProfile profile)
    {
        profile.EnsureInitialized();
        CraftStoneDatabase db = CraftStoneDataLoader.Get();
        var owned = new List<OwnedRerollStone>();

        for (int i = 0; i < db.Stones.Count; i++)
        {
            CraftStoneDefinition stone = db.Stones[i];
            int count = profile.Backpack.GetCraftStoneCount(stone.Id);
            if (count > 0)
            {
                owned.Add(new OwnedRerollStone(stone, count));
            }
        }

        owned.Sort((a, b) => a.Stone.StoneTier.CompareTo(b.Stone.StoneTier));
        return owned;
    }

    // Recommends the highest owned stone whose tier does NOT exceed the item's max affix tier
    // so new players never accidentally burn a Mythic stone on Copper gear.
    public static CraftStoneDefinition? PickRecommendedStone(PlayerProfile profile, EquipmentInstance item)
    {
        List<OwnedRerollStone> owned = GetOwnedRerollStones(profile);
        if (owned.Count == 0) return null;

        int itemMaxTier = Math.Max(1, item.GetMaterialTier().MaxAffixTier);
        CraftStoneDefinition? bestSafe = null;
        for (int i = 0; i < owned.Count; i++)
        {
            CraftStoneDefinition stone = owned[i].Stone;
            if (stone.StoneTier <= itemMaxTier)
            {
                bestSafe = stone;
            }
        }

        return bestSafe ?? owned[0].Stone;
    }

    public static bool IsStoneOverTierForItem(CraftStoneDefinition stone, EquipmentInstance item)
    {
        int itemMaxTier = Math.Max(1, item.GetMaterialTier().MaxAffixTier);
        return stone.StoneTier > itemMaxTier;
    }

    public static RerollPreview GetPreview(EquipmentInstance item)
    {
        SyncUnlockedSlots(item);
        List<AffixDefinition> pool = GetEligibleAffixes(item);

        if (item.UnlockedAffixSlots <= 0)
        {
            return new RerollPreview(false, false, 0, item.Affixes.Count, pool.Count, "No affix slots unlocked (upgrade to Copper+).");
        }

        if (pool.Count == 0)
        {
            return new RerollPreview(false, false, item.UnlockedAffixSlots, item.Affixes.Count, 0, "No eligible affixes configured for this item's tags yet.");
        }

        int maxFillable = Math.Min(item.UnlockedAffixSlots, pool.Count);
        bool hasEmpty = item.Affixes.Count < maxFillable;
        return new RerollPreview(true, hasEmpty, item.UnlockedAffixSlots, item.Affixes.Count, pool.Count, null);
    }

    public static ForgeActionResult TryRollEmptySlots(PlayerProfile profile, EquipmentInstance item, string? stoneId)
    {
        profile.EnsureInitialized();
        RerollPreview preview = GetPreview(item);
        if (!preview.CanReroll)
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, preview.BlockReason ?? "Cannot roll affixes.");
        }

        if (!preview.HasEmptySlots)
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, "All fillable slots already have affixes. Use Reroll All.");
        }

        CraftStoneDefinition? stone = CraftStoneDataLoader.Get().FindById(stoneId);
        if (stone == null || !profile.Backpack.TryConsumeCraftStone(stone.Id, 1))
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, "No selected Reroll Stone in Backpack.");
        }

        int added = FillMissingAffixes(item, stone);
        PlayerProfileService.SaveAndNotify();

        return new ForgeActionResult(
            Ok: true,
            Succeeded: true,
            Outcome: ForgeOutcomeKind.Crafted,
            Message: $"Used 1x {stone.DisplayName}: rolled +{added} new affix(es) on {item.GetDisplayName()}!",
            Item: item);
    }

    public static ForgeActionResult TryRerollAll(PlayerProfile profile, EquipmentInstance item, string? stoneId)
    {
        profile.EnsureInitialized();
        RerollPreview preview = GetPreview(item);
        if (!preview.CanReroll)
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, preview.BlockReason ?? "Cannot reroll affixes.");
        }

        CraftStoneDefinition? stone = CraftStoneDataLoader.Get().FindById(stoneId);
        if (stone == null || !profile.Backpack.TryConsumeCraftStone(stone.Id, 1))
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, "No selected Reroll Stone in Backpack.");
        }

        item.Affixes.Clear();
        int rolled = FillMissingAffixes(item, stone);
        PlayerProfileService.SaveAndNotify();

        return new ForgeActionResult(
            Ok: true,
            Succeeded: true,
            Outcome: ForgeOutcomeKind.Crafted,
            Message: $"Used 1x {stone.DisplayName}: rerolled {rolled} affix(es) on {item.GetDisplayName()}!",
            Item: item);
    }

    private static int FillMissingAffixes(EquipmentInstance item, CraftStoneDefinition stone)
    {
        AffixDatabase db = AffixDataLoader.Get();
        List<AffixDefinition> pool = GetEligibleAffixes(item);
        int maxAffixTier = Math.Max(1, item.GetMaterialTier().MaxAffixTier);
        (int minAllowedTier, int maxAllowedTier) = stone.ResolveAllowedTierRange(maxAffixTier);

        var existingIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < item.Affixes.Count; i++)
        {
            existingIds.Add(item.Affixes[i].AffixId);
        }

        var available = new List<AffixDefinition>();
        for (int i = 0; i < pool.Count; i++)
        {
            if (!existingIds.Contains(pool[i].Id))
            {
                available.Add(pool[i]);
            }
        }

        int added = 0;
        while (item.Affixes.Count < item.UnlockedAffixSlots && available.Count > 0)
        {
            int pickIndex = Random.Shared.Next(available.Count);
            AffixDefinition picked = available[pickIndex];
            available.RemoveAt(pickIndex);

            item.Affixes.Add(RollSingleAffix(picked, item, minAllowedTier, maxAllowedTier, db));
            added++;
        }

        return added;
    }

    private static AffixInstance RollSingleAffix(
        AffixDefinition def,
        EquipmentInstance item,
        int minTier,
        int maxTier,
        AffixDatabase db)
    {
        var allowedTiers = new List<AffixTierRange>();
        for (int i = 0; i < def.Tiers.Count; i++)
        {
            int t = def.Tiers[i].Tier;
            if (t >= minTier && t <= maxTier)
            {
                allowedTiers.Add(def.Tiers[i]);
            }
        }

        AffixTierRange tierRange = allowedTiers.Count > 0
            ? allowedTiers[Random.Shared.Next(allowedTiers.Count)]
            : def.Tiers[0];

        float scale = def.ScaleByArmorSlot ? db.GetArmorSlotMultiplier(item) : 1.0f;
        float r = Random.Shared.NextSingle();
        float raw = tierRange.MinValue + (tierRange.MaxValue - tierRange.MinValue) * r;
        float finalValue = def.FormatRounded(raw * scale);

        return new AffixInstance
        {
            AffixId = def.Id,
            Tier = tierRange.Tier,
            Value = finalValue
        };
    }
}
