using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed class StabSkillExecution : ISkillExecution
{
    private enum Phase { Windup, Dash }

    private readonly StabSkillDefinition _def;
    private readonly Enemy _target;

    private Phase _phase = Phase.Windup;
    private float _windupRemaining;
    private Vector3 _dashStart;
    private Vector3 _dashEnd;
    private float _dashDuration;
    private float _dashElapsed;

    public StabSkillExecution(
        StabSkillDefinition def,
        Player player,
        PlayerBalanceConfig balanceConfig,
        Enemy target)
    {
        _def = def;
        _target = target;

        AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
        float skillSpeedMult = MathF.Max(0.25f, 1.0f + agg.MovementSkillSpeedBonusPercent / 100.0f);
        float attackSpeed = MathF.Max(0.1f, agg.Weapon.AttackSpeed);
        _windupRemaining = agg.NoWindupAndCastWhileMoving
            ? 0.0f
            : MathF.Max(0.0f, def.WindupSeconds / (attackSpeed * skillSpeedMult));

        FaceTarget(player);
        if (_windupRemaining > 0.01f)
        {
            player.PlayActionAnimation("Crouching", 1.0f, restart: true);
        }
        else
        {
            BeginDash(player, balanceConfig);
        }
    }

    public bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        if (_phase == Phase.Windup)
        {
            FaceTarget(player);
            _windupRemaining -= dt;
            if (_windupRemaining > 0.0f)
            {
                return true;
            }

            if (!GodotObject.IsInstanceValid(_target) || !_target.IsAlive)
            {
                return false;
            }

            BeginDash(player, balanceConfig);
            return true;
        }

        _dashElapsed += dt;
        float t = Mathf.Clamp(_dashElapsed / _dashDuration, 0.0f, 1.0f);
        float easeOut = 1.0f - (1.0f - t) * (1.0f - t);
        player.GlobalPosition = _dashStart.Lerp(_dashEnd, easeOut);

        if (t < 1.0f)
        {
            return true;
        }

        player.GlobalPosition = _dashEnd;
        ResolveStabImpact(player, balanceConfig, controller);
        return false;
    }

    public void Cancel(Player player)
    {
        player.GlobalPosition = new Vector3(player.GlobalPosition.X, 0.0f, player.GlobalPosition.Z);
    }

    private void BeginDash(Player player, PlayerBalanceConfig balanceConfig)
    {
        _phase = Phase.Dash;
        _dashElapsed = 0.0f;

        _dashStart = new Vector3(player.GlobalPosition.X, 0.0f, player.GlobalPosition.Z);
        Vector3 targetPos = GodotObject.IsInstanceValid(_target)
            ? new Vector3(_target.GlobalPosition.X, 0.0f, _target.GlobalPosition.Z)
            : _dashStart - player.GlobalTransform.Basis.Z * 2.5f;

        Vector3 toTarget = targetPos - _dashStart;
        float dist = toTarget.Length();
        float stopOffset = Player.CollisionRadius + (GodotObject.IsInstanceValid(_target) ? _target.CollisionRadius : 0.45f) + 0.22f;

        _dashEnd = dist > stopOffset + 0.1f
            ? targetPos - (toTarget / dist) * stopOffset
            : targetPos;

        // Very fast dash scaled by effective MoveSpeed and Movement Skill Speed bonuses.
        AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
        float skillSpeedMult = MathF.Max(0.25f, 1.0f + agg.MovementSkillSpeedBonusPercent / 100.0f);
        float speedScale = MathF.Max(0.5f, agg.MoveSpeed * 0.5f) * skillSpeedMult;
        _dashDuration = MathF.Max(0.04f, _def.DashDuration / speedScale);

        FaceTarget(player);
        float attackSpeed = player.Inventory.GetEffectiveStats(balanceConfig).AttackSpeed;
        player.PlayActionAnimation("Melee_1H_Attack_Stab", Mathf.Clamp(attackSpeed * 1.45f, 1.1f, 2.4f), restart: true);

        Node scene = player.GetTree().CurrentScene ?? player.GetParent();
        PhysicalSkillVfx.SpawnStabDash(scene, _dashStart, _dashEnd);
    }

    private void ResolveStabImpact(Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        float attackSpeed = player.Inventory.GetEffectiveStats(balanceConfig).AttackSpeed;
        if (GodotObject.IsInstanceValid(_target) && _target.IsAlive)
        {
            DamageType dmgType = (_def.CombinedType & SkillType.Magical) != 0 ? DamageType.Magical : DamageType.Physical;
            bool isBackAttack = _target.IsBackAttackFrom(player.GlobalPosition);
            float dmgMult = _def.DamageMultiplier;
            AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
            if (agg.SingleTargetAoeToMoreDmgPercent > 0.0f && agg.AreaOfEffectPercent > 0.0f)
            {
                dmgMult *= 1.0f + (agg.AreaOfEffectPercent * (agg.SingleTargetAoeToMoreDmgPercent / 100.0f)) / 100.0f;
            }
            int damage = player.Inventory.RollPhysicalDamage(balanceConfig, dmgMult, out bool isCrit, isBackAttack, dmgType, isSkill: true);
            string source = isBackAttack ? $"{_def.DisplayName} Back" : _def.DisplayName;
            player.DealDamageToEnemy(_target, damage, isCrit, source, dmgType);

            Node scene = player.GetTree().CurrentScene ?? player.GetParent();
            PhysicalSkillVfx.SpawnStabImpact(scene, _target.GlobalPosition);
        }

        controller.TriggerGlobalDelay(attackSpeed);
        player.TriggerAttackRecovery(attackSpeed);
    }

    private void FaceTarget(Player player)
    {
        if (!GodotObject.IsInstanceValid(_target))
        {
            return;
        }

        Vector3 dir = _target.GlobalPosition - player.GlobalPosition;
        dir.Y = 0.0f;
        if (dir.LengthSquared() > 0.001f)
        {
            player.Rotation = new Vector3(0.0f, MathF.Atan2(-dir.X, -dir.Z), 0.0f);
        }
    }
}
