using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Core;

public partial class FoliageScatter : Node3D
{
    private const string ForestTexturePath = "res://assets/nature/forest_texture.png";
    private const string WindShaderPath = "res://assets/shaders/foliage_wind.gdshader";

    private static readonly string[] DefaultFoliageAssets =
    {
        "res://assets/nature/Grass_1_D_Singlesided_Color1.gltf",
        "res://assets/nature/Grass_1_C_Singlesided_Color1.gltf",
        "res://assets/nature/Grass_1_B_Singlesided_Color1.gltf",
        "res://assets/nature/Grass_1_A_Singlesided_Color1.gltf",
        "res://assets/nature/Bush_4_A_Color1.gltf"
    };

    public void ScatterAlongMap(
        IReadOnlyList<Vector3> waypoints,
        float corridorWidth,
        float bossArenaRadius,
        IReadOnlyList<(Vector3 Position, float Radius)> obstacleZones,
        BiomeFoliageConfig foliageConfig,
        IReadOnlyList<RiverCrossing> rivers,
        Vector3? bossCenterOverride = null)
    {
        ClearExisting();
        if (!foliageConfig.Enabled || waypoints.Count < 2 || foliageConfig.MaxInstances <= 0)
        {
            return;
        }

        IReadOnlyList<string> assetPaths = foliageConfig.AssetPaths.Count > 0
            ? foliageConfig.AssetPaths
            : DefaultFoliageAssets;

        List<Mesh> meshes = LoadFoliageMeshes(assetPaths);
        if (meshes.Count == 0)
        {
            GD.PushWarning("FoliageScatter: No foliage meshes loaded.");
            return;
        }

        ShaderMaterial? windMat = BuildWindMaterial(foliageConfig.GrassTintHex);
        var buckets = new List<List<Transform3D>>(meshes.Count);
        for (int i = 0; i < meshes.Count; i++)
        {
            buckets.Add(new List<Transform3D>());
        }

        Vector3 min = waypoints[0];
        Vector3 max = waypoints[0];
        for (int i = 1; i < waypoints.Count; i++)
        {
            min = min.Min(waypoints[i]);
            max = max.Max(waypoints[i]);
        }

        float cellSize = MathF.Max(0.8f, foliageConfig.GridCellSize);
        float maxBand = corridorWidth * 2.15f;
        float trailClearHalf = corridorWidth * foliageConfig.TrailClearFactor;
        float margin = maxBand + 4.0f;

        Vector3 bossCenter = bossCenterOverride ?? waypoints[waypoints.Count - 1];
        int placed = 0;
        for (float x = min.X - margin; x <= max.X + margin && placed < foliageConfig.MaxInstances; x += cellSize)
        {
            for (float z = min.Z - margin; z <= max.Z + margin && placed < foliageConfig.MaxInstances; z += cellSize)
            {
                float jx = x + (float)GD.RandRange(-cellSize * 0.44, cellSize * 0.44);
                float jz = z + (float)GD.RandRange(-cellSize * 0.44, cellSize * 0.44);
                Vector3 pos = new(jx, 0.0f, jz);

                float distToPath = DistanceToMap(pos, waypoints, bossCenter, bossArenaRadius);
                if (distToPath > maxBand || distToPath < trailClearHalf)
                {
                    continue;
                }

                if (GD.Randf() > foliageConfig.DensityKeepChance)
                {
                    continue;
                }

                if (IsInsideObstacle(pos, obstacleZones)
                    || RiverBuilder.IsInsideRiver(pos, rivers, extraMargin: 0.75f)
                    || RiverBuilder.IsNearBridge(pos, rivers, extraMargin: 1.0f))
                {
                    continue;
                }

                int bucketIndex = PickBucket(meshes.Count);
                bool isBush = bucketIndex == meshes.Count - 1 && meshes.Count >= 5;

                float scaleXZ = isBush
                    ? (float)GD.RandRange(0.42, 0.72)
                    : (float)GD.RandRange(1.15, 1.75);
                float scaleY = isBush
                    ? scaleXZ * (float)GD.RandRange(0.75, 0.95)
                    : (float)GD.RandRange(0.42, 0.68);

                float yaw = (float)GD.RandRange(0.0, MathF.Tau);
                Basis basis = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f)).Scaled(new Vector3(scaleXZ, scaleY, scaleXZ));
                buckets[bucketIndex].Add(new Transform3D(basis, pos));
                placed++;
            }
        }

        BuildMultiMeshes(meshes, buckets, windMat);
    }

    public void ScatterForHideout(
        Vector3 hubCenter,
        float hubClearRadius,
        IReadOnlyList<(Vector3 Position, float ClearRadius)> stationPads,
        IReadOnlyList<(Vector3 Position, float Radius)> obstacleZones,
        BiomeFoliageConfig foliageConfig,
        IReadOnlyList<RiverCrossing> rivers,
        float scatterRadius = 30.0f)
    {
        ClearExisting();
        if (!foliageConfig.Enabled || foliageConfig.MaxInstances <= 0)
        {
            return;
        }

        IReadOnlyList<string> assetPaths = foliageConfig.AssetPaths.Count > 0
            ? foliageConfig.AssetPaths
            : DefaultFoliageAssets;

        List<Mesh> meshes = LoadFoliageMeshes(assetPaths);
        if (meshes.Count == 0)
        {
            return;
        }

        ShaderMaterial? windMat = BuildWindMaterial(foliageConfig.GrassTintHex);
        var buckets = new List<List<Transform3D>>(meshes.Count);
        for (int i = 0; i < meshes.Count; i++)
        {
            buckets.Add(new List<Transform3D>());
        }

        float cellSize = MathF.Max(0.95f, foliageConfig.GridCellSize);
        float maxRadiusSq = scatterRadius * scatterRadius;
        Vector2 hub2 = new(hubCenter.X, hubCenter.Z);
        int maxCount = Math.Min(foliageConfig.MaxInstances, 2600);
        int placed = 0;

        for (float x = hubCenter.X - scatterRadius; x <= hubCenter.X + scatterRadius && placed < maxCount; x += cellSize)
        {
            for (float z = hubCenter.Z - scatterRadius; z <= hubCenter.Z + scatterRadius && placed < maxCount; z += cellSize)
            {
                float jx = x + (float)GD.RandRange(-cellSize * 0.44, cellSize * 0.44);
                float jz = z + (float)GD.RandRange(-cellSize * 0.44, cellSize * 0.44);
                Vector3 pos = new(jx, 0.0f, jz);
                Vector2 p2 = new(jx, jz);

                if (p2.DistanceSquaredTo(hub2) > maxRadiusSq)
                {
                    continue;
                }

                if (IsInsideHideoutDirt(p2, hub2, hubClearRadius, stationPads))
                {
                    continue;
                }

                if (GD.Randf() > foliageConfig.DensityKeepChance)
                {
                    continue;
                }

                if (IsInsideObstacle(pos, obstacleZones)
                    || RiverBuilder.IsInsideRiver(pos, rivers, extraMargin: 0.95f))
                {
                    continue;
                }

                AddFoliageTransform(buckets, meshes.Count, pos);
                placed++;
            }
        }

        BuildMultiMeshes(meshes, buckets, windMat);
    }

    private static bool IsInsideHideoutDirt(
        Vector2 p,
        Vector2 hub,
        float hubClearRadius,
        IReadOnlyList<(Vector3 Position, float ClearRadius)> stationPads)
    {
        if (p.DistanceSquaredTo(hub) < hubClearRadius * hubClearRadius)
        {
            return true;
        }

        const float spokeHalfWidth = 1.65f;
        float spokeSq = spokeHalfWidth * spokeHalfWidth;
        for (int i = 0; i < stationPads.Count; i++)
        {
            Vector2 target = new(stationPads[i].Position.X, stationPads[i].Position.Z);
            float padR = stationPads[i].ClearRadius;
            if (p.DistanceSquaredTo(target) < padR * padR)
            {
                return true;
            }

            Vector2 ab = target - hub;
            float lenSq = ab.LengthSquared();
            float t = lenSq < 0.0001f ? 0.0f : Mathf.Clamp((p - hub).Dot(ab) / lenSq, 0.0f, 1.0f);
            if (p.DistanceSquaredTo(hub + ab * t) < spokeSq)
            {
                return true;
            }
        }

        return false;
    }

    private static void AddFoliageTransform(List<List<Transform3D>> buckets, int meshCount, Vector3 pos)
    {
        int bucketIndex = PickBucket(meshCount);
        bool isBush = bucketIndex == meshCount - 1 && meshCount >= 5;

        float scaleXZ = isBush
            ? (float)GD.RandRange(0.42, 0.72)
            : (float)GD.RandRange(1.15, 1.75);
        float scaleY = isBush
            ? scaleXZ * (float)GD.RandRange(0.75, 0.95)
            : (float)GD.RandRange(0.42, 0.68);

        float yaw = (float)GD.RandRange(0.0, MathF.Tau);
        Basis basis = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f)).Scaled(new Vector3(scaleXZ, scaleY, scaleXZ));
        buckets[bucketIndex].Add(new Transform3D(basis, pos));
    }

    private void BuildMultiMeshes(List<Mesh> meshes, List<List<Transform3D>> buckets, ShaderMaterial? windMat)
    {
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

            if (i < 4 && windMat != null)
            {
                instance.MaterialOverride = windMat;
            }

            AddChild(instance);
        }
    }

    private static int PickBucket(int count)
    {
        float roll = GD.Randf();
        if (roll < 0.38f) return 0;
        if (roll < 0.70f) return Math.Min(1, count - 1);
        if (roll < 0.88f) return Math.Min(2, count - 1);
        if (roll < 0.94f) return Math.Min(3, count - 1);
        return count - 1;
    }

    private static float DistanceToMap(Vector3 pos, IReadOnlyList<Vector3> waypoints, Vector3 bossCenter, float bossArenaRadius)
    {
        Vector2 p = new(pos.X, pos.Z);
        float minSq = float.MaxValue;

        for (int i = 0; i < waypoints.Count - 1; i++)
        {
            Vector2 a = new(waypoints[i].X, waypoints[i].Z);
            Vector2 b = new(waypoints[i + 1].X, waypoints[i + 1].Z);
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            float t = lenSq < 0.0001f ? 0.0f : Mathf.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f);
            float dSq = p.DistanceSquaredTo(a + ab * t);
            if (dSq < minSq)
            {
                minSq = dSq;
            }
        }

        float bossDist = p.DistanceTo(new Vector2(bossCenter.X, bossCenter.Z)) - bossArenaRadius * 0.62f;
        return MathF.Min(MathF.Sqrt(minSq), MathF.Max(0.0f, bossDist));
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

    private static ShaderMaterial? BuildWindMaterial(string tintHex)
    {
        Shader? shader = ResourceLoader.Load<Shader>(WindShaderPath);
        Texture2D? texture = ResourceLoader.Load<Texture2D>(ForestTexturePath);
        if (shader == null || texture == null)
        {
            return null;
        }

        var mat = new ShaderMaterial { Shader = shader };
        mat.SetShaderParameter("albedo_texture", texture);
        mat.SetShaderParameter("color_tint", Color.FromHtml(tintHex));
        return mat;
    }

    private static List<Mesh> LoadFoliageMeshes(IReadOnlyList<string> assetPaths)
    {
        var meshes = new List<Mesh>(assetPaths.Count);
        for (int i = 0; i < assetPaths.Count; i++)
        {
            PackedScene? scene = ResourceLoader.Load<PackedScene>(assetPaths[i]);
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
