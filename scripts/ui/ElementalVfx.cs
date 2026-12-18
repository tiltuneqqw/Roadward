using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.UI;

public sealed partial class ElementalVfx : Node3D
{
    private const float CastHeight = 1.15f;

    private float _elapsed;
    private float _duration;
    private float _targetScale = 1.0f;
    private bool _expandRing;
    private readonly List<StandardMaterial3D> _mats = new();
    private readonly List<float> _baseAlphas = new();
    private readonly List<(MeshInstance3D Mesh, Vector3 Vel)> _shards = new();

    public static void SpawnLightningChain(Node parent, IReadOnlyList<Vector3> points)
    {
        if (points == null || points.Count < 2)
        {
            return;
        }

        var vfx = new ElementalVfx { Name = "LightningArcVfx", _duration = 0.22f };
        var boltMat = CreateUnshadedMat(new Color(0.55f, 0.96f, 1.0f, 0.95f));
        var coreMat = CreateUnshadedMat(new Color(0.92f, 0.99f, 1.0f, 0.95f));
        vfx.TrackMaterial(boltMat);
        vfx.TrackMaterial(coreMat);

        var mesh = new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector3 a = new(points[i].X, CastHeight, points[i].Z);
            Vector3 b = new(points[i + 1].X, CastHeight, points[i + 1].Z);
            AddJaggedSegment(mesh, a, b, segments: 5, jitter: 0.24f);
        }
        mesh.SurfaceEnd();

        vfx.AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = boltMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        for (int i = 1; i < points.Count; i++)
        {
            vfx.AddChild(new MeshInstance3D
            {
                Position = new Vector3(points[i].X, CastHeight, points[i].Z),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 8, Rings = 4, Material = coreMat }
            });
        }

        parent.AddChild(vfx);
    }

    public static void SpawnFireSplash(Node parent, Vector3 origin, float radius)
    {
        var vfx = new ElementalVfx
        {
            Name = "FireSplashVfx",
            _duration = 0.28f,
            _targetScale = MathF.Max(0.4f, radius),
            _expandRing = true
        };

        var fillMat = CreateUnshadedMat(new Color(1.0f, 0.42f, 0.14f, 0.46f));
        vfx.TrackMaterial(fillMat);

        vfx.AddChild(new MeshInstance3D
        {
            Position = new Vector3(0.0f, 0.12f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new CylinderMesh
            {
                TopRadius = 1.0f,
                BottomRadius = 1.0f,
                Height = 0.08f,
                RadialSegments = 20,
                Material = fillMat
            }
        });

        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(origin.X, 0.0f, origin.Z);
        vfx.Scale = Vector3.One * 0.25f;
    }

    public static void SpawnEarthImpact(Node parent, Vector3 origin)
    {
        var vfx = new ElementalVfx { Name = "EarthImpactVfx", _duration = 0.26f };
        var rockMat = CreateUnshadedMat(new Color(0.78f, 0.60f, 0.30f, 0.90f));
        vfx.TrackMaterial(rockMat);

        for (int i = 0; i < 6; i++)
        {
            float angle = i * (MathF.Tau / 6.0f) + (float)GD.RandRange(-0.25, 0.25);
            var shard = new MeshInstance3D
            {
                Position = new Vector3(0.0f, 0.5f, 0.0f),
                Rotation = new Vector3(GD.Randf() * 3.0f, GD.Randf() * 3.0f, 0.0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.14f, 0.14f), Material = rockMat }
            };
            vfx.AddChild(shard);
            Vector3 vel = new(MathF.Cos(angle) * 2.8f, (float)GD.RandRange(2.4, 4.0), MathF.Sin(angle) * 2.8f);
            vfx._shards.Add((shard, vel));
        }

        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(origin.X, 0.0f, origin.Z);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;
        float t = Mathf.Clamp(_elapsed / MathF.Max(0.05f, _duration), 0.0f, 1.0f);

        if (_expandRing)
        {
            float s = Mathf.Lerp(0.25f, _targetScale, 1.0f - (1.0f - t) * (1.0f - t));
            Scale = new Vector3(s, 1.0f, s);
        }

        for (int i = 0; i < _shards.Count; i++)
        {
            (MeshInstance3D mesh, Vector3 vel) = _shards[i];
            vel.Y -= 12.0f * dt;
            mesh.Position += vel * dt;
            mesh.Rotation += new Vector3(4.0f * dt, 5.0f * dt, 0.0f);
            _shards[i] = (mesh, vel);
        }

        float fade = 1.0f - t * t;
        for (int i = 0; i < _mats.Count; i++)
        {
            Color c = _mats[i].AlbedoColor;
            c.A = _baseAlphas[i] * fade;
            _mats[i].AlbedoColor = c;
        }

        if (t >= 1.0f)
        {
            QueueFree();
        }
    }

    private void TrackMaterial(StandardMaterial3D mat)
    {
        _mats.Add(mat);
        _baseAlphas.Add(mat.AlbedoColor.A);
    }

    private static void AddJaggedSegment(ImmediateMesh mesh, Vector3 start, Vector3 end, int segments, float jitter)
    {
        Vector3 prev = start;
        for (int i = 1; i <= segments; i++)
        {
            float frac = i / (float)segments;
            Vector3 next = start.Lerp(end, frac);
            if (i < segments)
            {
                next += new Vector3(
                    (float)GD.RandRange(-jitter, jitter),
                    (float)GD.RandRange(-jitter * 0.6f, jitter * 0.6f),
                    (float)GD.RandRange(-jitter, jitter));
            }
            mesh.SurfaceAddVertex(prev);
            mesh.SurfaceAddVertex(next);
            prev = next;
        }
    }

    private static StandardMaterial3D CreateUnshadedMat(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        NoDepthTest = true,
        AlbedoColor = color
    };
}
