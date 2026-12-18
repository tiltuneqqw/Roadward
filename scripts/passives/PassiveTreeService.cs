using System;
using System.Collections.Generic;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Passives;

public readonly record struct PassiveActionResult(bool Success, string Message);

public static class PassiveTreeService
{
    public static bool IsTreeUnlocked(PlayerProfile profile)
    {
        profile.EnsureInitialized();
        return profile.PassiveTree.IsUnlocked;
    }

    public static int GetAvailablePoints(PlayerProfile profile)
    {
        profile.EnsureInitialized();
        return profile.PassiveTree.AvailablePoints;
    }

    public static int ComputeBossFirstKillOrbReward(int bossLevel, PlayerProfile profile)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        BossPassiveRewardConfig cfg = db.Config.BossRewards;
        if (bossLevel < cfg.FirstBossLevel) return 0;

        profile.EnsureInitialized();
        if (profile.PassiveTree.HasClaimedBossLevel(bossLevel)) return 0;

        if (bossLevel == cfg.FirstBossLevel)
        {
            return Math.Max(1, cfg.FirstBossAmount);
        }

        int milestone = Math.Max(1, cfg.MilestoneEveryLevels);
        return bossLevel % milestone == 0
            ? Math.Max(1, cfg.MilestoneAmount)
            : Math.Max(1, cfg.NormalAmount);
    }

    public static bool CanAllocate(PlayerProfile profile, string nodeId, out string reason)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();

        PassiveNodeDefinition? node = db.FindNode(nodeId);
        if (node == null)
        {
            reason = "Unknown node.";
            return false;
        }

        if (node.Tier == PassiveNodeTier.Origin || profile.PassiveTree.IsAllocated(node.Id))
        {
            reason = "Already allocated.";
            return false;
        }

        if (!IsAdjacentToAllocated(db, profile.PassiveTree, node.Id))
        {
            reason = "Must be connected to an allocated node.";
            return false;
        }

        if (node.Tier == PassiveNodeTier.Core && !PassiveCoreLimitSolver.CanAllocateCore(db, profile.PassiveTree, node, out string coreReason))
        {
            reason = coreReason;
            return false;
        }

        if (GetAvailablePoints(profile) < 1)
        {
            reason = "Requires 1 Passive Point.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public static bool IsReachableToAllocate(PlayerProfile profile, string nodeId)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();
        PassiveNodeDefinition? node = db.FindNode(nodeId);
        if (node == null || node.Tier == PassiveNodeTier.Origin || profile.PassiveTree.IsAllocated(node.Id))
        {
            return false;
        }

        return IsAdjacentToAllocated(db, profile.PassiveTree, node.Id);
    }

    public static PassiveActionResult TryAllocate(PlayerProfile profile, string nodeId)
    {
        if (!CanAllocate(profile, nodeId, out string reason))
        {
            return new PassiveActionResult(false, reason);
        }

        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        PassiveNodeDefinition node = db.FindNode(nodeId)!;
        if (profile.PassiveTree.AvailablePoints < 1)
        {
            return new PassiveActionResult(false, "Not enough Passive Points.");
        }

        profile.PassiveTree.AvailablePoints--;
        profile.PassiveTree.AllocatedNodeIds.Add(node.Id);
        PlayerProfileService.SaveAndNotify();
        return new PassiveActionResult(true, $"Allocated {node.Name}.");
    }

    public static bool CanRespec(PlayerProfile profile, string nodeId, out int goldCost, out string reason)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();
        goldCost = 0;

        PassiveNodeDefinition? node = db.FindNode(nodeId);
        if (node == null)
        {
            reason = "Unknown node.";
            return false;
        }

        if (node.Tier == PassiveNodeTier.Origin || string.Equals(node.Id, db.Config.OriginNodeId, StringComparison.Ordinal))
        {
            reason = "Center node cannot be removed.";
            return false;
        }

        if (!profile.PassiveTree.IsAllocated(node.Id))
        {
            reason = "Node is not allocated.";
            return false;
        }

        if (!RemainsConnectedWithout(db, profile.PassiveTree, node.Id))
        {
            reason = "Cannot remove: other allocated nodes depend on this link.";
            return false;
        }

        goldCost = db.Config.GetRespecGoldCost(node.Tier);
        if (profile.Currency.Gold < goldCost)
        {
            reason = $"Requires {goldCost} Gold to remove.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public static PassiveActionResult TryRespec(PlayerProfile profile, string nodeId)
    {
        if (!CanRespec(profile, nodeId, out int goldCost, out string reason))
        {
            return new PassiveActionResult(false, reason);
        }

        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        PassiveNodeDefinition node = db.FindNode(nodeId)!;
        if (goldCost > 0 && !profile.Currency.TrySpend(new CurrencyCost { Gold = goldCost }))
        {
            return new PassiveActionResult(false, $"Requires {goldCost} Gold.");
        }

        profile.PassiveTree.AllocatedNodeIds.RemoveAll(id => string.Equals(id, node.Id, StringComparison.Ordinal));
        profile.PassiveTree.AvailablePoints++;
        PlayerProfileService.SaveAndNotify();
        string msg = goldCost > 0
            ? $"Removed {node.Name} (-{goldCost} Gold, +1 Passive Point)."
            : $"Removed {node.Name} (Free, +1 Passive Point).";
        return new PassiveActionResult(true, msg);
    }

    public static PassiveActionResult TryResetAll(PlayerProfile profile)
    {
        profile.EnsureInitialized();
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        string originId = db.Config.OriginNodeId;
        int refundCount = profile.PassiveTree.GetSpentPointCount(originId);
        if (refundCount <= 0)
        {
            return new PassiveActionResult(false, "No allocated nodes to reset.");
        }

        profile.PassiveTree.AllocatedNodeIds.Clear();
        if (!string.IsNullOrWhiteSpace(originId))
        {
            profile.PassiveTree.AllocatedNodeIds.Add(originId);
        }

        profile.PassiveTree.AvailablePoints += refundCount;
        PlayerProfileService.SaveAndNotify();
        return new PassiveActionResult(true, $"Reset tree (Free): refunded {refundCount} Passive Point(s).");
    }

    public static void CollectStaticModifiers(PlayerProfile profile, List<StatModifier> output)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();

        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;
        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;

            for (int j = 0; j < node.Effects.Count; j++)
            {
                PassiveEffectDefinition eff = node.Effects[j];
                if (eff.Kind == PassiveEffectKind.StaticStat && eff.Value != 0.0f)
                {
                    output.Add(new StatModifier(eff.Stat, eff.Op, eff.Value, $"Passive:{node.Id}"));
                }
            }
        }
    }

    public static bool HasCritBypassesBlock(PlayerProfile profile)
    {
        return HasEffectKind(profile, PassiveEffectKind.CritBypassesBlock);
    }

    public static bool HasEffectKind(PlayerProfile profile, PassiveEffectKind kind)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();

        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;
        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;
            for (int j = 0; j < node.Effects.Count; j++)
            {
                if (node.Effects[j].Kind == kind)
                {
                    return true;
                }
            }
        }
        return false;
    }

    public static float SumEffectValue(PlayerProfile profile, PassiveEffectKind kind)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();

        float sum = 0.0f;
        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;
        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;
            for (int j = 0; j < node.Effects.Count; j++)
            {
                if (node.Effects[j].Kind == kind)
                {
                    sum += node.Effects[j].Value;
                }
            }
        }
        return sum;
    }

    public static float MaxEffectValue(PlayerProfile profile, PassiveEffectKind kind)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();

        float max = 0.0f;
        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;
        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;
            for (int j = 0; j < node.Effects.Count; j++)
            {
                if (node.Effects[j].Kind == kind && node.Effects[j].Value > max)
                {
                    max = node.Effects[j].Value;
                }
            }
        }
        return max;
    }

    public static float GetEffectMoveDistance(PlayerProfile profile, PassiveEffectKind kind)
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        profile.EnsureInitialized();

        float max = 0.0f;
        List<string> allocated = profile.PassiveTree.AllocatedNodeIds;
        for (int i = 0; i < allocated.Count; i++)
        {
            PassiveNodeDefinition? node = db.FindNode(allocated[i]);
            if (node == null) continue;
            for (int j = 0; j < node.Effects.Count; j++)
            {
                if (node.Effects[j].Kind == kind && node.Effects[j].MoveDistanceMeters > max)
                {
                    max = node.Effects[j].MoveDistanceMeters;
                }
            }
        }
        return max;
    }

    private static bool IsAdjacentToAllocated(PassiveTreeDatabase db, PassiveTreeState state, string nodeId)
    {
        PassiveNodeDefinition? node = db.FindNode(nodeId);
        if (node == null) return false;

        // Outward-only progression: parent must be at the same or smaller radius than the target node.
        float maxParentRadius = node.Radius + 0.5f;
        foreach (string neighborId in db.GetNeighbors(nodeId))
        {
            if (!state.IsAllocated(neighborId)) continue;
            PassiveNodeDefinition? neighbor = db.FindNode(neighborId);
            if (neighbor != null && neighbor.Radius <= maxParentRadius)
            {
                return true;
            }
        }
        return false;
    }

    // Outward-only BFS from Origin over remaining allocated nodes so removing candidateId leaves no disconnected or reversed branch.
    private static bool RemainsConnectedWithout(PassiveTreeDatabase db, PassiveTreeState state, string candidateId)
    {
        var remaining = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < state.AllocatedNodeIds.Count; i++)
        {
            string id = state.AllocatedNodeIds[i];
            if (!string.Equals(id, candidateId, StringComparison.Ordinal))
            {
                remaining.Add(id);
            }
        }

        string originId = db.Config.OriginNodeId;
        if (!remaining.Contains(originId))
        {
            return false;
        }

        var visited = new HashSet<string>(StringComparer.Ordinal) { originId };
        var queue = new Queue<string>();
        queue.Enqueue(originId);

        while (queue.Count > 0)
        {
            string curId = queue.Dequeue();
            PassiveNodeDefinition? curNode = db.FindNode(curId);
            float minChildRadius = (curNode?.Radius ?? 0.0f) - 0.5f;

            foreach (string nextId in db.GetNeighbors(curId))
            {
                if (!remaining.Contains(nextId) || visited.Contains(nextId)) continue;
                PassiveNodeDefinition? nextNode = db.FindNode(nextId);
                if (nextNode != null && nextNode.Radius >= minChildRadius && visited.Add(nextId))
                {
                    queue.Enqueue(nextId);
                }
            }
        }

        return visited.Count == remaining.Count;
    }
}
