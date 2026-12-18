using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Inventory;

public static class ProgressionService
{
    public static long GetXpRequiredForNextLevel(int level)
    {
        ProgressionConfig cfg = ProgressionDataLoader.Get();
        if (level >= cfg.MaxLevel)
        {
            return 0L;
        }

        int exponent = Math.Max(0, level - 1);
        double baseXp = Math.Max(1L, cfg.BaseXpToNext);
        double growth = Math.Max(1.0, cfg.XpRequiredGrowthFactor);
        double paceMult = 1.0 + Math.Max(0.0, cfg.RunsPerLevelScale) * Math.Pow(exponent, Math.Max(0.0, cfg.RunsPerLevelExponent));
        double raw = baseXp * Math.Pow(growth, exponent) * paceMult;

        const double maxSafe = long.MaxValue / 2.0;
        if (double.IsNaN(raw) || double.IsInfinity(raw) || raw >= maxSafe)
        {
            return long.MaxValue / 2;
        }

        return Math.Max(1L, (long)Math.Round(raw));
    }

    public static long ComputeMobKillXp(int areaLevel, MobRarity rarity, float rewardMultiplier)
    {
        ProgressionConfig cfg = ProgressionDataLoader.Get();
        int baseXp = 2;
        if (cfg.XpByRarity != null && cfg.XpByRarity.TryGetValue(rarity.ToString(), out int configured) && configured > 0)
        {
            baseXp = configured;
        }

        int exponent = Math.Max(0, areaLevel - 1);
        double growth = Math.Max(1.0, cfg.MobXpGrowthFactor);
        double diffMult = Math.Max(0.1, rewardMultiplier);
        double raw = baseXp * Math.Pow(growth, exponent) * diffMult;

        const double maxSafe = long.MaxValue / 4.0;
        if (double.IsNaN(raw) || double.IsInfinity(raw) || raw >= maxSafe)
        {
            return long.MaxValue / 4;
        }

        return Math.Max(1L, (long)Math.Round(raw));
    }

    public static ExperienceGainResult ApplyExperience(PlayerProfile profile, long xpAmount)
    {
        profile.EnsureInitialized();
        ProgressionConfig cfg = ProgressionDataLoader.Get();
        PlayerProgressionState state = profile.Progression;

        int previousLevel = state.Level;
        if (xpAmount <= 0L || state.Level >= cfg.MaxLevel)
        {
            return new ExperienceGainResult(0L, previousLevel, previousLevel, 0, 0, false);
        }

        state.CurrentXp = SafeAdd(state.CurrentXp, xpAmount);
        state.TotalXpEarned = SafeAdd(state.TotalXpEarned, xpAmount);

        int levelsGained = 0;
        int pointsGranted = 0;
        int perLevelPoints = Math.Max(0, cfg.PassivePointsPerLevel);

        while (state.Level < cfg.MaxLevel)
        {
            long req = GetXpRequiredForNextLevel(state.Level);
            if (req <= 0L || state.CurrentXp < req)
            {
                break;
            }

            state.CurrentXp -= req;
            state.Level++;
            levelsGained++;

            if (perLevelPoints > 0)
            {
                profile.PassiveTree.AvailablePoints += perLevelPoints;
                pointsGranted += perLevelPoints;
            }
        }

        if (state.Level >= cfg.MaxLevel)
        {
            state.CurrentXp = 0L;
        }

        bool unlockedTree = false;
        if (!profile.PassiveTree.IsUnlocked && state.Level >= cfg.PassiveTreeUnlockLevel)
        {
            profile.PassiveTree.IsUnlocked = true;
            unlockedTree = true;
        }

        return new ExperienceGainResult(
            xpAmount,
            previousLevel,
            state.Level,
            levelsGained,
            pointsGranted,
            unlockedTree);
    }

    public static void CollectLevelStatModifiers(PlayerProfile profile, List<StatModifier> output)
    {
        profile.EnsureInitialized();
        int bonusLevels = Math.Max(0, profile.Progression.Level - 1);
        if (bonusLevels <= 0)
        {
            return;
        }

        ProgressionConfig cfg = ProgressionDataLoader.Get();
        if (cfg.StatBonusesPerLevel == null)
        {
            return;
        }

        for (int i = 0; i < cfg.StatBonusesPerLevel.Count; i++)
        {
            LevelStatBonusDefinition def = cfg.StatBonusesPerLevel[i];
            if (Math.Abs(def.ValuePerLevel) < 0.0001f)
            {
                continue;
            }

            output.Add(new StatModifier(def.Stat, def.Op, def.ValuePerLevel * bonusLevels, "CharacterLevel"));
        }
    }

    public static string FormatXp(long value)
    {
        if (value < 0L) value = 0L;
        if (value < 1_000L) return value.ToString(CultureInfo.InvariantCulture);
        if (value < 1_000_000L) return FormatScaled(value, 1_000.0, "K");
        if (value < 1_000_000_000L) return FormatScaled(value, 1_000_000.0, "M");
        if (value < 1_000_000_000_000L) return FormatScaled(value, 1_000_000_000.0, "B");
        if (value < 1_000_000_000_000_000L) return FormatScaled(value, 1_000_000_000_000.0, "T");
        return FormatScaled(value, 1_000_000_000_000_000.0, "Q");
    }

    public static string FormatLevelBonusesSummary(PlayerProfile profile)
    {
        profile.EnsureInitialized();
        int bonusLevels = Math.Max(0, profile.Progression.Level - 1);
        if (bonusLevels <= 0)
        {
            return string.Empty;
        }

        ProgressionConfig cfg = ProgressionDataLoader.Get();
        if (cfg.StatBonusesPerLevel == null || cfg.StatBonusesPerLevel.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        for (int i = 0; i < cfg.StatBonusesPerLevel.Count; i++)
        {
            LevelStatBonusDefinition def = cfg.StatBonusesPerLevel[i];
            float total = def.ValuePerLevel * bonusLevels;
            if (Math.Abs(total) < 0.001f) continue;

            if (sb.Length > 0) sb.Append(" | ");
            string label = def.Stat switch
            {
                StatType.MoveSpeedPercent => "MS",
                StatType.AttackSpeedPercent => "AS",
                StatType.CooldownRecoveryPercent => "CDR",
                StatType.AreaOfEffectPercent => "AoE",
                _ => def.Stat.ToString()
            };
            string suffix = def.Op == ModifierOp.Flat ? string.Empty : "%";
            sb.Append($"+{total.ToString("0.##", CultureInfo.InvariantCulture)}{suffix} {label}");
        }

        return sb.ToString();
    }

    private static string FormatScaled(long value, double divisor, string suffix)
    {
        double scaled = value / divisor;
        return scaled >= 100.0
            ? $"{scaled.ToString("0", CultureInfo.InvariantCulture)}{suffix}"
            : $"{scaled.ToString("0.#", CultureInfo.InvariantCulture)}{suffix}";
    }

    private static long SafeAdd(long a, long b)
    {
        if (b > 0L && a > long.MaxValue - b)
        {
            return long.MaxValue;
        }
        return a + b;
    }
}
