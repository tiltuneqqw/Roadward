using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace LetTheDeadManTalk.Inventory;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BackpackItemType
{
    Equipment,
    CraftStone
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

    public static BackpackSlotItem FromEquipment(EquipmentInstance eq) => new()
    {
        ItemType = BackpackItemType.Equipment,
        Equipment = eq,
        Quantity = 1
    };

    public static BackpackSlotItem FromCraftStone(string stoneId, int quantity) => new()
    {
        ItemType = BackpackItemType.CraftStone,
        StackItemId = stoneId,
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
        while (Slots.Count < cap)
        {
            Slots.Add(null);
        }

        if (Slots.Count > cap)
        {
            Slots.RemoveRange(cap, Slots.Count - cap);
        }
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
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(stoneId) || quantity <= 0)
        {
            return 0;
        }

        CraftStoneDefinition? def = CraftStoneDataLoader.Get().FindById(stoneId);
        int maxStack = Math.Max(1, def?.MaxStack ?? 99);
        int remaining = quantity;

        // First merge into existing stacks.
        for (int i = 0; i < Slots.Count && remaining > 0; i++)
        {
            BackpackSlotItem? slot = Slots[i];
            if (slot == null || slot.ItemType != BackpackItemType.CraftStone)
            {
                continue;
            }

            if (!string.Equals(slot.StackItemId, stoneId, StringComparison.Ordinal))
            {
                continue;
            }

            int space = maxStack - slot.Quantity;
            if (space <= 0)
            {
                continue;
            }

            int add = Math.Min(space, remaining);
            slot.Quantity += add;
            remaining -= add;
        }

        // Then fill empty cells.
        for (int i = 0; i < Slots.Count && remaining > 0; i++)
        {
            if (Slots[i] != null)
            {
                continue;
            }

            int add = Math.Min(maxStack, remaining);
            Slots[i] = BackpackSlotItem.FromCraftStone(stoneId, add);
            remaining -= add;
        }

        return quantity - remaining;
    }

    public int GetCraftStoneCount(string stoneId)
    {
        EnsureInitialized();
        int total = 0;
        for (int i = 0; i < Slots.Count; i++)
        {
            BackpackSlotItem? slot = Slots[i];
            if (slot != null &&
                slot.ItemType == BackpackItemType.CraftStone &&
                string.Equals(slot.StackItemId, stoneId, StringComparison.Ordinal))
            {
                total += slot.Quantity;
            }
        }

        return total;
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
        if (from == null)
        {
            return false;
        }

        // Stack merge if both are identical craft stones.
        if (from.ItemType == BackpackItemType.CraftStone &&
            to != null &&
            to.ItemType == BackpackItemType.CraftStone &&
            string.Equals(from.StackItemId, to.StackItemId, StringComparison.Ordinal))
        {
            CraftStoneDefinition? def = CraftStoneDataLoader.Get().FindById(from.StackItemId);
            int maxStack = Math.Max(1, def?.MaxStack ?? 99);
            int space = maxStack - to.Quantity;
            if (space > 0)
            {
                int moved = Math.Min(space, from.Quantity);
                to.Quantity += moved;
                from.Quantity -= moved;
                if (from.Quantity <= 0)
                {
                    Slots[fromIndex] = null;
                }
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
        if (index < 0 || index >= Slots.Count)
        {
            return null;
        }

        BackpackSlotItem? item = Slots[index];
        Slots[index] = null;
        return item;
    }
}
