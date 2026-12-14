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
        return PlayerStatsAggregator.Compute(ActiveProfile, fallback, externalModifiers);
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
            _ => false
        };
    }

    public int RollDamage(PlayerBalanceConfig fallback, out bool isCrit, bool isBackAttack = false)
    {
        return RollPhysicalDamage(fallback, 1.0f, out isCrit, isBackAttack);
    }

    // Shared damage + crit + back-attack roll for basic attacks and all Physical skills.
    public int RollPhysicalDamage(PlayerBalanceConfig fallback, float damageMultiplier, out bool isCrit, bool isBackAttack = false)
    {
        EffectiveWeaponStats stats = GetEffectiveStats(fallback);
        int baseRoll = GD.RandRange(stats.MinDamage, Math.Max(stats.MinDamage, stats.MaxDamage));
        float scaledDamage = baseRoll * MathF.Max(0.0f, damageMultiplier);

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

        return Math.Max(1, Mathf.RoundToInt(scaledDamage));
    }
}
