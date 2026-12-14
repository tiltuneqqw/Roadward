using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BiomeType
{
    Forest,
    Meadow,
    Mountain,
    Desert
}

public sealed class BiomeDatabase
{
    [JsonPropertyName("biomes")]
    public List<BiomeDefinition> Biomes { get; set; } = new();

    public BiomeDefinition? FindById(string id)
    {
        return Biomes.Find(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public List<BiomeDefinition> GetEnabledBiomes()
    {
        return Biomes.FindAll(b => b.Enabled);
    }
}

public sealed class BiomeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "forest";

    [JsonPropertyName("type")]
    public BiomeType Type { get; set; } = BiomeType.Forest;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Whispering Forest";

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("supportsRiver")]
    public bool SupportsRiver { get; set; } = true;

    [JsonPropertyName("alwaysHasSideRiver")]
    public bool AlwaysHasSideRiver { get; set; }

    [JsonPropertyName("riverChance")]
    public float RiverChance { get; set; } = 0.5f;

    [JsonPropertyName("corridorWidthMultiplier")]
    public float CorridorWidthMultiplier { get; set; } = 1.0f;

    [JsonPropertyName("ground")]
    public BiomeGroundConfig Ground { get; set; } = new();

    [JsonPropertyName("border")]
    public BiomeBorderConfig Border { get; set; } = new();

    [JsonPropertyName("foliage")]
    public BiomeFoliageConfig Foliage { get; set; } = new();

    [JsonPropertyName("river")]
    public BiomeRiverConfig River { get; set; } = new();
}

public sealed class BiomeGroundConfig
{
    [JsonPropertyName("grassColorA")]
    public string GrassColorA { get; set; } = "#478529";

    [JsonPropertyName("grassColorB")]
    public string GrassColorB { get; set; } = "#69A133";

    [JsonPropertyName("rimGrassColor")]
    public string RimGrassColor { get; set; } = "#85B03D";

    [JsonPropertyName("pathColorA")]
    public string PathColorA { get; set; } = "#C9A666";

    [JsonPropertyName("pathColorB")]
    public string PathColorB { get; set; } = "#B38C54";

    [JsonPropertyName("bossClearingColor")]
    public string BossClearingColor { get; set; } = "#AD8F5E";

    [JsonPropertyName("bankSandColor")]
    public string BankSandColor { get; set; } = "#B8A06C";

    [JsonPropertyName("riverbedColor")]
    public string RiverbedColor { get; set; } = "#334D52";

    [JsonPropertyName("pathHalfWidthFactor")]
    public float PathHalfWidthFactor { get; set; } = 0.30f;
}

public sealed class BiomePropPool
{
    [JsonPropertyName("paths")]
    public List<string> Paths { get; set; } = new();

    [JsonPropertyName("minScale")]
    public float MinScale { get; set; } = 1.0f;

    [JsonPropertyName("maxScale")]
    public float MaxScale { get; set; } = 1.4f;

    [JsonPropertyName("colliderRadius")]
    public float ColliderRadius { get; set; } = 0.68f;

    [JsonPropertyName("applyCutout")]
    public bool ApplyCutout { get; set; }
}

public sealed class BiomeBorderConfig
{
    [JsonPropertyName("stepSpacing")]
    public float StepSpacing { get; set; } = 2.8f;

    [JsonPropertyName("borderSkipChance")]
    public float BorderSkipChance { get; set; }

    [JsonPropertyName("primaryChance")]
    public float PrimaryChance { get; set; } = 0.58f;

    [JsonPropertyName("primaryClusterMin")]
    public int PrimaryClusterMin { get; set; } = 1;

    [JsonPropertyName("primaryClusterMax")]
    public int PrimaryClusterMax { get; set; } = 1;

    [JsonPropertyName("primaryClusterRadius")]
    public float PrimaryClusterRadius { get; set; } = 2.0f;

    [JsonPropertyName("secondaryTreeChance")]
    public float SecondaryTreeChance { get; set; }

    [JsonPropertyName("rockChance")]
    public float RockChance { get; set; } = 0.22f;

    [JsonPropertyName("bushUnderPrimaryChance")]
    public float BushUnderPrimaryChance { get; set; } = 0.60f;

    [JsonPropertyName("backdropLayers")]
    public int BackdropLayers { get; set; } = 3;

    [JsonPropertyName("backdropSpawnChance")]
    public float BackdropSpawnChance { get; set; } = 1.0f;

    [JsonPropertyName("backdropLargeChance")]
    public float BackdropLargeChance { get; set; } = 0.14f;

    [JsonPropertyName("clearingRingCountStart")]
    public int ClearingRingCountStart { get; set; } = 20;

    [JsonPropertyName("clearingRingCountBoss")]
    public int ClearingRingCountBoss { get; set; } = 24;

    [JsonPropertyName("primaryProps")]
    public BiomePropPool PrimaryProps { get; set; } = new();

    [JsonPropertyName("compactPrimaryProps")]
    public BiomePropPool CompactPrimaryProps { get; set; } = new();

    [JsonPropertyName("secondaryTreeProps")]
    public BiomePropPool SecondaryTreeProps { get; set; } = new();

    [JsonPropertyName("rockProps")]
    public BiomePropPool RockProps { get; set; } = new();

    [JsonPropertyName("bushProps")]
    public BiomePropPool BushProps { get; set; } = new();

    [JsonPropertyName("backdropAccentProps")]
    public BiomePropPool BackdropAccentProps { get; set; } = new();

    [JsonPropertyName("backdropLargeProps")]
    public BiomePropPool BackdropLargeProps { get; set; } = new();
}

public sealed class BiomeFoliageConfig
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("gridCellSize")]
    public float GridCellSize { get; set; } = 1.45f;

    [JsonPropertyName("maxInstances")]
    public int MaxInstances { get; set; } = 5200;

    [JsonPropertyName("densityKeepChance")]
    public float DensityKeepChance { get; set; } = 0.90f;

    [JsonPropertyName("grassTintHex")]
    public string GrassTintHex { get; set; } = "#FFFFFF";

    [JsonPropertyName("trailClearFactor")]
    public float TrailClearFactor { get; set; } = 0.35f;

    [JsonPropertyName("assetPaths")]
    public List<string> AssetPaths { get; set; } = new();
}

public sealed class BiomeRiverConfig
{
    [JsonPropertyName("shallowColor")]
    public string ShallowColor { get; set; } = "#4BA8B8";

    [JsonPropertyName("deepColor")]
    public string DeepColor { get; set; } = "#1E6278";

    [JsonPropertyName("foamColor")]
    public string FoamColor { get; set; } = "#D8F2F5";

    [JsonPropertyName("halfWidth")]
    public float HalfWidth { get; set; } = 2.4f;

    [JsonPropertyName("bankWidth")]
    public float BankWidth { get; set; } = 1.6f;

    [JsonPropertyName("flowSpeed")]
    public float FlowSpeed { get; set; } = 0.48f;
}

public static class BiomeDataLoader
{
    private const string ConfigPath = "res://data/biomes.json";
    private static BiomeDatabase? _cached;

    public static BiomeDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushError($"Biomes config not found at '{ConfigPath}'.");
            _cached = new BiomeDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushError($"Failed to open '{ConfigPath}'.");
            _cached = new BiomeDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<BiomeDatabase>(file.GetAsText()) ?? new BiomeDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new BiomeDatabase();
        }

        return _cached;
    }
}
