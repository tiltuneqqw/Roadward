using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public static class SkillAreaHelper
{
    public static bool AreActivationConditionsMet(
        SkillDefinition skill,
        Player player,
        Enemy target,
        float distanceToTarget)
    {
        SkillActivationConditions cond = skill.ActivationConditions;
        float edgeDist = Mathf.Max(0.0f, distanceToTarget - (Player.CollisionRadius + target.CollisionRadius));
        if (edgeDist < cond.MinRange || edgeDist > cond.MaxRange)
        {
            return false;
        }

        if (cond.MinTargetsByRarity == null || cond.MinTargetsByRarity.Count == 0)
        {
            return true;
        }

        Vector3 origin = player.GlobalPosition;
        Vector3 facing = target.GlobalPosition - origin;
        facing.Y = 0.0f;
        facing = facing.LengthSquared() > 0.001f ? facing.Normalized() : -player.GlobalTransform.Basis.Z;

        bool isFullCircle = skill.ActivationConeAngleDeg >= 359.0f;
        float minDot = isFullCircle ? -1.0f : MathF.Cos(Mathf.DegToRad(skill.ActivationConeAngleDeg * 0.5f));

        float effectiveRadius = player.GetEffectiveSkillRadius(skill.Radius);
        float weightedScore = 0.0f;
        foreach (Node node in player.GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy enemy || !GodotObject.IsInstanceValid(enemy) || !enemy.IsAlive)
            {
                continue;
            }

            Vector3 toEnemy = enemy.GlobalPosition - origin;
            toEnemy.Y = 0.0f;
            float distSq = toEnemy.LengthSquared();
            float hitRadius = effectiveRadius + enemy.CollisionRadius;
            if (distSq > hitRadius * hitRadius)
            {
                continue;
            }

            if (!isFullCircle && distSq > 0.0001f)
            {
                Vector3 dir = toEnemy / MathF.Sqrt(distSq);
                if (facing.Dot(dir) < minDot)
                {
                    continue;
                }
            }

            if (cond.MinTargetsByRarity.TryGetValue(enemy.Rarity.ToString(), out int requiredCount) && requiredCount > 0)
            {
                weightedScore += 1.0f / requiredCount;
                if (weightedScore >= 0.999f)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static void ApplyAreaDamage(
        Player player,
        PlayerBalanceConfig balanceConfig,
        SkillDefinition skill,
        Vector3 origin,
        Vector3 forward,
        float coneAngleDeg,
        Enemy? excludeEnemy = null,
        float? damageMultiplierOverride = null)
    {
        bool isFullCircle = coneAngleDeg >= 359.0f;
        float minDot = isFullCircle ? -1.0f : MathF.Cos(Mathf.DegToRad(coneAngleDeg * 0.5f));
        float dmgMult = damageMultiplierOverride ?? skill.DamageMultiplier;
        float effectiveRadius = player.GetEffectiveSkillRadius(skill.Radius);

        if (DebugTestState.IsHitboxObservedForSkill(skill.Id))
        {
            Node scene = player.GetTree().CurrentScene ?? player.GetParent();
            Color debugColor = ActiveSkillScanDebug.PickSkillColor(skill);
            SkillHitboxDebugVisual.SpawnSector(scene, origin, forward, effectiveRadius, coneAngleDeg, debugColor);
        }

        foreach (Node node in player.GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy enemy || enemy == excludeEnemy || !GodotObject.IsInstanceValid(enemy) || !enemy.IsAlive)
            {
                continue;
            }

            Vector3 toEnemy = enemy.GlobalPosition - origin;
            toEnemy.Y = 0.0f;
            float distSq = toEnemy.LengthSquared();
            float hitRadius = effectiveRadius + enemy.CollisionRadius;
            if (distSq > hitRadius * hitRadius)
            {
                continue;
            }

            if (!isFullCircle && distSq > 0.0001f)
            {
                Vector3 dir = toEnemy / MathF.Sqrt(distSq);
                if (forward.Dot(dir) < minDot)
                {
                    continue;
                }
            }

            DamageType dmgType = (skill.CombinedType & SkillType.Magical) != 0 ? DamageType.Magical : DamageType.Physical;
            bool isBackAttack = enemy.IsBackAttackFrom(player.GlobalPosition);
            int damage = player.Inventory.RollPhysicalDamage(balanceConfig, dmgMult, out bool isCrit, isBackAttack, dmgType);
            string source = isBackAttack ? $"{skill.DisplayName} Back" : skill.DisplayName;
            player.DealDamageToEnemy(enemy, damage, isCrit, source, dmgType);
        }
    }
}
