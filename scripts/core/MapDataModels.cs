using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MobRarity
{
    Normal = 0,
    Magic = 1,
    Rare = 2,
    Boss = 3
}

public sealed class MapDatabase
{
    [JsonPropertyName("mobTemplates")]
    public List<MobTemplate> MobTemplates { get; set; } = new();

    [JsonPropertyName("packTemplates")]
    public List<PackTemplate> PackTemplates { get; set; } = new();

    [JsonPropertyName("bossPackTemplate")]
    public PackTemplate BossPackTemplate { get; set; } = new();

    [JsonPropertyName("defaultMap")]
    public MapDefinition DefaultMap { get; set; } = new();

    public MobTemplate? FindMobTemplate(string id)
    {
        return MobTemplates.Find(t => string.Equals(t.Id, id, StringComparison.Ordinal));
    }
}

public sealed class MobTemplate
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Mob";

    [JsonPropertyName("rarity")]
    public MobRarity Rarity { get; set; } = MobRarity.Normal;

    [JsonPropertyName("baseHp")]
    public int BaseHp { get; set; } = 100;

    [JsonPropertyName("scale")]
    public float Scale { get; set; } = 1.0f;

    [JsonPropertyName("colorHex")]
    public string ColorHex { get; set; } = "#E8ECEF";
}

public sealed class PackTemplate
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Pack";

    [JsonPropertyName("entries")]
    public List<PackEntry> Entries { get; set; } = new();
}

public sealed class PackEntry
{
    [JsonPropertyName("mobTemplateId")]
    public string MobTemplateId { get; set; } = string.Empty;

    [JsonPropertyName("count")]
    public int Count { get; set; } = 1;
}

public sealed class MapDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "whispering_ridge";

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Whispering Ridge";

    [JsonPropertyName("mapLevel")]
    public int MapLevel { get; set; } = 1;

    [JsonPropertyName("difficulty")]
    public float Difficulty { get; set; } = 1.0f;

    [JsonPropertyName("packCount")]
    public int PackCount { get; set; } = 10;

    [JsonPropertyName("minPackSpacing")]
    public float MinPackSpacing { get; set; } = 10.5f;

    [JsonPropertyName("maxPackSpacing")]
    public float MaxPackSpacing { get; set; } = 15.0f;

    [JsonPropertyName("corridorWidth")]
    public float CorridorWidth { get; set; } = 11.0f;

    [JsonPropertyName("bossArenaRadius")]
    public float BossArenaRadius { get; set; } = 9.5f;
}

public sealed class MapRunContext
{
    public string MapId { get; init; } = string.Empty;
    public string MapName { get; init; } = string.Empty;
    public int MapLevel { get; init; }
    public float Difficulty { get; init; }
    public int TotalNormalPacks { get; init; }
    public Node3D? PlayerNode { get; set; }
    public Action<LootDropResult>? OnLootPickedUp { get; set; }
}

public static class MapDataLoader
{
    private const string ConfigPath = "res://data/map_definitions.json";
    private static MapDatabase? _cached;

    public static MapDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushError($"Map definitions file not found at '{ConfigPath}'.");
            _cached = new MapDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushError($"Failed to open '{ConfigPath}'.");
            _cached = new MapDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<MapDatabase>(file.GetAsText()) ?? new MapDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new MapDatabase();
        }

        return _cached;
    }
}
