using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Hideout;

public sealed class ExpeditionBoardContentGenerator
{
    private readonly List<ExpeditionBoardBiomeConfig> _enabledBiomes = new();
    private readonly Dictionary<string, PackedScene?> _sceneCache = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ExpeditionBoardBiomeConfig> EnabledBiomes => _enabledBiomes;

    public ExpeditionBoardContentGenerator()
    {
        ExpeditionBoardBiomeDatabase boardDb = ExpeditionBoardBiomeLoader.Get();
        List<BiomeDefinition> enabledDefs = BiomeDataLoader.Get().GetEnabledBiomes();

        for (int i = 0; i < enabledDefs.Count; i++)
        {
            BiomeDefinition def = enabledDefs[i];
            ExpeditionBoardBiomeConfig? cfg = boardDb.FindById(def.Id);
            if (cfg != null)
            {
                _enabledBiomes.Add(cfg);
                PreloadBiomeScenes(cfg);
            }
        }

        // Order regions by progression level range (Meadow 1-5 -> Forest 6-10 -> Highlands 11-15).
        _enabledBiomes.Sort((a, b) => a.MinLevel.CompareTo(b.MinLevel));

        if (_enabledBiomes.Count == 0 && boardDb.Biomes.Count > 0)
        {
            _enabledBiomes.Add(boardDb.Biomes[0]);
            PreloadBiomeScenes(boardDb.Biomes[0]);
        }
    }

    public HexTileContent GenerateTileContent(ExpeditionBoardBiomeConfig biome, int q, int r)
    {
        var rng = new RandomNumberGenerator { Seed = ComputeTileSeed(biome.Seed, q, r) };

        Color primary = Color.FromHtml(biome.TopColorHex);
        Color topColor = string.IsNullOrWhiteSpace(biome.SecondaryColorHex)
            ? primary
            : primary.Lerp(Color.FromHtml(biome.SecondaryColorHex), rng.RandfRange(0.0f, 0.75f));

        bool hasRiver = rng.Randf() < biome.RiverChance;
        float riverAngleDeg = rng.RandiRange(0, 2) * 60.0f + 30.0f;

        PackedScene? propScene = null;
        float propScale = 0.18f;
        float propYawDeg = rng.RandiRange(0, 5) * 60.0f;

        if (biome.Props.Count > 0 && rng.Randf() >= biome.EmptyChance)
        {
            BoardPropEntry picked = PickWeighted(biome.Props, rng);
            propScene = GetCachedScene(picked.Path);
            propScale = picked.Scale;
        }

        PackedScene? waterPropScene = null;
        float waterPropScale = 0.12f;
        if (hasRiver && biome.WaterProps.Count > 0 && rng.Randf() < 0.55f)
        {
            BoardPropEntry pickedWater = PickWeighted(biome.WaterProps, rng);
            waterPropScene = GetCachedScene(pickedWater.Path);
            waterPropScale = pickedWater.Scale;
        }

        BoardTileOverride? tileOverride = FindOverride(biome, q, r);
        if (tileOverride != null)
        {
            if (!string.IsNullOrWhiteSpace(tileOverride.ColorHex))
            {
                topColor = Color.FromHtml(tileOverride.ColorHex);
            }

            if (tileOverride.Prop != null)
            {
                propScene = tileOverride.Prop.Length == 0 ? null : GetCachedScene(tileOverride.Prop);
            }

            if (tileOverride.Scale.HasValue)
            {
                propScale = tileOverride.Scale.Value;
            }

            if (tileOverride.YawDeg.HasValue)
            {
                propYawDeg = tileOverride.YawDeg.Value;
            }

            if (tileOverride.River.HasValue)
            {
                hasRiver = tileOverride.River.Value;
                if (!hasRiver)
                {
                    waterPropScene = null;
                }
            }

            if (tileOverride.RiverAngleDeg.HasValue)
            {
                riverAngleDeg = tileOverride.RiverAngleDeg.Value;
            }
        }

        return new HexTileContent(
            topColor,
            propScene,
            propScale,
            propYawDeg,
            hasRiver,
            riverAngleDeg,
            waterPropScene,
            waterPropScale);
    }

    private void PreloadBiomeScenes(ExpeditionBoardBiomeConfig biome)
    {
        for (int i = 0; i < biome.Props.Count; i++)
        {
            CacheScene(biome.Props[i].Path);
        }

        for (int i = 0; i < biome.WaterProps.Count; i++)
        {
            CacheScene(biome.WaterProps[i].Path);
        }

        for (int i = 0; i < biome.Overrides.Count; i++)
        {
            string? path = biome.Overrides[i].Prop;
            if (!string.IsNullOrWhiteSpace(path))
            {
                CacheScene(path);
            }
        }
    }

    private void CacheScene(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || _sceneCache.ContainsKey(path))
        {
            return;
        }

        _sceneCache[path] = ResourceLoader.Load<PackedScene>(path);
    }

    private PackedScene? GetCachedScene(string path)
    {
        if (_sceneCache.TryGetValue(path, out PackedScene? scene))
        {
            return scene;
        }

        scene = ResourceLoader.Load<PackedScene>(path);
        _sceneCache[path] = scene;
        return scene;
    }

    private static BoardPropEntry PickWeighted(List<BoardPropEntry> entries, RandomNumberGenerator rng)
    {
        float totalWeight = 0.0f;
        for (int i = 0; i < entries.Count; i++)
        {
            totalWeight += MathF.Max(0.01f, entries[i].Weight);
        }

        float roll = rng.RandfRange(0.0f, totalWeight);
        float acc = 0.0f;
        for (int i = 0; i < entries.Count; i++)
        {
            acc += MathF.Max(0.01f, entries[i].Weight);
            if (roll <= acc)
            {
                return entries[i];
            }
        }

        return entries[entries.Count - 1];
    }

    private static BoardTileOverride? FindOverride(ExpeditionBoardBiomeConfig biome, int q, int r)
    {
        for (int i = 0; i < biome.Overrides.Count; i++)
        {
            BoardTileOverride entry = biome.Overrides[i];
            if (entry.Q == q && entry.R == r)
            {
                return entry;
            }
        }
        return null;
    }

    private static ulong ComputeTileSeed(ulong biomeSeed, int q, int r)
    {
        unchecked
        {
            ulong h = biomeSeed ^ 0x9E3779B97F4A7C15UL;
            h ^= (ulong)(long)(q + 1024) * 0xBF58476D1CE4E5B9UL;
            h = (h ^ (h >> 30)) * 0x94D049BB133111EBUL;
            h ^= (ulong)(long)(r + 2048) * 0xD6E8FEB86659FD93UL;
            h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
            return h ^ (h >> 31);
        }
    }
}
