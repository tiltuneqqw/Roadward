using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Inventory;

public sealed class CurrencyCost
{
    [JsonPropertyName("gold")]
    public int Gold { get; set; }

    public string FormatShort() => $"{Gold}G";
}

public sealed class MaterialUpgradeConfig
{
    [JsonPropertyName("costPerStrike")]
    public CurrencyCost CostPerStrike { get; set; } = new();

    [JsonPropertyName("requiredItemId")]
    public string RequiredItemId { get; set; } = string.Empty;

    [JsonPropertyName("requiredItemQuantity")]
    public int RequiredItemQuantity { get; set; } = 1;

    [JsonPropertyName("maxStrikes")]
    public int MaxStrikes { get; set; } = 10;

    [JsonPropertyName("instantUpgradeChance")]
    public float InstantUpgradeChance { get; set; }
}

public static class MaterialStatKeys
{
    public const string Damage = "damage";
    public const string AttackSpeed = "attackSpeed";
    public const string CritChance = "critChance";
    public const string CritDamage = "critDamage";
    public const string BlockChance = "blockChance";
    public const string BackAttack = "backAttack";
    public const string Armor = "armor";
    public const string Evasion = "evasion";
    public const string PhantomVeil = "phantomVeil";
    public const string Hp = "hp";
    public const string VeilRegen = "veilRegen";
    public const string MoveSpeed = "moveSpeed";
    public const string TurnSpeed = "turnSpeed";
}

public sealed class MaterialTierDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "wooden";

    [JsonPropertyName("order")]
    public int Order { get; set; }

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Wooden";

    [JsonPropertyName("colorHex")]
    public string ColorHex { get; set; } = "#B68D60";

    [JsonPropertyName("statMultipliers")]
    public Dictionary<string, float> StatMultipliers { get; set; } = new();

    [JsonPropertyName("affixSlots")]
    public int AffixSlots { get; set; }

    [JsonPropertyName("maxAffixTier")]
    public int MaxAffixTier { get; set; }

    [JsonPropertyName("canUpgrade")]
    public bool CanUpgrade { get; set; } = true;

    [JsonPropertyName("baseCraftCost")]
    public CurrencyCost? BaseCraftCost { get; set; }

    [JsonPropertyName("upgradeFromPrevious")]
    public MaterialUpgradeConfig? UpgradeFromPrevious { get; set; }

    public Color GetColor() => Color.FromHtml(ColorHex);

    public float GetStatMultiplier(string statKey)
    {
        if (StatMultipliers != null && StatMultipliers.TryGetValue(statKey, out float mult) && mult > 0.0f)
        {
            return mult;
        }

        return 1.0f;
    }
}

public sealed class MaterialDatabase
{
    [JsonPropertyName("defaultTierId")]
    public string DefaultTierId { get; set; } = "wooden";

    [JsonPropertyName("baseCraftTierId")]
    public string BaseCraftTierId { get; set; } = "copper";

    [JsonPropertyName("tiers")]
    public List<MaterialTierDefinition> Tiers { get; set; } = new();

    public MaterialTierDefinition GetDefaultTier()
    {
        MaterialTierDefinition? found = FindById(DefaultTierId);
        if (found != null)
        {
            return found;
        }

        return Tiers.Count > 0 ? Tiers[0] : new MaterialTierDefinition();
    }

    public MaterialTierDefinition GetBaseCraftTier()
    {
        return FindById(BaseCraftTierId) ?? GetDefaultTier();
    }

    public MaterialTierDefinition? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return Tiers.Find(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public MaterialTierDefinition GetOrDefault(string? id)
    {
        return FindById(id) ?? GetDefaultTier();
    }

    public MaterialTierDefinition? GetNextTier(string? currentTierId)
    {
        MaterialTierDefinition current = GetOrDefault(currentTierId);
        if (!current.CanUpgrade)
        {
            return null;
        }

        MaterialTierDefinition? bestNext = null;

        for (int i = 0; i < Tiers.Count; i++)
        {
            MaterialTierDefinition candidate = Tiers[i];
            if (candidate.Order > current.Order && (bestNext == null || candidate.Order < bestNext.Order))
            {
                bestNext = candidate;
            }
        }

        return bestNext;
    }
}

public static class MaterialDataLoader
{
    private const string ConfigPath = "res://data/materials.json";
    private static MaterialDatabase? _cached;

    public static MaterialDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Materials config not found at '{ConfigPath}'.");
            _cached = new MaterialDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new MaterialDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<MaterialDatabase>(file.GetAsText()) ?? new MaterialDatabase();
            _cached.Tiers.Sort((a, b) => a.Order.CompareTo(b.Order));
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new MaterialDatabase();
        }

        return _cached;
    }
}
