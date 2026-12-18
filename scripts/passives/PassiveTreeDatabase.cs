using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Passives;

public sealed class PassiveTreeDatabase
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("config")]
    public PassiveTreeConfig Config { get; set; } = new();

    [JsonPropertyName("layoutPath")]
    public string? LayoutPath { get; set; }

    [JsonPropertyName("branches")]
    public List<PassiveBranchDefinition> Branches { get; set; } = new();

    [JsonPropertyName("nodeContent")]
    public Dictionary<string, NodeContentSpec>? NodeContent { get; set; }

    [JsonPropertyName("nodes")]
    public List<PassiveNodeDefinition> Nodes { get; set; } = new();

    private Dictionary<string, PassiveNodeDefinition>? _nodeMap;
    private Dictionary<string, PassiveBranchDefinition>? _branchMap;
    private Dictionary<string, HashSet<string>>? _adjacency;
    private readonly List<(PassiveNodeDefinition A, PassiveNodeDefinition B)> _uniqueEdges = new();

    public IReadOnlyList<(PassiveNodeDefinition A, PassiveNodeDefinition B)> UniqueEdges
    {
        get
        {
            if (_adjacency == null) BuildIndex();
            return _uniqueEdges;
        }
    }

    public void BuildIndex()
    {
        List<PassiveNodeDefinition>? layoutNodes = PassiveTreeLayoutLoader.TryLoadFromLayout(this);
        if (layoutNodes != null && layoutNodes.Count > 0)
        {
            Nodes = layoutNodes;
        }

        _nodeMap = new Dictionary<string, PassiveNodeDefinition>(Nodes.Count, StringComparer.Ordinal);
        _branchMap = new Dictionary<string, PassiveBranchDefinition>(Branches.Count, StringComparer.Ordinal);
        _adjacency = new Dictionary<string, HashSet<string>>(Nodes.Count, StringComparer.Ordinal);
        _uniqueEdges.Clear();

        for (int i = 0; i < Branches.Count; i++)
        {
            PassiveBranchDefinition b = Branches[i];
            if (!string.IsNullOrWhiteSpace(b.Id)) _branchMap[b.Id] = b;
        }

        for (int i = 0; i < Nodes.Count; i++)
        {
            PassiveNodeDefinition n = Nodes[i];
            if (string.IsNullOrWhiteSpace(n.Id)) continue;
            _nodeMap[n.Id] = n;
            _adjacency[n.Id] = new HashSet<string>(StringComparer.Ordinal);
        }

        // Normalize edges to be symmetric (undirected graph) and cache deduplicated draw edges.
        var edgeKeys = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Nodes.Count; i++)
        {
            PassiveNodeDefinition n = Nodes[i];
            if (!_adjacency.TryGetValue(n.Id, out HashSet<string>? set)) continue;
            for (int j = 0; j < n.Neighbors.Count; j++)
            {
                string otherId = n.Neighbors[j];
                if (string.Equals(otherId, n.Id, StringComparison.Ordinal)) continue;
                if (!_adjacency.TryGetValue(otherId, out HashSet<string>? otherSet)) continue;
                set.Add(otherId);
                otherSet.Add(n.Id);

                string key = string.CompareOrdinal(n.Id, otherId) < 0 ? $"{n.Id}|{otherId}" : $"{otherId}|{n.Id}";
                if (edgeKeys.Add(key) && _nodeMap.TryGetValue(otherId, out PassiveNodeDefinition? otherNode))
                {
                    _uniqueEdges.Add((n, otherNode));
                }
            }
        }

        DetectCoreBranches();
    }

    // Automatically detects which Core nodes are shared across two adjacent branches based on neighbor sectors.
    private void DetectCoreBranches()
    {
        if (_nodeMap == null || _adjacency == null) return;

        for (int i = 0; i < Nodes.Count; i++)
        {
            PassiveNodeDefinition n = Nodes[i];
            n.CoreBranches.Clear();
            if (n.Tier != PassiveNodeTier.Core) continue;

            if (!string.IsNullOrWhiteSpace(n.BranchId) && !string.Equals(n.BranchId, "origin", StringComparison.OrdinalIgnoreCase))
            {
                n.CoreBranches.Add(n.BranchId);
            }
            if (!string.IsNullOrWhiteSpace(n.SecondaryBranchId) && !n.CoreBranches.Contains(n.SecondaryBranchId))
            {
                n.CoreBranches.Add(n.SecondaryBranchId);
            }

            if (_adjacency.TryGetValue(n.Id, out HashSet<string>? neighbors))
            {
                foreach (string nbId in neighbors)
                {
                    if (!_nodeMap.TryGetValue(nbId, out PassiveNodeDefinition? nb)) continue;
                    if (string.IsNullOrWhiteSpace(nb.BranchId) || string.Equals(nb.BranchId, "origin", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!n.CoreBranches.Contains(nb.BranchId))
                    {
                        n.CoreBranches.Add(nb.BranchId);
                    }
                }
            }

            if (n.CoreBranches.Count >= 2 && string.IsNullOrWhiteSpace(n.SecondaryBranchId))
            {
                n.SecondaryBranchId = n.CoreBranches[1];
            }
        }
    }

    public PassiveNodeDefinition? FindNode(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (_nodeMap == null) BuildIndex();
        return _nodeMap!.TryGetValue(id, out PassiveNodeDefinition? n) ? n : null;
    }

    public PassiveBranchDefinition? FindBranch(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (_branchMap == null) BuildIndex();
        return _branchMap!.TryGetValue(id, out PassiveBranchDefinition? b) ? b : null;
    }

    public IReadOnlyCollection<string> GetNeighbors(string nodeId)
    {
        if (_adjacency == null) BuildIndex();
        return _adjacency!.TryGetValue(nodeId, out HashSet<string>? set) ? set : Array.Empty<string>();
    }
}

public static class PassiveTreeDataLoader
{
    private const string ConfigPath = "res://data/passive_tree.json";
    private static PassiveTreeDatabase? _cached;

    public static PassiveTreeDatabase Get()
    {
        if (_cached != null) return _cached;
        return Reload();
    }

    public static PassiveTreeDatabase Reload()
    {
        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"PassiveTreeDataLoader: '{ConfigPath}' not found.");
            _cached = new PassiveTreeDatabase();
            _cached.BuildIndex();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"PassiveTreeDataLoader: failed to open '{ConfigPath}'.");
            _cached = new PassiveTreeDatabase();
            _cached.BuildIndex();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<PassiveTreeDatabase>(file.GetAsText()) ?? new PassiveTreeDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"PassiveTreeDataLoader: failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new PassiveTreeDatabase();
        }

        _cached.BuildIndex();
        return _cached;
    }
}
