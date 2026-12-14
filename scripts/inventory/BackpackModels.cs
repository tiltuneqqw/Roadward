using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.Inventory;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BackpackItemType
{
    Equipment,
    CraftStone,
    UpgradeCurrency,
    PassiveOrb
}

public sealed class BackpackSlotItem
{
    [JsonPropertyName("itemType")]
    public BackpackItemType ItemType { get; set; } = BackpackItemType.Equipment;

    [JsonPropertyName("equipment")]
    public EquipmentInstance? Equipment { get; set; }

    [JsonPropertyName("stackItemId")]
    public string StackItemId { get; set; } = string.Empty;

    [JsonPropertyName("quantity")]
    public int Quantity { get; set; } = 1;

    public bool IsStackable => ItemType is BackpackItemType.CraftStone or BackpackItemType.UpgradeCurrency or BackpackItemType.PassiveOrb;

    public static BackpackSlotItem FromEquipment(EquipmentInstance eq) => new()
    {
        ItemType = BackpackItemType.Equipment,
        Equipment = eq,
        Quantity = 1
    };

    public static BackpackSlotItem FromStackItem(BackpackItemType type, string itemId, int quantity) => new()
    {
        ItemType = type,
        StackItemId = itemId,
        Quantity = Math.Max(1, quantity)
    };
}

// Uniform 1x1 PoE-style backpack grid (1 item or stack per cell).
public sealed class BackpackGrid
{
    public const int DefaultColumns = 6;
    public const int DefaultRows = 5;

    [JsonPropertyName("columns")]
    public int Columns { get; set; } = DefaultColumns;

    [JsonPropertyName("rows")]
    public int Rows { get; set; } = DefaultRows;

    [JsonPropertyName("slots")]
    public List<BackpackSlotItem?> Slots { get; set; } = new();

    public int Capacity => Math.Max(1, Columns * Rows);

    public void EnsureInitialized()
    {
        if (Columns <= 0) Columns = DefaultColumns;
        if (Rows <= 0) Rows = DefaultRows;

        int cap = Capacity;
        while (Slots.Count < cap) Slots.Add(null);
        if (Slots.Count > cap) Slots.RemoveRange(cap, Slots.Count - cap);
    }

    public BackpackSlotItem? GetSlot(int index)
    {
        EnsureInitialized();
        return index >= 0 && index < Slots.Count ? Slots[index] : null;
    }

    public bool TryAddEquipment(EquipmentInstance equipment, out int slotIndex)
    {
        EnsureInitialized();
        for (int i = 0; i < Slots.Count; i++)
        {
            if (Slots[i] == null)
            {
                Slots[i] = BackpackSlotItem.FromEquipment(equipment);
                slotIndex = i;
                return true;
            }
        }

        slotIndex = -1;
        return false;
    }

    public int AddCraftStone(string stoneId, int quantity)
    {
        int maxStack = Math.Max(1, CraftStoneDataLoader.Get().FindById(stoneId)?.MaxStack ?? 99);
        return AddStackItem(BackpackItemType.CraftStone, stoneId, quantity, maxStack);
    }

    public int AddUpgradeCurrency(string currencyId, int quantity)
    {
        int maxStack = Math.Max(1, UpgradeCurrencyDataLoader.Get().FindById(currencyId)?.MaxStack ?? 999);
        return AddStackItem(BackpackItemType.UpgradeCurrency, currencyId, quantity, maxStack);
    }

    public int AddPassiveOrb(string orbId, int quantity)
    {
        int maxStack = Math.Max(1, PassiveTreeDataLoader.Get().Config.OrbItem.MaxStack);
        return AddStackItem(BackpackItemType.PassiveOrb, orbId, quantity, maxStack);
    }

    public bool CanAddPassiveOrb(string orbId, int quantity)
    {
        EnsureInitialized();
        if (quantity <= 0) return true;
        int cap = Math.Max(1, PassiveTreeDataLoader.Get().Config.OrbItem.MaxStack);
        int space = 0;
        for (int i = 0; i < Slots.Count; i++)
        {
            BackpackSlotItem? slot = Slots[i];
            if (slot == null)
            {
                space += cap;
            }
            else if (slot.ItemType == BackpackItemType.PassiveOrb && string.Equals(slot.StackItemId, orbId, StringComparison.Ordinal))
            {
                space += Math.Max(0, cap - slot.Quantity);
            }
            if (space >= quantity) return true;
        }
        return false;
    }

    public int GetCraftStoneCount(string stoneId) => GetStackItemCount(BackpackItemType.CraftStone, stoneId);

    public int GetUpgradeCurrencyCount(string currencyId) => GetStackItemCount(BackpackItemType.UpgradeCurrency, currencyId);

    public int GetPassiveOrbCount(string orbId) => GetStackItemCount(BackpackItemType.PassiveOrb, orbId);

    public bool TryConsumeCraftStone(string stoneId, int quantity) => TryConsumeStackItem(BackpackItemType.CraftStone, stoneId, quantity);

    public bool TryConsumeUpgradeCurrency(string currencyId, int quantity) => TryConsumeStackItem(BackpackItemType.UpgradeCurrency, currencyId, quantity);

    public bool TryConsumePassiveOrb(string orbId, int quantity) => TryConsumeStackItem(BackpackItemType.PassiveOrb, orbId, quantity);

    public int AddStackItem(BackpackItemType type, string itemId, int quantity, int maxStack)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0) return 0;

        int cap = Math.Max(1, maxStack);
        int remaining = quantity;

        for (int i = 0; i < Slots.Count && remaining > 0; i++)
        {
            BackpackSlotItem? slot = Slots[i];
            if (slot == null || slot.ItemType != type || !string.Equals(slot.StackItemId, itemId, StringComparison.Ordinal))
            {
                continue;
            }

            int space = cap - slot.Quantity;
            if (space <= 0) continue;

            int add = Math.Min(space, remaining);
            slot.Quantity += add;
            remaining -= add;
        }

        for (int i = 0; i < Slots.Count && remaining > 0; i++)
        {
            if (Slots[i] != null) continue;
            int add = Math.Min(cap, remaining);
            Slots[i] = BackpackSlotItem.FromStackItem(type, itemId, add);
            remaining -= add;
        }

        return quantity - remaining;
    }

    public int GetStackItemCount(BackpackItemType type, string itemId)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(itemId)) return 0;

        int total = 0;
        for (int i = 0; i < Slots.Count; i++)
        {
            BackpackSlotItem? slot = Slots[i];
            if (slot != null && slot.ItemType == type && string.Equals(slot.StackItemId, itemId, StringComparison.Ordinal))
            {
                total += slot.Quantity;
            }
        }
        return total;
    }

    public bool TryConsumeStackItem(BackpackItemType type, string itemId, int quantity)
    {
        if (quantity <= 0) return true;
        if (GetStackItemCount(type, itemId) < quantity) return false;

        int remaining = quantity;
        for (int i = Slots.Count - 1; i >= 0 && remaining > 0; i--)
        {
            BackpackSlotItem? slot = Slots[i];
            if (slot == null || slot.ItemType != type || !string.Equals(slot.StackItemId, itemId, StringComparison.Ordinal))
            {
                continue;
            }

            int take = Math.Min(slot.Quantity, remaining);
            slot.Quantity -= take;
            remaining -= take;
            if (slot.Quantity <= 0)
            {
                Slots[i] = null;
            }
        }

        return true;
    }

    public bool TryMoveOrSwap(int fromIndex, int toIndex)
    {
        EnsureInitialized();
        if (fromIndex < 0 || fromIndex >= Slots.Count || toIndex < 0 || toIndex >= Slots.Count || fromIndex == toIndex)
        {
            return false;
        }

        BackpackSlotItem? from = Slots[fromIndex];
        BackpackSlotItem? to = Slots[toIndex];
        if (from == null) return false;

        if (from.IsStackable && to != null && to.ItemType == from.ItemType &&
            string.Equals(from.StackItemId, to.StackItemId, StringComparison.Ordinal))
        {
            int maxStack = from.ItemType switch
            {
                BackpackItemType.UpgradeCurrency => Math.Max(1, UpgradeCurrencyDataLoader.Get().FindById(from.StackItemId)?.MaxStack ?? 999),
                BackpackItemType.PassiveOrb => Math.Max(1, PassiveTreeDataLoader.Get().Config.OrbItem.MaxStack),
                _ => Math.Max(1, CraftStoneDataLoader.Get().FindById(from.StackItemId)?.MaxStack ?? 99)
            };

            int space = maxStack - to.Quantity;
            if (space > 0)
            {
                int moved = Math.Min(space, from.Quantity);
                to.Quantity += moved;
                from.Quantity -= moved;
                if (from.Quantity <= 0) Slots[fromIndex] = null;
                return true;
            }
        }

        Slots[toIndex] = from;
        Slots[fromIndex] = to;
        return true;
    }

    public BackpackSlotItem? RemoveAt(int index)
    {
        EnsureInitialized();
        if (index < 0 || index >= Slots.Count) return null;
        BackpackSlotItem? item = Slots[index];
        Slots[index] = null;
        return item;
    }
}
