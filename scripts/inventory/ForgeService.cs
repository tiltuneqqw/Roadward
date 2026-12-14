using System;

namespace LetTheDeadManTalk.Inventory;

public enum ForgeOutcomeKind
{
    Error,
    Crafted,
    NormalStrike,
    InstantUpgrade,
    GuaranteedUpgrade
}

public readonly record struct UpgradePreview(
    bool CanUpgrade,
    MaterialTierDefinition CurrentTier,
    MaterialTierDefinition? NextTier,
    CurrencyCost? CostPerStrike,
    string RequiredItemId,
    string RequiredItemName,
    int RequiredItemQuantity,
    int CurrentStrikes,
    int MaxStrikes,
    float InstantUpgradeChance,
    int UnlockedSlotsAfter,
    int MaxAffixTierAfter
)
{
    public float ProgressRatio => MaxStrikes > 0 ? Math.Clamp((float)CurrentStrikes / MaxStrikes, 0.0f, 1.0f) : 0.0f;
    public float ProgressPercent => ProgressRatio * 100.0f;

    public bool HasRequiredMaterial(PlayerProfile profile)
    {
        if (string.IsNullOrWhiteSpace(RequiredItemId) || RequiredItemQuantity <= 0) return true;
        return profile.Backpack.GetUpgradeCurrencyCount(RequiredItemId) >= RequiredItemQuantity;
    }

    public int GetOwnedMaterialCount(PlayerProfile profile)
    {
        return string.IsNullOrWhiteSpace(RequiredItemId) ? 0 : profile.Backpack.GetUpgradeCurrencyCount(RequiredItemId);
    }

    public bool CanAffordStrike(PlayerProfile profile)
    {
        return CanUpgrade && profile.Currency.CanAfford(CostPerStrike) && HasRequiredMaterial(profile);
    }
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
    public static UpgradePreview GetUpgradePreview(EquipmentInstance item)
    {
        AffixRollService.SyncUnlockedSlots(item);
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
                RequiredItemId: string.Empty,
                RequiredItemName: string.Empty,
                RequiredItemQuantity: 0,
                CurrentStrikes: 0,
                MaxStrikes: 0,
                InstantUpgradeChance: 0.0f,
                UnlockedSlotsAfter: item.UnlockedAffixSlots,
                MaxAffixTierAfter: current.MaxAffixTier);
        }

        MaterialUpgradeConfig cfg = next.UpgradeFromPrevious;
        int maxStrikes = Math.Max(1, cfg.MaxStrikes);
        int currentStrikes = Math.Clamp(item.UpgradeStrikes, 0, maxStrikes);
        float instantChance = Math.Clamp(cfg.InstantUpgradeChance, 0.0f, 1.0f);
        int nextSlotCount = AffixRollService.ResolveSlotCount(item, next.Id);
        UpgradeCurrencyDefinition? matDef = UpgradeCurrencyDataLoader.Get().FindById(cfg.RequiredItemId);
        string matName = matDef?.DisplayName ?? cfg.RequiredItemId;

        return new UpgradePreview(
            CanUpgrade: true,
            CurrentTier: current,
            NextTier: next,
            CostPerStrike: cfg.CostPerStrike,
            RequiredItemId: cfg.RequiredItemId,
            RequiredItemName: matName,
            RequiredItemQuantity: Math.Max(0, cfg.RequiredItemQuantity),
            CurrentStrikes: currentStrikes,
            MaxStrikes: maxStrikes,
            InstantUpgradeChance: instantChance,
            UnlockedSlotsAfter: Math.Max(item.UnlockedAffixSlots, nextSlotCount),
            MaxAffixTierAfter: next.MaxAffixTier);
    }

    public static ForgeActionResult TryUpgradeItem(PlayerProfile profile, EquipmentInstance item)
    {
        profile.EnsureInitialized();
        UpgradePreview preview = GetUpgradePreview(item);
        if (!preview.CanUpgrade || preview.NextTier == null || preview.CostPerStrike == null)
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, $"{item.GetDisplayName()} is already at maximum tier.");
        }

        if (!profile.Currency.CanAfford(preview.CostPerStrike))
        {
            return new ForgeActionResult(false, false, ForgeOutcomeKind.Error, $"Need {preview.CostPerStrike.FormatShort()} per hammer strike.");
        }

        if (!preview.HasRequiredMaterial(profile))
        {
            return new ForgeActionResult(
                false,
                false,
                ForgeOutcomeKind.Error,
                $"Need {preview.RequiredItemQuantity}x {preview.RequiredItemName} per strike.");
        }

        profile.Currency.TrySpend(preview.CostPerStrike);
        if (!string.IsNullOrWhiteSpace(preview.RequiredItemId) && preview.RequiredItemQuantity > 0)
        {
            profile.Backpack.TryConsumeUpgradeCurrency(preview.RequiredItemId, preview.RequiredItemQuantity);
        }

        // 1. Roll Instant Upgrade chance first.
        if (preview.InstantUpgradeChance > 0.0f && Random.Shared.NextSingle() < preview.InstantUpgradeChance)
        {
            string slotNote = ApplyTierUpgrade(item, preview.NextTier);
            PlayerProfileService.SaveAndNotify();
            return new ForgeActionResult(
                Ok: true,
                Succeeded: true,
                Outcome: ForgeOutcomeKind.InstantUpgrade,
                Message: $"✦ INSTANT UPGRADE! Forged {item.GetDisplayName()}{slotNote}",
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
        int nextSlotCount = AffixRollService.ResolveSlotCount(item, nextTier.Id);
        item.UnlockedAffixSlots = Math.Max(item.UnlockedAffixSlots, nextSlotCount);
        int gained = item.UnlockedAffixSlots - slotsBefore;
        return gained > 0 ? $" (+{gained} affix slot!)" : string.Empty;
    }
}
