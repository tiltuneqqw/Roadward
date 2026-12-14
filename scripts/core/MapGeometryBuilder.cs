using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Core;

public sealed class MapGeometryBuilder
{
    private const string ForestTexturePath = "res://assets/nature/forest_texture.png";
    private const string GroundShaderPath = "res://assets/shaders/forest_ground.gdshader";
    private const string OccluderShaderPath = "res://assets/shaders/forest_occluder_cutout.gdshader";

    private static readonly Vector3 CameraSideDir = new Vector3(1.0f, 0.0f, 1.0f).Normalized();

    private readonly BiomeDefinition _biome;
    private readonly LoadedPropPool _primaryProps;
    private readonly LoadedPropPool _compactPrimaryProps;
    private readonly LoadedPropPool _secondaryTreeProps;
    private readonly LoadedPropPool _rockProps;
    private readonly LoadedPropPool _bushProps;
    private readonly LoadedPropPool _backdropAccentProps;
    private readonly LoadedPropPool _backdropLargeProps;

    private readonly Shader? _occluderShader;
    private readonly Texture2D? _fallbackNatureTexture;
    private readonly Dictionary<Texture2D, ShaderMaterial> _occluderMaterialsByTexture = new();
    private readonly List<ShaderMaterial> _occluderMaterials = new();
    private Vector3 _bossCenter;

    public IReadOnlyList<ShaderMaterial> OccluderMaterials => _occluderMaterials;
    public List<(Vector3 Position, float Radius)> ObstacleZones { get; } = new();

    public MapGeometryBuilder(BiomeDefinition biome)
    {
        _biome = biome;
        BiomeBorderConfig b = biome.Border;
        _primaryProps = LoadedPropPool.Load(b.PrimaryProps);
        _compactPrimaryProps = LoadedPropPool.Load(b.CompactPrimaryProps);
        _secondaryTreeProps = LoadedPropPool.Load(b.SecondaryTreeProps);
        _rockProps = LoadedPropPool.Load(b.RockProps);
        _bushProps = LoadedPropPool.Load(b.BushProps);
        _backdropAccentProps = LoadedPropPool.Load(b.BackdropAccentProps);
        _backdropLargeProps = LoadedPropPool.Load(b.BackdropLargeProps);
        _occluderShader = ResourceLoader.Load<Shader>(OccluderShaderPath);
        _fallbackNatureTexture = ResourceLoader.Load<Texture2D>(ForestTexturePath);
    }

    public void BuildMapGeometry(
        Node3D navParent,
        Node3D visualParent,
        IReadOnlyList<Vector3> waypoints,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<RiverCrossing> rivers,
        Vector3? bossCenterOverride = null)
    {
        ObstacleZones.Clear();
        _bossCenter = bossCenterOverride ?? waypoints[waypoints.Count - 1];
        BuildContinuousShaderGround(visualParent, waypoints, corridorWidth, bossArenaRadius, rivers);

        SpawnFloorCollider(navParent, "StartPad", waypoints[0] + new Vector3(0, -0.2f, 0),
            new Vector3(13.0f, 0.4f, 13.0f), 0.0f);

        for (int i = 0; i < waypoints.Count - 1; i++)
        {
            BuildSegment(navParent, visualParent, i, waypoints, corridorWidth, bossArenaRadius, rivers);
        }

        float bossDiameter = bossArenaRadius * 2.0f;
        SpawnFloorCollider(navParent, "BossPad", _bossCenter + new Vector3(0, -0.2f, 0),
            new Vector3(bossDiameter, 0.4f, bossDiameter), 0.0f);

        Vector3 bossApproachTarget = waypoints.Count >= 3 && bossCenterOverride.HasValue
            ? waypoints[waypoints.Count - 3]
            : waypoints[waypoints.Count - 2];

        BuildClearingRing(navParent, visualParent, waypoints, waypoints[0], 7.5f, waypoints[1], corridorWidth, bossArenaRadius, rivers, isStart: true);
        BuildClearingRing(navParent, visualParent, waypoints, _bossCenter, bossArenaRadius + 1.0f, bossApproachTarget, corridorWidth, bossArenaRadius, rivers, isStart: false);

        RiverBuilder.BuildRivers(navParent, visualParent, rivers, _biome);
    }

    private void BuildContinuousShaderGround(
        Node3D parent,
        IReadOnlyList<Vector3> waypoints,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<RiverCrossing> rivers)
    {
        Vector3 min = waypoints[0];
        Vector3 max = waypoints[0];
        for (int i = 1; i < waypoints.Count; i++)
        {
            min = min.Min(waypoints[i]);
            max = max.Max(waypoints[i]);
        }

        Vector3 center = (min + max) * 0.5f;
        float span = MathF.Max(max.X - min.X, max.Z - min.Z) + 260.0f;

        Shader? shader = ResourceLoader.Load<Shader>(GroundShaderPath);
        Material groundMat;
        if (shader != null)
        {
            BiomeGroundConfig g = _biome.Ground;
            var shaderMat = new ShaderMaterial { Shader = shader };
            int count = Math.Min(16, waypoints.Count);
            var packedPoints = new Vector2[16];
            for (int i = 0; i < count; i++)
            {
                packedPoints[i] = new Vector2(waypoints[i].X, waypoints[i].Z);
            }

            shaderMat.SetShaderParameter("grass_color_a", Color.FromHtml(g.GrassColorA));
            shaderMat.SetShaderParameter("grass_color_b", Color.FromHtml(g.GrassColorB));
            shaderMat.SetShaderParameter("rim_grass_color", Color.FromHtml(g.RimGrassColor));
            shaderMat.SetShaderParameter("path_color_a", Color.FromHtml(g.PathColorA));
            shaderMat.SetShaderParameter("path_color_b", Color.FromHtml(g.PathColorB));
            shaderMat.SetShaderParameter("boss_clearing_color", Color.FromHtml(g.BossClearingColor));
            shaderMat.SetShaderParameter("bank_sand_color", Color.FromHtml(g.BankSandColor));
            shaderMat.SetShaderParameter("riverbed_color", Color.FromHtml(g.RiverbedColor));

            shaderMat.SetShaderParameter("path_point_count", count);
            shaderMat.SetShaderParameter("path_points", packedPoints);
            shaderMat.SetShaderParameter("path_half_width", corridorWidth * g.PathHalfWidthFactor);
            shaderMat.SetShaderParameter("boss_clearing_radius", bossArenaRadius * 0.92f);
            shaderMat.SetShaderParameter("boss_clearing_center", new Vector2(_bossCenter.X, _bossCenter.Z));
            shaderMat.SetShaderParameter("has_boss_clearing_center", true);

            int riverCount = Math.Min(6, rivers.Count);
            var riverCenters = new Vector2[6];
            var riverFlows = new Vector2[6];
            var riverRoads = new Vector2[6];
            var riverParams = new Vector4[6];
            var riverArcAway = new float[6];
            for (int r = 0; r < riverCount; r++)
            {
                RiverCrossing rv = rivers[r];
                riverCenters[r] = new Vector2(rv.Center.X, rv.Center.Z);
                riverFlows[r] = new Vector2(rv.FlowDir.X, rv.FlowDir.Z);
                riverRoads[r] = new Vector2(rv.RoadDir.X, rv.RoadDir.Z);
                riverParams[r] = new Vector4(rv.HalfWidth, rv.BankWidth, rv.MeanderPhase, rv.MeanderAmp);
                riverArcAway[r] = rv.ArcAway;
            }

            shaderMat.SetShaderParameter("river_count", riverCount);
            shaderMat.SetShaderParameter("river_centers", riverCenters);
            shaderMat.SetShaderParameter("river_flow_dirs", riverFlows);
            shaderMat.SetShaderParameter("river_road_dirs", riverRoads);
            shaderMat.SetShaderParameter("river_params", riverParams);
            shaderMat.SetShaderParameter("river_arc_away", riverArcAway);

            groundMat = shaderMat;
        }
        else
        {
            groundMat = new StandardMaterial3D { AlbedoColor = Color.FromHtml(_biome.Ground.GrassColorA), Roughness = 0.92f };
        }

        parent.AddChild(new MeshInstance3D
        {
            Name = "BiomeGround",
            Position = new Vector3(center.X, 0.0f, center.Z),
            Mesh = new PlaneMesh { Size = new Vector2(span, span), Material = groundMat }
        });
    }

    private void BuildSegment(
        Node3D navParent,
        Node3D visualParent,
        int index,
        IReadOnlyList<Vector3> waypoints,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<RiverCrossing> rivers)
    {
        Vector3 a = waypoints[index];
        Vector3 b = waypoints[index + 1];
        Vector3 delta = b - a;
        float length = delta.Length();
        Vector3 mid = (a + b) * 0.5f;
        float yaw = MathF.Atan2(delta.X, delta.Z);

        Vector3 floorSize = new(corridorWidth, 0.4f, length + corridorWidth * 0.85f);
        SpawnFloorCollider(navParent, $"FloorSeg_{index}", mid + new Vector3(0, -0.2f, 0), floorSize, yaw);

        Vector3 forward = delta.Normalized();
        Vector3 right = new(-forward.Z, 0.0f, forward.X);

        float spacing = MathF.Max(1.8f, _biome.Border.StepSpacing);
        int steps = Math.Max(3, Mathf.RoundToInt(length / spacing));
        for (int s = 0; s < steps; s++)
        {
            float t = (s + 0.5f) / steps;
            Vector3 along = a.Lerp(b, t);

            SpawnBorderProp(navParent, visualParent, waypoints, along, -right, corridorWidth, bossArenaRadius, rivers);
            SpawnBorderProp(navParent, visualParent, waypoints, along, right, corridorWidth, bossArenaRadius, rivers);

            SpawnBackdropProps(visualParent, waypoints, along, -right, corridorWidth, bossArenaRadius, rivers);
            SpawnBackdropProps(visualParent, waypoints, along, right, corridorWidth, bossArenaRadius, rivers);
        }
    }

    private void SpawnBorderProp(
        Node3D navParent,
        Node3D visualParent,
        IReadOnlyList<Vector3> waypoints,
        Vector3 basePos,
        Vector3 sideDir,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<RiverCrossing> rivers)
    {
        BiomeBorderConfig cfg = _biome.Border;
        if (cfg.BorderSkipChance > 0.0f && GD.Randf() < cfg.BorderSkipChance)
        {
            return;
        }

        float lateral = corridorWidth * (float)GD.RandRange(0.56, 0.82);
        float jitter = (float)GD.RandRange(-1.2, 1.2);
        Vector3 pos = basePos + sideDir * lateral + new Vector3(-sideDir.Z * jitter, 0.0f, sideDir.X * jitter);

        if (IsInsideWalkableClearance(pos, waypoints, corridorWidth * 0.50f, bossArenaRadius + 0.5f)
            || RiverBuilder.IsInsideRiver(pos, rivers, extraMargin: 1.4f))
        {
            return;
        }

        bool isForeground = IsCameraForeground(sideDir);
        float roll = GD.Randf();

        if (roll < cfg.PrimaryChance)
        {
            bool useTall = !isForeground || GD.Randf() < 0.45f;
            LoadedPropPool pool = useTall || _compactPrimaryProps.IsEmpty ? _primaryProps : _compactPrimaryProps;
            SpawnPrimaryCluster(navParent, visualParent, pool, pos, waypoints, corridorWidth, bossArenaRadius, rivers, solidFirst: true);

            if (GD.Randf() < cfg.BushUnderPrimaryChance && !_bushProps.IsEmpty)
            {
                Vector3 bushPos = pos - sideDir * (float)GD.RandRange(0.8, 1.3);
                if (!IsInsideWalkableClearance(bushPos, waypoints, corridorWidth * 0.45f, bossArenaRadius)
                    && !RiverBuilder.IsInsideRiver(bushPos, rivers, extraMargin: 1.0f))
                {
                    SpawnVisualFromPool(visualParent, _bushProps, bushPos);
                }
            }
        }
        else if (roll < cfg.PrimaryChance + cfg.SecondaryTreeChance && !_secondaryTreeProps.IsEmpty)
        {
            SpawnSolidFromPool(navParent, _secondaryTreeProps, pos);
        }
        else if (roll < cfg.PrimaryChance + cfg.SecondaryTreeChance + cfg.RockChance)
        {
            SpawnSolidFromPool(navParent, _rockProps, pos);
        }
        else
        {
            SpawnVisualFromPool(visualParent, _bushProps, pos);
        }
    }

    private void SpawnBackdropProps(
        Node3D visualParent,
        IReadOnlyList<Vector3> waypoints,
        Vector3 basePos,
        Vector3 sideDir,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<RiverCrossing> rivers)
    {
        BiomeBorderConfig cfg = _biome.Border;
        bool isForeground = IsCameraForeground(sideDir);

        for (int layer = 0; layer < cfg.BackdropLayers; layer++)
        {
            float minLat = corridorWidth * (0.90f + layer * 0.62f);
            float maxLat = corridorWidth * (1.50f + layer * 0.68f);
            float lateral = (float)GD.RandRange(minLat, maxLat);
            float jitter = (float)GD.RandRange(-2.4, 2.4);
            Vector3 pos = basePos + sideDir * lateral + new Vector3(-sideDir.Z * jitter, 0.0f, sideDir.X * jitter);

            // Large backdrop features (hills in Meadow, mountains in Mountain, boulders in Forest) roll independently of tree sparsity.
            bool allowLargeOnLayer = layer >= 1 || cfg.BackdropLargeChance >= 1.0f;
            if (allowLargeOnLayer && !_backdropLargeProps.IsEmpty)
            {
                int guaranteed = (int)MathF.Floor(cfg.BackdropLargeChance);
                float remainder = cfg.BackdropLargeChance - guaranteed;
                int largeCount = guaranteed + (GD.Randf() < remainder ? 1 : 0);

                for (int l = 0; l < largeCount; l++)
                {
                    float extraSide = layer == 0 ? (float)GD.RandRange(0.8, 3.2) : (float)GD.RandRange(1.8, 6.2);
                    float extraAlong = (float)GD.RandRange(-3.2, 3.2);
                    Vector3 largePos = pos + sideDir * extraSide + new Vector3(-sideDir.Z * extraAlong, 0.0f, sideDir.X * extraAlong);
                    float roadClear = layer == 0 ? corridorWidth * 0.76f : corridorWidth * 0.88f;
                    if (!IsInsideWalkableClearance(largePos, waypoints, roadClear, bossArenaRadius + 4.0f)
                        && !RiverBuilder.IsInsideRiver(largePos, rivers, extraMargin: 3.0f))
                    {
                        SpawnVisualFromPool(visualParent, _backdropLargeProps, largePos);
                    }
                }
            }

            if (cfg.BackdropSpawnChance < 1.0f && GD.Randf() > cfg.BackdropSpawnChance)
            {
                continue;
            }

            if (IsInsideWalkableClearance(pos, waypoints, corridorWidth * 0.56f, bossArenaRadius + 1.0f)
                || RiverBuilder.IsInsideRiver(pos, rivers, extraMargin: 1.8f))
            {
                continue;
            }

            if (cfg.SecondaryTreeChance > 0.0f && !_secondaryTreeProps.IsEmpty && GD.Randf() < cfg.SecondaryTreeChance * 1.4f)
            {
                SpawnVisualFromPool(visualParent, _secondaryTreeProps, pos);
            }
            else
            {
                bool useTall = !isForeground || layer >= 1 || GD.Randf() < 0.55f;
                LoadedPropPool mainPool = useTall || _compactPrimaryProps.IsEmpty ? _primaryProps : _compactPrimaryProps;
                SpawnPrimaryCluster(visualParent, visualParent, mainPool, pos, waypoints, corridorWidth, bossArenaRadius, rivers, solidFirst: false);
            }

            if (GD.Randf() < 0.50f)
            {
                Vector3 extra = pos + new Vector3((float)GD.RandRange(-1.8, 1.8), 0.0f, (float)GD.RandRange(-1.8, 1.8));
                if (!RiverBuilder.IsInsideRiver(extra, rivers, extraMargin: 1.2f))
                {
                    LoadedPropPool extraPool = GD.Randf() < 0.50f ? _bushProps : _backdropAccentProps;
                    SpawnVisualFromPool(visualParent, extraPool, extra);
                }
            }
        }
    }

    private void BuildClearingRing(
        Node3D navParent,
        Node3D visualParent,
        IReadOnlyList<Vector3> waypoints,
        Vector3 center,
        float radius,
        Vector3 exitTarget,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<RiverCrossing> rivers,
        bool isStart)
    {
        BiomeBorderConfig cfg = _biome.Border;
        Vector3 openDir = (exitTarget - center).Normalized();
        int count = isStart ? cfg.ClearingRingCountStart : cfg.ClearingRingCountBoss;

        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)count) * MathF.Tau + (float)GD.RandRange(-0.09, 0.09);
            Vector3 dir = new(MathF.Cos(angle), 0.0f, MathF.Sin(angle));
            bool inOpening = isStart ? dir.Dot(openDir) > 0.62f : MathF.Abs(dir.Dot(openDir)) > 0.62f;
            if (inOpening)
            {
                continue;
            }

            bool isForeground = IsCameraForeground(dir);
            Vector3 innerPos = center + dir * (radius + (float)GD.RandRange(0.3, 1.8));

            if (!IsInsideWalkableClearance(innerPos, waypoints, corridorWidth * 0.48f, bossArenaRadius)
                && !RiverBuilder.IsInsideRiver(innerPos, rivers, extraMargin: 1.5f))
            {
                float ringPrimaryChance = Mathf.Clamp(cfg.PrimaryChance + 0.14f, 0.16f, 0.72f);
                if (GD.Randf() < ringPrimaryChance)
                {
                    LoadedPropPool pool = isForeground && !_compactPrimaryProps.IsEmpty ? _compactPrimaryProps : _primaryProps;
                    SpawnSolidFromPool(navParent, pool, innerPos);
                }
                else
                {
                    SpawnSolidFromPool(navParent, _rockProps, innerPos);
                }
            }

            for (int ring = 0; ring < 2; ring++)
            {
                float dist = radius + (ring == 0 ? (float)GD.RandRange(4.5, 9.5) : (float)GD.RandRange(10.0, 17.5));
                Vector3 outerPos = center + dir * dist;

                if (!_backdropLargeProps.IsEmpty && (ring == 1 || cfg.BackdropLargeChance >= 1.0f))
                {
                    float ringChance = ring == 1 ? cfg.BackdropLargeChance : cfg.BackdropLargeChance * 0.55f;
                    if (GD.Randf() < ringChance)
                    {
                        Vector3 farPos = center + dir * (dist + (float)GD.RandRange(2.2, 6.5));
                        if (!IsInsideWalkableClearance(farPos, waypoints, corridorWidth * 0.78f, bossArenaRadius + 3.5f)
                            && !RiverBuilder.IsInsideRiver(farPos, rivers, extraMargin: 3.0f))
                        {
                            SpawnVisualFromPool(visualParent, _backdropLargeProps, farPos);
                        }
                    }
                }

                if (cfg.BackdropSpawnChance < 1.0f && GD.Randf() > cfg.BackdropSpawnChance)
                {
                    continue;
                }

                if (IsInsideWalkableClearance(outerPos, waypoints, corridorWidth * 0.56f, bossArenaRadius + 1.0f)
                    || RiverBuilder.IsInsideRiver(outerPos, rivers, extraMargin: 2.0f))
                {
                    continue;
                }

                SpawnVisualFromPool(visualParent, _primaryProps, outerPos, scaleBias: isForeground ? 0.92f : 1.08f);
            }
        }
    }

    private void SpawnPrimaryCluster(
        Node3D navParent,
        Node3D visualParent,
        LoadedPropPool pool,
        Vector3 anchorPos,
        IReadOnlyList<Vector3> waypoints,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<RiverCrossing> rivers,
        bool solidFirst)
    {
        if (solidFirst)
        {
            SpawnSolidFromPool(navParent, pool, anchorPos);
        }
        else
        {
            SpawnVisualFromPool(visualParent, pool, anchorPos, scaleBias: 1.04f);
        }

        BiomeBorderConfig cfg = _biome.Border;
        int minCount = Math.Max(1, cfg.PrimaryClusterMin);
        int maxCount = Math.Max(minCount, cfg.PrimaryClusterMax);
        int count = maxCount > 1 ? GD.RandRange(minCount, maxCount) : 1;
        if (count <= 1)
        {
            return;
        }

        float baseAngle = (float)GD.RandRange(0.0, MathF.Tau);
        for (int i = 1; i < count; i++)
        {
            float angle = baseAngle + (i / (float)(count - 1)) * MathF.Tau + (float)GD.RandRange(-0.5, 0.5);
            float dist = (float)GD.RandRange(cfg.PrimaryClusterRadius * 0.55, cfg.PrimaryClusterRadius);
            Vector3 subPos = anchorPos + new Vector3(MathF.Cos(angle) * dist, 0.0f, MathF.Sin(angle) * dist);
            if (IsInsideWalkableClearance(subPos, waypoints, corridorWidth * 0.50f, bossArenaRadius + 0.5f)
                || RiverBuilder.IsInsideRiver(subPos, rivers, extraMargin: 1.4f))
            {
                continue;
            }

            if (solidFirst)
            {
                SpawnSolidFromPool(navParent, pool, subPos);
            }
            else
            {
                SpawnVisualFromPool(visualParent, pool, subPos, scaleBias: (float)GD.RandRange(0.85, 1.05));
            }
        }
    }

    private void SpawnSolidFromPool(Node3D navParent, LoadedPropPool pool, Vector3 pos)
    {
        PackedScene? scene = pool.PickRandom();
        if (scene == null)
        {
            return;
        }

        float scale = pool.RollScale();
        var body = new StaticBody3D
        {
            Position = pos,
            Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, MathF.Tau), 0.0f)
        };
        body.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0.0f, 1.0f, 0.0f),
            Shape = new CylinderShape3D { Radius = pool.ColliderRadius, Height = 2.0f }
        });

        if (scene.Instantiate() is Node3D visual)
        {
            visual.Scale = Vector3.One * scale;
            if (pool.ApplyCutout)
            {
                ApplyCutoutOverride(visual);
            }
            body.AddChild(visual);
        }

        navParent.AddChild(body);
        ObstacleZones.Add((pos, pool.ColliderRadius + 0.5f));
    }

    private void SpawnVisualFromPool(Node3D parent, LoadedPropPool pool, Vector3 pos, float scaleBias = 1.0f)
    {
        PackedScene? scene = pool.PickRandom();
        if (scene?.Instantiate() is not Node3D node)
        {
            return;
        }

        node.Position = pos;
        node.Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, MathF.Tau), 0.0f);
        node.Scale = Vector3.One * (pool.RollScale() * scaleBias);
        if (pool.ApplyCutout)
        {
            ApplyCutoutOverride(node);
        }
        parent.AddChild(node);
    }

    private ShaderMaterial? GetOrCreateOccluderMaterial(Texture2D? texture)
    {
        Texture2D? resolved = texture ?? _fallbackNatureTexture;
        if (_occluderShader == null || resolved == null)
        {
            return null;
        }

        if (_occluderMaterialsByTexture.TryGetValue(resolved, out ShaderMaterial? existing))
        {
            return existing;
        }

        var mat = new ShaderMaterial { Shader = _occluderShader };
        mat.SetShaderParameter("albedo_texture", resolved);
        _occluderMaterialsByTexture[resolved] = mat;
        _occluderMaterials.Add(mat);
        return mat;
    }

    private void ApplyCutoutOverride(Node root)
    {
        if (root is MeshInstance3D meshInstance)
        {
            Texture2D? tex = ExtractAlbedoTexture(meshInstance);
            ShaderMaterial? mat = GetOrCreateOccluderMaterial(tex);
            if (mat != null)
            {
                meshInstance.MaterialOverride = mat;
            }
        }

        foreach (Node child in root.GetChildren())
        {
            ApplyCutoutOverride(child);
        }
    }

    private static Texture2D? ExtractAlbedoTexture(MeshInstance3D meshInstance)
    {
        Material? active = meshInstance.GetActiveMaterial(0);
        if (active is BaseMaterial3D baseMat && baseMat.AlbedoTexture != null)
        {
            return baseMat.AlbedoTexture;
        }

        if (meshInstance.Mesh != null && meshInstance.Mesh.GetSurfaceCount() > 0)
        {
            Material? surfMat = meshInstance.Mesh.SurfaceGetMaterial(0);
            if (surfMat is BaseMaterial3D surfBase && surfBase.AlbedoTexture != null)
            {
                return surfBase.AlbedoTexture;
            }
        }

        return null;
    }

    private bool IsInsideWalkableClearance(
        Vector3 pos,
        IReadOnlyList<Vector3> waypoints,
        float pathHalfClearance,
        float bossClearance)
    {
        float pathSq = pathHalfClearance * pathHalfClearance;
        Vector2 p = new(pos.X, pos.Z);

        for (int i = 0; i < waypoints.Count - 1; i++)
        {
            Vector2 a = new(waypoints[i].X, waypoints[i].Z);
            Vector2 b = new(waypoints[i + 1].X, waypoints[i + 1].Z);
            if (DistSqToSegment(p, a, b) < pathSq)
            {
                return true;
            }
        }

        return p.DistanceSquaredTo(new Vector2(_bossCenter.X, _bossCenter.Z)) < bossClearance * bossClearance;
    }

    private static float DistSqToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 0.0001f)
        {
            return p.DistanceSquaredTo(a);
        }

        float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f);
        return p.DistanceSquaredTo(a + ab * t);
    }

    private static bool IsCameraForeground(Vector3 dir)
    {
        return dir.Normalized().Dot(CameraSideDir) > 0.15f;
    }

    private static void SpawnFloorCollider(Node3D parent, string name, Vector3 position, Vector3 size, float yaw)
    {
        var body = new StaticBody3D { Name = name, Position = position, Rotation = new Vector3(0.0f, yaw, 0.0f) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        parent.AddChild(body);
    }

    private sealed class LoadedPropPool
    {
        public PackedScene[] Scenes { get; }
        public float MinScale { get; }
        public float MaxScale { get; }
        public float ColliderRadius { get; }
        public bool ApplyCutout { get; }
        public bool IsEmpty => Scenes.Length == 0;

        private LoadedPropPool(PackedScene[] scenes, float minScale, float maxScale, float colliderRadius, bool applyCutout)
        {
            Scenes = scenes;
            MinScale = minScale;
            MaxScale = MathF.Max(minScale, maxScale);
            ColliderRadius = colliderRadius;
            ApplyCutout = applyCutout;
        }

        public static LoadedPropPool Load(BiomePropPool config)
        {
            var list = new List<PackedScene>(config.Paths.Count);
            for (int i = 0; i < config.Paths.Count; i++)
            {
                PackedScene? scene = ResourceLoader.Load<PackedScene>(config.Paths[i]);
                if (scene != null)
                {
                    list.Add(scene);
                }
            }
            return new LoadedPropPool(list.ToArray(), config.MinScale, config.MaxScale, config.ColliderRadius, config.ApplyCutout);
        }

        public PackedScene? PickRandom() => Scenes.Length == 0 ? null : Scenes[GD.RandRange(0, Scenes.Length - 1)];
        public float RollScale() => (float)GD.RandRange(MinScale, MaxScale);
    }
}
