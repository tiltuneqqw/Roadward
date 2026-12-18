using System;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed class TotemAuraExecution : ISkillExecution
{
    private readonly TotemAuraSkillDefinition _def;
    private float _windupRemaining;
    private readonly bool _allowMove;

    public bool AllowsPlayerMovement => _allowMove;

    public TotemAuraExecution(
        TotemAuraSkillDefinition def,
        Player player,
        PlayerBalanceConfig balanceConfig)
    {
        _def = def;
        var agg = player.Inventory.GetAggregatedStats(balanceConfig);
        _allowMove = agg.NoWindupAndCastWhileMoving;
        float attackSpeed = MathF.Max(0.25f, agg.Weapon.AttackSpeed);
        _windupRemaining = _allowMove ? 0.0f : MathF.Max(0.05f, def.CastWindupSeconds / attackSpeed);

        if (!_allowMove)
        {
            player.PlayActionAnimation("Ranged_Magic_Raise", Mathf.Clamp(attackSpeed * 1.25f, 0.9f, 2.5f), restart: true);
        }
    }

    public bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        _windupRemaining -= dt;
        if (_windupRemaining > 0.0f)
        {
            return true;
        }

        TotemAuraEffect.ActivateOrRefresh(player, balanceConfig, _def);
        float attackSpeed = MathF.Max(0.25f, player.Inventory.GetEffectiveStats(balanceConfig).AttackSpeed);
        controller.TriggerGlobalDelay(attackSpeed);
        player.TriggerAttackRecovery(attackSpeed);
        return false;
    }

    public void Cancel(Player player)
    {
    }
}
