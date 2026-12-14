using System;
using System.Collections.Generic;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Passives;

public readonly record struct PassiveActionResult(bool Success, string Message);

public static class PassiveTreeService
{
    public static int GetAvailableOrbs(PlayerProfile profile)
    {
        PassiveOrbConfig orb = PassiveTreeDataLoader.Get().Config.OrbItem;
        return profile.Backpack.GetPassiveOrbCount(orb.Id);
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

        if (GetAvailableOrbs(profile) < 1)
        {
            reason = $"Requires 1 {db.Config.OrbItem.DisplayName}.";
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
        if (!profile.Backpack.TryConsumePassiveOrb(db.Config.OrbItem.Id, 1))
        {
            return new PassiveActionResult(false, $"Not enough {db.Config.OrbItem.DisplayName}s.");
        }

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

        if (!profile.Backpack.CanAddPassiveOrb(db.Config.OrbItem.Id, 1))
        {
            reason = "Backpack full: free 1 slot to refund Talent Orb.";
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
        profile.Backpack.AddPassiveOrb(db.Config.OrbItem.Id, 1);
        PlayerProfileService.SaveAndNotify();
        return new PassiveActionResult(true, $"Removed {node.Name} (-{goldCost} Gold, +1 {db.Config.OrbItem.DisplayName}).");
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

    private static bool IsAdjacentToAllocated(PassiveTreeDatabase db, PassiveTreeState state, string nodeId)
    {
        foreach (string neighborId in db.GetNeighbors(nodeId))
        {
            if (state.IsAllocated(neighborId))
            {
                return true;
            }
        }
        return false;
    }

    // BFS from Origin over remaining allocated nodes to ensure removing candidateId leaves no disconnected island.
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
            string cur = queue.Dequeue();
            foreach (string next in db.GetNeighbors(cur))
            {
                if (remaining.Contains(next) && visited.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return visited.Count == remaining.Count;
    }
}
