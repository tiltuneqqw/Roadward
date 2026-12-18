using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed class SpinSkillExecution : ISkillExecution
{
    private readonly SpinSkillDefinition _def;
    private readonly int _totalSpins;
    private readonly float _singleSpinDuration;
    private readonly float _animSpeedScale;
    private readonly bool _allowMove;

    private int _currentSpinIndex;
    private float _spinElapsed;
    private bool _hitAppliedThisSpin;

    public bool AllowsPlayerMovement => _allowMove;

    public SpinSkillExecution(
        SpinSkillDefinition def,
        Player player,
        PlayerBalanceConfig balanceConfig,
        Vector3 targetPos)
    {
        _def = def;
        _totalSpins = Math.Max(1, def.SpinCount);

        var agg = player.Inventory.GetAggregatedStats(balanceConfig);
        _allowMove = agg.NoWindupAndCastWhileMoving;
        float attackSpeed = MathF.Max(0.25f, agg.Weapon.AttackSpeed);
        _singleSpinDuration = MathF.Max(0.08f, def.SpinDuration / attackSpeed);
        _animSpeedScale = Mathf.Clamp(attackSpeed * 1.25f, 0.9f, 3.5f);

        Vector3 facing = targetPos - player.GlobalPosition;
        facing.Y = 0.0f;
        if (facing.LengthSquared() > 0.001f)
        {
            player.Rotation = new Vector3(0.0f, MathF.Atan2(-facing.X, -facing.Z), 0.0f);
        }

        BeginSpinCycle(player);
    }

    public bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        _spinElapsed += dt;
        float t = Mathf.Clamp(_spinElapsed / _singleSpinDuration, 0.0f, 1.0f);

        // Rotate the character visual mesh a full 360 degrees during each Cleave slash animation.
        player.SetVisualSpinYaw(t * MathF.Tau);

        if (!_hitAppliedThisSpin && t >= 0.45f)
        {
            _hitAppliedThisSpin = true;
            SkillAreaHelper.ApplyAreaDamage(player, balanceConfig, _def, player.GlobalPosition, Vector3.Forward, coneAngleDeg: 360.0f);
        }

        if (t < 1.0f)
        {
            return true;
        }

        _currentSpinIndex++;
        if (_currentSpinIndex < _totalSpins)
        {
            // Immediately chain into the next 360-degree spin with zero delay between spins.
            BeginSpinCycle(player);
            return true;
        }

        player.SetVisualSpinYaw(0.0f);
        float attackSpeed = player.Inventory.GetEffectiveStats(balanceConfig).AttackSpeed;
        controller.TriggerGlobalDelay(attackSpeed);
        player.TriggerAttackRecovery(attackSpeed);
        return false;
    }

    public void Cancel(Player player)
    {
        player.SetVisualSpinYaw(0.0f);
    }

    private void BeginSpinCycle(Player player)
    {
        _spinElapsed = 0.0f;
        _hitAppliedThisSpin = false;
        player.SetVisualSpinYaw(0.0f);
        player.PlayActionAnimation("Melee_1H_Attack_Slice_Horizontal", _animSpeedScale, restart: true);

        Node scene = player.GetTree().CurrentScene ?? player.GetParent();
        PhysicalSkillVfx.SpawnSpinSlash(scene, player.GlobalPosition, player.Rotation.Y, player.GetEffectiveSkillRadius(_def.Radius), _singleSpinDuration);
    }
}
