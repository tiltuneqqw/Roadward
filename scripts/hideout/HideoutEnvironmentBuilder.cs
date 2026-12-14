using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Hideout;

public sealed class HideoutEnvironmentBuilder
{
    private const string GroundShaderPath = "res://assets/shaders/hideout_ground.gdshader";
    private const string OccluderShaderPath = "res://assets/shaders/forest_occluder_cutout.gdshader";
    private const string ForestTexturePath = "res://assets/nature/forest_texture.png";

    private readonly BiomeDefinition _biome;
    private readonly Shader? _occluderShader;
    private readonly Texture2D? _fallbackTexture;
    private readonly Dictionary<Texture2D, ShaderMaterial> _occluderByTexture = new();
    private readonly List<ShaderMaterial> _occluderMaterials = new();

    private readonly PackedScene[] _tallTrees;
    private readonly PackedScene[] _compactTrees;
    private readonly PackedScene[] _secondaryTrees;
    private readonly PackedScene[] _bushes;
    private readonly PackedScene[] _rocks;
    private readonly PackedScene[] _largeRocks;

    public IReadOnlyList<ShaderMaterial> OccluderMaterials => _occluderMaterials;
    public List<(Vector3 Position, float Radius)> ObstacleZones { get; } = new();

    public HideoutEnvironmentBuilder(BiomeDefinition forestBiome)
    {
        _biome = forestBiome;
        _occluderShader = ResourceLoader.Load<Shader>(OccluderShaderPath);
        _fallbackTexture = ResourceLoader.Load<Texture2D>(ForestTexturePath);

        BiomeBorderConfig b = forestBiome.Border;
        _tallTrees = LoadPool(b.PrimaryProps.Paths);
        _compactTrees = LoadPool(b.CompactPrimaryProps.Paths);
        _secondaryTrees = LoadPool(b.SecondaryTreeProps.Paths);
        _bushes = LoadPool(b.BushProps.Paths);
        _rocks = LoadPool(b.RockProps.Paths);
        _largeRocks = LoadPool(b.BackdropLargeProps.Paths);
    }

    public void Build(
        Node3D navParent,
        Node3D visualParent,
        IReadOnlyList<HideoutStationSpec> stations,
        IReadOnlyList<RiverCrossing> rivers)
    {
        ObstacleZones.Clear();
        ObstacleZones.Add((HideoutLayout.CampfirePosition, HideoutLayout.CampfireColliderRadius + 0.6f));

        BuildGroundPlane(visualParent, stations, rivers);
        BuildWalkableFloorAndBankCollider(navParent, rivers);
        RiverBuilder.BuildRivers(navParent, visualParent, rivers, _biome);
        BuildSurroundingForest(navParent, visualParent, stations, rivers);
    }

    private void BuildGroundPlane(
        Node3D visualParent,
        IReadOnlyList<HideoutStationSpec> stations,
        IReadOnlyList<RiverCrossing> rivers)
    {
        Shader? shader = ResourceLoader.Load<Shader>(GroundShaderPath);
        Material groundMat;
        if (shader != null)
        {
            BiomeGroundConfig g = _biome.Ground;
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("grass_color_a", Color.FromHtml(g.GrassColorA));
            mat.SetShaderParameter("grass_color_b", Color.FromHtml(g.GrassColorB));
            mat.SetShaderParameter("rim_grass_color", Color.FromHtml(g.RimGrassColor));
            mat.SetShaderParameter("path_color_a", Color.FromHtml(g.PathColorA));
            mat.SetShaderParameter("path_color_b", Color.FromHtml(g.PathColorB));
            mat.SetShaderParameter("hub_clearing_color", Color.FromHtml(g.BossClearingColor));
            mat.SetShaderParameter("bank_sand_color", Color.FromHtml(g.BankSandColor));
            mat.SetShaderParameter("riverbed_color", Color.FromHtml(g.RiverbedColor));

            mat.SetShaderParameter("hub_center", new Vector2(HideoutLayout.CampfirePosition.X, HideoutLayout.CampfirePosition.Z));
            mat.SetShaderParameter("hub_radius", 4.1f);
            mat.SetShaderParameter("spoke_half_width", 1.38f);

            int spokeCount = Math.Min(6, stations.Count);
            var targets = new Vector2[6];
            var radii = new float[6];
            for (int i = 0; i < spokeCount; i++)
            {
                targets[i] = new Vector2(stations[i].Position.X, stations[i].Position.Z);
                radii[i] = stations[i].PadRadius;
            }
            mat.SetShaderParameter("spoke_count", spokeCount);
            mat.SetShaderParameter("spoke_targets", targets);
            mat.SetShaderParameter("spoke_pad_radii", radii);

            int riverCount = Math.Min(6, rivers.Count);
            var rCenters = new Vector2[6];
            var rFlows = new Vector2[6];
            var rRoads = new Vector2[6];
            var rParams = new Vector4[6];
            var rArcs = new float[6];
            for (int r = 0; r < riverCount; r++)
            {
                RiverCrossing rv = rivers[r];
                rCenters[r] = new Vector2(rv.Center.X, rv.Center.Z);
                rFlows[r] = new Vector2(rv.FlowDir.X, rv.FlowDir.Z);
                rRoads[r] = new Vector2(rv.RoadDir.X, rv.RoadDir.Z);
                rParams[r] = new Vector4(rv.HalfWidth, rv.BankWidth, rv.MeanderPhase, rv.MeanderAmp);
                rArcs[r] = rv.ArcAway;
            }
            mat.SetShaderParameter("river_count", riverCount);
            mat.SetShaderParameter("river_centers", rCenters);
            mat.SetShaderParameter("river_flow_dirs", rFlows);
            mat.SetShaderParameter("river_road_dirs", rRoads);
            mat.SetShaderParameter("river_params", rParams);
            mat.SetShaderParameter("river_arc_away", rArcs);

            groundMat = mat;
        }
        else
        {
            groundMat = new StandardMaterial3D { AlbedoColor = Color.FromHtml(_biome.Ground.GrassColorA), Roughness = 0.92f };
        }

        visualParent.AddChild(new MeshInstance3D
        {
            Name = "HideoutGround",
            Position = Vector3.Zero,
            Mesh = new PlaneMesh { Size = new Vector2(220.0f, 220.0f), Material = groundMat }
        });
    }

    private static void BuildWalkableFloorAndBankCollider(Node3D navParent, IReadOnlyList<RiverCrossing> rivers)
    {
        // Solid walkable ground collider for navigation and character physics.
        var floor = new StaticBody3D
        {
            Name = "HideoutWalkFloor",
            Position = new Vector3(0.0f, -0.2f, 0.0f)
        };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(34.0f, 0.4f, 34.0f) } });
        navParent.AddChild(floor);

        // Invisible river bank boundary so hero cannot walk into the water.
        for (int r = 0; r < rivers.Count; r++)
        {
            RiverCrossing river = rivers[r];
            const float chunkLen = 5.0f;
            float thickness = river.HalfWidth * 2.15f;
            for (float along = -30.0f; along <= 30.0f; along += chunkLen)
            {
                float curve = RiverBuilder.EvaluateCurveOffset(river, along);
                Vector3 pos = river.Center + river.FlowDir * along + river.RoadDir * curve;
                float yaw = MathF.Atan2(river.FlowDir.X, river.FlowDir.Z);

                var blocker = new StaticBody3D
                {
                    Name = $"HideoutRiverBlocker_{r}_{(int)along}",
                    Position = new Vector3(pos.X, 1.0f, pos.Z),
                    Rotation = new Vector3(0.0f, yaw, 0.0f)
                };
                blocker.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(thickness, 2.2f, chunkLen + 0.6f) } });
                navParent.AddChild(blocker);
            }
        }
    }

    private void BuildSurroundingForest(
        Node3D navParent,
        Node3D visualParent,
        IReadOnlyList<HideoutStationSpec> stations,
        IReadOnlyList<RiverCrossing> rivers)
    {
        // Inner forest perimeter + 3 lush outer rings + dense far-bank woods across the river.
        const float minSpan = -36.0f;
        const float maxSpan = 36.0f;
        const float step = 3.2f;

        for (float rx = minSpan; rx <= maxSpan; rx += step)
        {
            for (float ry = minSpan; ry <= maxSpan; ry += step)
            {
                float sx = rx + (float)GD.RandRange(-1.35, 1.35);
                float sy = ry + (float)GD.RandRange(-1.35, 1.35);
                Vector3 pos = HideoutLayout.ScreenPoint(sx, sy);

                if (IsInsidePlayableClearing(sx, sy, pos, stations))
                {
                    continue;
                }

                if (IsInsideWelcomeCameraSightline(sx, sy))
                {
                    continue;
                }

                if (RiverBuilder.IsInsideRiver(pos, rivers, extraMargin: 1.55f))
                {
                    continue;
                }

                bool isNearEdge = MathF.Abs(sx) < 16.0f && sy > -12.0f && sy < 11.0f;
                bool isForeground = sy < -6.5f;
                bool isFarBank = sy > 15.0f;

                float roll = GD.Randf();
                if (roll < 0.62f)
                {
                    PackedScene[] pool = isForeground && _compactTrees.Length > 0 ? _compactTrees : _tallTrees;
                    float scale = isForeground
                        ? (float)GD.RandRange(0.90, 1.25)
                        : isFarBank
                            ? (float)GD.RandRange(1.25, 1.85)
                            : (float)GD.RandRange(1.10, 1.65);

                    SpawnProp(isNearEdge ? navParent : visualParent, pool, pos, scale, solidCollider: isNearEdge, colliderRadius: 0.68f);

                    if (GD.Randf() < 0.45f && _bushes.Length > 0)
                    {
                        Vector3 bPos = pos + new Vector3((float)GD.RandRange(-1.3, 1.3), 0.0f, (float)GD.RandRange(-1.3, 1.3));
                        if (!RiverBuilder.IsInsideRiver(bPos, rivers, extraMargin: 1.0f) && !IsInsidePlayableClearing(sx, sy, bPos, stations))
                        {
                            SpawnProp(visualParent, _bushes, bPos, (float)GD.RandRange(0.95, 1.45), solidCollider: false, colliderRadius: 0.0f);
                        }
                    }
                }
                else if (roll < 0.78f && _secondaryTrees.Length > 0 && !isForeground)
                {
                    SpawnProp(isNearEdge ? navParent : visualParent, _secondaryTrees, pos, (float)GD.RandRange(3.2, 4.7), solidCollider: isNearEdge, colliderRadius: 0.85f);
                }
                else if (roll < 0.90f && _rocks.Length > 0)
                {
                    PackedScene[] rockPool = !isNearEdge && GD.Randf() < 0.35f && _largeRocks.Length > 0 ? _largeRocks : _rocks;
                    SpawnProp(isNearEdge ? navParent : visualParent, rockPool, pos, (float)GD.RandRange(0.9, 1.4), solidCollider: isNearEdge, colliderRadius: 0.70f);
                }
                else if (_bushes.Length > 0)
                {
                    SpawnProp(visualParent, _bushes, pos, (float)GD.RandRange(0.95, 1.45), solidCollider: false, colliderRadius: 0.0f);
                }
            }
        }
    }

    private static bool IsInsidePlayableClearing(float sx, float sy, Vector3 pos, IReadOnlyList<HideoutStationSpec> stations)
    {
        // Keep central campfire oval open.
        if (sx * sx / (7.5f * 7.5f) + sy * sy / (6.4f * 6.4f) < 1.0f)
        {
            return true;
        }

        // Keep around storytelling tent and woodpile.
        if (pos.DistanceSquaredTo(HideoutLayout.TentPosition) < 3.4f * 3.4f
            || pos.DistanceSquaredTo(HideoutLayout.WoodpilePosition) < 2.4f * 2.4f)
        {
            return true;
        }

        // Keep every station pad, its camera-side sightline, and radial trail from campfire open.
        Vector2 p2 = new(pos.X, pos.Z);
        Vector2 hub2 = new(HideoutLayout.CampfirePosition.X, HideoutLayout.CampfirePosition.Z);
        for (int i = 0; i < stations.Count; i++)
        {
            HideoutStationSpec st = stations[i];
            float padClear = st.PadRadius + 2.1f;
            if (pos.DistanceSquaredTo(st.Position) < padClear * padClear)
            {
                return true;
            }

            // Keep trees out of the isometric camera sightline directly in front of each station (ScreenDown).
            float stSx = st.Position.Dot(HideoutLayout.ScreenRight);
            float stSy = st.Position.Dot(HideoutLayout.ScreenUp);
            if (MathF.Abs(sx - stSx) < st.PadRadius + 1.15f && sy < stSy && sy > stSy - 8.5f)
            {
                return true;
            }

            Vector2 target2 = new(st.Position.X, st.Position.Z);
            Vector2 ab = target2 - hub2;
            float lenSq = ab.LengthSquared();
            float t = lenSq < 0.0001f ? 0.0f : Mathf.Clamp((p2 - hub2).Dot(ab) / lenSq, 0.0f, 1.0f);
            if (p2.DistanceSquaredTo(hub2 + ab * t) < 3.1f * 3.1f)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInsideWelcomeCameraSightline(float sx, float sy)
    {
        // Keep a clean visual corridor around the Welcome Menu camera and toward the river view.
        if (sx > -4.6f && sx < 5.6f && sy > -11.5f && sy < -2.2f)
        {
            return true;
        }

        // Keep a scenic open window toward the river directly behind the campfire.
        if (sx > -4.8f && sx < 5.2f && sy > 5.2f && sy < 11.4f)
        {
            return true;
        }

        return false;
    }

    private void SpawnProp(Node3D parent, PackedScene[] pool, Vector3 pos, float scale, bool solidCollider, float colliderRadius)
    {
        if (pool.Length == 0)
        {
            return;
        }

        PackedScene scene = pool[GD.RandRange(0, pool.Length - 1)];
        if (scene.Instantiate() is not Node3D visual)
        {
            return;
        }

        float yaw = (float)GD.RandRange(0.0, MathF.Tau);
        visual.Scale = Vector3.One * scale;
        ApplyCutoutOverride(visual);

        if (solidCollider)
        {
            var body = new StaticBody3D { Position = pos, Rotation = new Vector3(0.0f, yaw, 0.0f) };
            body.AddChild(new CollisionShape3D
            {
                Position = new Vector3(0.0f, 1.0f, 0.0f),
                Shape = new CylinderShape3D { Radius = colliderRadius, Height = 2.0f }
            });
            body.AddChild(visual);
            parent.AddChild(body);
            ObstacleZones.Add((pos, colliderRadius + 0.55f));
        }
        else
        {
            visual.Position = pos;
            visual.Rotation = new Vector3(0.0f, yaw, 0.0f);
            parent.AddChild(visual);
        }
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

    private ShaderMaterial? GetOrCreateOccluderMaterial(Texture2D? texture)
    {
        Texture2D? resolved = texture ?? _fallbackTexture;
        if (_occluderShader == null || resolved == null)
        {
            return null;
        }

        if (_occluderByTexture.TryGetValue(resolved, out ShaderMaterial? existing))
        {
            return existing;
        }

        var mat = new ShaderMaterial { Shader = _occluderShader };
        mat.SetShaderParameter("albedo_texture", resolved);
        _occluderByTexture[resolved] = mat;
        _occluderMaterials.Add(mat);
        return mat;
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

    private static PackedScene[] LoadPool(IReadOnlyList<string> paths)
    {
        var list = new List<PackedScene>(paths.Count);
        for (int i = 0; i < paths.Count; i++)
        {
            PackedScene? scene = ResourceLoader.Load<PackedScene>(paths[i]);
            if (scene != null)
            {
                list.Add(scene);
            }
        }
        return list.ToArray();
    }
}
