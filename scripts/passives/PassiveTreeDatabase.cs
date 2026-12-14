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

    [JsonPropertyName("branchTemplate")]
    public BranchTemplateConfig? BranchTemplate { get; set; }

    [JsonPropertyName("branches")]
    public List<PassiveBranchDefinition> Branches { get; set; } = new();

    [JsonPropertyName("bridges")]
    public List<BridgeNodeSpec>? Bridges { get; set; }

    [JsonPropertyName("nodeOverrides")]
    public Dictionary<string, NodeOverrideSpec>? NodeOverrides { get; set; }

    [JsonPropertyName("customNodes")]
    public List<PassiveNodeDefinition>? CustomNodes { get; set; }

    [JsonPropertyName("nodes")]
    public List<PassiveNodeDefinition> Nodes { get; set; } = new();

    private Dictionary<string, PassiveNodeDefinition>? _nodeMap;
    private Dictionary<string, PassiveBranchDefinition>? _branchMap;
    private Dictionary<string, HashSet<string>>? _adjacency;

    public void BuildIndex()
    {
        if (BranchTemplate != null && BranchTemplate.Nodes.Count > 0)
        {
            Nodes = PassiveTreeTemplateBuilder.BuildExpandedNodes(this);
        }

        _nodeMap = new Dictionary<string, PassiveNodeDefinition>(Nodes.Count, StringComparer.Ordinal);
        _branchMap = new Dictionary<string, PassiveBranchDefinition>(Branches.Count, StringComparer.Ordinal);
        _adjacency = new Dictionary<string, HashSet<string>>(Nodes.Count, StringComparer.Ordinal);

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

        // Normalize edges to be symmetric (undirected graph) so JSON only needs to declare a link once if desired.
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
