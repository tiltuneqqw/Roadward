using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed class ShieldAttackSkillExecution : ISkillExecution
{
    private readonly ShieldAttackSkillDefinition _def;
    private readonly Enemy _target;
    private readonly float _chargeSpeed;
    private Vector3 _chargeDir;
    private Vector3 _lastTargetPos;
    private float _maxChargeTime;

    public ShieldAttackSkillExecution(
        ShieldAttackSkillDefinition def,
        Player player,
        PlayerBalanceConfig balanceConfig,
        Enemy target)
    {
        _def = def;
        _target = target;
        AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
        float skillSpeedMult = MathF.Max(0.25f, 1.0f + agg.MovementSkillSpeedBonusPercent / 100.0f);
        _chargeSpeed = MathF.Max(4.0f, agg.MoveSpeed * MathF.Max(1.0f, def.ChargeSpeedMultiplier) * skillSpeedMult);
        _lastTargetPos = new Vector3(target.GlobalPosition.X, 0.0f, target.GlobalPosition.Z);

        Vector3 start = new(player.GlobalPosition.X, 0.0f, player.GlobalPosition.Z);
        Vector3 toTarget = _lastTargetPos - start;
        float dist = toTarget.Length();
        _chargeDir = dist > 0.001f ? toTarget / dist : -player.GlobalTransform.Basis.Z;
        _chargeDir.Y = 0.0f;
        _chargeDir = _chargeDir.LengthSquared() > 0.001f ? _chargeDir.Normalized() : Vector3.Forward;

        _maxChargeTime = MathF.Max(0.45f, (dist / _chargeSpeed) + 0.30f);

        player.Rotation = new Vector3(0.0f, MathF.Atan2(-_chargeDir.X, -_chargeDir.Z), 0.0f);
        player.PlayActionAnimation("Melee_Blocking", 1.0f, restart: true);
    }

    public bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        bool targetValid = GodotObject.IsInstanceValid(_target) && _target.IsAlive;
        if (targetValid)
        {
            _lastTargetPos = new Vector3(_target.GlobalPosition.X, 0.0f, _target.GlobalPosition.Z);
        }

        Vector3 curPos = new(player.GlobalPosition.X, 0.0f, player.GlobalPosition.Z);
        Vector3 toTarget = _lastTargetPos - curPos;
        float dist = toTarget.Length();
        float stopOffset = Player.CollisionRadius + (targetValid ? _target.CollisionRadius : 0.45f) + 0.25f;

        if (dist > 0.001f)
        {
            _chargeDir = toTarget / dist;
            player.Rotation = new Vector3(0.0f, MathF.Atan2(-_chargeDir.X, -_chargeDir.Z), 0.0f);
        }

        _maxChargeTime -= dt;
        float step = _chargeSpeed * dt;
        if (dist > stopOffset + 0.12f && _maxChargeTime > 0.0f)
        {
            float travel = MathF.Min(step, dist - stopOffset);
            Vector3 nextPos = curPos + _chargeDir * travel;
            player.GlobalPosition = new Vector3(nextPos.X, 0.0f, nextPos.Z);
            return true;
        }

        ResolveBashImpact(player, balanceConfig, controller, targetValid);
        return false;
    }

    public void Cancel(Player player)
    {
        player.GlobalPosition = new Vector3(player.GlobalPosition.X, 0.0f, player.GlobalPosition.Z);
    }

    private void ResolveBashImpact(Player player, PlayerBalanceConfig balanceConfig, SkillController controller, bool targetValid)
    {
        float attackSpeed = player.Inventory.GetEffectiveStats(balanceConfig).AttackSpeed;
        player.PlayActionAnimation("Melee_Block_Attack", Mathf.Clamp(attackSpeed * 1.15f, 0.9f, 2.0f), restart: true);

        Vector3 impactOrigin = player.GlobalPosition;
        DamageType dmgType = (_def.CombinedType & SkillType.Magical) != 0 ? DamageType.Magical : DamageType.Physical;

        // Primary hit target takes 200% once; all other enemies in 1.5m 180-deg cone from player stop position take 150%.
        if (targetValid)
        {
            bool isBackAttack = _target.IsBackAttackFrom(player.GlobalPosition);
            float dmgMult = _def.DamageMultiplier;
            if (!SkillAreaHelper.HasOtherTargetsInSector(player, _def, impactOrigin, _chargeDir, _def.ConeAngleDeg, _target))
            {
                AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
                if (agg.SingleTargetAoeToMoreDmgPercent > 0.0f && agg.AreaOfEffectPercent > 0.0f)
                {
                    dmgMult *= 1.0f + (agg.AreaOfEffectPercent * (agg.SingleTargetAoeToMoreDmgPercent / 100.0f)) / 100.0f;
                }
            }
            int directDmg = player.Inventory.RollPhysicalDamage(balanceConfig, dmgMult, out bool isCrit, isBackAttack, dmgType, isSkill: true);
            string source = isBackAttack ? $"{_def.DisplayName} Back" : _def.DisplayName;
            player.DealDamageToEnemy(_target, directDmg, isCrit, source, dmgType);
        }

        SkillAreaHelper.ApplyAreaDamage(
            player,
            balanceConfig,
            _def,
            impactOrigin,
            _chargeDir,
            _def.ConeAngleDeg,
            excludeEnemy: targetValid ? _target : null,
            damageMultiplierOverride: _def.SplashDamageMultiplier);

        Node scene = player.GetTree().CurrentScene ?? player.GetParent();
        PhysicalSkillVfx.SpawnShieldBash(scene, impactOrigin, _chargeDir, player.GetEffectiveSkillRadius(_def.Radius));

        controller.TriggerGlobalDelay(attackSpeed);
        player.TriggerAttackRecovery(attackSpeed);
    }
}
