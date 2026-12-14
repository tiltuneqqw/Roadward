using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.UI;

public partial class AttackSlashVfx : Node3D
{
    private const float SlashDuration = 0.26f;
    private const float SparkDuration = 0.30f;
    private const int ArcSegments = 20;

    private struct SparkParticle
    {
        public MeshInstance3D Mesh;
        public Vector3 Velocity;
    }

    private float _elapsed;
    private float _startAngleRad;
    private float _endAngleRad;
    private float _outerRadius;
    private float _bandWidth;
    private Color _headColor;
    private Color _tailColor;

    private ImmediateMesh _slashMesh = null!;
    private readonly List<SparkParticle> _sparks = new();

    public static void SpawnBasicSlash(Node parent, Vector3 attackerPos, Vector3 targetPos, bool isCrit)
    {
        Vector3 dir = targetPos - attackerPos;
        dir.Y = 0.0f;
        dir = dir.LengthSquared() < 0.0001f ? Vector3.Forward : dir.Normalized();

        float yaw = MathF.Atan2(dir.X, dir.Z);
        // Slight organic tilt off pure vertical (~12 deg) so the overhead chop reads crisply from iso camera.
        float rollTilt = (float)GD.RandRange(-0.24, -0.10);

        var vfx = new AttackSlashVfx
        {
            Name = "AttackSlashVfx",
            // Overhead vertical sweep: starts high behind/above shoulder (+118 deg) and chops down to ground (-22 deg).
            _startAngleRad = Mathf.DegToRad(isCrit ? 124.0f : 114.0f),
            _endAngleRad = Mathf.DegToRad(isCrit ? -26.0f : -18.0f),
            _outerRadius = isCrit ? 2.15f : 1.85f,
            _bandWidth = isCrit ? 0.85f : 0.68f,
            // HDR-bright colors (>1.0) so the slash pops clearly and catches soft bloom.
            _headColor = isCrit ? new Color(2.4f, 1.85f, 0.55f, 1.0f) : new Color(1.9f, 1.82f, 1.55f, 0.96f),
            _tailColor = isCrit ? new Color(1.8f, 0.55f, 0.12f, 0.0f) : new Color(1.1f, 0.90f, 0.52f, 0.0f)
        };

        vfx._slashMesh = new ImmediateMesh();
        var slashMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        var slashNode = new MeshInstance3D
        {
            Name = "VerticalSlashArc",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = vfx._slashMesh,
            MaterialOverride = slashMat,
            Rotation = new Vector3(0.0f, yaw, rollTilt)
        };
        vfx.AddChild(slashNode);

        parent.AddChild(vfx);
        // Anchor slightly forward at shoulder height so the vertical arc cleaves directly through the target.
        vfx.GlobalPosition = new Vector3(attackerPos.X, 1.05f, attackerPos.Z) + dir * 0.35f;
        vfx.SpawnHitSparks(targetPos + new Vector3(0.0f, 1.15f, 0.0f), isCrit);
        vfx.RebuildArc(0.08f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;

        float slashT = Mathf.Clamp(_elapsed / SlashDuration, 0.0f, 1.0f);
        if (slashT < 1.0f)
        {
            RebuildArc(slashT);
        }
        else
        {
            _slashMesh.ClearSurfaces();
        }

        float sparkT = Mathf.Clamp(_elapsed / SparkDuration, 0.0f, 1.0f);
        UpdateSparks(dt, sparkT);

        if (_elapsed >= MathF.Max(SlashDuration, SparkDuration))
        {
            QueueFree();
        }
    }

    private void RebuildArc(float t)
    {
        _slashMesh.ClearSurfaces();

        // Fast snappy downward chop; trailing tail catches up smoothly.
        float headFrac = 1.0f - (1.0f - t) * (1.0f - t) * (1.0f - t);
        float tailFrac = Mathf.Clamp((t - 0.16f) / 0.84f, 0.0f, 1.0f);
        tailFrac *= tailFrac;

        if (headFrac - tailFrac <= 0.02f)
        {
            return;
        }

        float fadeOut = 1.0f - Mathf.Clamp((t - 0.50f) / 0.50f, 0.0f, 1.0f);

        _slashMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i <= ArcSegments; i++)
        {
            float segFrac = i / (float)ArcSegments;
            float along = Mathf.Lerp(tailFrac, headFrac, segFrac);
            float elevAngle = Mathf.Lerp(_startAngleRad, _endAngleRad, along);

            float widthEnvelope = Mathf.Sin(segFrac * Mathf.Pi);
            float innerR = _outerRadius - _bandWidth * (0.22f + 0.78f * widthEnvelope);

            // Vertical arc in the local YZ plane (Z = forward toward target, Y = up).
            float cosA = MathF.Cos(elevAngle);
            float sinA = MathF.Sin(elevAngle);
            Vector3 outerPos = new(0.0f, sinA * _outerRadius, cosA * _outerRadius);
            Vector3 innerPos = new(0.0f, sinA * innerR, cosA * innerR);

            Color outerCol = _tailColor.Lerp(_headColor, segFrac);
            outerCol.A = _headColor.A * segFrac * fadeOut;

            Color innerCol = outerCol;
            innerCol.A *= 0.22f;

            _slashMesh.SurfaceSetColor(innerCol);
            _slashMesh.SurfaceAddVertex(innerPos);
            _slashMesh.SurfaceSetColor(outerCol);
            _slashMesh.SurfaceAddVertex(outerPos);
        }
        _slashMesh.SurfaceEnd();
    }

    private void SpawnHitSparks(Vector3 hitWorldPos, bool isCrit)
    {
        int count = isCrit ? 12 : 8;
        Vector3 localHit = hitWorldPos - GlobalPosition;

        Color sparkBase = isCrit ? new Color(1.0f, 0.78f, 0.25f) : new Color(1.0f, 0.94f, 0.72f);
        var sparkMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = sparkBase,
            EmissionEnabled = true,
            Emission = sparkBase,
            EmissionEnergyMultiplier = isCrit ? 3.2f : 2.2f
        };

        float size = isCrit ? 0.10f : 0.075f;
        var boxMesh = new BoxMesh { Size = new Vector3(size, size, size * 2.8f), Material = sparkMat };

        for (int i = 0; i < count; i++)
        {
            float angle = (float)GD.RandRange(0.0, MathF.Tau);
            float speed = (float)GD.RandRange(isCrit ? 3.6 : 2.6, isCrit ? 6.8 : 4.8);
            Vector3 vel = new(
                MathF.Cos(angle) * speed,
                (float)GD.RandRange(1.2, 3.6),
                MathF.Sin(angle) * speed
            );

            var mesh = new MeshInstance3D
            {
                Position = localHit,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = boxMesh,
                Rotation = new Vector3(0.0f, MathF.Atan2(vel.X, vel.Z), 0.0f)
            };
            AddChild(mesh);
            _sparks.Add(new SparkParticle { Mesh = mesh, Velocity = vel });
        }
    }

    private void UpdateSparks(float dt, float t)
    {
        float scale = Mathf.Max(0.01f, 1.0f - t * t);
        for (int i = 0; i < _sparks.Count; i++)
        {
            SparkParticle p = _sparks[i];
            p.Velocity.Y -= 10.0f * dt;
            p.Mesh.Position += p.Velocity * dt;
            p.Mesh.Scale = Vector3.One * scale;
            _sparks[i] = p;
        }
    }
}
