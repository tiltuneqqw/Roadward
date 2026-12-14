using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Core;

public readonly record struct RiverCrossing(
    Vector3 Center,
    Vector3 RoadDir,
    Vector3 FlowDir,
    float HalfWidth,
    float BankWidth,
    float BridgeWidth,
    float BridgeLength,
    float MeanderPhase,
    float MeanderAmp,
    bool IsCrossing,
    float ArcAway
);

public static class RiverBuilder
{
    private const string WaterShaderPath = "res://assets/shaders/river_water.gdshader";
    private const string PalletModelPath = "res://assets/decoration/props/pallet.gltf";

    private static readonly string[] ShoreRockPaths =
    {
        "res://assets/nature/Rock_1_E_Color1.gltf",
        "res://assets/nature/Rock_2_C_Color1.gltf",
        "res://assets/nature/Rock_3_D_Color1.gltf"
    };

    private static readonly string[] ShoreBushPaths =
    {
        "res://assets/nature/Bush_1_A_Color1.gltf",
        "res://assets/nature/Bush_3_A_Color1.gltf",
        "res://assets/nature/Bush_4_C_Color1.gltf"
    };

    private static readonly string[] WaterPlantPaths =
    {
        "res://assets/nature/waterplant_A.gltf",
        "res://assets/nature/waterplant_B.gltf",
        "res://assets/nature/waterplant_C.gltf"
    };

    private static readonly string[] WaterLilyPaths =
    {
        "res://assets/nature/waterlily_A.gltf",
        "res://assets/nature/waterlily_B.gltf"
    };

    public static float EvaluateCurveOffset(in RiverCrossing river, float along)
    {
        float blend = Mathf.SmoothStep(4.0f, 11.0f, MathF.Abs(along));
        float meander = MathF.Sin(along * 0.095f + river.MeanderPhase) * river.MeanderAmp * blend;
        return meander + along * along * river.ArcAway;
    }

    public static bool IsInsideRiver(Vector3 worldPos, IReadOnlyList<RiverCrossing> rivers, float extraMargin = 0.0f)
    {
        for (int i = 0; i < rivers.Count; i++)
        {
            RiverCrossing river = rivers[i];
            Vector3 rel = worldPos - river.Center;
            float along = rel.X * river.FlowDir.X + rel.Z * river.FlowDir.Z;
            float across = rel.X * river.RoadDir.X + rel.Z * river.RoadDir.Z;
            float curve = EvaluateCurveOffset(river, along);
            if (MathF.Abs(across - curve) < river.HalfWidth + extraMargin)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsNearBridge(Vector3 worldPos, IReadOnlyList<RiverCrossing> rivers, float extraMargin = 1.2f)
    {
        for (int i = 0; i < rivers.Count; i++)
        {
            RiverCrossing river = rivers[i];
            if (!river.IsCrossing)
            {
                continue;
            }

            Vector3 rel = worldPos - river.Center;
            float along = MathF.Abs(rel.X * river.FlowDir.X + rel.Z * river.FlowDir.Z);
            float across = MathF.Abs(rel.X * river.RoadDir.X + rel.Z * river.RoadDir.Z);
            if (along < river.BridgeWidth * 0.5f + extraMargin && across < river.BridgeLength * 0.5f + extraMargin)
            {
                return true;
            }
        }

        return false;
    }

    public static void BuildRivers(
        Node3D navParent,
        Node3D visualParent,
        IReadOnlyList<RiverCrossing> rivers,
        BiomeDefinition biome)
    {
        if (rivers.Count == 0)
        {
            return;
        }

        Material waterMat = BuildWaterMaterial(biome.River);
        PackedScene? palletScene = ResourceLoader.Load<PackedScene>(PalletModelPath);
        PackedScene[] shoreRocks = LoadScenes(ShoreRockPaths);
        PackedScene[] shoreBushes = LoadScenes(ShoreBushPaths);
        PackedScene[] waterPlants = LoadScenes(WaterPlantPaths);
        PackedScene[] waterLilies = LoadScenes(WaterLilyPaths);

        for (int i = 0; i < rivers.Count; i++)
        {
            RiverCrossing river = rivers[i];
            BuildWaterRibbon(visualParent, river, waterMat, i);

            if (river.IsCrossing)
            {
                BuildPalletBridge(visualParent, river, palletScene, shoreRocks, i);
                BuildWaterBlockers(navParent, river, i);
            }

            BuildShoreProps(visualParent, river, shoreRocks, shoreBushes, waterPlants, waterLilies, biome.Type);
        }
    }

    private static Material BuildWaterMaterial(BiomeRiverConfig cfg)
    {
        Shader? shader = ResourceLoader.Load<Shader>(WaterShaderPath);
        if (shader == null)
        {
            return new StandardMaterial3D
            {
                AlbedoColor = Color.FromHtml(cfg.ShallowColor),
                Roughness = 0.2f
            };
        }

        var mat = new ShaderMaterial { Shader = shader };
        mat.SetShaderParameter("shallow_color", Color.FromHtml(cfg.ShallowColor));
        mat.SetShaderParameter("deep_color", Color.FromHtml(cfg.DeepColor));
        mat.SetShaderParameter("foam_color", Color.FromHtml(cfg.FoamColor));
        mat.SetShaderParameter("flow_speed", cfg.FlowSpeed);
        return mat;
    }

    private static void BuildWaterRibbon(Node3D parent, in RiverCrossing river, Material waterMat, int index)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float spanHalf = river.IsCrossing ? 68.0f : 56.0f;
        const float step = 1.6f;
        float ribbonHalfW = river.HalfWidth * 1.08f;
        const float y = 0.03f;

        int slices = Mathf.CeilToInt((spanHalf * 2.0f) / step);
        Vector3 prevLeft = Vector3.Zero;
        Vector3 prevRight = Vector3.Zero;
        float prevV = 0.0f;

        for (int s = 0; s <= slices; s++)
        {
            float along = -spanHalf + s * step;
            float curve = EvaluateCurveOffset(river, along);
            Vector3 center = river.Center + river.FlowDir * along + river.RoadDir * curve;
            Vector3 left = new(center.X - river.RoadDir.X * ribbonHalfW, y, center.Z - river.RoadDir.Z * ribbonHalfW);
            Vector3 right = new(center.X + river.RoadDir.X * ribbonHalfW, y, center.Z + river.RoadDir.Z * ribbonHalfW);
            float v = along * 0.20f;

            if (s > 0)
            {
                AddQuad(st, prevLeft, prevRight, left, right, prevV, v);
            }

            prevLeft = left;
            prevRight = right;
            prevV = v;
        }

        var meshInstance = new MeshInstance3D
        {
            Name = river.IsCrossing ? $"RiverWater_{index}" : $"SideRiverWater_{index}",
            Mesh = st.Commit(),
            MaterialOverride = waterMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(meshInstance);
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float v0, float v1)
    {
        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(0.0f, v0)); st.AddVertex(a);
        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(1.0f, v0)); st.AddVertex(b);
        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(1.0f, v1)); st.AddVertex(d);

        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(0.0f, v0)); st.AddVertex(a);
        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(1.0f, v1)); st.AddVertex(d);
        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(0.0f, v1)); st.AddVertex(c);
    }

    private static void BuildPalletBridge(
        Node3D parent,
        in RiverCrossing river,
        PackedScene? palletScene,
        PackedScene[] shoreRocks,
        int index)
    {
        var bridgeRoot = new Node3D
        {
            Name = $"PalletBridge_{index}",
            Position = river.Center,
            Rotation = new Vector3(0.0f, MathF.Atan2(river.RoadDir.X, river.RoadDir.Z), 0.0f)
        };
        parent.AddChild(bridgeRoot);

        const float tileScaleXZ = 6.2f;
        const float tileScaleY = 2.0f;
        const float tileStep = 1.86f;
        const int cols = 2;
        const int rows = 4;

        for (int c = 0; c < cols; c++)
        {
            float localX = (c - (cols - 1) * 0.5f) * tileStep;
            for (int r = 0; r < rows; r++)
            {
                float localZ = (r - (rows - 1) * 0.5f) * tileStep;
                if (palletScene?.Instantiate() is Node3D pallet)
                {
                    pallet.Position = new Vector3(localX, 0.02f, localZ);
                    pallet.RotationDegrees = new Vector3(0.0f, (float)GD.RandRange(-1.8, 1.8), 0.0f);
                    pallet.Scale = new Vector3(tileScaleXZ, tileScaleY, tileScaleXZ);
                    bridgeRoot.AddChild(pallet);
                }
            }
        }

        var timberMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.36f, 0.24f, 0.14f),
            Roughness = 0.88f
        };

        float halfW = river.BridgeWidth * 0.5f + 0.04f;
        float halfL = river.BridgeLength * 0.5f - 0.25f;
        float[] postZs = { -halfL, 0.0f, halfL };

        foreach (float side in new[] { -1.0f, 1.0f })
        {
            bridgeRoot.AddChild(new MeshInstance3D
            {
                Position = new Vector3(side * halfW, 0.16f, 0.0f),
                Mesh = new BoxMesh { Size = new Vector3(0.18f, 0.18f, river.BridgeLength + 0.15f), Material = timberMat }
            });

            foreach (float pz in postZs)
            {
                bridgeRoot.AddChild(new MeshInstance3D
                {
                    Position = new Vector3(side * halfW, 0.34f, pz),
                    Mesh = new CylinderMesh
                    {
                        TopRadius = 0.11f,
                        BottomRadius = 0.14f,
                        Height = 0.68f,
                        RadialSegments = 7,
                        Material = timberMat
                    }
                });
            }
        }

        foreach (float side in new[] { -1.0f, 1.0f })
        {
            foreach (float end in new[] { -1.0f, 1.0f })
            {
                PackedScene? rock = PickRandom(shoreRocks);
                if (rock?.Instantiate() is Node3D rockNode)
                {
                    rockNode.Position = new Vector3(side * (halfW + 0.65f), 0.0f, end * (halfL + 0.35f));
                    rockNode.Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, MathF.Tau), 0.0f);
                    rockNode.Scale = Vector3.One * (float)GD.RandRange(0.75, 1.15);
                    bridgeRoot.AddChild(rockNode);
                }
            }
        }
    }

    private static void BuildWaterBlockers(Node3D navParent, in RiverCrossing river, int index)
    {
        float startAlong = river.BridgeWidth * 0.58f;
        const float maxAlong = 28.0f;
        const float chunkLen = 4.0f;
        float blockerThickness = river.HalfWidth * 1.90f;

        foreach (float side in new[] { -1.0f, 1.0f })
        {
            for (float a = startAlong; a < maxAlong; a += chunkLen)
            {
                float midAlong = side * (a + chunkLen * 0.5f);
                float nextAlong = side * (a + chunkLen);
                float prevAlong = side * a;

                float mMid = EvaluateCurveOffset(river, midAlong);
                float mPrev = EvaluateCurveOffset(river, prevAlong);
                float mNext = EvaluateCurveOffset(river, nextAlong);

                Vector3 pPrev = river.Center + river.FlowDir * prevAlong + river.RoadDir * mPrev;
                Vector3 pNext = river.Center + river.FlowDir * nextAlong + river.RoadDir * mNext;
                Vector3 seg = pNext - pPrev;
                float segLen = seg.Length();
                float yaw = MathF.Atan2(seg.X, seg.Z);

                var body = new StaticBody3D
                {
                    Name = $"RiverBlocker_{index}_{(side < 0 ? "L" : "R")}_{(int)a}",
                    Position = river.Center + river.FlowDir * midAlong + river.RoadDir * mMid + new Vector3(0.0f, 1.0f, 0.0f),
                    Rotation = new Vector3(0.0f, yaw, 0.0f)
                };
                body.AddChild(new CollisionShape3D
                {
                    Shape = new BoxShape3D { Size = new Vector3(blockerThickness, 2.2f, segLen + 0.35f) }
                });
                navParent.AddChild(body);
            }
        }
    }

    private static void BuildShoreProps(
        Node3D parent,
        in RiverCrossing river,
        PackedScene[] rocks,
        PackedScene[] bushes,
        PackedScene[] waterPlants,
        PackedScene[] waterLilies,
        BiomeType biomeType)
    {
        bool lushWater = biomeType != BiomeType.Mountain;
        float startAlong = river.IsCrossing ? 3.4f : 0.0f;
        float maxAlong = 26.0f;

        foreach (float side in new[] { -1.0f, 1.0f })
        {
            float first = side < 0 && !river.IsCrossing ? 2.5f : startAlong;
            for (float alongAbs = first; alongAbs <= maxAlong; alongAbs += (float)GD.RandRange(2.4, 4.0))
            {
                float along = side * alongAbs;
                float curve = EvaluateCurveOffset(river, along);
                Vector3 center = river.Center + river.FlowDir * along + river.RoadDir * curve;

                // Floating waterlilies on calm Forest & Meadow rivers.
                if (lushWater && GD.Randf() < 0.45f)
                {
                    PackedScene? lily = PickRandom(waterLilies);
                    if (lily?.Instantiate() is Node3D lilyNode)
                    {
                        float across = (float)GD.RandRange(-river.HalfWidth * 0.65, river.HalfWidth * 0.65);
                        Vector3 lilyPos = center + river.RoadDir * across;
                        lilyNode.Position = new Vector3(lilyPos.X, 0.045f, lilyPos.Z);
                        lilyNode.Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, MathF.Tau), 0.0f);
                        lilyNode.Scale = Vector3.One * (float)GD.RandRange(3.8, 5.5);
                        parent.AddChild(lilyNode);
                    }
                }

                foreach (float bankSide in new[] { -1.0f, 1.0f })
                {
                    if (GD.Randf() > 0.65f)
                    {
                        continue;
                    }

                    // Reeds / waterplants close to the water edge in Forest & Meadow.
                    if (lushWater && GD.Randf() < 0.42f)
                    {
                        PackedScene? reed = PickRandom(waterPlants);
                        if (reed?.Instantiate() is Node3D reedNode)
                        {
                            float edgeOff = river.HalfWidth + (float)GD.RandRange(-0.15, 0.65);
                            reedNode.Position = center + river.RoadDir * (bankSide * edgeOff);
                            reedNode.Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, MathF.Tau), 0.0f);
                            reedNode.Scale = Vector3.One * (float)GD.RandRange(3.6, 5.4);
                            parent.AddChild(reedNode);
                        }
                        continue;
                    }

                    float bankOffset = river.HalfWidth + (float)GD.RandRange(0.8, 2.0);
                    Vector3 pos = center + river.RoadDir * (bankSide * bankOffset);

                    bool spawnBush = lushWater && GD.Randf() < 0.45f;
                    PackedScene? scene = spawnBush ? PickRandom(bushes) : PickRandom(rocks);
                    if (scene?.Instantiate() is Node3D node)
                    {
                        node.Position = pos;
                        node.Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, MathF.Tau), 0.0f);
                        node.Scale = Vector3.One * (spawnBush
                            ? (float)GD.RandRange(0.75, 1.20)
                            : (float)GD.RandRange(0.70, 1.25));
                        parent.AddChild(node);
                    }
                }
            }
        }
    }

    private static PackedScene[] LoadScenes(string[] paths)
    {
        var list = new List<PackedScene>(paths.Length);
        foreach (string p in paths)
        {
            PackedScene? scene = ResourceLoader.Load<PackedScene>(p);
            if (scene != null)
            {
                list.Add(scene);
            }
        }
        return list.ToArray();
    }

    private static PackedScene? PickRandom(PackedScene[] pool)
    {
        return pool.Length == 0 ? null : pool[GD.RandRange(0, pool.Length - 1)];
    }
}
