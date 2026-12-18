using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.Inventory;

public sealed class CurrencyWallet
{
    [JsonPropertyName("gold")]
    public int Gold { get; set; }

    public void Add(string currencyId, int amount)
    {
        if (amount <= 0) return;

        if (string.Equals(currencyId, "gold", StringComparison.OrdinalIgnoreCase))
        {
            Gold += amount;
        }
    }

    public bool CanAfford(CurrencyCost? cost)
    {
        if (cost == null) return true;
        return Gold >= cost.Gold;
    }

    public bool TrySpend(CurrencyCost? cost)
    {
        if (cost == null) return true;
        if (!CanAfford(cost)) return false;

        Gold -= cost.Gold;
        return true;
    }
}

public sealed class PlayerProfile
{
    [JsonPropertyName("saveVersion")]
    public int SaveVersion { get; set; } = 1;

    [JsonPropertyName("maxUnlockedLevel")]
    public int MaxUnlockedLevel { get; set; } = 1;

    [JsonPropertyName("currency")]
    public CurrencyWallet Currency { get; set; } = new();

    [JsonPropertyName("equipped")]
    public Dictionary<EquipmentSlotType, EquipmentInstance?> Equipped { get; set; } = CreateEmptyEquipmentMap();

    [JsonPropertyName("backpack")]
    public BackpackGrid Backpack { get; set; } = new();

    [JsonPropertyName("passiveTree")]
    public PassiveTreeState PassiveTree { get; set; } = new();

    [JsonPropertyName("progression")]
    public PlayerProgressionState Progression { get; set; } = new();

    public void EnsureInitialized()
    {
        if (MaxUnlockedLevel < 1) MaxUnlockedLevel = 1;
        Currency ??= new CurrencyWallet();
        Equipped ??= CreateEmptyEquipmentMap();
        foreach (EquipmentSlotType slot in Enum.GetValues<EquipmentSlotType>())
        {
            Equipped.TryAdd(slot, null);
        }

        Backpack ??= new BackpackGrid();
        Backpack.EnsureInitialized();

        PassiveTree ??= new PassiveTreeState();
        PassiveTree.EnsureInitialized(PassiveTreeDataLoader.Get().Config.OriginNodeId);

        Progression ??= new PlayerProgressionState();
        ProgressionConfig progCfg = ProgressionDataLoader.Get();
        Progression.EnsureInitialized(progCfg.MaxLevel);

        // Migrate legacy PassiveOrb stacks from backpack into the profile points counter.
        for (int i = 0; i < Backpack.Slots.Count; i++)
        {
            BackpackSlotItem? slotItem = Backpack.Slots[i];
            if (slotItem != null && slotItem.ItemType == BackpackItemType.PassiveOrb)
            {
                PassiveTree.AvailablePoints += Math.Max(0, slotItem.Quantity);
                Backpack.Slots[i] = null;
            }
        }

        if (!PassiveTree.IsUnlocked &&
            (Progression.Level >= progCfg.PassiveTreeUnlockLevel ||
             PassiveTree.AvailablePoints > 0 ||
             PassiveTree.AllocatedNodeIds.Count > 1))
        {
            PassiveTree.IsUnlocked = true;
        }
    }

    public EquipmentInstance? GetEquipped(EquipmentSlotType slot)
    {
        EnsureInitialized();
        return Equipped.TryGetValue(slot, out EquipmentInstance? item) ? item : null;
    }

    public bool CanEquipInSlot(EquipmentInstance item, EquipmentSlotType slot)
    {
        if (item.Kind == EquipmentKind.Armor)
        {
            ArmorDefinition? armor = item.GetArmorDef();
            if (armor == null) return false;
            return item.GetPreferredEquipSlot() == slot;
        }

        WeaponDefinition? weapon = item.GetWeaponDef();
        if (weapon == null) return false;

        if (slot == EquipmentSlotType.MainHand)
        {
            return !weapon.IsOffHandOnly;
        }

        if (slot == EquipmentSlotType.OffHand)
        {
            if (weapon.IsTwoHanded) return false;
            if (weapon.Type == WeaponType.Quiver)
            {
                return GetEquipped(EquipmentSlotType.MainHand)?.GetWeaponDef()?.Type == WeaponType.Bow;
            }
            return true;
        }

        return false;
    }

    public bool TryEquipFromBackpack(int backpackIndex, EquipmentSlotType? targetSlotOverride = null)
    {
        EnsureInitialized();
        BackpackSlotItem? slotItem = Backpack.GetSlot(backpackIndex);
        if (slotItem == null || slotItem.ItemType != BackpackItemType.Equipment || slotItem.Equipment == null)
        {
            return false;
        }

        EquipmentInstance incoming = slotItem.Equipment;
        EquipmentSlotType targetSlot = targetSlotOverride ?? incoming.GetPreferredEquipSlot();
        if (!CanEquipInSlot(incoming, targetSlot))
        {
            return false;
        }

        EquipmentInstance? displacedPrimary = Equipped[targetSlot];
        EquipmentInstance? displacedSecondary = null;

        // Enforce 2H / OffHand / Quiver rules before mutating state.
        if (incoming.Kind == EquipmentKind.Weapon)
        {
            WeaponDefinition? weapon = incoming.GetWeaponDef();
            if (weapon != null)
            {
                if (targetSlot == EquipmentSlotType.MainHand && weapon.IsTwoHanded)
                {
                    EquipmentInstance? off = Equipped[EquipmentSlotType.OffHand];
                    bool keepQuiver = weapon.Type == WeaponType.Bow && off?.GetWeaponDef()?.Type == WeaponType.Quiver;
                    if (!keepQuiver && off != null)
                    {
                        displacedSecondary = off;
                    }
                }
                else if (targetSlot == EquipmentSlotType.MainHand && weapon.Type != WeaponType.Bow)
                {
                    EquipmentInstance? off = Equipped[EquipmentSlotType.OffHand];
                    if (off?.GetWeaponDef()?.Type == WeaponType.Quiver)
                    {
                        displacedSecondary = off;
                    }
                }
                else if (targetSlot == EquipmentSlotType.OffHand)
                {
                    EquipmentInstance? main = Equipped[EquipmentSlotType.MainHand];
                    bool keepBowWithQuiver = weapon.Type == WeaponType.Quiver && main?.GetWeaponDef()?.Type == WeaponType.Bow;
                    if (!keepBowWithQuiver && main?.GetWeaponDef()?.IsTwoHanded == true)
                    {
                        displacedSecondary = main;
                    }
                }
            }
        }

        // If two items would be unequipped, verify there is a spare backpack cell for the second one.
        if (displacedSecondary != null && displacedPrimary != null)
        {
            int freeCells = CountFreeBackpackCells();
            if (freeCells < 1)
            {
                return false;
            }
        }

        // Apply swap cleanly.
        Equipped[targetSlot] = incoming;
        if (displacedSecondary != null)
        {
            EquipmentSlotType secondarySlot = targetSlot == EquipmentSlotType.MainHand
                ? EquipmentSlotType.OffHand
                : EquipmentSlotType.MainHand;
            Equipped[secondarySlot] = null;
        }

        Backpack.Slots[backpackIndex] = displacedPrimary != null
            ? BackpackSlotItem.FromEquipment(displacedPrimary)
            : null;

        if (displacedSecondary != null)
        {
            if (Backpack.Slots[backpackIndex] == null)
            {
                Backpack.Slots[backpackIndex] = BackpackSlotItem.FromEquipment(displacedSecondary);
            }
            else
            {
                Backpack.TryAddEquipment(displacedSecondary, out _);
            }
        }

        return true;
    }

    public bool TryUnequipToBackpack(EquipmentSlotType slot, int? preferredBackpackIndex = null)
    {
        EnsureInitialized();
        EquipmentInstance? item = Equipped[slot];
        if (item == null)
        {
            return false;
        }

        // Unequipping a Bow must also unequip an active Quiver so Quiver never stays equipped alone.
        EquipmentInstance? dependentOffHand = null;
        if (slot == EquipmentSlotType.MainHand &&
            Equipped[EquipmentSlotType.OffHand]?.GetWeaponDef()?.Type == WeaponType.Quiver)
        {
            dependentOffHand = Equipped[EquipmentSlotType.OffHand];
            if (CountFreeBackpackCells() < 2)
            {
                return false;
            }
        }

        bool placedPrimary = false;
        if (preferredBackpackIndex.HasValue &&
            preferredBackpackIndex.Value >= 0 &&
            preferredBackpackIndex.Value < Backpack.Slots.Count &&
            Backpack.Slots[preferredBackpackIndex.Value] == null)
        {
            Backpack.Slots[preferredBackpackIndex.Value] = BackpackSlotItem.FromEquipment(item);
            placedPrimary = true;
        }
        else if (Backpack.TryAddEquipment(item, out _))
        {
            placedPrimary = true;
        }

        if (!placedPrimary)
        {
            return false;
        }

        Equipped[slot] = null;
        if (dependentOffHand != null)
        {
            Backpack.TryAddEquipment(dependentOffHand, out _);
            Equipped[EquipmentSlotType.OffHand] = null;
        }
        return true;
    }

    public List<(string LocationLabel, EquipmentInstance Item)> GetAllOwnedEquipment()
    {
        EnsureInitialized();
        var result = new List<(string, EquipmentInstance)>();

        foreach (EquipmentSlotType slot in Enum.GetValues<EquipmentSlotType>())
        {
            if (Equipped.TryGetValue(slot, out EquipmentInstance? eq) && eq != null)
            {
                result.Add(($"Equipped: {slot}", eq));
            }
        }

        for (int i = 0; i < Backpack.Slots.Count; i++)
        {
            BackpackSlotItem? slotItem = Backpack.Slots[i];
            if (slotItem != null && slotItem.ItemType == BackpackItemType.Equipment && slotItem.Equipment != null)
            {
                result.Add(($"Bag #{i + 1}", slotItem.Equipment));
            }
        }

        return result;
    }

    public EquipmentInstance? FindEquipmentByInstanceId(string? instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId)) return null;
        EnsureInitialized();

        foreach (EquipmentInstance? eq in Equipped.Values)
        {
            if (eq != null && string.Equals(eq.InstanceId, instanceId, StringComparison.Ordinal))
            {
                return eq;
            }
        }

        for (int i = 0; i < Backpack.Slots.Count; i++)
        {
            EquipmentInstance? eq = Backpack.Slots[i]?.Equipment;
            if (eq != null && string.Equals(eq.InstanceId, instanceId, StringComparison.Ordinal))
            {
                return eq;
            }
        }

        return null;
    }

    private int CountFreeBackpackCells()
    {
        int free = 0;
        for (int i = 0; i < Backpack.Slots.Count; i++)
        {
            if (Backpack.Slots[i] == null) free++;
        }
        return free;
    }

    private static Dictionary<EquipmentSlotType, EquipmentInstance?> CreateEmptyEquipmentMap() => new()
    {
        [EquipmentSlotType.MainHand] = null,
        [EquipmentSlotType.OffHand] = null,
        [EquipmentSlotType.Helmet] = null,
        [EquipmentSlotType.Chest] = null,
        [EquipmentSlotType.Pants] = null,
        [EquipmentSlotType.Gloves] = null,
        [EquipmentSlotType.Boots] = null
    };
}
