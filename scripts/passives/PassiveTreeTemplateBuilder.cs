using System;
using System.Collections.Generic;

namespace LetTheDeadManTalk.Passives;

// Expands a single reusable BranchTemplate across all branches + bridges + optional overrides/custom nodes.
public static class PassiveTreeTemplateBuilder
{
    public static List<PassiveNodeDefinition> BuildExpandedNodes(PassiveTreeDatabase db)
    {
        BranchTemplateConfig? tpl = db.BranchTemplate;
        if (tpl == null || tpl.Nodes.Count == 0)
        {
            return db.Nodes;
        }

        string originId = string.IsNullOrWhiteSpace(db.Config.OriginNodeId) ? "origin" : db.Config.OriginNodeId;
        var result = new List<PassiveNodeDefinition>
        {
            new()
            {
                Id = originId,
                BranchId = "origin",
                Tier = PassiveNodeTier.Origin,
                Name = tpl.OriginName,
                Description = tpl.OriginDescription,
                AngleDeg = 0.0f,
                Radius = 0.0f
            }
        };

        int branchCount = db.Branches.Count;
        for (int bi = 0; bi < branchCount; bi++)
        {
            PassiveBranchDefinition branch = db.Branches[bi];
            PassiveBranchDefinition prevBranch = db.Branches[(bi - 1 + branchCount) % branchCount];
            PassiveBranchDefinition nextBranch = db.Branches[(bi + 1) % branchCount];

            for (int si = 0; si < tpl.Nodes.Count; si++)
            {
                TemplateNodeSlot slot = tpl.Nodes[si];
                string nodeId = MakeNodeId(branch.Id, slot.Slot);
                BranchTierSpec? spec = ResolveTierSpec(branch, slot.Tier);

                string baseName = !string.IsNullOrWhiteSpace(spec?.Name) ? spec.Name : $"{branch.DisplayName} {slot.Tier}";
                string fullName = string.IsNullOrWhiteSpace(slot.NameSuffix) ? baseName : $"{baseName} {slot.NameSuffix}";
                string desc = !string.IsNullOrWhiteSpace(spec?.Description) ? spec.Description : branch.Description;

                var neighbors = new List<string>(slot.ConnectTo.Count);
                for (int ci = 0; ci < slot.ConnectTo.Count; ci++)
                {
                    string target = ResolveConnectionTarget(slot.ConnectTo[ci], originId, branch.Id, prevBranch.Id, nextBranch.Id);
                    if (!string.IsNullOrWhiteSpace(target))
                    {
                        neighbors.Add(target);
                    }
                }

                var node = new PassiveNodeDefinition
                {
                    Id = nodeId,
                    BranchId = branch.Id,
                    Tier = slot.Tier,
                    Name = fullName,
                    Description = desc,
                    IsPlaceholder = branch.IsPlaceholder,
                    AngleDeg = NormalizeAngle(branch.AngleDeg + slot.AngleOffset),
                    Radius = slot.Radius,
                    OffsetX = slot.OffsetX,
                    OffsetY = slot.OffsetY,
                    Neighbors = neighbors,
                    Effects = spec != null ? CloneEffects(spec.Effects) : new List<PassiveEffectDefinition>()
                };

                ApplyOverrideIfPresent(db, node);
                result.Add(node);
            }
        }

        AppendBridges(db, tpl, result);

        if (db.CustomNodes != null)
        {
            for (int i = 0; i < db.CustomNodes.Count; i++)
            {
                result.Add(db.CustomNodes[i]);
            }
        }

        return result;
    }

    private static void AppendBridges(PassiveTreeDatabase db, BranchTemplateConfig tpl, List<PassiveNodeDefinition> result)
    {
        if (db.Bridges == null || db.Bridges.Count == 0 || tpl.Bridge == null) return;

        var branchById = new Dictionary<string, PassiveBranchDefinition>(StringComparer.Ordinal);
        for (int i = 0; i < db.Branches.Count; i++)
        {
            branchById[db.Branches[i].Id] = db.Branches[i];
        }

        for (int i = 0; i < db.Bridges.Count; i++)
        {
            BridgeNodeSpec b = db.Bridges[i];
            if (!branchById.TryGetValue(b.BranchA, out PassiveBranchDefinition? brA)) continue;
            if (!branchById.TryGetValue(b.BranchB, out PassiveBranchDefinition? brB)) continue;

            float midAngle = ComputeMidAngleDeg(brA.AngleDeg, brB.AngleDeg);
            var neighbors = new List<string>();
            if (!string.IsNullOrWhiteSpace(tpl.Bridge.LeftSlot)) neighbors.Add(MakeNodeId(brA.Id, tpl.Bridge.LeftSlot));
            if (!string.IsNullOrWhiteSpace(tpl.Bridge.RightSlot)) neighbors.Add(MakeNodeId(brB.Id, tpl.Bridge.RightSlot));

            var node = new PassiveNodeDefinition
            {
                Id = b.Id,
                BranchId = b.BranchA,
                SecondaryBranchId = b.BranchB,
                Tier = PassiveNodeTier.Core,
                Name = b.Name,
                Description = b.Description,
                IsPlaceholder = b.IsPlaceholder || brA.IsPlaceholder || brB.IsPlaceholder,
                AngleDeg = midAngle,
                Radius = b.Radius ?? tpl.Bridge.Radius,
                Neighbors = neighbors,
                Effects = CloneEffects(b.Effects)
            };

            ApplyOverrideIfPresent(db, node);
            result.Add(node);
        }
    }

    private static string ResolveConnectionTarget(string raw, string originId, string branchId, string prevBranchId, string nextBranchId)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        if (string.Equals(raw, "origin", StringComparison.OrdinalIgnoreCase) || string.Equals(raw, originId, StringComparison.Ordinal))
        {
            return originId;
        }
        if (raw.StartsWith("prev:", StringComparison.OrdinalIgnoreCase))
        {
            return MakeNodeId(prevBranchId, raw[5..]);
        }
        if (raw.StartsWith("next:", StringComparison.OrdinalIgnoreCase))
        {
            return MakeNodeId(nextBranchId, raw[5..]);
        }
        return raw.Contains(':') ? raw : MakeNodeId(branchId, raw);
    }

    private static BranchTierSpec? ResolveTierSpec(PassiveBranchDefinition branch, PassiveNodeTier tier) => tier switch
    {
        PassiveNodeTier.Minor => branch.Minor,
        PassiveNodeTier.Major => branch.Major,
        PassiveNodeTier.Crucial => branch.Crucial,
        PassiveNodeTier.Core => branch.Core,
        _ => null
    };

    private static void ApplyOverrideIfPresent(PassiveTreeDatabase db, PassiveNodeDefinition node)
    {
        if (db.NodeOverrides == null || !db.NodeOverrides.TryGetValue(node.Id, out NodeOverrideSpec? ov) || ov == null) return;
        if (ov.Name != null) node.Name = ov.Name;
        if (ov.Description != null) node.Description = ov.Description;
        if (ov.Tier.HasValue) node.Tier = ov.Tier.Value;
        if (ov.IsPlaceholder.HasValue) node.IsPlaceholder = ov.IsPlaceholder.Value;
        if (ov.AngleDeg.HasValue) node.AngleDeg = ov.AngleDeg.Value;
        if (ov.Radius.HasValue) node.Radius = ov.Radius.Value;
        if (ov.Effects != null) node.Effects = CloneEffects(ov.Effects);
    }

    private static List<PassiveEffectDefinition> CloneEffects(List<PassiveEffectDefinition> src)
    {
        var copy = new List<PassiveEffectDefinition>(src.Count);
        for (int i = 0; i < src.Count; i++)
        {
            PassiveEffectDefinition e = src[i];
            copy.Add(new PassiveEffectDefinition
            {
                Kind = e.Kind,
                Trigger = e.Trigger,
                Stat = e.Stat,
                Op = e.Op,
                Value = e.Value,
                DurationSeconds = e.DurationSeconds,
                MaxStacks = e.MaxStacks,
                BuffLabel = e.BuffLabel
            });
        }
        return copy;
    }

    private static string MakeNodeId(string branchId, string slot) => $"{branchId}:{slot}";

    private static float NormalizeAngle(float deg)
    {
        float a = deg % 360.0f;
        return a < 0.0f ? a + 360.0f : a;
    }

    private static float ComputeMidAngleDeg(float a, float b)
    {
        float diff = ((b - a + 540.0f) % 360.0f) - 180.0f;
        return NormalizeAngle(a + diff * 0.5f);
    }
}
