using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed class LeapSkillExecution : ISkillExecution
{
    private readonly LeapSkillDefinition _def;
    private readonly Vector3 _startPos;
    private readonly Vector3 _endPos;
    private float _elapsed;

    public LeapSkillExecution(
        LeapSkillDefinition def,
        Player player,
        PlayerBalanceConfig balanceConfig,
        Enemy target,
        SkillController controller)
    {
        _def = def;
        controller.TriggerGlobalDelay(player.Inventory.GetEffectiveStats(balanceConfig).AttackSpeed);

        _startPos = new Vector3(player.GlobalPosition.X, 0.0f, player.GlobalPosition.Z);
        Vector3 flatTarget = new(target.GlobalPosition.X, 0.0f, target.GlobalPosition.Z);
        Vector3 toTarget = flatTarget - _startPos;
        float dist = toTarget.Length();
        float stopOffset = Player.CollisionRadius + target.CollisionRadius + 0.3f;

        _endPos = dist > stopOffset + 0.2f
            ? flatTarget - (toTarget / dist) * stopOffset
            : flatTarget;

        if (toTarget.LengthSquared() > 0.001f)
        {
            player.Rotation = new Vector3(0.0f, MathF.Atan2(-toTarget.X, -toTarget.Z), 0.0f);
        }

        player.PlayActionAnimation("Melee_1H_Attack_Jump_Chop", 1.15f);
        Node scene = player.GetTree().CurrentScene ?? player.GetParent();
        PhysicalSkillVfx.SpawnLeapTakeoff(scene, _startPos);
    }

    public bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        float duration = MathF.Max(0.1f, _def.LeapDuration);
        _elapsed += dt;
        float t = Mathf.Clamp(_elapsed / duration, 0.0f, 1.0f);

        Vector3 pos = _startPos.Lerp(_endPos, t);
        pos.Y = Mathf.Sin(t * Mathf.Pi) * _def.LeapArcHeight;
        player.GlobalPosition = pos;

        if (t < 1.0f)
        {
            return true;
        }

        player.GlobalPosition = _endPos;
        controller.TriggerGlobalDelay(player.Inventory.GetEffectiveStats(balanceConfig).AttackSpeed);
        SkillAreaHelper.ApplyAreaDamage(player, balanceConfig, _def, _endPos, Vector3.Forward, coneAngleDeg: 360.0f);

        Node scene = player.GetTree().CurrentScene ?? player.GetParent();
        PhysicalSkillVfx.SpawnLeapImpact(scene, _endPos, player.GetEffectiveSkillRadius(_def.Radius));
        return false;
    }

    public void Cancel(Player player)
    {
        player.GlobalPosition = new Vector3(player.GlobalPosition.X, 0.0f, player.GlobalPosition.Z);
    }
}
