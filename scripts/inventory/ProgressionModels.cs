using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Inventory;

public sealed class LevelStatBonusDefinition
{
    [JsonPropertyName("stat")]
    public StatType Stat { get; set; } = StatType.MoveSpeedPercent;

    [JsonPropertyName("op")]
    public ModifierOp Op { get; set; } = ModifierOp.PercentAdd;

    [JsonPropertyName("valuePerLevel")]
    public float ValuePerLevel { get; set; }
}

public sealed class ProgressionConfig
{
    [JsonPropertyName("maxLevel")]
    public int MaxLevel { get; set; } = 100;

    [JsonPropertyName("baseXpToNext")]
    public long BaseXpToNext { get; set; } = 120;

    [JsonPropertyName("xpRequiredGrowthFactor")]
    public double XpRequiredGrowthFactor { get; set; } = 1.35;

    [JsonPropertyName("mobXpGrowthFactor")]
    public double MobXpGrowthFactor { get; set; } = 1.35;

    [JsonPropertyName("runsPerLevelScale")]
    public double RunsPerLevelScale { get; set; } = 0.45;

    [JsonPropertyName("runsPerLevelExponent")]
    public double RunsPerLevelExponent { get; set; } = 1.65;

    [JsonPropertyName("passivePointsPerLevel")]
    public int PassivePointsPerLevel { get; set; } = 1;

    [JsonPropertyName("passiveTreeUnlockLevel")]
    public int PassiveTreeUnlockLevel { get; set; } = 2;

    [JsonPropertyName("xpByRarity")]
    public Dictionary<string, int> XpByRarity { get; set; } = new()
    {
        ["Normal"] = 2,
        ["Magic"] = 3,
        ["Rare"] = 7,
        ["Boss"] = 35
    };

    [JsonPropertyName("statBonusesPerLevel")]
    public List<LevelStatBonusDefinition> StatBonusesPerLevel { get; set; } = new();
}

public sealed class PlayerProgressionState
{
    [JsonPropertyName("level")]
    public int Level { get; set; } = 1;

    [JsonPropertyName("currentXp")]
    public long CurrentXp { get; set; }

    [JsonPropertyName("totalXpEarned")]
    public long TotalXpEarned { get; set; }

    public void EnsureInitialized(int maxLevel)
    {
        int clampedMax = Math.Max(1, maxLevel);
        Level = Math.Clamp(Level, 1, clampedMax);
        CurrentXp = Math.Max(0L, CurrentXp);
        TotalXpEarned = Math.Max(0L, TotalXpEarned);
        if (Level >= clampedMax)
        {
            CurrentXp = 0L;
        }
    }
}

public readonly record struct ExperienceGainResult(
    long XpAdded,
    int PreviousLevel,
    int NewLevel,
    int LevelsGained,
    int PassivePointsGranted,
    bool UnlockedPassiveTree
);

public static class ProgressionDataLoader
{
    private const string ConfigPath = "res://data/progression.json";
    private static ProgressionConfig? _cached;

    public static ProgressionConfig Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"ProgressionDataLoader: config not found at '{ConfigPath}'. Using defaults.");
            _cached = new ProgressionConfig();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"ProgressionDataLoader: failed to open '{ConfigPath}'. Using defaults.");
            _cached = new ProgressionConfig();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<ProgressionConfig>(file.GetAsText()) ?? new ProgressionConfig();
        }
        catch (JsonException ex)
        {
            GD.PushError($"ProgressionDataLoader: failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new ProgressionConfig();
        }

        return _cached;
    }

    public static ProgressionConfig Reload()
    {
        _cached = null;
        return Get();
    }
}
