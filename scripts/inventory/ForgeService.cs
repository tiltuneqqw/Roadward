using System;
using System.Collections.Generic;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Inventory;

public enum ForgeOutcomeKind
{
    Error,
    Crafted,
    NormalStrike,
    CritUpgrade,
    GuaranteedUpgrade
}

public readonly record struct ForgeRecipe(
    string BaseItemId,
    EquipmentKind Kind,
    string DisplayName,
    string SlotLabel,
    string BaseStatsSummary,
    CurrencyCost Cost
);

public readonly record struct UpgradePreview(
    bool CanUpgrade,
    MaterialTierDefinition CurrentTier,
    MaterialTierDefinition? NextTier,
    CurrencyCost? CostPerStrike,
    int CurrentStrikes,
    int MaxStrikes,
    float CritUpgradeChance,
    int UnlockedSlotsAfter,
    int MaxAffixTierAfter
)
{
    public float ProgressRatio => MaxStrikes > 0 ? Math.Clamp((float)CurrentStrikes / MaxStrikes, 0.0f, 1.0f) : 0.0f;
    public float ProgressPercent => ProgressRatio * 100.0f;
}

public readonly record struct ForgeActionResult(
    bool Ok,
    bool Succeeded,
    ForgeOutcomeKind Outcome,
    string Message,
    EquipmentInstance? Item = null
);

public static class ForgeService
{
    public static List<ForgeRecipe> GetCraftableRecipes()
    {
        var recipes = new List<ForgeRecipe>();
        MaterialTierDefinition baseTier = MaterialDataLoader.Get().GetBaseCraftTier();
        CurrencyCost craftCost = baseTier.BaseCraftCost ?? new CurrencyCost { Gold = 10 };

        WeaponDatabase weaponDb = WeaponDataLoader.Get();
        for (int i = 0; i < weaponDb.Weapons.Count; i++)
        {
            WeaponDefinition w = weaponDb.Weapons[i];
            if (!w.CraftableInForge) continue;

            string slotLabel = w.IsOffHandOnly ? "Off-Hand" : "Main-Hand";
            EffectiveWeaponStats scaled = EquipmentInstance.Create(w.Id, EquipmentKind.Weapon, baseTier.Id).ComputeScaledWeaponStats(baseTier);

            string stats = scaled.BlockChancePercent > 0.0f
                ? $"Block {scaled.BlockChancePercent:0.#}%"
                : $"DMG {scaled.MinDamage}-{scaled.MaxDamage} | AS {scaled.AttackSpeed:0.00}";

            recipes.Add(new ForgeRecipe(
                w.Id,
                EquipmentKind.Weapon,
                $"{baseTier.DisplayName} {w.DisplayName}",
                slotLabel,
                stats,
                craftCost));
        }

        ArmorDatabase armorDb = ArmorDataLoader.Get();
        for (int i = 0; i < armorDb.Armors.Count; i++)
        {
            ArmorDefinition a = armorDb.Armors[i];
            if (!a.CraftableInForge) continue;

            (int scaledArm, int scaledEva, int scaledVeil) = EquipmentInstance.Create(a.Id, EquipmentKind.Armor, baseTier.Id).ComputeScaledArmorStats(baseTier);
            string stats = scaledArm > 0 ? $"ARM +{scaledArm}" :
                           scaledEva > 0 ? $"EVA +{scaledEva}" :
                           $"Veil +{scaledVeil}";

            recipes.Add(new ForgeRecipe(
                a.Id,
                EquipmentKind.Armor,
                $"{baseTier.DisplayName} {a.DisplayName}",
                a.Slot.ToString(),
                stats,
                craftCost));
        }

        return recipes;
    }

    public static ForgeActionResult TryCraftBaseItem(PlayerProfile profile, ForgeRecipe recipe)
    {
        profile.EnsureInitialized();
        if (!profile.Currency.CanAfford(recipe.Cost))
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, $"Not enough currency ({recipe.Cost.FormatShort()} needed).");
        }

        MaterialTierDefinition craftTier = MaterialDataLoader.Get().GetBaseCraftTier();
        EquipmentInstance crafted = EquipmentInstance.Create(recipe.BaseItemId, recipe.Kind, craftTier.Id);

        if (!profile.Backpack.TryAddEquipment(crafted, out _))
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, "Backpack is full! Free a slot first.");
        }

        profile.Currency.TrySpend(recipe.Cost);
        PlayerProfileService.SaveAndNotify();
        return new ForgeActionResult(true, true, ForgeOutcomeKind.Crafted, $"Crafted {crafted.GetDisplayName()} (placed in Backpack).", crafted);
    }

    public static UpgradePreview GetUpgradePreview(EquipmentInstance item)
    {
        MaterialDatabase db = MaterialDataLoader.Get();
        MaterialTierDefinition current = db.GetOrDefault(item.MaterialTierId);
        MaterialTierDefinition? next = db.GetNextTier(current.Id);

        if (next == null || next.UpgradeFromPrevious == null)
        {
            return new UpgradePreview(
                CanUpgrade: false,
                CurrentTier: current,
                NextTier: null,
                CostPerStrike: null,
                CurrentStrikes: 0,
                MaxStrikes: 0,
                CritUpgradeChance: 0.0f,
                UnlockedSlotsAfter: item.UnlockedAffixSlots,
                MaxAffixTierAfter: current.MaxAffixTier);
        }

        MaterialUpgradeConfig cfg = next.UpgradeFromPrevious;
        int maxStrikes = Math.Max(1, cfg.MaxStrikes);
        int currentStrikes = Math.Clamp(item.UpgradeStrikes, 0, maxStrikes);
        float critChance = Math.Clamp(cfg.CritUpgradeChance, 0.0f, 1.0f);

        return new UpgradePreview(
            CanUpgrade: true,
            CurrentTier: current,
            NextTier: next,
            CostPerStrike: cfg.CostPerStrike,
            CurrentStrikes: currentStrikes,
            MaxStrikes: maxStrikes,
            CritUpgradeChance: critChance,
            UnlockedSlotsAfter: Math.Max(item.UnlockedAffixSlots, next.AffixSlots),
            MaxAffixTierAfter: next.MaxAffixTier);
    }

    public static ForgeActionResult TryUpgradeItem(PlayerProfile profile, EquipmentInstance item)
    {
        profile.EnsureInitialized();
        UpgradePreview preview = GetUpgradePreview(item);
        if (!preview.CanUpgrade || preview.NextTier == null || preview.CostPerStrike == null)
        {
            string reason = !preview.CurrentTier.CanUpgrade
                ? $"{item.GetDisplayName()} cannot be upgraded. Craft a {MaterialDataLoader.Get().GetBaseCraftTier().DisplayName} item instead."
                : $"{item.GetDisplayName()} is already at maximum tier.";
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, reason);
        }

        if (!profile.Currency.CanAfford(preview.CostPerStrike))
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, $"Need {preview.CostPerStrike.FormatShort()} per hammer strike.");
        }

        profile.Currency.TrySpend(preview.CostPerStrike);

        // 1. Roll instant Crit-Up chance first.
        if (preview.CritUpgradeChance > 0.0f && Random.Shared.NextSingle() < preview.CritUpgradeChance)
        {
            string slotNote = ApplyTierUpgrade(item, preview.NextTier);
            PlayerProfileService.SaveAndNotify();
            return new ForgeActionResult(
                Ok: true,
                Succeeded: true,
                Outcome: ForgeOutcomeKind.CritUpgrade,
                Message: $"✦ CRIT UPGRADE! Instantly forged {item.GetDisplayName()}{slotNote}",
                Item: item);
        }

        // 2. Otherwise normal hammer strike (+1).
        item.UpgradeStrikes++;
        if (item.UpgradeStrikes >= preview.MaxStrikes)
        {
            string slotNote = ApplyTierUpgrade(item, preview.NextTier);
            PlayerProfileService.SaveAndNotify();
            return new ForgeActionResult(
                Ok: true,
                Succeeded: true,
                Outcome: ForgeOutcomeKind.GuaranteedUpgrade,
                Message: $"★ GUARANTEED UPGRADE! Forged {item.GetDisplayName()}{slotNote}",
                Item: item);
        }

        PlayerProfileService.SaveAndNotify();
        float pct = Math.Clamp((float)item.UpgradeStrikes / preview.MaxStrikes * 100.0f, 0.0f, 100.0f);
        return new ForgeActionResult(
            Ok: true,
            Succeeded: true,
            Outcome: ForgeOutcomeKind.NormalStrike,
            Message: $"⚒ Strike! {item.UpgradeStrikes} / {preview.MaxStrikes} ({pct:0}%)",
            Item: item);
    }

    private static string ApplyTierUpgrade(EquipmentInstance item, MaterialTierDefinition nextTier)
    {
        int slotsBefore = item.UnlockedAffixSlots;
        item.MaterialTierId = nextTier.Id;
        item.UpgradeStrikes = 0;
        item.UnlockedAffixSlots = Math.Max(item.UnlockedAffixSlots, nextTier.AffixSlots);
        int gained = item.UnlockedAffixSlots - slotsBefore;
        return gained > 0 ? $" (+{gained} affix slot!)" : string.Empty;
    }

    public static string DescribeStonePoolForItem(EquipmentInstance item, CraftStoneDefinition stone)
    {
        MaterialTierDefinition tier = item.GetMaterialTier();
        if (tier.MaxAffixTier <= 0 || item.UnlockedAffixSlots <= 0)
        {
            return "Requires at least 1 unlocked affix slot (Copper+).";
        }

        (int minT, int maxT) = stone.ResolveAllowedTierRange(tier.MaxAffixTier);
        return minT == maxT
            ? $"Allowed affix tier: T{maxT}"
            : $"Allowed affix tiers: T{minT}..T{maxT}";
    }
}
