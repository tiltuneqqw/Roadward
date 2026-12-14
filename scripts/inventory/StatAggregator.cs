using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.Inventory;

public readonly record struct StatModifier(
    StatType Stat,
    ModifierOp Op,
    float Value,
    string Source
);

public readonly record struct AggregatedPlayerStats(
    int MaxHp,
    float HpRegenPerSecond,
    float MoveSpeed,
    float TurnSpeed,
    float VeilRegenPerSecond,
    EffectiveWeaponStats Weapon,
    EffectiveDefenseStats Defense,
    float CooldownRecoveryPercent = 0.0f,
    float AreaOfEffectPercent = 0.0f,
    float ElementalDamagePercent = 0.0f,
    float StatusEffectPotencyPercent = 0.0f,
    float StatusEffectDurationPercent = 0.0f
);

// Single point of truth for computing final player stats from Base + Equipment + Affixes + future Passives/Buffs/Magic.
public static class PlayerStatsAggregator
{
    public static AggregatedPlayerStats Compute(
        PlayerProfile profile,
        PlayerBalanceConfig baseConfig,
        IEnumerable<StatModifier>? externalModifiers = null)
    {
        profile.EnsureInitialized();

        var modifiers = new List<StatModifier>();
        CollectEquipmentAffixModifiers(profile, modifiers);
        PassiveTreeService.CollectStaticModifiers(profile, modifiers);
        if (externalModifiers != null)
        {
            modifiers.AddRange(externalModifiers);
        }

        EffectiveWeaponStats weapon = ComputeWeaponStats(profile, baseConfig, modifiers);
        EffectiveDefenseStats defense = ComputeDefenseStats(profile, modifiers);

        float armorFlatHp = 0.0f;
        float armorFlatMove = 0.0f;
        float armorFlatTurn = 0.0f;
        float armorVeilRegen = 0.0f;

        foreach (EquipmentSlotType slot in new[] { EquipmentSlotType.Helmet, EquipmentSlotType.Chest, EquipmentSlotType.Pants, EquipmentSlotType.Gloves, EquipmentSlotType.Boots })
        {
            EquipmentInstance? piece = profile.GetEquipped(slot);
            if (piece == null) continue;
            (int hpBonus, float flatMove, float flatTurn, float veilRegen) = piece.ComputeScaledArmorBonusStats();
            armorFlatHp += hpBonus;
            armorFlatMove += flatMove;
            armorFlatTurn += flatTurn;
            armorVeilRegen += veilRegen;
        }

        float flatHpPool = baseConfig.MaxHp + armorFlatHp + Sum(modifiers, StatType.MaxHpFlat, ModifierOp.Flat);
        float maxHpPct = Sum(modifiers, StatType.MaxHpPercent, ModifierOp.PercentAdd);
        int maxHp = Math.Max(1, Mathf.RoundToInt(flatHpPool * (1.0f + maxHpPct / 100.0f)));
        float hpRegenPerSec = MathF.Max(0.0f, baseConfig.HpRegenPerSecond + Sum(modifiers, StatType.HpRegenFlat, ModifierOp.Flat));

        float moveFlat = Sum(modifiers, StatType.MoveSpeedFlat, ModifierOp.Flat);
        float movePct = Sum(modifiers, StatType.MoveSpeedPercent, ModifierOp.PercentAdd);
        float moveSpeed = MathF.Max(1.0f, (baseConfig.MoveSpeed + armorFlatMove + moveFlat) * (1.0f + movePct / 100.0f));
        float turnSpeed = MathF.Max(1.0f, baseConfig.TurnSpeed + armorFlatTurn);

        float veilRegenPct = Sum(modifiers, StatType.VeilRegenPercent, ModifierOp.PercentAdd);
        float veilRegenPerSec = MathF.Max(0.0f, (ArmorDataLoader.Get().Formulas.VeilRechargeFlatPerSecond + armorVeilRegen) * (1.0f + veilRegenPct / 100.0f));

        float cdrPct = MathF.Max(-50.0f, Sum(modifiers, StatType.CooldownRecoveryPercent, ModifierOp.PercentAdd));
        float aoePct = MathF.Max(-50.0f, Sum(modifiers, StatType.AreaOfEffectPercent, ModifierOp.PercentAdd));
        float elemPct = Sum(modifiers, StatType.ElementalDamagePercent, ModifierOp.PercentAdd);
        float statusPotencyPct = Sum(modifiers, StatType.StatusEffectPotencyPercent, ModifierOp.PercentAdd);
        float statusDurationPct = Sum(modifiers, StatType.StatusEffectDurationPercent, ModifierOp.PercentAdd);

        return new AggregatedPlayerStats(
            maxHp,
            hpRegenPerSec,
            moveSpeed,
            turnSpeed,
            veilRegenPerSec,
            weapon,
            defense,
            cdrPct,
            aoePct,
            elemPct,
            statusPotencyPct,
            statusDurationPct);
    }

    private static EffectiveWeaponStats ComputeWeaponStats(
        PlayerProfile profile,
        PlayerBalanceConfig fallback,
        List<StatModifier> modifiers)
    {
        EquipmentInstance? mainInst = profile.GetEquipped(EquipmentSlotType.MainHand);
        EquipmentInstance? offInst = profile.GetEquipped(EquipmentSlotType.OffHand);
        WeaponDefinition? mainDef = mainInst?.GetWeaponDef();
        WeaponDefinition? offDef = offInst?.GetWeaponDef();

        float minDmg;
        float maxDmg;
        float attackSpeed;
        float critChance;
        float critDamage;
        float blockChance;
        float backMult;

        if (mainInst == null || mainDef == null)
        {
            minDmg = fallback.AttackDamage;
            maxDmg = fallback.AttackDamage;
            attackSpeed = MathF.Max(0.1f, fallback.AttackSpeed);
            critChance = 5.0f;
            critDamage = 150.0f;
            EffectiveWeaponStats offScaled = offInst?.ComputeScaledWeaponStats() ?? default;
            blockChance = offScaled.BlockChancePercent;
            backMult = offScaled.BackAttackDamageMultiplier > 0.0f ? offScaled.BackAttackDamageMultiplier : 1.1f;
        }
        else
        {
            EffectiveWeaponStats mainScaled = mainInst.ComputeScaledWeaponStats();
            minDmg = mainScaled.MinDamage;
            maxDmg = Math.Max(mainScaled.MinDamage, mainScaled.MaxDamage);
            attackSpeed = MathF.Max(0.1f, mainScaled.AttackSpeed);
            critChance = mainScaled.CritChancePercent;
            critDamage = mainScaled.CritDamagePercent;
            blockChance = mainScaled.BlockChancePercent;
            backMult = mainScaled.BackAttackDamageMultiplier > 0.0f ? mainScaled.BackAttackDamageMultiplier : 1.1f;

            if (offInst != null && offDef != null)
            {
                EffectiveWeaponStats offScaled = offInst.ComputeScaledWeaponStats();
                minDmg += offScaled.MinDamage;
                maxDmg += offScaled.MaxDamage;
                attackSpeed = MathF.Max(0.1f, attackSpeed + offScaled.AttackSpeed);
                critChance += offScaled.CritChancePercent;
                critDamage += offScaled.CritDamagePercent;
                blockChance += offScaled.BlockChancePercent;
                if (offScaled.BackAttackDamageMultiplier > backMult)
                {
                    backMult = offScaled.BackAttackDamageMultiplier;
                }
            }
        }

        float flatPhys = Sum(modifiers, StatType.PhysicalDamageFlat, ModifierOp.Flat);
        float pctPhys = Sum(modifiers, StatType.PhysicalDamagePercent, ModifierOp.PercentAdd);
        float physMult = MathF.Max(0.1f, 1.0f + pctPhys / 100.0f);

        int finalMin = Math.Max(1, Mathf.RoundToInt((minDmg + flatPhys) * physMult));
        int finalMax = Math.Max(finalMin, Mathf.RoundToInt((maxDmg + flatPhys) * physMult));

        float asPct = Sum(modifiers, StatType.AttackSpeedPercent, ModifierOp.PercentAdd);
        float baseAsMult = MathF.Max(0.1f, fallback.AttackSpeed) * (1.0f + asPct / 100.0f);
        float finalAs = mainInst == null || mainDef == null
            ? MathF.Max(0.1f, baseAsMult)
            : MathF.Max(0.1f, baseAsMult * attackSpeed);

        float finalCritChance = Math.Clamp(critChance + Sum(modifiers, StatType.CritChanceFlat, ModifierOp.Flat), 0.0f, 100.0f);
        float finalCritDamage = MathF.Max(100.0f, critDamage + Sum(modifiers, StatType.CritDamageFlat, ModifierOp.Flat));
        float finalBlock = Math.Clamp(blockChance + Sum(modifiers, StatType.BlockChanceFlat, ModifierOp.Flat), 0.0f, 75.0f);

        return new EffectiveWeaponStats(finalMin, finalMax, finalAs, finalCritChance, finalCritDamage, finalBlock, backMult);
    }

    private static EffectiveDefenseStats ComputeDefenseStats(PlayerProfile profile, List<StatModifier> modifiers)
    {
        int totalArmor = 0;
        int totalEvasion = 0;
        int totalVeil = 0;

        foreach (EquipmentSlotType slot in new[] { EquipmentSlotType.Helmet, EquipmentSlotType.Chest, EquipmentSlotType.Pants, EquipmentSlotType.Gloves, EquipmentSlotType.Boots })
        {
            EquipmentInstance? piece = profile.GetEquipped(slot);
            if (piece == null) continue;
            (int arm, int eva, int veil) = piece.ComputeScaledArmorStats();
            totalArmor += arm;
            totalEvasion += eva;
            totalVeil += veil;
        }

        float flatArmor = Sum(modifiers, StatType.ArmorFlat, ModifierOp.Flat);
        float pctArmor = Sum(modifiers, StatType.ArmorPercent, ModifierOp.PercentAdd);
        int finalArmor = Math.Max(0, Mathf.RoundToInt((totalArmor + flatArmor) * (1.0f + pctArmor / 100.0f)));

        float flatEvasion = Sum(modifiers, StatType.EvasionFlat, ModifierOp.Flat);
        float pctEvasion = Sum(modifiers, StatType.EvasionPercent, ModifierOp.PercentAdd);
        int finalEvasion = Math.Max(0, Mathf.RoundToInt((totalEvasion + flatEvasion) * (1.0f + pctEvasion / 100.0f)));

        float flatVeil = Sum(modifiers, StatType.PhantomVeilFlat, ModifierOp.Flat);
        float pctVeil = Sum(modifiers, StatType.PhantomVeilPercent, ModifierOp.PercentAdd);
        int finalVeil = Math.Max(0, Mathf.RoundToInt((totalVeil + flatVeil) * (1.0f + pctVeil / 100.0f)));

        return DefenseCalculator.BuildStats(finalArmor, finalEvasion, finalVeil);
    }

    private static void CollectEquipmentAffixModifiers(PlayerProfile profile, List<StatModifier> output)
    {
        AffixDatabase affixDb = AffixDataLoader.Get();
        foreach (EquipmentInstance? eq in profile.Equipped.Values)
        {
            if (eq == null || eq.Affixes.Count == 0) continue;

            for (int i = 0; i < eq.Affixes.Count; i++)
            {
                AffixInstance inst = eq.Affixes[i];
                AffixDefinition? def = affixDb.FindById(inst.AffixId);
                if (def == null) continue;
                // Local weapon affixes are applied directly inside EquipmentInstance.ComputeScaledWeaponStats().
                if (def.StatType is StatType.LocalWeaponDamageFlat or StatType.LocalWeaponAttackSpeedPercent)
                {
                    continue;
                }
                output.Add(new StatModifier(def.StatType, def.ModifierOp, inst.Value, $"Affix:{eq.InstanceId}:{def.Id}"));
            }
        }
    }

    private static float Sum(List<StatModifier> modifiers, StatType stat, ModifierOp op)
    {
        float sum = 0.0f;
        for (int i = 0; i < modifiers.Count; i++)
        {
            if (modifiers[i].Stat == stat && modifiers[i].Op == op)
            {
                sum += modifiers[i].Value;
            }
        }

        return sum;
    }
}
