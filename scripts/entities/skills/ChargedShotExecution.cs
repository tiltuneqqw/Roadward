using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed class ChargedShotExecution : ISkillExecution
{
    private readonly ChargedShotSkillDefinition _def;
    private readonly Enemy _target;
    private readonly float _chargeDuration;
    private readonly bool _allowMove;
    private float _elapsed;
    private bool _switchedToAimIdle;
    private Vector3 _lastAimDir;

    private MeshInstance3D? _chargeGlow;
    private StandardMaterial3D? _glowMat;

    public bool AllowsPlayerMovement => _allowMove;

    public ChargedShotExecution(
        ChargedShotSkillDefinition def,
        Player player,
        PlayerBalanceConfig balanceConfig,
        Enemy target)
    {
        _def = def;
        _target = target;

        AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
        _allowMove = agg.NoWindupAndCastWhileMoving;
        float attackSpeed = MathF.Max(0.25f, agg.Weapon.AttackSpeed);
        _chargeDuration = _allowMove ? 0.0f : MathF.Max(0.2f, def.ChargeDuration / attackSpeed);

        Vector3 dir = target.GlobalPosition - player.GlobalPosition;
        dir.Y = 0.0f;
        _lastAimDir = dir.LengthSquared() > 0.0001f ? dir.Normalized() : -player.GlobalTransform.Basis.Z.Normalized();

        FaceDir(player, _lastAimDir);
        if (!_allowMove)
        {
            float drawSpeed = Mathf.Clamp(1.333f / MathF.Max(0.25f, _chargeDuration * 0.55f), 0.7f, 3.0f);
            player.PlayActionAnimation("Ranged_Bow_Draw", drawSpeed, restart: true);
            AttachChargeGlow(player);
        }
    }

    public bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        _elapsed += dt;
        UpdateAimDirection(player);
        FaceDir(player, _lastAimDir);

        float progress = _chargeDuration <= 0.0f ? 1.0f : Mathf.Clamp(_elapsed / _chargeDuration, 0.0f, 1.0f);
        UpdateChargeGlow(progress);

        if (!_switchedToAimIdle && progress >= 0.55f)
        {
            _switchedToAimIdle = true;
            player.PlayActionAnimation("Ranged_Bow_Aiming_Idle", 1.0f);
        }

        if (_elapsed < _chargeDuration)
        {
            return true;
        }

        Fire(player, balanceConfig, controller);
        return false;
    }

    public void Cancel(Player player)
    {
        CleanupGlow();
    }

    private void UpdateAimDirection(Player player)
    {
        if (GodotObject.IsInstanceValid(_target) && _target.IsAlive)
        {
            Vector3 toTarget = _target.GlobalPosition - player.GlobalPosition;
            toTarget.Y = 0.0f;
            if (toTarget.LengthSquared() > 0.0001f)
            {
                _lastAimDir = toTarget.Normalized();
            }
            return;
        }

        float maxRange = player.GetEffectiveProjectileRange();
        float bestDistSq = maxRange * maxRange;
        Enemy? fallback = null;
        foreach (Node node in player.GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy candidate || !GodotObject.IsInstanceValid(candidate) || !candidate.IsAlive)
            {
                continue;
            }

            float dx = candidate.GlobalPosition.X - player.GlobalPosition.X;
            float dz = candidate.GlobalPosition.Z - player.GlobalPosition.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                fallback = candidate;
            }
        }

        if (fallback != null)
        {
            Vector3 toFallback = fallback.GlobalPosition - player.GlobalPosition;
            toFallback.Y = 0.0f;
            if (toFallback.LengthSquared() > 0.0001f)
            {
                _lastAimDir = toFallback.Normalized();
            }
        }
    }

    private void Fire(Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        CleanupGlow();

        AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
        float attackSpeed = MathF.Max(0.25f, agg.Weapon.AttackSpeed);
        player.PlayActionAnimation("Ranged_Bow_Release", Mathf.Clamp(attackSpeed * 1.6f, 1.1f, 3.2f), restart: true);

        float maxRange = player.GetEffectiveProjectileRange();
        float speed = agg.ProjectileSpeed * MathF.Max(0.25f, _def.ProjectileSpeedMultiplier);
        Vector3 muzzleOrigin = player.GlobalPosition + _lastAimDir * 0.5f;

        Node scene = player.GetTree().CurrentScene ?? player.GetParent();
        PlayerProjectile.SpawnPiercingShot(
            scene,
            player,
            balanceConfig,
            muzzleOrigin,
            _lastAimDir,
            speed,
            _def.Radius,
            maxRange,
            _def.DamageMultiplier,
            _def.DisplayName);

        if (DebugTestState.IsHitboxObservedForSkill(_def.Id))
        {
            SkillHitboxDebugVisual.SpawnDashLine(
                scene,
                muzzleOrigin,
                muzzleOrigin + _lastAimDir * maxRange,
                _def.Radius,
                ActiveSkillScanDebug.PickSkillColor(_def));
        }

        controller.TriggerGlobalDelay(attackSpeed);
        player.TriggerAttackRecovery(attackSpeed);
    }

    private void AttachChargeGlow(Player player)
    {
        _glowMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.55f, 0.96f, 1.0f, 0.35f)
        };
        _chargeGlow = new MeshInstance3D
        {
            Name = "ChargedShotGlow",
            Position = new Vector3(0.0f, 1.15f, -0.75f),
            Scale = Vector3.One * 0.35f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh { Radius = 0.25f, Height = 0.5f, RadialSegments = 12, Rings = 8, Material = _glowMat }
        };
        player.AddChild(_chargeGlow);
    }

    private void UpdateChargeGlow(float progress)
    {
        if (_chargeGlow == null || !GodotObject.IsInstanceValid(_chargeGlow) || _glowMat == null)
        {
            return;
        }

        float pulse = 1.0f + 0.14f * MathF.Sin(progress * MathF.Tau * 3.0f);
        _chargeGlow.Scale = Vector3.One * (Mathf.Lerp(0.35f, 1.35f, progress) * pulse);
        Color c = _glowMat.AlbedoColor;
        c.A = Mathf.Lerp(0.30f, 0.90f, progress);
        _glowMat.AlbedoColor = c;
    }

    private void CleanupGlow()
    {
        if (_chargeGlow != null && GodotObject.IsInstanceValid(_chargeGlow))
        {
            _chargeGlow.QueueFree();
        }
        _chargeGlow = null;
        _glowMat = null;
    }

    private static void FaceDir(Player player, Vector3 dir)
    {
        if (dir.LengthSquared() > 0.0001f)
        {
            player.Rotation = new Vector3(0.0f, MathF.Atan2(-dir.X, -dir.Z), 0.0f);
        }
    }
}
