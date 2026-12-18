using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed class CleaveSkillExecution : ISkillExecution
{
    private readonly CleaveSkillDefinition _def;
    private readonly Vector3 _facing;
    private float _windupTimer;

    public CleaveSkillExecution(
        CleaveSkillDefinition def,
        Player player,
        PlayerBalanceConfig balanceConfig,
        Vector3 targetPos,
        SkillController controller,
        out bool completedImmediately)
    {
        _def = def;
        var agg = player.Inventory.GetAggregatedStats(balanceConfig);
        float attackSpeed = agg.Weapon.AttackSpeed;

        Vector3 facing = targetPos - player.GlobalPosition;
        facing.Y = 0.0f;
        if (facing.LengthSquared() < 0.001f)
        {
            facing = -player.GlobalTransform.Basis.Z;
            facing.Y = 0.0f;
        }
        _facing = facing.Normalized();
        player.Rotation = new Vector3(0.0f, MathF.Atan2(-_facing.X, -_facing.Z), 0.0f);
        player.PlayActionAnimation("Melee_1H_Attack_Slice_Horizontal", Mathf.Clamp(attackSpeed * 1.1f, 0.8f, 3.5f));

        bool isMovement = (def.CombinedType & SkillType.Movement) != 0;
        _windupTimer = (isMovement || agg.NoWindupAndCastWhileMoving)
            ? 0.0f
            : balanceConfig.AttackWindupSeconds / Mathf.Max(0.1f, attackSpeed);
        if (_windupTimer <= 0.005f)
        {
            ResolveImpact(player, balanceConfig, controller);
            completedImmediately = true;
            return;
        }

        completedImmediately = false;
    }

    public bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        _windupTimer -= dt;
        if (_windupTimer > 0.0f)
        {
            return true;
        }

        ResolveImpact(player, balanceConfig, controller);
        return false;
    }

    public void Cancel(Player player)
    {
    }

    private void ResolveImpact(Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        float attackSpeed = player.Inventory.GetEffectiveStats(balanceConfig).AttackSpeed;
        controller.TriggerGlobalDelay(attackSpeed);
        player.TriggerAttackRecovery(attackSpeed);
        SkillAreaHelper.ApplyAreaDamage(player, balanceConfig, _def, player.GlobalPosition, _facing, _def.ConeAngleDeg);

        Node scene = player.GetTree().CurrentScene ?? player.GetParent();
        PhysicalSkillVfx.SpawnCleave(scene, player.GlobalPosition, _facing, player.GetEffectiveSkillRadius(_def.Radius));
    }
}
