using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Inventory;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StatType
{
    MaxHpFlat,
    MaxHpPercent,
    HpRegenFlat,
    HpRegenSpeedPercent,
    HealEffectivenessPercent,
    LocalWeaponDamageFlat,
    LocalWeaponElementalDamageFlat,
    LocalWeaponAttackSpeedPercent,
    PhysicalDamageFlat,
    PhysicalDamagePercent,
    PhysicalSkillMoreDamagePercent,
    AttackSpeedPercent,
    CritChanceFlat,
    CritChanceMultiplierPercent,
    CritDamageFlat,
    CritDamageMultiplierPercent,
    BlockChanceFlat,
    ArmorFlat,
    ArmorPercent,
    EvasionFlat,
    EvasionPercent,
    PhantomVeilFlat,
    PhantomVeilPercent,
    VeilRegenPercent,
    MoveSpeedFlat,
    MoveSpeedPercent,
    CooldownRecoveryPercent,
    AreaOfEffectPercent,
    AreaOfEffectMorePercent,
    ProjectileCountFlat,
    ProjectileChainChancePercent,
    ProjectileChainBonusJumpsFlat,
    ElementalDamageFlat,
    ElementalDamagePercent,
    StatusEffectPotencyPercent,
    StatusEffectDurationPercent
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ModifierOp
{
    Flat,
    PercentAdd,
    PercentMult
}

public sealed class AffixTierRange
{
    [JsonPropertyName("tier")]
    public int Tier { get; set; } = 1;

    [JsonPropertyName("minValue")]
    public float MinValue { get; set; }

    [JsonPropertyName("maxValue")]
    public float MaxValue { get; set; }
}

public sealed class AffixDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Affix";

    [JsonPropertyName("statType")]
    public StatType StatType { get; set; } = StatType.PhysicalDamageFlat;

    [JsonPropertyName("modifierOp")]
    public ModifierOp ModifierOp { get; set; } = ModifierOp.Flat;

    [JsonPropertyName("isInteger")]
    public bool IsInteger { get; set; }

    [JsonPropertyName("scaleByArmorSlot")]
    public bool ScaleByArmorSlot { get; set; }

    [JsonPropertyName("slotMultiplierOverrides")]
    public Dictionary<string, float>? SlotMultiplierOverrides { get; set; }

    [JsonPropertyName("eligibleTags")]
    public List<string> EligibleTags { get; set; } = new();

    [JsonPropertyName("tiers")]
    public List<AffixTierRange> Tiers { get; set; } = new();

    public bool IsEligibleFor(EquipmentInstance item) => item.HasAnyTag(EligibleTags);

    public bool IsPercent => ModifierOp is ModifierOp.PercentAdd or ModifierOp.PercentMult;

    public (float Min, float Max) GetOverallRangeForItem(EquipmentInstance item, AffixDatabase db, CraftStoneDefinition? stone = null)
    {
        if (Tiers.Count == 0) return (0.0f, 0.0f);

        int itemMaxTier = Math.Max(1, item.GetMaterialTier().MaxAffixTier);
        (int minAllowed, int maxAllowed) = stone != null
            ? stone.ResolveAllowedTierRange(itemMaxTier)
            : (1, itemMaxTier);

        float min = float.MaxValue;
        float max = float.MinValue;
        for (int i = 0; i < Tiers.Count; i++)
        {
            int t = Tiers[i].Tier;
            if (t < minAllowed || t > maxAllowed) continue;
            if (Tiers[i].MinValue < min) min = Tiers[i].MinValue;
            if (Tiers[i].MaxValue > max) max = Tiers[i].MaxValue;
        }

        if (min == float.MaxValue)
        {
            min = Tiers[0].MinValue;
            max = Tiers[0].MaxValue;
        }

        float scale = GetSlotScaleForItem(item, db);
        return (FormatRounded(min * scale), FormatRounded(max * scale));
    }

    public float GetSlotScaleForItem(EquipmentInstance item, AffixDatabase db)
    {
        if (!ScaleByArmorSlot) return 1.0f;

        if (SlotMultiplierOverrides != null && SlotMultiplierOverrides.Count > 0)
        {
            ArmorDefinition? armor = item.GetArmorDef();
            if (armor != null)
            {
                string key = armor.Slot.ToString();
                foreach (var kv in SlotMultiplierOverrides)
                {
                    if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase) && kv.Value > 0.0f)
                    {
                        return kv.Value;
                    }
                }
            }
        }

        return db.GetArmorSlotMultiplier(item);
    }

    public float FormatRounded(float raw)
    {
        return IsInteger ? MathF.Max(1.0f, MathF.Round(raw)) : MathF.Round(raw * 10.0f) / 10.0f;
    }

    public string FormatValue(float value)
    {
        string num = IsInteger ? $"{Mathf.RoundToInt(value)}" : $"{value:0.#}";
        string suffix = IsPercent ? "%" : string.Empty;
        return $"+{num}{suffix} {DisplayName}";
    }

    public string FormatOverallRangeForItem(EquipmentInstance item, AffixDatabase db, CraftStoneDefinition? stone = null)
    {
        (float min, float max) = GetOverallRangeForItem(item, db, stone);
        string suffix = IsPercent ? "%" : string.Empty;
        string minTxt = IsInteger ? $"{Mathf.RoundToInt(min)}" : $"{min:0.#}";
        string maxTxt = IsInteger ? $"{Mathf.RoundToInt(max)}" : $"{max:0.#}";
        return $"+{minTxt}–{maxTxt}{suffix} {DisplayName}";
    }
}

public sealed class AffixDatabase
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 2;

    [JsonPropertyName("rollingEnabled")]
    public bool RollingEnabled { get; set; } = true;

    [JsonPropertyName("rerollCostGoldByMaterial")]
    public Dictionary<string, int> RerollCostGoldByMaterial { get; set; } = new();

    [JsonPropertyName("armorSlotMultipliers")]
    public Dictionary<string, float> ArmorSlotMultipliers { get; set; } = new();

    [JsonPropertyName("affixes")]
    public List<AffixDefinition> Affixes { get; set; } = new();

    public AffixDefinition? FindById(string id)
    {
        return Affixes.Find(a => string.Equals(a.Id, id, StringComparison.Ordinal));
    }

    public int GetRerollCostGold(string materialTierId)
    {
        foreach (var kv in RerollCostGoldByMaterial)
        {
            if (string.Equals(kv.Key, materialTierId, StringComparison.OrdinalIgnoreCase))
            {
                return Math.Max(1, kv.Value);
            }
        }
        return 5;
    }

    public float GetArmorSlotMultiplier(EquipmentInstance item)
    {
        ArmorDefinition? armor = item.GetArmorDef();
        if (armor == null) return 1.0f;

        string key = armor.Slot.ToString();
        foreach (var kv in ArmorSlotMultipliers)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase) && kv.Value > 0.0f)
            {
                return kv.Value;
            }
        }
        return 1.0f;
    }
}

public sealed class AffixInstance
{
    [JsonPropertyName("affixId")]
    public string AffixId { get; set; } = string.Empty;

    [JsonPropertyName("tier")]
    public int Tier { get; set; } = 1;

    [JsonPropertyName("value")]
    public float Value { get; set; }

    public string FormatDisplay()
    {
        AffixDefinition? def = AffixDataLoader.Get().FindById(AffixId);
        return def != null ? def.FormatValue(Value) : $"+{Value:0.#} {AffixId}";
    }
}

public static class AffixDataLoader
{
    private const string ConfigPath = "res://data/affixes.json";
    private static AffixDatabase? _cached;

    public static AffixDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Affixes config not found at '{ConfigPath}'.");
            _cached = new AffixDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new AffixDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<AffixDatabase>(file.GetAsText()) ?? new AffixDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new AffixDatabase();
        }

        return _cached;
    }
}
