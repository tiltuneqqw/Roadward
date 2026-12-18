using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Passives;

// Loads exported Godot layout JSON (schema v3) and applies branch defaults + per-node content from passive_tree.json.
public static class PassiveTreeLayoutLoader
{
    private sealed class LayoutFileDto
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = 3;

        [JsonPropertyName("nodes")]
        public List<LayoutNodeDto> Nodes { get; set; } = new();
    }

    private sealed class LayoutNodeDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("sector")]
        public string Sector { get; set; } = string.Empty;

        [JsonPropertyName("tier")]
        public PassiveNodeTier Tier { get; set; } = PassiveNodeTier.Minor;

        [JsonPropertyName("angleDeg")]
        public float AngleDeg { get; set; }

        [JsonPropertyName("radius")]
        public float Radius { get; set; }

        [JsonPropertyName("neighbors")]
        public List<string> Neighbors { get; set; } = new();
    }

    public static List<PassiveNodeDefinition>? TryLoadFromLayout(PassiveTreeDatabase db)
    {
        if (string.IsNullOrWhiteSpace(db.LayoutPath) || !FileAccess.FileExists(db.LayoutPath))
        {
            return null;
        }

        using FileAccess? file = FileAccess.Open(db.LayoutPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"PassiveTreeLayoutLoader: failed to open '{db.LayoutPath}'.");
            return null;
        }

        LayoutFileDto? layout;
        try
        {
            layout = JsonSerializer.Deserialize<LayoutFileDto>(file.GetAsText());
        }
        catch (JsonException ex)
        {
            GD.PushError($"PassiveTreeLayoutLoader: failed to parse '{db.LayoutPath}': {ex.Message}");
            return null;
        }

        if (layout == null || layout.Nodes.Count == 0)
        {
            return null;
        }

        Dictionary<string, PassiveBranchDefinition> branchMap = BuildBranchMap(db);
        var nodes = new List<PassiveNodeDefinition>(layout.Nodes.Count);

        for (int i = 0; i < layout.Nodes.Count; i++)
        {
            LayoutNodeDto src = layout.Nodes[i];
            if (string.IsNullOrWhiteSpace(src.Id)) continue;

            branchMap.TryGetValue(src.Sector, out PassiveBranchDefinition? branch);
            var node = new PassiveNodeDefinition
            {
                Id = src.Id,
                BranchId = src.Sector,
                Tier = src.Tier,
                AngleDeg = src.AngleDeg,
                Radius = src.Radius,
                Neighbors = src.Neighbors ?? new List<string>(),
                IsPlaceholder = branch?.IsPlaceholder ?? false
            };

            if (src.Tier == PassiveNodeTier.Origin)
            {
                node.Name = "Awakened Core";
                node.Description = "The center of your passive atlas. All disciplines radiate from here.";
            }
            else if (db.NodeContent != null && db.NodeContent.TryGetValue(src.Id, out NodeContentSpec? content) && content != null)
            {
                ApplyNodeContent(node, content, branch);
            }
            else
            {
                ApplyBranchFallback(node, branch);
            }

            nodes.Add(node);
        }

        EnsureAllSectorsHaveBranches(db, branchMap, nodes);
        return nodes;
    }

    private static void ApplyNodeContent(PassiveNodeDefinition node, NodeContentSpec content, PassiveBranchDefinition? branch)
    {
        if (content.Tier.HasValue) node.Tier = content.Tier.Value;
        if (content.IsPlaceholder.HasValue) node.IsPlaceholder = content.IsPlaceholder.Value;
        if (content.AngleDeg.HasValue) node.AngleDeg = content.AngleDeg.Value;
        if (content.Radius.HasValue) node.Radius = content.Radius.Value;

        node.Name = !string.IsNullOrWhiteSpace(content.Name)
            ? content.Name
            : $"{branch?.DisplayName ?? node.BranchId} {node.Tier}";

        if (content.Effects != null)
        {
            for (int i = 0; i < content.Effects.Count; i++)
            {
                node.Effects.Add(content.Effects[i].Clone());
            }
        }

        node.Description = PassiveDescriptionFormatter.ResolveDescription(
            content.Description,
            node.Effects,
            branch?.Description ?? "[Unconfigured node]");
    }

    private static void ApplyBranchFallback(PassiveNodeDefinition node, PassiveBranchDefinition? branch)
    {
        BranchTierSpec? spec = node.Tier switch
        {
            PassiveNodeTier.Minor => branch?.Minor,
            PassiveNodeTier.Major => branch?.Major,
            PassiveNodeTier.Crucial => branch?.Crucial,
            PassiveNodeTier.Core => branch?.Core,
            _ => null
        };

        node.Name = !string.IsNullOrWhiteSpace(spec?.Name) ? spec.Name : $"{branch?.DisplayName ?? node.BranchId} {node.Tier}";
        if (spec?.Effects != null)
        {
            for (int i = 0; i < spec.Effects.Count; i++)
            {
                node.Effects.Add(spec.Effects[i].Clone());
            }
        }

        node.Description = PassiveDescriptionFormatter.ResolveDescription(
            spec?.Description,
            node.Effects,
            branch?.Description ?? "[Unconfigured node]");
    }

    private static Dictionary<string, PassiveBranchDefinition> BuildBranchMap(PassiveTreeDatabase db)
    {
        var map = new Dictionary<string, PassiveBranchDefinition>(StringComparer.Ordinal);
        for (int i = 0; i < db.Branches.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(db.Branches[i].Id))
            {
                map[db.Branches[i].Id] = db.Branches[i];
            }
        }
        return map;
    }

    // Keep only branches present in layout (auto-adding unknown sectors) and sync each branch's center angle from its nodes.
    private static void EnsureAllSectorsHaveBranches(
        PassiveTreeDatabase db,
        Dictionary<string, PassiveBranchDefinition> existing,
        List<PassiveNodeDefinition> nodes)
    {
        var sectorAngles = new Dictionary<string, (float SinSum, float CosSum, int Count)>(StringComparer.Ordinal);
        var orderedSectors = new List<string>();

        for (int i = 0; i < nodes.Count; i++)
        {
            PassiveNodeDefinition n = nodes[i];
            if (n.Tier == PassiveNodeTier.Origin || string.IsNullOrWhiteSpace(n.BranchId)) continue;
            if (!sectorAngles.TryGetValue(n.BranchId, out var acc))
            {
                orderedSectors.Add(n.BranchId);
            }
            if (n.Tier != PassiveNodeTier.Core)
            {
                float rad = Mathf.DegToRad(n.AngleDeg);
                acc.SinSum += MathF.Sin(rad);
                acc.CosSum += MathF.Cos(rad);
                acc.Count++;
            }
            sectorAngles[n.BranchId] = acc;
        }

        var syncedBranches = new List<PassiveBranchDefinition>(orderedSectors.Count);
        for (int i = 0; i < orderedSectors.Count; i++)
        {
            string sectorId = orderedSectors[i];
            PassiveBranchDefinition branch = existing.TryGetValue(sectorId, out PassiveBranchDefinition? found)
                ? found
                : new PassiveBranchDefinition
                {
                    Id = sectorId,
                    DisplayName = sectorId.Replace('_', ' '),
                    ShortName = sectorId.ToUpperInvariant(),
                    ColorHex = "#CBD5E1"
                };

            var acc = sectorAngles[sectorId];
            if (acc.Count > 0)
            {
                float avgDeg = Mathf.RadToDeg(MathF.Atan2(acc.SinSum, acc.CosSum));
                branch.AngleDeg = (avgDeg % 360.0f + 360.0f) % 360.0f;
            }
            syncedBranches.Add(branch);
        }

        db.Branches = syncedBranches;
    }
}
