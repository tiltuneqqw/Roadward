using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public readonly record struct HexTileContent(
    Color TopColor,
    PackedScene? PropScene,
    float PropScale,
    float PropYawDeg,
    bool HasRiver,
    float RiverAngleDeg,
    PackedScene? WaterPropScene,
    float WaterPropScale
);

public sealed class ExpeditionBoardBiomeDatabase
{
    [JsonPropertyName("biomes")]
    public List<ExpeditionBoardBiomeConfig> Biomes { get; set; } = new();

    public ExpeditionBoardBiomeConfig? FindById(string id)
    {
        return Biomes.Find(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class ExpeditionBoardBiomeConfig
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "forest";

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Whispering Forest";

    [JsonPropertyName("minLevel")]
    public int MinLevel { get; set; } = 1;

    [JsonPropertyName("maxLevel")]
    public int MaxLevel { get; set; } = 5;

    [JsonPropertyName("topColorHex")]
    public string TopColorHex { get; set; } = "#47852A";

    [JsonPropertyName("secondaryColorHex")]
    public string? SecondaryColorHex { get; set; }

    [JsonPropertyName("seed")]
    public ulong Seed { get; set; } = 1001UL;

    [JsonPropertyName("emptyChance")]
    public float EmptyChance { get; set; } = 0.08f;

    [JsonPropertyName("riverChance")]
    public float RiverChance { get; set; } = 0.25f;

    [JsonPropertyName("props")]
    public List<BoardPropEntry> Props { get; set; } = new();

    [JsonPropertyName("waterProps")]
    public List<BoardPropEntry> WaterProps { get; set; } = new();

    [JsonPropertyName("overrides")]
    public List<BoardTileOverride> Overrides { get; set; } = new();
}

public sealed class BoardPropEntry
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("scale")]
    public float Scale { get; set; } = 0.18f;

    [JsonPropertyName("weight")]
    public float Weight { get; set; } = 1.0f;
}

public sealed class BoardTileOverride
{
    [JsonPropertyName("q")]
    public int Q { get; set; }

    [JsonPropertyName("r")]
    public int R { get; set; }

    // Set to "" to force an empty tile; omit (null) to keep the generated prop.
    [JsonPropertyName("prop")]
    public string? Prop { get; set; }

    [JsonPropertyName("scale")]
    public float? Scale { get; set; }

    [JsonPropertyName("yawDeg")]
    public float? YawDeg { get; set; }

    [JsonPropertyName("river")]
    public bool? River { get; set; }

    [JsonPropertyName("riverAngleDeg")]
    public float? RiverAngleDeg { get; set; }

    [JsonPropertyName("colorHex")]
    public string? ColorHex { get; set; }
}

public static class ExpeditionBoardBiomeLoader
{
    private const string DataPath = "res://data/expedition_board_biomes.json";
    private static ExpeditionBoardBiomeDatabase? _cached;

    public static ExpeditionBoardBiomeDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(DataPath))
        {
            GD.PushError($"ExpeditionBoardBiomeLoader: missing {DataPath}");
            _cached = new ExpeditionBoardBiomeDatabase();
            return _cached;
        }

        using FileAccess file = FileAccess.Open(DataPath, FileAccess.ModeFlags.Read);
        string json = file.GetAsText();
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        _cached = JsonSerializer.Deserialize<ExpeditionBoardBiomeDatabase>(json, options)
            ?? new ExpeditionBoardBiomeDatabase();
        return _cached;
    }
}
