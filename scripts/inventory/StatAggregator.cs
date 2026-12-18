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
    float StatusEffectDurationPercent = 0.0f,
    float HealEffectivenessPercent = 0.0f,
    float PhysicalSkillMoreDamagePercent = 0.0f,
    bool CritBypassesBlock = false,
    float PhysicalSkillAdditivePercent = 0.0f,
    float PhysicalDamageAdditivePercent = 0.0f,
    float MeleeSplashDamagePercent = 0.0f,
    float SingleTargetAoeToMoreDmgPercent = 0.0f,
    int AdditionalProjectiles = 0,
    float ProjectileChainChancePercent = 0.0f,
    int ProjectileChainBonusJumps = 0,
    float ProjectileSpeed = 18.0f,
    float HpRegenSpeedPercent = 0.0f,
    float LifeLeechPercent = 0.0f,
    float RegenOvercapMultiplier = 1.0f,
    bool InstantLeechAndBloodlust = false,
    bool LuckyEvasion = false,
    float FailedEvasionDrRatioPercent = 0.0f,
    float DamageTakenRecoupPercent = 0.0f,
    float MovementSkillSpeedBonusPercent = 0.0f,
    bool NoWindupAndCastWhileMoving = false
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
        ProgressionService.CollectLevelStatModifiers(profile, modifiers);
        if (externalModifiers != null)
        {
            modifiers.AddRange(externalModifiers);
        }

        EffectiveWeaponStats weapon = ComputeWeaponStats(profile, baseConfig, modifiers);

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
        float rawMaxHpPct = Sum(modifiers, StatType.MaxHpPercent, ModifierOp.PercentAdd);
        float rawArmPct = Sum(modifiers, StatType.ArmorPercent, ModifierOp.PercentAdd);
        float rawEvaPct = Sum(modifiers, StatType.EvasionPercent, ModifierOp.PercentAdd);
        float rawVeilPct = Sum(modifiers, StatType.PhantomVeilPercent, ModifierOp.PercentAdd);
        float linkDefHpPct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.LinkDefenseAndMaxHp);
        float linkDefFactor = MathF.Max(0.0f, linkDefHpPct / 100.0f);

        float avgDefPct = (rawArmPct + rawEvaPct + rawVeilPct) / 3.0f;
        float linkedMaxHpPct = rawMaxHpPct + avgDefPct * linkDefFactor;
        float hpPctScale = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.MaxHpPercentScaling);
        float finalMaxHpPct = linkedMaxHpPct * (1.0f + hpPctScale / 100.0f);
        int maxHp = Math.Max(1, Mathf.RoundToInt(flatHpPool * (1.0f + finalMaxHpPct / 100.0f)));

        float bonusDefPct = rawMaxHpPct * linkDefFactor;
        float armorGearDefMorePct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.ArmorGearDefenseMorePercent);
        EffectiveDefenseStats defense = ComputeDefenseStats(profile, modifiers, bonusDefPct, armorGearDefMorePct);

        float moveFlat = Sum(modifiers, StatType.MoveSpeedFlat, ModifierOp.Flat);
        float rawMovePct = Sum(modifiers, StatType.MoveSpeedPercent, ModifierOp.PercentAdd);
        float rawAoeAddPct = Sum(modifiers, StatType.AreaOfEffectPercent, ModifierOp.PercentAdd);
        float linkMsAoePct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.LinkMoveSpeedAndAoe);
        float linkFactor = MathF.Max(0.0f, linkMsAoePct / 100.0f);
        float effectiveMovePct = rawMovePct + rawAoeAddPct * linkFactor;
        float effectiveAoeAddPct = rawAoeAddPct + rawMovePct * linkFactor;

        float moveSpeed = MathF.Max(1.0f, (baseConfig.MoveSpeed + armorFlatMove + moveFlat) * (1.0f + effectiveMovePct / 100.0f) * Product(modifiers, StatType.MoveSpeedPercent));
        float turnSpeed = MathF.Max(1.0f, baseConfig.TurnSpeed + armorFlatTurn);

        float veilRegenPct = Sum(modifiers, StatType.VeilRegenPercent, ModifierOp.PercentAdd);
        float veilRegenPerSec = MathF.Max(0.0f, (ArmorDataLoader.Get().Formulas.VeilRechargeFlatPerSecond + armorVeilRegen) * (1.0f + veilRegenPct / 100.0f));

        bool veilRegenToHp = PassiveTreeService.HasEffectKind(profile, PassiveEffectKind.VeilRegenAppliesToHp);
        float regenFromMaxHpPct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.MaxHpPercentAsRegen);
        float hpRegenSpeedPct = MathF.Max(-75.0f, Sum(modifiers, StatType.HpRegenSpeedPercent, ModifierOp.PercentAdd));
        float baseRegenPerSec = MathF.Max(0.0f, baseConfig.HpRegenPerSecond + Sum(modifiers, StatType.HpRegenFlat, ModifierOp.Flat) + maxHp * (regenFromMaxHpPct / 100.0f) + (veilRegenToHp ? veilRegenPerSec : 0.0f));
        float hpRegenPerSec = baseRegenPerSec * (1.0f + hpRegenSpeedPct / 100.0f);

        float baseLeech = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.LifeLeechPercent);
        float lifeLeechPct = baseLeech > 0.0f
            ? baseLeech + PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.ModifyLifeLeechPercent)
            : 0.0f;
        float overcapMult = MathF.Max(1.0f, PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.RegenOvercapMaxHpMultiplier));
        bool instantLeechBloodlust = PassiveTreeService.HasEffectKind(profile, PassiveEffectKind.InstantLeechAndBloodlust);
        bool luckyEvasion = PassiveTreeService.HasEffectKind(profile, PassiveEffectKind.LuckyEvasion);
        float failedEvadeDrRatio = Math.Clamp(PassiveTreeService.MaxEffectValue(profile, PassiveEffectKind.FailedEvasionDamageReductionRatio), 0.0f, 100.0f);
        float recoupPct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.DamageTakenRecoupAsLifePercent);

        float cdrPct = MathF.Max(-50.0f, Sum(modifiers, StatType.CooldownRecoveryPercent, ModifierOp.PercentAdd));
        float aoeMorePct = Sum(modifiers, StatType.AreaOfEffectMorePercent, ModifierOp.PercentAdd);
        float aoeMult = MathF.Max(0.25f, 1.0f + effectiveAoeAddPct / 100.0f) * MathF.Max(0.25f, 1.0f + aoeMorePct / 100.0f);
        float aoePct = (aoeMult - 1.0f) * 100.0f;

        float elemPct = Sum(modifiers, StatType.ElementalDamagePercent, ModifierOp.PercentAdd);
        float statusPotencyPct = Sum(modifiers, StatType.StatusEffectPotencyPercent, ModifierOp.PercentAdd);
        float statusDurationPct = Sum(modifiers, StatType.StatusEffectDurationPercent, ModifierOp.PercentAdd);
        float healEffPct = MathF.Max(-90.0f, Sum(modifiers, StatType.HealEffectivenessPercent, ModifierOp.PercentAdd));
        float physAddPct = Sum(modifiers, StatType.PhysicalDamagePercent, ModifierOp.PercentAdd);
        float physSkillAddPct = Sum(modifiers, StatType.PhysicalSkillMoreDamagePercent, ModifierOp.PercentAdd);
        float physSkillMult = Product(modifiers, StatType.PhysicalSkillMoreDamagePercent);
        float physSkillMorePct = (physSkillMult - 1.0f) * 100.0f;
        bool critBypassesBlock = PassiveTreeService.HasCritBypassesBlock(profile);

        float meleeSplashPct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.MeleeBasicAttackSplash);
        float singleTargetAoePct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.SingleTargetAoeToMoreDamage);
        int addProj = Mathf.RoundToInt(Sum(modifiers, StatType.ProjectileCountFlat, ModifierOp.Flat));
        float chainChance = Math.Clamp(Sum(modifiers, StatType.ProjectileChainChancePercent, ModifierOp.PercentAdd), 0.0f, 100.0f);
        int chainBonusJumps = Mathf.RoundToInt(Sum(modifiers, StatType.ProjectileChainBonusJumpsFlat, ModifierOp.Flat));
        float moveSkillSpeedBonusPct = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.MovementSkillSpeedBonusPercent);
        bool noWindupMoveCast = PassiveTreeService.HasEffectKind(profile, PassiveEffectKind.NoWindupAndCastWhileMoving);
        float projMsRatio = PassiveTreeService.SumEffectValue(profile, PassiveEffectKind.ProjectileSpeedFromMoveSpeedPercent);
        float totalMsBonus = MathF.Max(0.0f, (moveSpeed / MathF.Max(0.5f, baseConfig.MoveSpeed)) - 1.0f);
        float projSpeed = MathF.Max(1.0f, baseConfig.ProjectileSpeed * (1.0f + totalMsBonus * (projMsRatio / 100.0f)));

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
            statusDurationPct,
            healEffPct,
            physSkillMorePct,
            critBypassesBlock,
            physSkillAddPct,
            physAddPct,
            meleeSplashPct,
            singleTargetAoePct,
            addProj,
            chainChance,
            chainBonusJumps,
            projSpeed,
            hpRegenSpeedPct,
            lifeLeechPct,
            overcapMult,
            instantLeechBloodlust,
            luckyEvasion,
            failedEvadeDrRatio,
            recoupPct,
            moveSkillSpeedBonusPct,
            noWindupMoveCast);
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

        float physMin;
        float physMax;
        float elemMin;
        float elemMax;
        float attackSpeed;
        float critChance;
        float critDamage;
        float blockChance;
        float backMult;
        DamageType primaryDamageType = mainDef?.DamageType ?? DamageType.Physical;

        if (mainInst == null || mainDef == null)
        {
            physMin = fallback.AttackDamage;
            physMax = fallback.AttackDamage;
            elemMin = 0.0f;
            elemMax = 0.0f;
            attackSpeed = MathF.Max(0.1f, fallback.AttackSpeed);
            critChance = 5.0f;
            critDamage = 150.0f;
            EffectiveWeaponStats offScaled = offInst?.ComputeScaledWeaponStats() ?? default;
            physMin += offScaled.MinDamage;
            physMax += offScaled.MaxDamage;
            elemMin += offScaled.ElementalMinDamage;
            elemMax += offScaled.ElementalMaxDamage;
            blockChance = offScaled.BlockChancePercent;
            backMult = offScaled.BackAttackDamageMultiplier > 0.0f ? offScaled.BackAttackDamageMultiplier : 1.1f;
        }
        else
        {
            EffectiveWeaponStats mainScaled = mainInst.ComputeScaledWeaponStats();
            physMin = mainScaled.MinDamage;
            physMax = Math.Max(mainScaled.MinDamage, mainScaled.MaxDamage);
            elemMin = mainScaled.ElementalMinDamage;
            elemMax = Math.Max(mainScaled.ElementalMinDamage, mainScaled.ElementalMaxDamage);
            attackSpeed = MathF.Max(0.1f, mainScaled.AttackSpeed);
            critChance = mainScaled.CritChancePercent;
            critDamage = mainScaled.CritDamagePercent;
            blockChance = mainScaled.BlockChancePercent;
            backMult = mainScaled.BackAttackDamageMultiplier > 0.0f ? mainScaled.BackAttackDamageMultiplier : 1.1f;

            if (offInst != null && offDef != null)
            {
                EffectiveWeaponStats offScaled = offInst.ComputeScaledWeaponStats();
                physMin += offScaled.MinDamage;
                physMax += offScaled.MaxDamage;
                elemMin += offScaled.ElementalMinDamage;
                elemMax += offScaled.ElementalMaxDamage;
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
        float physMult = MathF.Max(0.1f, 1.0f + pctPhys / 100.0f) * Product(modifiers, StatType.PhysicalDamagePercent);
        bool hasPhys = physMin > 0.0f || physMax > 0.0f || flatPhys > 0.0f;
        int finalMin = hasPhys ? Math.Max(1, Mathf.RoundToInt((physMin + flatPhys) * physMult)) : 0;
        int finalMax = hasPhys ? Math.Max(finalMin, Mathf.RoundToInt((physMax + flatPhys) * physMult)) : 0;

        float flatElem = Sum(modifiers, StatType.ElementalDamageFlat, ModifierOp.Flat);
        float pctElem = Sum(modifiers, StatType.ElementalDamagePercent, ModifierOp.PercentAdd);
        float elemMult = MathF.Max(0.1f, 1.0f + pctElem / 100.0f) * Product(modifiers, StatType.ElementalDamagePercent);
        bool hasElem = elemMin > 0.0f || elemMax > 0.0f || flatElem > 0.0f;
        int finalElemMin = hasElem ? Math.Max(1, Mathf.RoundToInt((elemMin + flatElem) * elemMult)) : 0;
        int finalElemMax = hasElem ? Math.Max(finalElemMin, Mathf.RoundToInt((elemMax + flatElem) * elemMult)) : 0;

        float asPct = Sum(modifiers, StatType.AttackSpeedPercent, ModifierOp.PercentAdd);
        float baseAsMult = MathF.Max(0.1f, fallback.AttackSpeed) * (1.0f + asPct / 100.0f);
        float finalAs = mainInst == null || mainDef == null
            ? MathF.Max(0.1f, baseAsMult)
            : MathF.Max(0.1f, baseAsMult * attackSpeed);

        float critChanceMultPct = Sum(modifiers, StatType.CritChanceMultiplierPercent, ModifierOp.PercentAdd);
        float critDmgMultPct = Sum(modifiers, StatType.CritDamageMultiplierPercent, ModifierOp.PercentAdd);

        float rawCritChance = Math.Clamp(critChance + Sum(modifiers, StatType.CritChanceFlat, ModifierOp.Flat), 0.0f, 100.0f);
        float finalCritChance = Math.Clamp(rawCritChance * MathF.Max(0.0f, 1.0f + critChanceMultPct / 100.0f), 0.0f, 100.0f);
        float rawCritDamage = MathF.Max(100.0f, critDamage + Sum(modifiers, StatType.CritDamageFlat, ModifierOp.Flat));
        float finalCritDamage = MathF.Max(100.0f, rawCritDamage * MathF.Max(0.1f, 1.0f + critDmgMultPct / 100.0f) * Product(modifiers, StatType.CritDamageFlat));
        float finalBlock = Math.Clamp(blockChance + Sum(modifiers, StatType.BlockChanceFlat, ModifierOp.Flat), 0.0f, 75.0f);

        return new EffectiveWeaponStats(finalMin, finalMax, finalAs, finalCritChance, finalCritDamage, finalBlock, backMult, primaryDamageType, finalElemMin, finalElemMax);
    }

    private static EffectiveDefenseStats ComputeDefenseStats(
        PlayerProfile profile,
        List<StatModifier> modifiers,
        float bonusDefPct = 0.0f,
        float armorGearDefMorePct = 0.0f)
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

        float gearScale = 1.0f + MathF.Max(0.0f, armorGearDefMorePct) / 100.0f;
        totalArmor = Mathf.RoundToInt(totalArmor * gearScale);
        totalEvasion = Mathf.RoundToInt(totalEvasion * gearScale);
        totalVeil = Mathf.RoundToInt(totalVeil * gearScale);

        float flatArmor = Sum(modifiers, StatType.ArmorFlat, ModifierOp.Flat);
        float pctArmor = Sum(modifiers, StatType.ArmorPercent, ModifierOp.PercentAdd) + bonusDefPct;
        int finalArmor = Math.Max(0, Mathf.RoundToInt((totalArmor + flatArmor) * (1.0f + pctArmor / 100.0f) * Product(modifiers, StatType.ArmorPercent)));

        float flatEvasion = Sum(modifiers, StatType.EvasionFlat, ModifierOp.Flat);
        float pctEvasion = Sum(modifiers, StatType.EvasionPercent, ModifierOp.PercentAdd) + bonusDefPct;
        int finalEvasion = Math.Max(0, Mathf.RoundToInt((totalEvasion + flatEvasion) * (1.0f + pctEvasion / 100.0f) * Product(modifiers, StatType.EvasionPercent)));

        float flatVeil = Sum(modifiers, StatType.PhantomVeilFlat, ModifierOp.Flat);
        float pctVeil = Sum(modifiers, StatType.PhantomVeilPercent, ModifierOp.PercentAdd) + bonusDefPct;
        int finalVeil = Math.Max(0, Mathf.RoundToInt((totalVeil + flatVeil) * (1.0f + pctVeil / 100.0f) * Product(modifiers, StatType.PhantomVeilPercent)));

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
                if (def.StatType is StatType.LocalWeaponDamageFlat or StatType.LocalWeaponElementalDamageFlat or StatType.LocalWeaponAttackSpeedPercent)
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

    private static float Product(List<StatModifier> modifiers, StatType stat)
    {
        float mult = 1.0f;
        for (int i = 0; i < modifiers.Count; i++)
        {
            if (modifiers[i].Stat == stat && modifiers[i].Op == ModifierOp.PercentMult)
            {
                mult *= MathF.Max(0.1f, 1.0f + modifiers[i].Value / 100.0f);
            }
        }
        return mult;
    }
}
