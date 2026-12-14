using System;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Entities;

public partial class EnemyProjectile : Node3D
{
    private const float Speed = 11.5f;
    private const float MaxLifetime = 2.6f;
    private const float HitRadius = 0.72f;

    private Player? _target;
    private Vector3 _fallbackDir;
    private int _damage;
    private string _sourceName = string.Empty;
    private DamageType _damageType = DamageType.Physical;
    private float _elapsed;

    public static void Spawn(
        Node parent,
        Vector3 spawnPosition,
        Player target,
        int damage,
        string sourceName,
        DamageType damageType,
        string modelPath,
        Color accentColor)
    {
        var proj = new EnemyProjectile
        {
            Name = "EnemyProjectile",
            _target = target,
            _damage = damage,
            _sourceName = sourceName,
            _damageType = damageType
        };

        Vector3 aimPoint = target.GlobalPosition + new Vector3(0.0f, 1.1f, 0.0f);
        Vector3 dir = aimPoint - spawnPosition;
        proj._fallbackDir = dir.LengthSquared() > 0.001f ? dir.Normalized() : Vector3.Forward;

        if (TryAttachModel(proj, modelPath))
        {
            AttachStreak(proj, accentColor, length: 0.75f, thickness: 0.055f, offsetZ: -0.45f);
        }
        else
        {
            AttachMagicOrb(proj, accentColor);
            AttachStreak(proj, accentColor, length: 0.65f, thickness: 0.11f, offsetZ: -0.35f);
        }

        parent.AddChild(proj);
        proj.GlobalPosition = spawnPosition;
        proj.OrientAlong(proj._fallbackDir);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;
        if (_elapsed >= MaxLifetime)
        {
            QueueFree();
            return;
        }

        Vector3 moveDir = _fallbackDir;
        if (_target != null && IsInstanceValid(_target) && !_target.IsDead)
        {
            Vector3 targetPoint = _target.GlobalPosition + new Vector3(0.0f, 1.1f, 0.0f);
            Vector3 toTarget = targetPoint - GlobalPosition;
            float dist = toTarget.Length();

            if (dist <= HitRadius)
            {
                _target.TakeDamage(_damage, _sourceName, _damageType);
                QueueFree();
                return;
            }

            moveDir = toTarget / dist;
            _fallbackDir = moveDir;
        }

        GlobalPosition += moveDir * Speed * dt;
        OrientAlong(moveDir);
    }

    private void OrientAlong(Vector3 direction)
    {
        if (direction.LengthSquared() < 0.0001f)
        {
            return;
        }

        float yaw = MathF.Atan2(direction.X, direction.Z);
        Rotation = new Vector3(0.0f, yaw, 0.0f);
    }

    private static bool TryAttachModel(EnemyProjectile proj, string modelPath)
    {
        if (string.IsNullOrWhiteSpace(modelPath))
        {
            return false;
        }

        PackedScene? scene = ResourceLoader.Load<PackedScene>(modelPath);
        if (scene?.Instantiate() is not Node3D model)
        {
            return false;
        }

        model.Scale = Vector3.One * 1.85f;
        proj.AddChild(model);
        return true;
    }

    private static void AttachMagicOrb(EnemyProjectile proj, Color color)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 2.0f,
            Roughness = 0.2f
        };

        proj.AddChild(new MeshInstance3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 10, Rings = 6, Material = mat }
        });
    }

    private static void AttachStreak(EnemyProjectile proj, Color color, float length, float thickness, float offsetZ)
    {
        Color streakColor = color;
        streakColor.A = 0.72f;

        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = streakColor
        };

        proj.AddChild(new MeshInstance3D
        {
            Position = new Vector3(0.0f, 0.0f, offsetZ),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new BoxMesh { Size = new Vector3(thickness, thickness, length), Material = mat }
        });
    }
}
