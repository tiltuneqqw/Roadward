using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Inventory;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EquipmentKind
{
    Weapon,
    Armor
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EquipmentSlotType
{
    MainHand,
    OffHand,
    Helmet,
    Chest,
    Gloves,
    Boots
}

public sealed class EquipmentInstance
{
    [JsonPropertyName("instanceId")]
    public string InstanceId { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("baseItemId")]
    public string BaseItemId { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public EquipmentKind Kind { get; set; } = EquipmentKind.Weapon;

    [JsonPropertyName("materialTierId")]
    public string MaterialTierId { get; set; } = "wooden";

    [JsonPropertyName("upgradeStrikes")]
    public int UpgradeStrikes { get; set; }

    [JsonPropertyName("unlockedAffixSlots")]
    public int UnlockedAffixSlots { get; set; }

    [JsonPropertyName("affixes")]
    public List<AffixInstance> Affixes { get; set; } = new();

    public static EquipmentInstance Create(string baseItemId, EquipmentKind kind, string? materialTierId = null)
    {
        MaterialTierDefinition tier = MaterialDataLoader.Get().GetOrDefault(materialTierId);
        return new EquipmentInstance
        {
            InstanceId = Guid.NewGuid().ToString("N"),
            BaseItemId = baseItemId,
            Kind = kind,
            MaterialTierId = tier.Id,
            UpgradeStrikes = 0,
            UnlockedAffixSlots = tier.AffixSlots,
            Affixes = new List<AffixInstance>()
        };
    }

    public MaterialTierDefinition GetMaterialTier()
    {
        return MaterialDataLoader.Get().GetOrDefault(MaterialTierId);
    }

    public WeaponDefinition? GetWeaponDef()
    {
        return Kind == EquipmentKind.Weapon ? WeaponDataLoader.Get().FindById(BaseItemId) : null;
    }

    public ArmorDefinition? GetArmorDef()
    {
        return Kind == EquipmentKind.Armor ? ArmorDataLoader.Get().FindById(BaseItemId) : null;
    }

    public string GetDisplayName()
    {
        MaterialTierDefinition tier = GetMaterialTier();
        if (Kind == EquipmentKind.Weapon)
        {
            WeaponDefinition? def = GetWeaponDef();
            return def == null ? $"{tier.DisplayName} {BaseItemId}" : $"{tier.DisplayName} {def.DisplayName}";
        }

        ArmorDefinition? armor = GetArmorDef();
        return armor == null ? $"{tier.DisplayName} {BaseItemId}" : $"{tier.DisplayName} {armor.DisplayName}";
    }

    public string GetShortTag()
    {
        if (Kind == EquipmentKind.Weapon)
        {
            WeaponDefinition? def = GetWeaponDef();
            if (def == null) return "WPN";
            return def.Type == WeaponType.Shield ? "SHD" : "SWD";
        }

        ArmorDefinition? armor = GetArmorDef();
        return armor?.Slot switch
        {
            ArmorSlot.Helmet => "HLM",
            ArmorSlot.Chest => "CHS",
            ArmorSlot.Gloves => "GLV",
            ArmorSlot.Boots => "BTS",
            _ => "ARM"
        };
    }

    public EffectiveWeaponStats ComputeScaledWeaponStats(MaterialTierDefinition? tierOverride = null)
    {
        WeaponDefinition? def = GetWeaponDef();
        if (def == null)
        {
            return new EffectiveWeaponStats(0, 0, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f);
        }

        MaterialTierDefinition tier = tierOverride ?? GetMaterialTier();
        float dmgMult = tier.GetStatMultiplier(MaterialStatKeys.Damage);
        int minDmg = def.BaseMinDamage > 0 ? Math.Max(1, Mathf.RoundToInt(def.BaseMinDamage * dmgMult)) : 0;
        int maxDmg = def.BaseMaxDamage > 0 ? Math.Max(minDmg, Mathf.RoundToInt(def.BaseMaxDamage * dmgMult)) : 0;
        float attackSpeed = def.AttackSpeedBase > 0.0f ? def.AttackSpeedBase * tier.GetStatMultiplier(MaterialStatKeys.AttackSpeed) : 0.0f;
        float critChance = def.BaseCritChance > 0.0f ? def.BaseCritChance * tier.GetStatMultiplier(MaterialStatKeys.CritChance) : 0.0f;
        float critDamage = def.BaseCritDamage > 0.0f ? def.BaseCritDamage * tier.GetStatMultiplier(MaterialStatKeys.CritDamage) : 0.0f;
        float block = def.BlockChancePercent > 0.0f ? def.BlockChancePercent * tier.GetStatMultiplier(MaterialStatKeys.BlockChance) : 0.0f;
        float backMult = def.BackAttackDamageMultiplier > 0.0f ? def.BackAttackDamageMultiplier * tier.GetStatMultiplier(MaterialStatKeys.BackAttack) : 0.0f;

        return new EffectiveWeaponStats(minDmg, maxDmg, attackSpeed, critChance, critDamage, block, backMult);
    }

    public (int Armor, int Evasion, int PhantomVeil) ComputeScaledArmorStats(MaterialTierDefinition? tierOverride = null)
    {
        ArmorDefinition? def = GetArmorDef();
        if (def == null)
        {
            return (0, 0, 0);
        }

        MaterialTierDefinition tier = tierOverride ?? GetMaterialTier();
        int armor = def.FlatArmor > 0 ? Math.Max(1, Mathf.RoundToInt(def.FlatArmor * tier.GetStatMultiplier(MaterialStatKeys.Armor))) : 0;
        int evasion = def.FlatEvasion > 0 ? Math.Max(1, Mathf.RoundToInt(def.FlatEvasion * tier.GetStatMultiplier(MaterialStatKeys.Evasion))) : 0;
        int veil = def.FlatPhantomVeil > 0 ? Math.Max(1, Mathf.RoundToInt(def.FlatPhantomVeil * tier.GetStatMultiplier(MaterialStatKeys.PhantomVeil))) : 0;
        return (armor, evasion, veil);
    }

    public (float MoveSpeedMultiplier, float TurnSpeedMultiplier) ComputeScaledMobilityStats(MaterialTierDefinition? tierOverride = null)
    {
        ArmorDefinition? def = GetArmorDef();
        if (def == null || def.Slot != ArmorSlot.Boots)
        {
            return (1.0f, 1.0f);
        }

        MaterialTierDefinition tier = tierOverride ?? GetMaterialTier();
        float moveMult = def.MoveSpeedBonus > 0.0f ? def.MoveSpeedBonus * tier.GetStatMultiplier(MaterialStatKeys.MoveSpeed) : 1.0f;
        float turnMult = def.TurnSpeedBonus > 0.0f ? def.TurnSpeedBonus * tier.GetStatMultiplier(MaterialStatKeys.TurnSpeed) : 1.0f;
        return (moveMult, turnMult);
    }

    public EquipmentSlotType GetPreferredEquipSlot()
    {
        if (Kind == EquipmentKind.Weapon)
        {
            WeaponDefinition? def = GetWeaponDef();
            return def != null && def.IsOffHandOnly ? EquipmentSlotType.OffHand : EquipmentSlotType.MainHand;
        }

        ArmorDefinition? armor = GetArmorDef();
        return armor?.Slot switch
        {
            ArmorSlot.Helmet => EquipmentSlotType.Helmet,
            ArmorSlot.Chest => EquipmentSlotType.Chest,
            ArmorSlot.Gloves => EquipmentSlotType.Gloves,
            ArmorSlot.Boots => EquipmentSlotType.Boots,
            _ => EquipmentSlotType.Chest
        };
    }
}
