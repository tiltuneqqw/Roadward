using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public static class SkillAreaHelper
{
    public static (float MinRange, float MaxRange) GetEffectiveActivationRanges(SkillDefinition skill, Player player)
    {
        SkillActivationConditions cond = skill.ActivationConditions;
        if (cond.MaxRange <= 0.0f)
        {
            return (cond.MinRange, cond.MaxRange);
        }

        bool isMovement = (skill.CombinedType & SkillType.Movement) != 0;
        if (cond.ScaleRangeWithAoe.HasValue)
        {
            float scaled = cond.ScaleRangeWithAoe.Value
                ? (isMovement || skill is RainOfArrowsSkillDefinition or ChargedShotSkillDefinition
                    ? player.GetSqrtAoeScaledRange(cond.MaxRange)
                    : player.GetEffectiveSkillRadius(cond.MaxRange))
                : cond.MaxRange;
            return (cond.MinRange, scaled);
        }

        float maxRange = isMovement || skill is RainOfArrowsSkillDefinition or ChargedShotSkillDefinition
            ? player.GetSqrtAoeScaledRange(cond.MaxRange)
            : player.GetEffectiveSkillRadius(cond.MaxRange);
        return (cond.MinRange, maxRange);
    }

    public static bool AreActivationConditionsMet(
        SkillDefinition skill,
        Player player,
        Enemy target,
        float distanceToTarget)
    {
        SkillActivationConditions cond = skill.ActivationConditions;
        (float minRange, float maxRange) = GetEffectiveActivationRanges(skill, player);
        float edgeDist = Mathf.Max(0.0f, distanceToTarget - (Player.CollisionRadius + target.CollisionRadius));
        if (edgeDist < minRange || edgeDist > maxRange)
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

        bool isRain = skill is RainOfArrowsSkillDefinition;
        bool isChargedLine = skill is ChargedShotSkillDefinition;
        Vector3 zoneCenter = isRain ? target.GlobalPosition : origin;
        Vector3 lineEnd = origin + facing * MathF.Max(0.5f, isChargedLine ? player.GetEffectiveProjectileRange() : maxRange);

        bool isFullCircle = isRain || skill.ActivationConeAngleDeg >= 359.0f;
        float minDot = isFullCircle ? -1.0f : MathF.Cos(Mathf.DegToRad(skill.ActivationConeAngleDeg * 0.5f));

        float effectiveRadius = isChargedLine ? skill.Radius : player.GetEffectiveSkillRadius(skill.Radius);
        float weightedScore = 0.0f;
        foreach (Node node in player.GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy enemy || !GodotObject.IsInstanceValid(enemy) || !enemy.IsAlive)
            {
                continue;
            }

            float hitRadius = effectiveRadius + enemy.CollisionRadius;
            if (isChargedLine)
            {
                if (DistanceSqToSegmentXZ(enemy.GlobalPosition, origin, lineEnd) > hitRadius * hitRadius)
                {
                    continue;
                }
            }
            else
            {
                Vector3 toEnemy = enemy.GlobalPosition - zoneCenter;
                toEnemy.Y = 0.0f;
                float distSq = toEnemy.LengthSquared();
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

    private static float DistanceSqToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
    {
        float abx = b.X - a.X;
        float abz = b.Z - a.Z;
        float lenSq = abx * abx + abz * abz;
        if (lenSq < 0.000001f)
        {
            float dx0 = p.X - a.X;
            float dz0 = p.Z - a.Z;
            return dx0 * dx0 + dz0 * dz0;
        }

        float apx = p.X - a.X;
        float apz = p.Z - a.Z;
        float t = Math.Clamp((apx * abx + apz * abz) / lenSq, 0.0f, 1.0f);
        float cx = a.X + abx * t - p.X;
        float cz = a.Z + abz * t - p.Z;
        return cx * cx + cz * cz;
    }

    public static void ApplyAreaDamage(
        Player player,
        PlayerBalanceConfig balanceConfig,
        SkillDefinition skill,
        Vector3 origin,
        Vector3 forward,
        float coneAngleDeg,
        Enemy? excludeEnemy = null,
        float? damageMultiplierOverride = null,
        DamageType? damageTypeOverride = null,
        float stunDurationSeconds = 0.0f)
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

        var hitTargets = new List<Enemy>();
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

            hitTargets.Add(enemy);
        }

        if (hitTargets.Count == 1)
        {
            AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
            if (agg.SingleTargetAoeToMoreDmgPercent > 0.0f && agg.AreaOfEffectPercent > 0.0f)
            {
                dmgMult *= 1.0f + (agg.AreaOfEffectPercent * (agg.SingleTargetAoeToMoreDmgPercent / 100.0f)) / 100.0f;
            }
        }

        DamageType dmgType = damageTypeOverride ?? ((skill.CombinedType & SkillType.Magical) != 0 ? DamageType.Magical : DamageType.Physical);
        for (int i = 0; i < hitTargets.Count; i++)
        {
            Enemy enemy = hitTargets[i];
            bool isBackAttack = enemy.IsBackAttackFrom(player.GlobalPosition);
            int damage = player.Inventory.RollPhysicalDamage(balanceConfig, dmgMult, out bool isCrit, isBackAttack, dmgType, isSkill: true);
            string source = isBackAttack ? $"{skill.DisplayName} Back" : skill.DisplayName;
            player.DealDamageToEnemy(enemy, damage, isCrit, source, dmgType);
            if (stunDurationSeconds > 0.0f)
            {
                enemy.ApplyStun(stunDurationSeconds);
            }
        }
    }

    public static bool HasOtherTargetsInSector(
        Player player,
        SkillDefinition skill,
        Vector3 origin,
        Vector3 forward,
        float coneAngleDeg,
        Enemy excludeEnemy)
    {
        bool isFullCircle = coneAngleDeg >= 359.0f;
        float minDot = isFullCircle ? -1.0f : MathF.Cos(Mathf.DegToRad(coneAngleDeg * 0.5f));
        float effectiveRadius = player.GetEffectiveSkillRadius(skill.Radius);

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
            if (distSq > hitRadius * hitRadius) continue;

            if (!isFullCircle && distSq > 0.0001f)
            {
                Vector3 dir = toEnemy / MathF.Sqrt(distSq);
                if (forward.Dot(dir) < minDot) continue;
            }
            return true;
        }
        return false;
    }
}
