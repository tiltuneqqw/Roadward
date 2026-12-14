using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.UI;

public partial class PhysicalSkillVfx : Node3D
{
    private enum EffectMode { CleaveSlash, SpinSlash, ShieldBash, StabDash, LeapImpact, BurstOnly }

    private struct DebrisParticle
    {
        public MeshInstance3D Mesh;
        public Vector3 Velocity;
        public float Gravity;
    }

    private const int ArcSegments = 26;
    private const int RingSegments = 32;

    private EffectMode _mode;
    private float _elapsed;
    private float _meshDuration;
    private float _particleDuration;
    private float _maxRadius;
    private float _bandWidth;
    private float _coneHalfRad = Mathf.Pi * 0.5f;

    private ImmediateMesh? _dynamicMesh;
    private readonly List<DebrisParticle> _particles = new();

    public static void SpawnCleave(Node parent, Vector3 origin, Vector3 forward, float radius)
    {
        Vector3 dir = forward;
        dir.Y = 0.0f;
        dir = dir.LengthSquared() < 0.0001f ? Vector3.Forward : dir.Normalized();
        float yaw = MathF.Atan2(dir.X, dir.Z);

        var vfx = new PhysicalSkillVfx
        {
            Name = "CleaveVfx",
            _mode = EffectMode.CleaveSlash,
            _meshDuration = 0.30f,
            _particleDuration = 0.34f,
            _maxRadius = radius,
            _bandWidth = 1.05f
        };

        vfx.AttachDynamicMesh(new Vector3(0.0f, yaw, 0.08f));
        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(origin.X, 1.05f, origin.Z);

        vfx.SpawnArcSparks(yaw, radius, count: 14);
        vfx.RebuildCleaveSlash(0.06f);
    }

    public static void SpawnSpinSlash(Node parent, Vector3 origin, float startYaw, float radius, float duration)
    {
        float meshDur = Mathf.Clamp(duration, 0.20f, 0.45f);
        var vfx = new PhysicalSkillVfx
        {
            Name = "SpinSlashVfx",
            _mode = EffectMode.SpinSlash,
            _meshDuration = meshDur,
            _particleDuration = meshDur + 0.12f,
            _maxRadius = radius,
            _bandWidth = 0.95f
        };

        vfx.AttachDynamicMesh(new Vector3(0.0f, startYaw, 0.05f));
        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(origin.X, 1.05f, origin.Z);

        vfx.SpawnRadialBurst(count: 10, minSpeed: 2.8f, maxSpeed: 5.2f, upBoost: 1.8f, crimsonRatio: 0.85f);
        vfx.RebuildSpinSlash(0.06f);
    }

    public static void SpawnShieldBash(Node parent, Vector3 impactOrigin, Vector3 forward, float radius, float coneAngleDeg = 180.0f)
    {
        Vector3 dir = forward;
        dir.Y = 0.0f;
        dir = dir.LengthSquared() < 0.0001f ? Vector3.Forward : dir.Normalized();
        float yaw = MathF.Atan2(dir.X, dir.Z);

        var vfx = new PhysicalSkillVfx
        {
            Name = "ShieldBashVfx",
            _mode = EffectMode.ShieldBash,
            _meshDuration = 0.28f,
            _particleDuration = 0.34f,
            _maxRadius = radius,
            _bandWidth = 0.65f,
            _coneHalfRad = Mathf.DegToRad(Mathf.Clamp(coneAngleDeg, 20.0f, 360.0f) * 0.5f)
        };

        vfx.AttachDynamicMesh(new Vector3(0.0f, yaw, 0.0f));
        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(impactOrigin.X, 0.95f, impactOrigin.Z);

        vfx.SpawnArcSparks(yaw, radius, count: 14);
        vfx.RebuildShieldBashCone(0.06f);
    }

    public static void SpawnStabDash(Node parent, Vector3 startPos, Vector3 endPos)
    {
        Vector3 delta = endPos - startPos;
        delta.Y = 0.0f;
        float length = MathF.Max(0.4f, delta.Length());
        Vector3 dir = delta.LengthSquared() > 0.0001f ? delta / length : Vector3.Forward;
        float yaw = MathF.Atan2(dir.X, dir.Z);

        var vfx = new PhysicalSkillVfx
        {
            Name = "StabDashVfx",
            _mode = EffectMode.StabDash,
            _meshDuration = 0.24f,
            _particleDuration = 0.30f,
            _maxRadius = length,
            _bandWidth = 0.42f
        };

        vfx.AttachDynamicMesh(new Vector3(0.0f, yaw, 0.0f));
        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(startPos.X, 1.05f, startPos.Z);

        vfx.RebuildStabThrust(0.06f);
    }

    public static void SpawnStabImpact(Node parent, Vector3 impactPos)
    {
        var vfx = new PhysicalSkillVfx
        {
            Name = "StabImpactVfx",
            _mode = EffectMode.BurstOnly,
            _meshDuration = 0.0f,
            _particleDuration = 0.28f
        };

        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(impactPos.X, 1.05f, impactPos.Z);
        vfx.SpawnRadialBurst(count: 12, minSpeed: 3.0f, maxSpeed: 6.2f, upBoost: 2.2f, crimsonRatio: 0.85f);
    }

    public static void SpawnLeapTakeoff(Node parent, Vector3 takeoffPos)
    {
        var vfx = new PhysicalSkillVfx
        {
            Name = "LeapTakeoffVfx",
            _mode = EffectMode.BurstOnly,
            _meshDuration = 0.0f,
            _particleDuration = 0.28f
        };

        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(takeoffPos.X, 0.20f, takeoffPos.Z);
        vfx.SpawnRadialBurst(count: 8, minSpeed: 2.0f, maxSpeed: 4.0f, upBoost: 2.2f, crimsonRatio: 0.55f);
    }

    public static void SpawnLeapImpact(Node parent, Vector3 landingPos, float radius)
    {
        var vfx = new PhysicalSkillVfx
        {
            Name = "LeapImpactVfx",
            _mode = EffectMode.LeapImpact,
            _meshDuration = 0.36f,
            _particleDuration = 0.42f,
            _maxRadius = radius,
            _bandWidth = 0.72f
        };

        vfx.AttachDynamicMesh(Vector3.Zero);
        parent.AddChild(vfx);
        vfx.GlobalPosition = new Vector3(landingPos.X, 0.16f, landingPos.Z);

        vfx.SpawnRadialBurst(count: 18, minSpeed: 3.4f, maxSpeed: 7.4f, upBoost: 4.2f, crimsonRatio: 0.65f);
        vfx.RebuildShockwaveRing(0.05f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;

        if (_dynamicMesh != null && _meshDuration > 0.0f)
        {
            float meshT = Mathf.Clamp(_elapsed / _meshDuration, 0.0f, 1.0f);
            if (meshT < 1.0f)
            {
                if (_mode == EffectMode.CleaveSlash) RebuildCleaveSlash(meshT);
                else if (_mode == EffectMode.SpinSlash) RebuildSpinSlash(meshT);
                else if (_mode == EffectMode.ShieldBash) RebuildShieldBashCone(meshT);
                else if (_mode == EffectMode.StabDash) RebuildStabThrust(meshT);
                else if (_mode == EffectMode.LeapImpact) RebuildShockwaveRing(meshT);
            }
            else
            {
                _dynamicMesh.ClearSurfaces();
            }
        }

        float partT = _particleDuration > 0.0f ? Mathf.Clamp(_elapsed / _particleDuration, 0.0f, 1.0f) : 1.0f;
        UpdateParticles(dt, partT);

        if (_elapsed >= MathF.Max(_meshDuration, _particleDuration))
        {
            QueueFree();
        }
    }

    private void AttachDynamicMesh(Vector3 localRotation)
    {
        _dynamicMesh = new ImmediateMesh();
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        AddChild(new MeshInstance3D
        {
            Name = "DynamicEffectMesh",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = _dynamicMesh,
            MaterialOverride = mat,
            Rotation = localRotation
        });
    }

    private void RebuildCleaveSlash(float t)
    {
        if (_dynamicMesh == null) return;
        _dynamicMesh.ClearSurfaces();

        float headFrac = 1.0f - (1.0f - t) * (1.0f - t) * (1.0f - t);
        float tailFrac = Mathf.Clamp((t - 0.14f) / 0.86f, 0.0f, 1.0f);
        tailFrac *= tailFrac;
        if (headFrac - tailFrac <= 0.02f) return;

        float fadeOut = 1.0f - Mathf.Clamp((t - 0.48f) / 0.52f, 0.0f, 1.0f);
        float halfSpan = Mathf.Pi * 0.52f; // ~185 deg bold horizontal sweep.

        Color headCol = new(2.5f, 0.42f, 0.30f, 0.96f);
        Color tailCol = new(1.2f, 0.06f, 0.08f, 0.0f);

        _dynamicMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i <= ArcSegments; i++)
        {
            float segFrac = i / (float)ArcSegments;
            float along = Mathf.Lerp(tailFrac, headFrac, segFrac);
            float angle = Mathf.Lerp(-halfSpan, halfSpan, along);

            float envelope = Mathf.Sin(segFrac * Mathf.Pi);
            float innerR = Mathf.Max(0.25f, _maxRadius - _bandWidth * (0.20f + 0.80f * envelope));

            float s = MathF.Sin(angle);
            float c = MathF.Cos(angle);
            Vector3 outerPos = new(s * _maxRadius, 0.0f, c * _maxRadius);
            Vector3 innerPos = new(s * innerR, 0.0f, c * innerR);

            Color outerCol = tailCol.Lerp(headCol, segFrac);
            outerCol.A = headCol.A * segFrac * fadeOut;

            Color innerCol = outerCol;
            innerCol.A *= 0.16f;

            _dynamicMesh.SurfaceSetColor(innerCol);
            _dynamicMesh.SurfaceAddVertex(innerPos);
            _dynamicMesh.SurfaceSetColor(outerCol);
            _dynamicMesh.SurfaceAddVertex(outerPos);
        }
        _dynamicMesh.SurfaceEnd();
    }

    private void RebuildSpinSlash(float t)
    {
        if (_dynamicMesh == null) return;
        _dynamicMesh.ClearSurfaces();

        // Sweep a full 360-degree crimson crescent following the spinning character.
        float headAngle = t * MathF.Tau;
        float tailAngle = MathF.Max(0.0f, headAngle - MathF.Tau * 0.62f);
        if (headAngle - tailAngle <= 0.05f) return;

        float fadeOut = 1.0f - Mathf.Clamp((t - 0.65f) / 0.35f, 0.0f, 1.0f);
        Color headCol = new(2.6f, 0.44f, 0.30f, 0.95f);
        Color tailCol = new(1.2f, 0.06f, 0.08f, 0.0f);

        _dynamicMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i <= RingSegments; i++)
        {
            float segFrac = i / (float)RingSegments;
            float angle = Mathf.Lerp(tailAngle, headAngle, segFrac);
            float envelope = Mathf.Sin(segFrac * Mathf.Pi);
            float innerR = Mathf.Max(0.28f, _maxRadius - _bandWidth * (0.22f + 0.78f * envelope));

            float s = MathF.Sin(angle);
            float c = MathF.Cos(angle);
            Vector3 outerPos = new(s * _maxRadius, 0.0f, c * _maxRadius);
            Vector3 innerPos = new(s * innerR, 0.0f, c * innerR);

            Color outerCol = tailCol.Lerp(headCol, segFrac);
            outerCol.A = headCol.A * segFrac * fadeOut;
            Color innerCol = outerCol;
            innerCol.A *= 0.16f;

            _dynamicMesh.SurfaceSetColor(innerCol);
            _dynamicMesh.SurfaceAddVertex(innerPos);
            _dynamicMesh.SurfaceSetColor(outerCol);
            _dynamicMesh.SurfaceAddVertex(outerPos);
        }
        _dynamicMesh.SurfaceEnd();
    }

    private void RebuildShieldBashCone(float t)
    {
        if (_dynamicMesh == null) return;
        _dynamicMesh.ClearSurfaces();

        float easeOut = 1.0f - (1.0f - t) * (1.0f - t);
        float outerR = Mathf.Lerp(0.35f, _maxRadius, easeOut);
        float innerR = Mathf.Max(0.08f, outerR - _bandWidth * (1.0f - t * 0.45f));
        float alpha = (1.0f - t) * (1.0f - t * 0.25f) * 0.94f;

        Color outerCol = new(2.5f, 1.45f, 0.35f, alpha);
        Color innerCol = new(1.8f, 0.36f, 0.16f, alpha * 0.14f);
        float halfSpan = _coneHalfRad;

        _dynamicMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i <= ArcSegments; i++)
        {
            float segFrac = i / (float)ArcSegments;
            float angle = Mathf.Lerp(-halfSpan, halfSpan, segFrac);
            float s = MathF.Sin(angle);
            float c = MathF.Cos(angle);

            _dynamicMesh.SurfaceSetColor(innerCol);
            _dynamicMesh.SurfaceAddVertex(new Vector3(s * innerR, 0.0f, c * innerR));
            _dynamicMesh.SurfaceSetColor(outerCol);
            _dynamicMesh.SurfaceAddVertex(new Vector3(s * outerR, 0.12f * (1.0f - t), c * outerR));
        }
        _dynamicMesh.SurfaceEnd();
    }

    private void RebuildStabThrust(float t)
    {
        if (_dynamicMesh == null) return;
        _dynamicMesh.ClearSurfaces();

        float alpha = (1.0f - t) * 0.92f;
        float halfW = _bandWidth * 0.5f * (1.0f - t * 0.55f);
        float tipZ = _maxRadius + 0.45f;

        Color tailCol = new(1.6f, 0.18f, 0.14f, 0.0f);
        Color midCol = new(2.6f, 0.45f, 0.30f, alpha);
        Color tipCol = new(3.2f, 0.95f, 0.72f, alpha);

        _dynamicMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        _dynamicMesh.SurfaceSetColor(tailCol);
        _dynamicMesh.SurfaceAddVertex(new Vector3(-halfW * 0.6f, 0.0f, 0.0f));
        _dynamicMesh.SurfaceSetColor(tailCol);
        _dynamicMesh.SurfaceAddVertex(new Vector3(halfW * 0.6f, 0.0f, 0.0f));

        _dynamicMesh.SurfaceSetColor(midCol);
        _dynamicMesh.SurfaceAddVertex(new Vector3(-halfW, 0.0f, _maxRadius * 0.72f));
        _dynamicMesh.SurfaceSetColor(midCol);
        _dynamicMesh.SurfaceAddVertex(new Vector3(halfW, 0.0f, _maxRadius * 0.72f));

        _dynamicMesh.SurfaceSetColor(tipCol);
        _dynamicMesh.SurfaceAddVertex(new Vector3(0.0f, 0.0f, tipZ));
        _dynamicMesh.SurfaceSetColor(tipCol);
        _dynamicMesh.SurfaceAddVertex(new Vector3(0.0f, 0.0f, tipZ));
        _dynamicMesh.SurfaceEnd();
    }

    private void RebuildShockwaveRing(float t)
    {
        if (_dynamicMesh == null) return;
        _dynamicMesh.ClearSurfaces();

        float easeOut = 1.0f - (1.0f - t) * (1.0f - t);
        float outerR = Mathf.Lerp(0.65f, _maxRadius, easeOut);
        float thickness = _bandWidth * (1.0f - t * 0.55f);
        float innerR = Mathf.Max(0.10f, outerR - thickness);
        float alpha = (1.0f - t) * (1.0f - t * 0.35f) * 0.92f;

        Color outerCol = new(2.4f, 0.30f, 0.22f, alpha);
        Color innerCol = new(1.4f, 0.08f, 0.08f, alpha * 0.12f);

        _dynamicMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i <= RingSegments; i++)
        {
            float angle = (i / (float)RingSegments) * MathF.Tau;
            float s = MathF.Sin(angle);
            float c = MathF.Cos(angle);

            // Slight vertical lip on the outer edge for 3D punch.
            Vector3 innerPos = new(s * innerR, 0.0f, c * innerR);
            Vector3 outerPos = new(s * outerR, 0.18f * (1.0f - t), c * outerR);

            _dynamicMesh.SurfaceSetColor(innerCol);
            _dynamicMesh.SurfaceAddVertex(innerPos);
            _dynamicMesh.SurfaceSetColor(outerCol);
            _dynamicMesh.SurfaceAddVertex(outerPos);
        }
        _dynamicMesh.SurfaceEnd();
    }

    private void SpawnArcSparks(float centerYaw, float radius, int count)
    {
        StandardMaterial3D crimsonMat = CreateUnshadedMat(new Color(1.0f, 0.28f, 0.20f), emission: 2.8f);
        var sparkMesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 0.26f), Material = crimsonMat };

        for (int i = 0; i < count; i++)
        {
            float angle = centerYaw + (float)GD.RandRange(-Mathf.Pi * 0.48, Mathf.Pi * 0.48);
            float r = (float)GD.RandRange(radius * 0.45, radius * 0.95);
            Vector3 spawnLocal = new(MathF.Sin(angle) * r, (float)GD.RandRange(-0.15, 0.25), MathF.Cos(angle) * r);
            float speed = (float)GD.RandRange(3.2, 6.2);
            Vector3 vel = new(MathF.Sin(angle) * speed, (float)GD.RandRange(1.0, 3.0), MathF.Cos(angle) * speed);

            var mesh = new MeshInstance3D
            {
                Position = spawnLocal,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = sparkMesh,
                Rotation = new Vector3(0.0f, angle, 0.0f)
            };
            AddChild(mesh);
            _particles.Add(new DebrisParticle { Mesh = mesh, Velocity = vel, Gravity = 9.0f });
        }
    }

    private void SpawnRadialBurst(int count, float minSpeed, float maxSpeed, float upBoost, float crimsonRatio)
    {
        StandardMaterial3D crimsonMat = CreateUnshadedMat(new Color(1.0f, 0.24f, 0.18f), emission: 2.8f);
        StandardMaterial3D dustMat = CreateUnshadedMat(new Color(0.58f, 0.46f, 0.34f), emission: 0.0f);

        var sparkMesh = new BoxMesh { Size = new Vector3(0.09f, 0.09f, 0.28f), Material = crimsonMat };
        var chunkMesh = new BoxMesh { Size = new Vector3(0.14f, 0.14f, 0.14f), Material = dustMat };

        for (int i = 0; i < count; i++)
        {
            bool isCrimson = GD.Randf() < crimsonRatio;
            float angle = (float)GD.RandRange(0.0, MathF.Tau);
            float speed = (float)GD.RandRange(minSpeed, maxSpeed);
            Vector3 vel = new(
                MathF.Sin(angle) * speed,
                (float)GD.RandRange(upBoost * 0.45f, upBoost),
                MathF.Cos(angle) * speed
            );

            var mesh = new MeshInstance3D
            {
                Position = new Vector3(MathF.Sin(angle) * 0.35f, 0.05f, MathF.Cos(angle) * 0.35f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = isCrimson ? sparkMesh : chunkMesh,
                Rotation = new Vector3(0.0f, angle, 0.0f)
            };
            AddChild(mesh);
            _particles.Add(new DebrisParticle { Mesh = mesh, Velocity = vel, Gravity = isCrimson ? 9.5f : 13.0f });
        }
    }

    private void UpdateParticles(float dt, float t)
    {
        float scale = Mathf.Max(0.01f, 1.0f - t * t);
        for (int i = 0; i < _particles.Count; i++)
        {
            DebrisParticle p = _particles[i];
            p.Velocity.Y -= p.Gravity * dt;
            p.Mesh.Position += p.Velocity * dt;
            p.Mesh.Scale = Vector3.One * scale;
            _particles[i] = p;
        }
    }

    private static StandardMaterial3D CreateUnshadedMat(Color color, float emission)
    {
        return new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = color,
            EmissionEnabled = emission > 0.01f,
            Emission = color,
            EmissionEnergyMultiplier = emission
        };
    }
}
