using System;
using LetTheDeadManTalk.Core;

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

    private static PlayerProfile CreateDefaultVerticalSliceProfile()
    {
        var profile = new PlayerProfile();
        profile.EnsureInitialized();

        // Starter gear: free Wooden Sword + Wooden Shield, no armor (armor starts at Copper via Forge), 0 currency.
        string starterTier = MaterialDataLoader.Get().DefaultTierId;
        WeaponDatabase weaponDb = WeaponDataLoader.Get();

        EquipStarterWeapon(profile, weaponDb, weaponDb.StartingEquipment.MainHandId, EquipmentSlotType.MainHand, starterTier);
        EquipStarterWeapon(profile, weaponDb, weaponDb.StartingEquipment.OffHandId, EquipmentSlotType.OffHand, starterTier);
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
}
