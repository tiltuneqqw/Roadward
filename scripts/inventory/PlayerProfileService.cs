using System;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.Inventory;

// Single persistent session holder for PlayerProfile shared across Hideout and Expedition scenes.
public static class PlayerProfileService
{
    private static ISaveStorage _storage = new JsonFileSaveStorage();
    private static PlayerProfile? _activeProfile;

    public static event Action? ProfileChanged;
    public static event Action<ExperienceGainResult>? ExperienceGained;
    public static event Action<int, int, bool>? BossPassiveRewardClaimed;

    public static PlayerProfile Profile
    {
        get
        {
            if (_activeProfile == null)
            {
                LoadOrCreate();
            }

            return _activeProfile!;
        }
    }

    public static void ConfigureStorage(ISaveStorage storage)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _activeProfile = null;
    }

    public static void LoadOrCreate()
    {
        PlayerProfile? loaded = _storage.LoadProfile();
        if (loaded != null)
        {
            loaded.EnsureInitialized();
            _activeProfile = loaded;
            return;
        }

        _activeProfile = CreateDefaultVerticalSliceProfile();
        _storage.SaveProfile(_activeProfile);
    }

    public static void SaveOnly()
    {
        if (_activeProfile == null)
        {
            return;
        }

        _storage.SaveProfile(_activeProfile);
    }

    public static void SaveAndNotify()
    {
        if (_activeProfile == null)
        {
            return;
        }

        _storage.SaveProfile(_activeProfile);
        ProfileChanged?.Invoke();
    }

    public static void NotifyChanged()
    {
        ProfileChanged?.Invoke();
    }

    public static void ResetToStarterProfile()
    {
        _storage.DeleteProfile();
        _activeProfile = CreateDefaultVerticalSliceProfile();
        _storage.SaveProfile(_activeProfile);
        ProfileChanged?.Invoke();
    }

    public static void GrantCurrency(string currencyId, int amount)
    {
        if (amount <= 0) return;
        Profile.Currency.Add(currencyId, amount);
        SaveAndNotify();
    }

    public static int GrantCraftStone(string stoneId, int amount)
    {
        int added = Profile.Backpack.AddCraftStone(stoneId, amount);
        if (added > 0)
        {
            SaveAndNotify();
        }
        return added;
    }

    public static int GrantUpgradeCurrency(string currencyId, int amount)
    {
        int added = Profile.Backpack.AddUpgradeCurrency(currencyId, amount);
        if (added > 0)
        {
            SaveAndNotify();
        }
        return added;
    }

    public static ExperienceGainResult GrantExperience(long amount)
    {
        ExperienceGainResult result = ProgressionService.ApplyExperience(Profile, amount);
        if (result.LevelsGained > 0 || result.UnlockedPassiveTree)
        {
            SaveAndNotify();
        }

        if (result.XpAdded > 0L)
        {
            ExperienceGained?.Invoke(result);
        }

        return result;
    }

    public static ExperienceGainResult DebugGrantLevels(int levels)
    {
        if (levels <= 0)
        {
            return new ExperienceGainResult(0L, Profile.Progression.Level, Profile.Progression.Level, 0, 0, false);
        }

        Profile.EnsureInitialized();
        int maxLevel = ProgressionDataLoader.Get().MaxLevel;
        int startLevel = Profile.Progression.Level;
        long totalXp = 0L;
        int totalLevels = 0;
        int totalPoints = 0;
        bool unlockedTree = false;

        for (int i = 0; i < levels && Profile.Progression.Level < maxLevel; i++)
        {
            long req = ProgressionService.GetXpRequiredForNextLevel(Profile.Progression.Level);
            long remaining = Math.Max(1L, req - Profile.Progression.CurrentXp);
            ExperienceGainResult step = ProgressionService.ApplyExperience(Profile, remaining);
            totalXp += step.XpAdded;
            totalLevels += step.LevelsGained;
            totalPoints += step.PassivePointsGranted;
            unlockedTree |= step.UnlockedPassiveTree;
        }

        var aggregate = new ExperienceGainResult(
            totalXp,
            startLevel,
            Profile.Progression.Level,
            totalLevels,
            totalPoints,
            unlockedTree);

        if (totalLevels > 0 || unlockedTree)
        {
            SaveAndNotify();
        }

        if (totalXp > 0L)
        {
            ExperienceGained?.Invoke(aggregate);
        }

        return aggregate;
    }

    public static int GrantPassivePoints(int amount)
    {
        if (amount <= 0) return 0;
        Profile.EnsureInitialized();
        Profile.PassiveTree.AvailablePoints += amount;
        Profile.PassiveTree.IsUnlocked = true;
        SaveAndNotify();
        return amount;
    }

    public static bool GrantWeapon(string weaponId, string? tierId = null)
    {
        if (string.IsNullOrWhiteSpace(weaponId) || WeaponDataLoader.Get().FindById(weaponId) == null)
        {
            return false;
        }

        string resolvedTier = string.IsNullOrWhiteSpace(tierId)
            ? MaterialDataLoader.Get().DefaultTierId
            : tierId;
        EquipmentInstance weapon = EquipmentInstance.Create(weaponId, EquipmentKind.Weapon, resolvedTier);
        if (!Profile.Backpack.TryAddEquipment(weapon, out _))
        {
            return false;
        }

        SaveAndNotify();
        return true;
    }

    public static int ClaimBossPassiveReward(int bossLevel, int amount)
    {
        if (amount <= 0) return 0;
        Profile.EnsureInitialized();
        if (!Profile.PassiveTree.MarkBossLevelClaimed(bossLevel))
        {
            return 0;
        }

        Profile.PassiveTree.AvailablePoints += amount;
        Profile.PassiveTree.IsUnlocked = true;

        int firstBossLevel = PassiveTreeDataLoader.Get().Config.BossRewards.FirstBossLevel;
        bool showHint = !Profile.PassiveTree.BossMilestoneExplained && bossLevel >= firstBossLevel;
        if (showHint)
        {
            Profile.PassiveTree.BossMilestoneExplained = true;
        }

        SaveAndNotify();
        BossPassiveRewardClaimed?.Invoke(bossLevel, amount, showHint);
        return amount;
    }

    public static bool UnlockUpToLevel(int level)
    {
        if (level <= Profile.MaxUnlockedLevel)
        {
            return false;
        }

        Profile.MaxUnlockedLevel = level;
        SaveAndNotify();
        return true;
    }

    private static PlayerProfile CreateDefaultVerticalSliceProfile()
    {
        var profile = new PlayerProfile();
        profile.EnsureInitialized();

        // Starter loadout: free Wooden Sword + Wooden Shield + full Copper Plate armor set (future NPC/tutorial grant), 0 Gold.
        MaterialDatabase matDb = MaterialDataLoader.Get();
        string weaponTier = matDb.DefaultTierId;
        string armorTier = matDb.GetBaseCraftTier().Id;

        WeaponDatabase weaponDb = WeaponDataLoader.Get();
        EquipStarterWeapon(profile, weaponDb, weaponDb.StartingEquipment.MainHandId, EquipmentSlotType.MainHand, weaponTier);
        EquipStarterWeapon(profile, weaponDb, weaponDb.StartingEquipment.OffHandId, EquipmentSlotType.OffHand, weaponTier);

        ArmorDatabase armorDb = ArmorDataLoader.Get();
        EquipStarterArmor(profile, armorDb, "plate_helmet", EquipmentSlotType.Helmet, armorTier);
        EquipStarterArmor(profile, armorDb, "plate_chest", EquipmentSlotType.Chest, armorTier);
        EquipStarterArmor(profile, armorDb, "plate_pants", EquipmentSlotType.Pants, armorTier);
        EquipStarterArmor(profile, armorDb, "plate_gloves", EquipmentSlotType.Gloves, armorTier);
        EquipStarterArmor(profile, armorDb, "plate_boots", EquipmentSlotType.Boots, armorTier);
        return profile;
    }

    private static void EquipStarterWeapon(
        PlayerProfile profile,
        WeaponDatabase db,
        string id,
        EquipmentSlotType slot,
        string tierId)
    {
        if (string.IsNullOrWhiteSpace(id) || db.FindById(id) == null)
        {
            return;
        }

        profile.Equipped[slot] = EquipmentInstance.Create(id, EquipmentKind.Weapon, tierId);
    }

    private static void EquipStarterArmor(
        PlayerProfile profile,
        ArmorDatabase db,
        string id,
        EquipmentSlotType slot,
        string tierId)
    {
        if (string.IsNullOrWhiteSpace(id) || db.FindById(id) == null)
        {
            return;
        }

        profile.Equipped[slot] = EquipmentInstance.Create(id, EquipmentKind.Armor, tierId);
    }
}
