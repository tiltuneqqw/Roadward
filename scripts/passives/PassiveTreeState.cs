using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace LetTheDeadManTalk.Passives;

public sealed class PassiveTreeState
{
    [JsonPropertyName("allocatedNodeIds")]
    public List<string> AllocatedNodeIds { get; set; } = new();

    [JsonPropertyName("claimedBossRewardLevels")]
    public List<int> ClaimedBossRewardLevels { get; set; } = new();

    public void EnsureInitialized(string originNodeId)
    {
        AllocatedNodeIds ??= new List<string>();
        ClaimedBossRewardLevels ??= new List<int>();

        if (!string.IsNullOrWhiteSpace(originNodeId) && !IsAllocated(originNodeId))
        {
            AllocatedNodeIds.Insert(0, originNodeId);
        }
    }

    public bool IsAllocated(string nodeId)
    {
        for (int i = 0; i < AllocatedNodeIds.Count; i++)
        {
            if (string.Equals(AllocatedNodeIds[i], nodeId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    public bool HasClaimedBossLevel(int level)
    {
        return ClaimedBossRewardLevels.Contains(level);
    }

    public bool MarkBossLevelClaimed(int level)
    {
        if (level < 1 || ClaimedBossRewardLevels.Contains(level))
        {
            return false;
        }

        ClaimedBossRewardLevels.Add(level);
        ClaimedBossRewardLevels.Sort();
        return true;
    }

    public int GetSpentPointCount(string originNodeId)
    {
        int count = 0;
        for (int i = 0; i < AllocatedNodeIds.Count; i++)
        {
            if (!string.Equals(AllocatedNodeIds[i], originNodeId, StringComparison.Ordinal))
            {
                count++;
            }
        }
        return count;
    }
}
