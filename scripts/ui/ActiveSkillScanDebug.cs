using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Entities;

namespace LetTheDeadManTalk.UI;

public partial class ActiveSkillScanDebug : MeshInstance3D
{
    private const int ArcSegments = 32;
    private const float GroundY = 0.10f;

    private Player _player = null!;
    private ImmediateMesh _mesh = null!;
    private readonly List<(SkillDefinition Def, bool IsReady)> _scanBuffer = new();

    public static ActiveSkillScanDebug Create(Player player)
    {
        var mesh = new ImmediateMesh();
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            NoDepthTest = true
        };

        return new ActiveSkillScanDebug
        {
            Name = "ActiveSkillScanDebug",
            TopLevel = true,
            CastShadow = ShadowCastingSetting.Off,
            Mesh = mesh,
            MaterialOverride = mat,
            _player = player,
            _mesh = mesh,
            Visible = false
        };
    }

    public override void _Process(double delta)
    {
        if (!DebugTestState.HasAnyObservedHitboxSkill || _player == null || !IsInstanceValid(_player) || _player.IsDead)
        {
            if (Visible)
            {
                _mesh.ClearSurfaces();
                Visible = false;
            }
            return;
        }

        Visible = true;
        _player.Skills.FillActiveScanSpecs(_scanBuffer);
        _mesh.ClearSurfaces();
        if (_scanBuffer.Count == 0)
        {
            return;
        }

        Vector3 origin = new(_player.GlobalPosition.X, GroundY, _player.GlobalPosition.Z);
        Vector3 forward = -_player.GlobalTransform.Basis.Z;
        forward.Y = 0.0f;
        forward = forward.LengthSquared() > 0.0001f ? forward.Normalized() : Vector3.Forward;
        float baseYaw = MathF.Atan2(forward.X, forward.Z);

        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        for (int i = 0; i < _scanBuffer.Count; i++)
        {
            (SkillDefinition def, bool isReady) = _scanBuffer[i];
            Color color = PickSkillColor(def);
            color.A = isReady ? 0.90f : 0.28f;

            bool hasAreaScan = def.ActivationConditions.MinTargetsByRarity != null
                && def.ActivationConditions.MinTargetsByRarity.Count > 0;

            if (hasAreaScan)
            {
                DrawSectorOutline(origin, baseYaw, def.Radius, def.ActivationConeAngleDeg, color);
            }
            else if (def.ActivationConditions.MaxRange > 0.1f)
            {
                // Range-based movement skills: show min..max activation ring around the player.
                DrawSectorOutline(origin, baseYaw, def.ActivationConditions.MaxRange, 360.0f, color);
                if (def.ActivationConditions.MinRange > 0.1f)
                {
                    Color inner = color;
                    inner.A *= 0.45f;
                    DrawSectorOutline(origin, baseYaw, def.ActivationConditions.MinRange, 360.0f, inner);
                }

                // Also show impact AoE arc/circle (Shield Charge 1.5m 180-deg from player, Leap 4m 360-deg at target).
                if (def is ShieldAttackSkillDefinition chargeDef)
                {
                    DrawSectorOutline(origin, baseYaw, chargeDef.Radius, chargeDef.ConeAngleDeg, color);
                }
                else if (def is LeapSkillDefinition leapDef)
                {
                    (Vector3 impactCenter, float impactYaw) = ResolveImpactPreview(origin, forward, baseYaw, def.ActivationConditions.MinRange);
                    DrawSectorOutline(impactCenter, impactYaw, leapDef.Radius, 360.0f, color);
                }
            }
        }
        _mesh.SurfaceEnd();
    }

    private (Vector3 Center, float Yaw) ResolveImpactPreview(Vector3 playerOrigin, Vector3 playerForward, float playerYaw, float fallbackDist)
    {
        Enemy? target = _player.CurrentTarget;
        if (target != null && IsInstanceValid(target) && target.IsAlive)
        {
            Vector3 center = new(target.GlobalPosition.X, GroundY, target.GlobalPosition.Z);
            Vector3 dir = center - playerOrigin;
            dir.Y = 0.0f;
            float yaw = dir.LengthSquared() > 0.0001f ? MathF.Atan2(dir.X, dir.Z) : playerYaw;
            return (center, yaw);
        }

        return (playerOrigin + playerForward * fallbackDist, playerYaw);
    }

    private void DrawSectorOutline(Vector3 origin, float baseYaw, float radius, float coneAngleDeg, Color color)
    {
        bool isFullCircle = coneAngleDeg >= 359.0f;
        float halfRad = isFullCircle ? MathF.PI : Mathf.DegToRad(coneAngleDeg * 0.5f);

        Vector3 prev = Vector3.Zero;
        for (int i = 0; i <= ArcSegments; i++)
        {
            float angle = baseYaw + Mathf.Lerp(-halfRad, halfRad, i / (float)ArcSegments);
            Vector3 pt = origin + new Vector3(MathF.Sin(angle) * radius, 0.0f, MathF.Cos(angle) * radius);

            if (i == 0 && !isFullCircle)
            {
                AddLine(origin, pt, color);
            }
            else if (i > 0)
            {
                AddLine(prev, pt, color);
            }

            if (i == ArcSegments && !isFullCircle)
            {
                AddLine(pt, origin, color);
            }

            prev = pt;
        }
    }

    private void AddLine(Vector3 a, Vector3 b, Color color)
    {
        _mesh.SurfaceSetColor(color);
        _mesh.SurfaceAddVertex(a);
        _mesh.SurfaceSetColor(color);
        _mesh.SurfaceAddVertex(b);
    }

    public static Color PickSkillColor(SkillDefinition skill) => skill switch
    {
        LeapSkillDefinition => Color.FromHtml("#4CE0F5"),
        SpinSkillDefinition => Color.FromHtml("#C472FF"),
        ShieldBashSkillDefinition => Color.FromHtml("#FFD24C"),
        ShieldAttackSkillDefinition => Color.FromHtml("#FF943B"),
        StabSkillDefinition => Color.FromHtml("#FF5CE0"),
        _ => Color.FromHtml("#52F27A")
    };
}
