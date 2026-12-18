using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Entities;

// Facade over the persistent PlayerProfile & PlayerStatsAggregator used by Player combat, SkillController, and HUD.
public sealed class PlayerInventory
{
    private PlayerProfile ActiveProfile => PlayerProfileService.Profile;

    public Func<IEnumerable<StatModifier>>? ExternalModifiersProvider { get; set; }

    public EquipmentInstance? MainHandInstance => ActiveProfile.GetEquipped(EquipmentSlotType.MainHand);
    public EquipmentInstance? OffHandInstance => ActiveProfile.GetEquipped(EquipmentSlotType.OffHand);
    public WeaponDefinition? MainHand => MainHandInstance?.GetWeaponDef();
    public WeaponDefinition? OffHand => OffHandInstance?.GetWeaponDef();

    public EquipmentInstance? GetArmorInstance(ArmorSlot slot)
    {
        EquipmentSlotType slotType = slot switch
        {
            ArmorSlot.Helmet => EquipmentSlotType.Helmet,
            ArmorSlot.Chest => EquipmentSlotType.Chest,
            ArmorSlot.Pants => EquipmentSlotType.Pants,
            ArmorSlot.Gloves => EquipmentSlotType.Gloves,
            ArmorSlot.Boots => EquipmentSlotType.Boots,
            _ => EquipmentSlotType.Chest
        };
        return ActiveProfile.GetEquipped(slotType);
    }

    public ArmorDefinition? GetArmor(ArmorSlot slot) => GetArmorInstance(slot)?.GetArmorDef();

    public void EnsureProfileLoaded()
    {
        _ = PlayerProfileService.Profile;
    }

    public AggregatedPlayerStats GetAggregatedStats(PlayerBalanceConfig fallback, IEnumerable<StatModifier>? externalModifiers = null)
    {
        IEnumerable<StatModifier>? provided = ExternalModifiersProvider?.Invoke();
        if (provided == null)
        {
            return PlayerStatsAggregator.Compute(ActiveProfile, fallback, externalModifiers);
        }

        if (externalModifiers == null)
        {
            return PlayerStatsAggregator.Compute(ActiveProfile, fallback, provided);
        }

        var combined = new List<StatModifier>();
        combined.AddRange(provided);
        combined.AddRange(externalModifiers);
        return PlayerStatsAggregator.Compute(ActiveProfile, fallback, combined);
    }

    public EffectiveDefenseStats GetEffectiveDefenseStats(PlayerBalanceConfig? fallback = null)
    {
        return GetAggregatedStats(fallback ?? BalanceLoader.Get().Player).Defense;
    }

    public EffectiveWeaponStats GetEffectiveStats(PlayerBalanceConfig fallback)
    {
        return GetAggregatedStats(fallback).Weapon;
    }

    public bool MeetsWeaponRequirements(IReadOnlyList<WeaponRequirement>? requirements)
    {
        if (DebugTestState.IgnoreWeaponRequirements || requirements == null || requirements.Count == 0)
        {
            return true;
        }

        for (int i = 0; i < requirements.Count; i++)
        {
            if (MatchesRequirement(requirements[i]))
            {
                return true;
            }
        }

        return false;
    }

    private bool MatchesRequirement(WeaponRequirement req)
    {
        WeaponType? main = MainHand?.Type;
        WeaponType? off = OffHand?.Type;

        return req switch
        {
            WeaponRequirement.OneHandSword => main == WeaponType.OneHandSword || off == WeaponType.OneHandSword,
            WeaponRequirement.DualOneHandSword => main == WeaponType.OneHandSword && off == WeaponType.OneHandSword,
            WeaponRequirement.TwoHandSword => main == WeaponType.TwoHandSword,
            WeaponRequirement.OneHandAxe => main == WeaponType.OneHandAxe || off == WeaponType.OneHandAxe,
            WeaponRequirement.TwoHandAxe => main == WeaponType.TwoHandAxe,
            WeaponRequirement.OneHandDagger => main == WeaponType.OneHandDagger || off == WeaponType.OneHandDagger,
            WeaponRequirement.OneHandNoShield => MainHand != null && !MainHand.IsTwoHanded && !MainHand.IsOffHandOnly && off != WeaponType.Shield,
            WeaponRequirement.Shield => main == WeaponType.Shield || off == WeaponType.Shield,
            WeaponRequirement.Bow => main == WeaponType.Bow,
            WeaponRequirement.OneHandStaff => main == WeaponType.OneHandStaff || off == WeaponType.OneHandStaff,
            WeaponRequirement.TwoHandStaff => main == WeaponType.TwoHandStaff,
            WeaponRequirement.Spellbook => off == WeaponType.Spellbook,
            WeaponRequirement.TwoHandTotem => main == WeaponType.TwoHandTotem,
            WeaponRequirement.Sword => MainHand?.HasTag(ItemTags.Sword) == true || OffHand?.HasTag(ItemTags.Sword) == true,
            WeaponRequirement.Dagger => MainHand?.HasTag(ItemTags.Dagger) == true || OffHand?.HasTag(ItemTags.Dagger) == true,
            WeaponRequirement.FireMagic => IsMagicWeaponWithElement(WeaponElement.Fire),
            WeaponRequirement.LightningMagic => IsMagicWeaponWithElement(WeaponElement.Lightning),
            WeaponRequirement.EarthMagic => IsMagicWeaponWithElement(WeaponElement.Earth),
            _ => false
        };
    }

    private bool IsMagicWeaponWithElement(WeaponElement element)
    {
        return MainHand != null
            && MainHand.Type is WeaponType.OneHandStaff or WeaponType.TwoHandStaff
            && MainHand.Element == element;
    }

    public int RollDamage(PlayerBalanceConfig fallback, out bool isCrit, bool isBackAttack = false)
    {
        DamageType primaryType = GetEffectiveStats(fallback).PrimaryDamageType;
        return RollPhysicalDamage(fallback, 1.0f, out isCrit, isBackAttack, primaryType, isSkill: false);
    }

    // Shared damage + crit + back-attack roll for basic attacks and skills (Physical vs Elemental isolated).
    public int RollPhysicalDamage(
        PlayerBalanceConfig fallback,
        float damageMultiplier,
        out bool isCrit,
        bool isBackAttack = false,
        DamageType damageType = DamageType.Physical,
        bool isSkill = false)
    {
        AggregatedPlayerStats agg = GetAggregatedStats(fallback);
        EffectiveWeaponStats stats = agg.Weapon;
        int rollMin = damageType == DamageType.Magical ? stats.ElementalMinDamage : stats.MinDamage;
        int rollMax = damageType == DamageType.Magical ? stats.ElementalMaxDamage : stats.MaxDamage;
        if (rollMax <= 0 && rollMin <= 0)
        {
            isCrit = false;
            return 0;
        }

        int baseRoll = GD.RandRange(rollMin, Math.Max(rollMin, rollMax));
        float scaledDamage = baseRoll * MathF.Max(0.0f, damageMultiplier);

        if (isSkill && damageType == DamageType.Physical)
        {
            if (agg.PhysicalSkillAdditivePercent != 0.0f)
            {
                float basePool = MathF.Max(0.1f, 1.0f + agg.PhysicalDamageAdditivePercent / 100.0f);
                float skillPool = MathF.Max(0.1f, 1.0f + (agg.PhysicalDamageAdditivePercent + agg.PhysicalSkillAdditivePercent) / 100.0f);
                scaledDamage *= skillPool / basePool;
            }

            if (agg.PhysicalSkillMoreDamagePercent != 0.0f)
            {
                scaledDamage *= MathF.Max(0.1f, 1.0f + agg.PhysicalSkillMoreDamagePercent / 100.0f);
            }
        }

        if (isBackAttack && stats.BackAttackDamageMultiplier > 1.0f)
        {
            scaledDamage *= stats.BackAttackDamageMultiplier;
        }

        isCrit = GD.Randf() * 100.0f < stats.CritChancePercent;
        if (isCrit)
        {
            float critMult = MathF.Max(1.0f, stats.CritDamagePercent / 100.0f);
            scaledDamage *= critMult;
        }

        return scaledDamage <= 0.0f ? 0 : Math.Max(1, Mathf.RoundToInt(scaledDamage));
    }
}
