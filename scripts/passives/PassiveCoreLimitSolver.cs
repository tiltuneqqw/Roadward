using System;
using System.Collections.Generic;

namespace LetTheDeadManTalk.Passives;

// Enforces "max 1 Core per branch; shared adjacent Cores occupy either free branch slot"
// using exact maximum bipartite matching (Kuhn's algorithm), so allocation order never matters.
public static class PassiveCoreLimitSolver
{
    public static int GetMaxCoreSlots(PassiveTreeDatabase db)
    {
        return db.Branches.Count > 0 ? db.Branches.Count : CountDistinctNonOriginBranches(db);
    }

    public static int CountAllocatedCores(PassiveTreeDatabase db, PassiveTreeState state)
    {
        int count = 0;
        for (int i = 0; i < state.AllocatedNodeIds.Count; i++)
        {
            PassiveNodeDefinition? n = db.FindNode(state.AllocatedNodeIds[i]);
            if (n != null && n.Tier == PassiveNodeTier.Core)
            {
                count++;
            }
        }
        return count;
    }

    public static bool CanAllocateCore(
        PassiveTreeDatabase db,
        PassiveTreeState state,
        PassiveNodeDefinition candidate,
        out string reason)
    {
        reason = string.Empty;
        if (candidate.Tier != PassiveNodeTier.Core)
        {
            return true;
        }

        var cores = new List<PassiveNodeDefinition>();
        for (int i = 0; i < state.AllocatedNodeIds.Count; i++)
        {
            PassiveNodeDefinition? n = db.FindNode(state.AllocatedNodeIds[i]);
            if (n != null && n.Tier == PassiveNodeTier.Core)
            {
                cores.Add(n);
            }
        }
        cores.Add(candidate);

        int maxSlots = GetMaxCoreSlots(db);
        if (cores.Count > maxSlots)
        {
            reason = $"Core limit reached ({maxSlots}/{maxSlots} max).";
            return false;
        }

        if (TryMatchAllCores(cores, out _))
        {
            return true;
        }

        string branchLabel = FormatCoreBranches(db, candidate);
        reason = $"Core slot occupied for {branchLabel} (max 1 Core per branch).";
        return false;
    }

    public static bool TryMatchAllCores(
        IReadOnlyList<PassiveNodeDefinition> cores,
        out Dictionary<string, PassiveNodeDefinition> slotToCore)
    {
        slotToCore = new Dictionary<string, PassiveNodeDefinition>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < cores.Count; i++)
        {
            visited.Clear();
            if (!TryAugment(cores[i], slotToCore, visited))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryAugment(
        PassiveNodeDefinition core,
        Dictionary<string, PassiveNodeDefinition> slotToCore,
        HashSet<string> visited)
    {
        List<string> eligible = GetEligibleBranches(core);
        for (int i = 0; i < eligible.Count; i++)
        {
            string branchId = eligible[i];
            if (!visited.Add(branchId)) continue;

            if (!slotToCore.TryGetValue(branchId, out PassiveNodeDefinition? occupant)
                || TryAugment(occupant, slotToCore, visited))
            {
                slotToCore[branchId] = core;
                return true;
            }
        }

        return false;
    }

    public static List<string> GetEligibleBranches(PassiveNodeDefinition node)
    {
        if (node.CoreBranches != null && node.CoreBranches.Count > 0)
        {
            return node.CoreBranches;
        }

        var list = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(node.BranchId) && !string.Equals(node.BranchId, "origin", StringComparison.OrdinalIgnoreCase))
        {
            list.Add(node.BranchId);
        }
        if (!string.IsNullOrWhiteSpace(node.SecondaryBranchId) && !list.Contains(node.SecondaryBranchId))
        {
            list.Add(node.SecondaryBranchId);
        }
        return list;
    }

    private static string FormatCoreBranches(PassiveTreeDatabase db, PassiveNodeDefinition core)
    {
        List<string> branches = GetEligibleBranches(core);
        if (branches.Count == 0) return "this branch";
        if (branches.Count == 1) return db.FindBranch(branches[0])?.DisplayName ?? branches[0];
        string a = db.FindBranch(branches[0])?.DisplayName ?? branches[0];
        string b = db.FindBranch(branches[1])?.DisplayName ?? branches[1];
        return $"{a} / {b}";
    }

    private static int CountDistinctNonOriginBranches(PassiveTreeDatabase db)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < db.Nodes.Count; i++)
        {
            string b = db.Nodes[i].BranchId;
            if (!string.IsNullOrWhiteSpace(b) && !string.Equals(b, "origin", StringComparison.OrdinalIgnoreCase))
            {
                set.Add(b);
            }
        }
        return set.Count;
    }
}
