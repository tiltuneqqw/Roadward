using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities;

public static class MagicAttackResolver
{
    public static void FireLightningArc(
        Node scene,
        Player player,
        PlayerBalanceConfig config,
        Enemy primaryTarget,
        AggregatedPlayerStats agg)
    {
        var hitEnemies = new HashSet<Enemy>();
        var struckTargets = new List<Enemy>();
        FireSingleArc(scene, player, config, primaryTarget, agg, hitEnemies, struckTargets, isPrimaryBeam: true);

        int bonusBeams = Math.Max(0, agg.AdditionalProjectiles);
        if (bonusBeams > 0)
        {
            float maxRangeSq = MathF.Pow(player.GetEffectiveBowAttackRange() + 0.5f, 2.0f);
            var extraTargets = new List<(Enemy Enemy, float DistSq)>();
            foreach (Node node in scene.GetTree().GetNodesInGroup(Enemy.GroupName))
            {
                if (node is not Enemy candidate || !GodotObject.IsInstanceValid(candidate) || !candidate.IsAlive || hitEnemies.Contains(candidate))
                {
                    continue;
                }

                float distSq = HorizontalDistSq(player.GlobalPosition, candidate.GlobalPosition);
                if (distSq <= maxRangeSq)
                {
                    extraTargets.Add((candidate, distSq));
                }
            }

            extraTargets.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));
            int fired = 0;
            for (int i = 0; i < extraTargets.Count && fired < bonusBeams; i++)
            {
                Enemy extra = extraTargets[i].Enemy;
                if (!GodotObject.IsInstanceValid(extra) || !extra.IsAlive || hitEnemies.Contains(extra))
                {
                    continue;
                }

                FireSingleArc(scene, player, config, extra, agg, hitEnemies, struckTargets, isPrimaryBeam: false);
                fired++;
            }
        }

        player.Skills.TryTriggerElementalProcOnTargets(player, config, WeaponElement.Lightning, struckTargets);
    }

    private static void FireSingleArc(
        Node scene,
        Player player,
        PlayerBalanceConfig config,
        Enemy initialTarget,
        AggregatedPlayerStats agg,
        HashSet<Enemy> hitEnemies,
        List<Enemy> struckTargets,
        bool isPrimaryBeam)
    {
        var points = new List<Vector3> { player.GlobalPosition };
        Enemy? current = initialTarget;
        Vector3 impactOrigin = player.GlobalPosition;

        int totalJumps = Math.Max(0, config.LightningBaseChains);
        if (agg.ProjectileChainChancePercent > 0.0f && GD.Randf() * 100.0f < agg.ProjectileChainChancePercent)
        {
            totalJumps += 1 + Math.Max(0, agg.ProjectileChainBonusJumps);
        }

        float chainRadiusSq = MathF.Pow(MathF.Max(1.0f, config.LightningChainRadius), 2.0f);
        for (int step = 0; step <= totalJumps && current != null; step++)
        {
            if (!GodotObject.IsInstanceValid(current) || !current.IsAlive || !hitEnemies.Add(current))
            {
                break;
            }

            Vector3 hitPos = current.GlobalPosition;
            points.Add(hitPos);

            bool isFirstHit = step == 0;
            bool isBackAttack = current.IsBackAttackFrom(impactOrigin);
            int damage = player.Inventory.RollPhysicalDamage(config, 1.0f, out bool isCrit, isBackAttack, DamageType.Magical, isSkill: false);
            string baseLabel = isFirstHit ? "Lightning" : "Arc Chain";
            string source = isBackAttack ? $"{baseLabel} Back" : baseLabel;

            player.DealDamageToEnemy(
                current,
                damage,
                isCrit,
                source,
                DamageType.Magical,
                isBasicAttack: isPrimaryBeam && isFirstHit);

            struckTargets.Add(current);

            if (step >= totalJumps)
            {
                break;
            }

            impactOrigin = hitPos;
            current = FindNearestChainTarget(scene, hitPos, chainRadiusSq, hitEnemies);
        }

        if (points.Count >= 2)
        {
            ElementalVfx.SpawnLightningChain(scene, points);
        }
    }

    private static Enemy? FindNearestChainTarget(
        Node scene,
        Vector3 fromPos,
        float maxDistSq,
        HashSet<Enemy> hitEnemies)
    {
        Enemy? nearest = null;
        float bestDistSq = maxDistSq;

        foreach (Node node in scene.GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy candidate || !GodotObject.IsInstanceValid(candidate) || !candidate.IsAlive || hitEnemies.Contains(candidate))
            {
                continue;
            }

            float distSq = HorizontalDistSq(fromPos, candidate.GlobalPosition);
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                nearest = candidate;
            }
        }

        return nearest;
    }

    private static float HorizontalDistSq(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }
}
