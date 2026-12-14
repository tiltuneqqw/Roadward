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

    public static int GrantPassiveOrb(int amount)
    {
        if (amount <= 0) return 0;
        string orbId = PassiveTreeDataLoader.Get().Config.OrbItem.Id;
        int added = Profile.Backpack.AddPassiveOrb(orbId, amount);
        if (added > 0)
        {
            SaveAndNotify();
        }
        return added;
    }

    public static int ClaimBossPassiveReward(int bossLevel, int amount)
    {
        if (amount <= 0) return 0;
        Profile.EnsureInitialized();
        if (!Profile.PassiveTree.MarkBossLevelClaimed(bossLevel))
        {
            return 0;
        }

        string orbId = PassiveTreeDataLoader.Get().Config.OrbItem.Id;
        int added = Profile.Backpack.AddPassiveOrb(orbId, amount);
        SaveAndNotify();
        return added;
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
