using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Core;

public sealed class MapGeometryBuilder
{
    private const string NatureRoot = "res://assets/nature/";
    private const string GroundShaderPath = "res://assets/shaders/forest_ground.gdshader";

    private static readonly string[] TreeFiles =
    {
        "Tree_1_A_Color1.gltf", "Tree_1_B_Color1.gltf", "Tree_1_C_Color1.gltf",
        "Tree_2_A_Color1.gltf", "Tree_2_C_Color1.gltf", "Tree_2_D_Color1.gltf",
        "Tree_3_A_Color1.gltf", "Tree_3_B_Color1.gltf",
        "Tree_4_A_Color1.gltf", "Tree_4_B_Color1.gltf",
        "Tree_Bare_1_A_Color1.gltf", "Tree_Bare_2_B_Color1.gltf"
    };

    private static readonly string[] BushFiles =
    {
        "Bush_1_A_Color1.gltf", "Bush_1_C_Color1.gltf", "Bush_1_E_Color1.gltf",
        "Bush_2_B_Color1.gltf", "Bush_2_E_Color1.gltf",
        "Bush_3_A_Color1.gltf", "Bush_4_C_Color1.gltf", "Bush_4_E_Color1.gltf"
    };

    private static readonly string[] RockFiles =
    {
        "Rock_1_E_Color1.gltf", "Rock_1_I_Color1.gltf", "Rock_1_M_Color1.gltf",
        "Rock_2_C_Color1.gltf", "Rock_2_F_Color1.gltf",
        "Rock_3_D_Color1.gltf", "Rock_3_H_Color1.gltf", "Rock_3_M_Color1.gltf"
    };

    private readonly PackedScene[] _trees;
    private readonly PackedScene[] _bushes;
    private readonly PackedScene[] _rocks;

    public List<(Vector3 Position, float Radius)> ObstacleZones { get; } = new();

    public MapGeometryBuilder()
    {
        _trees = LoadScenes(TreeFiles);
        _bushes = LoadScenes(BushFiles);
        _rocks = LoadScenes(RockFiles);
    }

    public void BuildMapGeometry(
        Node3D navParent,
        Node3D visualParent,
        IReadOnlyList<Vector3> waypoints,
        float corridorWidth,
        float bossArenaRadius)
    {
        ObstacleZones.Clear();
        BuildContinuousShaderGround(visualParent, waypoints, corridorWidth, bossArenaRadius);

        // Collision-only walkable floor pads inside NavigationRegion3D.
        SpawnFloorCollider(navParent, "StartPad", waypoints[0] + new Vector3(0, -0.2f, 0),
            new Vector3(13.0f, 0.4f, 13.0f), 0.0f);

        for (int i = 0; i < waypoints.Count - 1; i++)
        {
            BuildSegment(navParent, visualParent, i, waypoints[i], waypoints[i + 1], corridorWidth);
        }

        Vector3 bossCenter = waypoints[waypoints.Count - 1];
        float bossDiameter = bossArenaRadius * 2.0f;
        SpawnFloorCollider(navParent, "BossPad", bossCenter + new Vector3(0, -0.2f, 0),
            new Vector3(bossDiameter, 0.4f, bossDiameter), 0.0f);

        BuildClearingForestRing(navParent, visualParent, waypoints[0], 7.5f, waypoints[1], isStart: true);
        BuildClearingForestRing(navParent, visualParent, bossCenter, bossArenaRadius + 0.8f, waypoints[waypoints.Count - 2], isStart: false);
    }

    private void BuildContinuousShaderGround(
        Node3D parent,
        IReadOnlyList<Vector3> waypoints,
        float corridorWidth,
        float bossArenaRadius)
    {
        Vector3 min = waypoints[0];
        Vector3 max = waypoints[0];
        for (int i = 1; i < waypoints.Count; i++)
        {
            min = min.Min(waypoints[i]);
            max = max.Max(waypoints[i]);
        }

        Vector3 center = (min + max) * 0.5f;
        float span = MathF.Max(max.X - min.X, max.Z - min.Z) + 220.0f;

        Shader? shader = ResourceLoader.Load<Shader>(GroundShaderPath);
        Material groundMat;
        if (shader != null)
        {
            var shaderMat = new ShaderMaterial { Shader = shader };
            int count = Math.Min(16, waypoints.Count);
            var packedPoints = new Vector2[16];
            for (int i = 0; i < count; i++)
            {
                packedPoints[i] = new Vector2(waypoints[i].X, waypoints[i].Z);
            }

            shaderMat.SetShaderParameter("path_point_count", count);
            shaderMat.SetShaderParameter("path_points", packedPoints);
            shaderMat.SetShaderParameter("path_half_width", corridorWidth * 0.30f);
            shaderMat.SetShaderParameter("boss_clearing_radius", bossArenaRadius * 0.92f);
            groundMat = shaderMat;
        }
        else
        {
            groundMat = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.57f, 0.26f), Roughness = 0.92f };
        }

        var groundMesh = new MeshInstance3D
        {
            Name = "ForestGround",
            Position = new Vector3(center.X, 0.0f, center.Z),
            Mesh = new PlaneMesh { Size = new Vector2(span, span), Material = groundMat }
        };
        parent.AddChild(groundMesh);
    }

    private void BuildSegment(
        Node3D navParent,
        Node3D visualParent,
        int index,
        Vector3 a,
        Vector3 b,
        float corridorWidth)
    {
        Vector3 delta = b - a;
        float length = delta.Length();
        Vector3 mid = (a + b) * 0.5f;
        float yaw = MathF.Atan2(delta.X, delta.Z);

        Vector3 floorSize = new(corridorWidth, 0.4f, length + corridorWidth * 0.85f);
        SpawnFloorCollider(navParent, $"FloorSeg_{index}", mid + new Vector3(0, -0.2f, 0), floorSize, yaw);

        Vector3 forward = delta.Normalized();
        Vector3 right = new(-forward.Z, 0.0f, forward.X);

        int steps = Math.Max(4, Mathf.RoundToInt(length / 3.0f));
        for (int s = 0; s < steps; s++)
        {
            float t = (s + 0.5f) / steps;
            Vector3 along = a.Lerp(b, t);

            // Inner border: trees, bushes, boulders framing the walkable path.
            SpawnBorderNature(navParent, visualParent, along, -right, corridorWidth);
            SpawnBorderNature(navParent, visualParent, along, right, corridorWidth);

            // Outer backdrop forest (2 deep layers) so empty space is never visible.
            SpawnBackdropTree(visualParent, along, -right, corridorWidth);
            SpawnBackdropTree(visualParent, along, right, corridorWidth);

            // Occasional interior boulder obstacle away from pack centers.
            if (t > 0.32f && t < 0.68f && GD.Randf() < 0.30f)
            {
                float sign = GD.Randf() < 0.5f ? -1.0f : 1.0f;
                Vector3 pos = along + right * (sign * corridorWidth * (float)GD.RandRange(0.24, 0.34));
                float scale = (float)GD.RandRange(1.5, 2.2);
                SpawnSolidAsset(navParent, PickRandom(_rocks), pos, scale, 0.95f * scale * 0.5f);
                ObstacleZones.Add((pos, 1.35f));
            }
        }
    }

    private void SpawnBorderNature(Node3D navParent, Node3D visualParent, Vector3 basePos, Vector3 sideDir, float corridorWidth)
    {
        float lateral = corridorWidth * (float)GD.RandRange(0.54, 0.82);
        float jitter = (float)GD.RandRange(-1.3, 1.3);
        Vector3 pos = basePos + sideDir * lateral + new Vector3(-sideDir.Z * jitter, 0.0f, sideDir.X * jitter);

        float roll = GD.Randf();
        if (roll < 0.52f)
        {
            float scale = (float)GD.RandRange(1.25, 1.85);
            SpawnSolidAsset(navParent, PickRandom(_trees), pos, scale, 0.75f);
            if (GD.Randf() < 0.65f)
            {
                Vector3 bushOffset = -sideDir * (float)GD.RandRange(0.8, 1.5);
                SpawnVisualAsset(visualParent, PickRandom(_bushes), pos + bushOffset, (float)GD.RandRange(0.95, 1.45));
            }
        }
        else if (roll < 0.78f)
        {
            float scale = (float)GD.RandRange(1.4, 2.4);
            SpawnSolidAsset(navParent, PickRandom(_rocks), pos, scale, 0.85f);
        }
        else
        {
            SpawnVisualAsset(visualParent, PickRandom(_bushes), pos, (float)GD.RandRange(1.1, 1.7));
        }
    }

    private void SpawnBackdropTree(Node3D visualParent, Vector3 basePos, Vector3 sideDir, float corridorWidth)
    {
        for (int layer = 0; layer < 2; layer++)
        {
            float minLat = layer == 0 ? corridorWidth * 0.92f : corridorWidth * 1.45f;
            float maxLat = layer == 0 ? corridorWidth * 1.45f : corridorWidth * 2.25f;
            float lateral = (float)GD.RandRange(minLat, maxLat);
            float jitter = (float)GD.RandRange(-2.2, 2.2);
            Vector3 pos = basePos + sideDir * lateral + new Vector3(-sideDir.Z * jitter, 0.0f, sideDir.X * jitter);

            float scale = (float)GD.RandRange(1.35, 2.15);
            SpawnVisualAsset(visualParent, PickRandom(_trees), pos, scale);

            if (GD.Randf() < 0.45f)
            {
                Vector3 extra = new((float)GD.RandRange(-1.8, 1.8), 0.0f, (float)GD.RandRange(-1.8, 1.8));
                PackedScene? prop = GD.Randf() < 0.65f ? PickRandom(_bushes) : PickRandom(_rocks);
                SpawnVisualAsset(visualParent, prop, pos + extra, (float)GD.RandRange(1.1, 1.9));
            }
        }
    }

    private void BuildClearingForestRing(
        Node3D navParent,
        Node3D visualParent,
        Vector3 center,
        float radius,
        Vector3 exitTarget,
        bool isStart)
    {
        Vector3 openDir = (exitTarget - center).Normalized();
        int count = isStart ? 18 : 22;

        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)count) * MathF.Tau + (float)GD.RandRange(-0.1, 0.1);
            Vector3 dir = new(MathF.Cos(angle), 0.0f, MathF.Sin(angle));
            if (dir.Dot(openDir) > 0.62f)
            {
                continue;
            }

            Vector3 innerPos = center + dir * (radius + (float)GD.RandRange(0.2, 1.8));
            if (GD.Randf() < 0.7f)
            {
                SpawnSolidAsset(navParent, PickRandom(_trees), innerPos, (float)GD.RandRange(1.3, 1.9), 0.75f);
            }
            else
            {
                SpawnSolidAsset(navParent, PickRandom(_rocks), innerPos, (float)GD.RandRange(1.6, 2.4), 0.9f);
            }

            // Deep outer trees behind the clearing so camera never sees empty ground edges.
            Vector3 outerPos = center + dir * (radius + (float)GD.RandRange(4.5, 11.5));
            SpawnVisualAsset(visualParent, PickRandom(_trees), outerPos, (float)GD.RandRange(1.4, 2.2));
            if (GD.Randf() < 0.55f)
            {
                SpawnVisualAsset(visualParent, PickRandom(_bushes), innerPos - dir * 1.1f, (float)GD.RandRange(1.0, 1.6));
            }
        }
    }

    private static void SpawnFloorCollider(Node3D parent, string name, Vector3 position, Vector3 size, float yaw)
    {
        var body = new StaticBody3D { Name = name, Position = position, Rotation = new Vector3(0.0f, yaw, 0.0f) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        parent.AddChild(body);
    }

    private static void SpawnSolidAsset(Node3D navParent, PackedScene? scene, Vector3 pos, float scale, float colliderRadius)
    {
        if (scene == null)
        {
            return;
        }

        var body = new StaticBody3D
        {
            Position = pos,
            Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, MathF.Tau), 0.0f)
        };
        body.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0.0f, 1.0f, 0.0f),
            Shape = new CylinderShape3D { Radius = colliderRadius, Height = 2.0f }
        });

        if (scene.Instantiate() is Node3D visual)
        {
            visual.Scale = Vector3.One * scale;
            body.AddChild(visual);
        }

        navParent.AddChild(body);
    }

    private static void SpawnVisualAsset(Node3D parent, PackedScene? scene, Vector3 pos, float scale)
    {
        if (scene?.Instantiate() is not Node3D node)
        {
            return;
        }

        node.Position = pos;
        node.Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, MathF.Tau), 0.0f);
        node.Scale = Vector3.One * scale;
        parent.AddChild(node);
    }

    private static PackedScene[] LoadScenes(string[] fileNames)
    {
        var list = new List<PackedScene>(fileNames.Length);
        foreach (string name in fileNames)
        {
            PackedScene? scene = ResourceLoader.Load<PackedScene>(NatureRoot + name);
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
