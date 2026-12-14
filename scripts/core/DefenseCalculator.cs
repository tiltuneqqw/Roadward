using System;
using Godot;

namespace LetTheDeadManTalk.Core;

public readonly record struct IncomingHitResult(
    bool Evaded,
    bool Blocked,
    int MitigatedDamage,
    int VeilAbsorbed,
    int HpDamage
);

public static class DefenseCalculator
{
    public static float ComputeArmorReduction(int totalArmor, DefenseFormulaConfig formulas)
    {
        if (totalArmor <= 0)
        {
            return 0.0f;
        }

        float p = MathF.Max(0.25f, formulas.ArmorExponent);
        float a = MathF.Pow(totalArmor, p);
        float k = MathF.Pow(MathF.Max(1.0f, formulas.ArmorConstant), p);
        float dr = a / (a + k);
        return Math.Clamp(dr, 0.0f, formulas.MaxArmorReduction);
    }

    public static float ComputeEvasionChance(int totalEvasion, DefenseFormulaConfig formulas)
    {
        if (totalEvasion <= 0)
        {
            return 0.0f;
        }

        float p = MathF.Max(0.25f, formulas.EvasionExponent);
        float e = MathF.Pow(totalEvasion, p);
        float k = MathF.Pow(MathF.Max(1.0f, formulas.EvasionConstant), p);
        float chance = e / (e + k);
        return Math.Clamp(chance, 0.0f, formulas.MaxEvasionChance);
    }

    public static EffectiveDefenseStats BuildStats(int totalArmor, int totalEvasion, int maxPhantomVeil)
    {
        DefenseFormulaConfig formulas = ArmorDataLoader.Get().Formulas;
        float dr = ComputeArmorReduction(totalArmor, formulas);
        float evade = ComputeEvasionChance(totalEvasion, formulas);
        return new EffectiveDefenseStats(totalArmor, totalEvasion, maxPhantomVeil, dr * 100.0f, evade * 100.0f);
    }

    public static IncomingHitResult ResolveIncomingHit(
        int rawDamage,
        EffectiveDefenseStats defense,
        int currentVeil,
        DamageType damageType = DamageType.Physical,
        float blockChancePercent = 0.0f)
    {
        if (rawDamage <= 0)
        {
            return new IncomingHitResult(false, false, 0, 0, 0);
        }

        // 1. Evasion check (chance for attacker to miss).
        if (GD.Randf() * 100.0f < defense.EvasionChancePercent)
        {
            return new IncomingHitResult(true, false, 0, 0, 0);
        }

        // 2. Shield Block check (blocks Physical melee/ranged hits, never Magical).
        if (damageType == DamageType.Physical && blockChancePercent > 0.0f && GD.Randf() * 100.0f < blockChancePercent)
        {
            return new IncomingHitResult(false, true, 0, 0, 0);
        }

        // 3. Armor percentage damage reduction.
        float multiplier = 1.0f - (defense.ArmorReductionPercent / 100.0f);
        int mitigated = Math.Max(1, Mathf.RoundToInt(rawDamage * multiplier));

        // 4. Phantom Veil absorbs damage before HP.
        int absorbed = Math.Min(Math.Max(0, currentVeil), mitigated);
        int hpDamage = mitigated - absorbed;

        return new IncomingHitResult(false, false, mitigated, absorbed, hpDamage);
    }
}
