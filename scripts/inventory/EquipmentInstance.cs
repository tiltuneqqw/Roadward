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
    Pants,
    Gloves,
    Boots
}

public static class ItemTags
{
    public const string Weapon = "Weapon";
    public const string Armor = "Armor";
    public const string OneHanded = "OneHanded";
    public const string TwoHanded = "TwoHanded";
    public const string OffHand = "OffHand";
    public const string Melee = "Melee";
    public const string Ranged = "Ranged";
    public const string Magic = "Magic";
    public const string Sword = "Sword";
    public const string Axe = "Axe";
    public const string Dagger = "Dagger";
    public const string Shield = "Shield";
    public const string Bow = "Bow";
    public const string Quiver = "Quiver";
    public const string Staff = "Staff";
    public const string Wand = "Wand";
    public const string Spellbook = "Spellbook";
    public const string Quarterstaff = "Quarterstaff";
    public const string Fire = "Fire";
    public const string Lightning = "Lightning";
    public const string Earth = "Earth";
    public const string Totem = "Totem";
    public const string Aura = "Aura";
    public const string Summon = "Summon";
    public const string Physical = "Physical";
    public const string Elemental = "Elemental";
    public const string Helmet = "Helmet";
    public const string Chest = "Chest";
    public const string Pants = "Pants";
    public const string Gloves = "Gloves";
    public const string Boots = "Boots";
    public const string Plate = "Plate";
    public const string Leather = "Leather";
    public const string Phantom = "Phantom";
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
        var instance = new EquipmentInstance
        {
            InstanceId = Guid.NewGuid().ToString("N"),
            BaseItemId = baseItemId,
            Kind = kind,
            MaterialTierId = tier.Id,
            UpgradeStrikes = 0,
            UnlockedAffixSlots = 0,
            Affixes = new List<AffixInstance>()
        };
        instance.UnlockedAffixSlots = AffixSlotConfigLoader.Get().ResolveSlotCount(instance, tier.Id);
        return instance;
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

    public IReadOnlyList<string> GetTags()
    {
        if (Kind == EquipmentKind.Weapon)
        {
            return GetWeaponDef()?.Tags ?? (IReadOnlyList<string>)Array.Empty<string>();
        }

        return GetArmorDef()?.Tags ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    public bool HasTag(string tag)
    {
        IReadOnlyList<string> tags = GetTags();
        for (int i = 0; i < tags.Count; i++)
        {
            if (string.Equals(tags[i], tag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public bool HasAnyTag(IReadOnlyList<string>? requiredTags)
    {
        if (requiredTags == null || requiredTags.Count == 0) return false;
        for (int i = 0; i < requiredTags.Count; i++)
        {
            if (HasTag(requiredTags[i])) return true;
        }
        return false;
    }

    public bool HasAllTags(IReadOnlyList<string>? requiredTags)
    {
        if (requiredTags == null || requiredTags.Count == 0) return false;
        for (int i = 0; i < requiredTags.Count; i++)
        {
            if (!HasTag(requiredTags[i])) return false;
        }
        return true;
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
            return def.Type switch
            {
                WeaponType.Shield => "SHD",
                WeaponType.Bow => "BOW",
                WeaponType.Quiver => "QVR",
                WeaponType.OneHandStaff => "WND",
                WeaponType.TwoHandStaff => "STF",
                WeaponType.Spellbook => "BOK",
                WeaponType.OneHandAxe or WeaponType.TwoHandAxe => "AXE",
                WeaponType.OneHandDagger => "DGR",
                WeaponType.TwoHandQuarterstaff => "QST",
                WeaponType.TwoHandTotem => "TTM",
                _ => "SWD"
            };
        }

        ArmorDefinition? armor = GetArmorDef();
        return armor?.Slot switch
        {
            ArmorSlot.Helmet => "HLM",
            ArmorSlot.Chest => "CHS",
            ArmorSlot.Pants => "PNT",
            ArmorSlot.Gloves => "GLV",
            ArmorSlot.Boots => "BTS",
            _ => "ARM"
        };
    }

    public EffectiveWeaponStats ComputeScaledWeaponStats(MaterialTierDefinition? tierOverride = null, bool includeLocalAffixes = true)
    {
        WeaponDefinition? def = GetWeaponDef();
        if (def == null)
        {
            return new EffectiveWeaponStats(0, 0, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f);
        }

        MaterialTierDefinition tier = tierOverride ?? GetMaterialTier();
        float dmgMult = tier.GetStatMultiplier(MaterialStatKeys.Damage);
        int baseMin = def.BaseMinDamage > 0 ? Math.Max(1, Mathf.RoundToInt(def.BaseMinDamage * dmgMult)) : 0;
        int baseMax = def.BaseMaxDamage > 0 ? Math.Max(baseMin, Mathf.RoundToInt(def.BaseMaxDamage * dmgMult)) : 0;
        float baseAs = def.AttackSpeedBase > 0.0f ? def.AttackSpeedBase * tier.GetStatMultiplier(MaterialStatKeys.AttackSpeed) : 0.0f;

        int localFlatPhys = 0;
        int localFlatElem = 0;
        float localAsPct = 0.0f;
        if (includeLocalAffixes && Affixes.Count > 0)
        {
            AffixDatabase affixDb = AffixDataLoader.Get();
            for (int i = 0; i < Affixes.Count; i++)
            {
                AffixDefinition? affixDef = affixDb.FindById(Affixes[i].AffixId);
                if (affixDef == null) continue;
                if (affixDef.StatType == StatType.LocalWeaponDamageFlat)
                {
                    localFlatPhys += Mathf.RoundToInt(Affixes[i].Value);
                }
                else if (affixDef.StatType == StatType.LocalWeaponElementalDamageFlat)
                {
                    localFlatElem += Mathf.RoundToInt(Affixes[i].Value);
                }
                else if (affixDef.StatType == StatType.LocalWeaponAttackSpeedPercent)
                {
                    localAsPct += Affixes[i].Value;
                }
            }
        }

        bool isMagical = def.DamageType == DamageType.Magical;
        int physBaseMin = isMagical ? 0 : baseMin;
        int physBaseMax = isMagical ? 0 : baseMax;
        int elemBaseMin = isMagical ? baseMin : 0;
        int elemBaseMax = isMagical ? baseMax : 0;

        int minDmg = physBaseMin > 0 || localFlatPhys > 0 ? Math.Max(1, physBaseMin + localFlatPhys) : 0;
        int maxDmg = physBaseMax > 0 || localFlatPhys > 0 ? Math.Max(minDmg, physBaseMax + localFlatPhys) : 0;
        int elemMin = elemBaseMin > 0 || localFlatElem > 0 ? Math.Max(1, elemBaseMin + localFlatElem) : 0;
        int elemMax = elemBaseMax > 0 || localFlatElem > 0 ? Math.Max(elemMin, elemBaseMax + localFlatElem) : 0;
        float attackSpeed = baseAs > 0.0f ? baseAs * (1.0f + localAsPct / 100.0f) : 0.0f;
        float critChance = def.BaseCritChance > 0.0f ? def.BaseCritChance * tier.GetStatMultiplier(MaterialStatKeys.CritChance) : 0.0f;
        float critDamage = def.BaseCritDamage > 0.0f ? def.BaseCritDamage * tier.GetStatMultiplier(MaterialStatKeys.CritDamage) : 0.0f;
        float block = def.BlockChancePercent > 0.0f ? def.BlockChancePercent * tier.GetStatMultiplier(MaterialStatKeys.BlockChance) : 0.0f;
        float backMult = def.BackAttackDamageMultiplier > 0.0f ? def.BackAttackDamageMultiplier * tier.GetStatMultiplier(MaterialStatKeys.BackAttack) : 0.0f;

        return new EffectiveWeaponStats(minDmg, maxDmg, attackSpeed, critChance, critDamage, block, backMult, def.DamageType, elemMin, elemMax);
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

    public (int FlatHp, float FlatMoveSpeed, float FlatTurnSpeed, float VeilRegenPerSec) ComputeScaledArmorBonusStats(MaterialTierDefinition? tierOverride = null)
    {
        ArmorDefinition? def = GetArmorDef();
        if (def == null)
        {
            return (0, 0.0f, 0.0f, 0.0f);
        }

        MaterialTierDefinition tier = tierOverride ?? GetMaterialTier();
        int flatHp = def.FlatHp > 0 ? Math.Max(1, Mathf.RoundToInt(def.FlatHp * tier.GetStatMultiplier(MaterialStatKeys.Hp))) : 0;
        float flatMove = def.FlatMoveSpeed > 0.0f ? def.FlatMoveSpeed * tier.GetStatMultiplier(MaterialStatKeys.MoveSpeed) : 0.0f;
        float flatTurn = def.FlatTurnSpeed > 0.0f ? def.FlatTurnSpeed * tier.GetStatMultiplier(MaterialStatKeys.TurnSpeed) : 0.0f;
        float veilRegen = def.FlatVeilRegen > 0.0f ? def.FlatVeilRegen * tier.GetStatMultiplier(MaterialStatKeys.VeilRegen) : 0.0f;
        return (flatHp, flatMove, flatTurn, veilRegen);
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
            ArmorSlot.Pants => EquipmentSlotType.Pants,
            ArmorSlot.Gloves => EquipmentSlotType.Gloves,
            ArmorSlot.Boots => EquipmentSlotType.Boots,
            _ => EquipmentSlotType.Chest
        };
    }
}
