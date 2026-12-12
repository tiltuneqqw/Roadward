using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Core;

public partial class FoliageScatter : Node3D
{
    private const string NatureRoot = "res://assets/nature/";

    private static readonly string[] FoliageAssets =
    {
        "Grass_1_A_Color1.gltf",
        "Grass_1_C_Color1.gltf",
        "Grass_2_A_Color1.gltf",
        "Grass_2_C_Color1.gltf",
        "Bush_4_A_Color1.gltf",
        "Bush_2_A_Color1.gltf"
    };

    [Export]
    public int TotalInstances { get; set; } = 300;

    public void ScatterAlongMap(
        IReadOnlyList<Vector3> waypoints,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<(Vector3 Position, float Radius)> obstacleZones)
    {
        ClearExisting();
        if (waypoints.Count < 2 || TotalInstances <= 0)
        {
            return;
        }

        List<Mesh> meshes = LoadFoliageMeshes();
        if (meshes.Count == 0)
        {
            GD.PushWarning("FoliageScatter: No foliage meshes loaded from assets/nature/.");
            return;
        }

        var buckets = new List<List<Transform3D>>(meshes.Count);
        for (int i = 0; i < meshes.Count; i++)
        {
            buckets.Add(new List<Transform3D>());
        }

        int segmentCount = waypoints.Count - 1;
        int placed = 0;
        int attempts = 0;
        int maxAttempts = TotalInstances * 4;

        while (placed < TotalInstances && attempts < maxAttempts)
        {
            attempts++;
            Vector3 pos = SampleFloorPosition(waypoints, segmentCount, corridorWidth, bossArenaRadius);
            if (IsInsideObstacle(pos, obstacleZones))
            {
                continue;
            }

            // Favor grass tufts (indices 0..3) and sprinkle small flowering bushes (4..5).
            int bucketIndex = GD.Randf() < 0.80f
                ? GD.RandRange(0, Math.Min(3, meshes.Count - 1))
                : GD.RandRange(Math.Min(4, meshes.Count - 1), meshes.Count - 1);

            float scale = bucketIndex >= 4
                ? (float)GD.RandRange(0.45, 0.78)
                : (float)GD.RandRange(0.95, 1.65);

            float yaw = (float)GD.RandRange(0.0, MathF.Tau);
            Basis basis = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f)).Scaled(Vector3.One * scale);
            buckets[bucketIndex].Add(new Transform3D(basis, pos));
            placed++;
        }

        for (int i = 0; i < meshes.Count; i++)
        {
            List<Transform3D> transforms = buckets[i];
            if (transforms.Count == 0)
            {
                continue;
            }

            var multiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = meshes[i],
                InstanceCount = transforms.Count
            };

            for (int idx = 0; idx < transforms.Count; idx++)
            {
                multiMesh.SetInstanceTransform(idx, transforms[idx]);
            }

            var instance = new MultiMeshInstance3D
            {
                Name = $"FoliageBatch_{i}",
                Multimesh = multiMesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(instance);
        }
    }

    private static Vector3 SampleFloorPosition(
        IReadOnlyList<Vector3> waypoints,
        int segmentCount,
        float corridorWidth,
        float bossArenaRadius)
    {
        float roll = GD.Randf();
        if (roll < 0.12f)
        {
            // Boss clearing rim.
            float angle = (float)GD.RandRange(0.0, MathF.Tau);
            float r = (float)GD.RandRange(bossArenaRadius * 0.45, bossArenaRadius * 1.15);
            return waypoints[waypoints.Count - 1] + new Vector3(MathF.Cos(angle) * r, 0.0f, MathF.Sin(angle) * r);
        }

        int seg = GD.RandRange(0, segmentCount - 1);
        Vector3 a = waypoints[seg];
        Vector3 b = waypoints[seg + 1];
        Vector3 along = a.Lerp(b, GD.Randf());

        Vector3 forward = (b - a).Normalized();
        Vector3 right = new(-forward.Z, 0.0f, forward.X);

        // Spread mostly along the grassy edges of the path, with occasional tufts near the trail.
        float sign = GD.Randf() < 0.5f ? -1.0f : 1.0f;
        float lateral = GD.Randf() < 0.78f
            ? sign * (float)GD.RandRange(corridorWidth * 0.22, corridorWidth * 0.56)
            : (float)GD.RandRange(-corridorWidth * 0.22, corridorWidth * 0.22);

        return new Vector3(along.X + right.X * lateral, 0.0f, along.Z + right.Z * lateral);
    }

    private static bool IsInsideObstacle(Vector3 pos, IReadOnlyList<(Vector3 Position, float Radius)> obstacles)
    {
        for (int i = 0; i < obstacles.Count; i++)
        {
            Vector3 diff = pos - obstacles[i].Position;
            diff.Y = 0.0f;
            float r = obstacles[i].Radius;
            if (diff.LengthSquared() < r * r)
            {
                return true;
            }
        }

        return false;
    }

    private static List<Mesh> LoadFoliageMeshes()
    {
        var meshes = new List<Mesh>(FoliageAssets.Length);
        foreach (string fileName in FoliageAssets)
        {
            PackedScene? scene = ResourceLoader.Load<PackedScene>(NatureRoot + fileName);
            if (scene == null)
            {
                continue;
            }

            Node instance = scene.Instantiate();
            Mesh? found = FindFirstMesh(instance);
            instance.QueueFree();

            if (found != null)
            {
                meshes.Add(found);
            }
        }

        return meshes;
    }

    private static Mesh? FindFirstMesh(Node root)
    {
        if (root is MeshInstance3D mi && mi.Mesh != null)
        {
            return mi.Mesh;
        }

        foreach (Node child in root.GetChildren())
        {
            Mesh? mesh = FindFirstMesh(child);
            if (mesh != null)
            {
                return mesh;
            }
        }

        return null;
    }

    private void ClearExisting()
    {
        foreach (Node child in GetChildren())
        {
            child.QueueFree();
        }
    }
}
