using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace LetTheDeadManTalk.Passives;

public sealed class TemplateNodeSlot
{
    [JsonPropertyName("slot")]
    public string Slot { get; set; } = string.Empty;

    [JsonPropertyName("tier")]
    public PassiveNodeTier Tier { get; set; } = PassiveNodeTier.Minor;

    [JsonPropertyName("angleOffset")]
    public float AngleOffset { get; set; }

    [JsonPropertyName("radius")]
    public float Radius { get; set; }

    [JsonPropertyName("offsetX")]
    public float OffsetX { get; set; }

    [JsonPropertyName("offsetY")]
    public float OffsetY { get; set; }

    // Supports: "origin", "<slot>" (same branch), "prev:<slot>" / "next:<slot>" (adjacent branch).
    [JsonPropertyName("connectTo")]
    public List<string> ConnectTo { get; set; } = new();

    // Optional label suffix appended to Minor/Major branch names (e.g. "I", "II", "Left").
    [JsonPropertyName("nameSuffix")]
    public string NameSuffix { get; set; } = string.Empty;
}

public sealed class BridgeTemplateConfig
{
    [JsonPropertyName("radius")]
    public float Radius { get; set; } = 585.0f;

    // Slot on branchA (clockwise-earlier branch) connected to the bridge Core.
    [JsonPropertyName("leftSlot")]
    public string LeftSlot { get; set; } = "major_r";

    // Slot on branchB (clockwise-next branch) connected to the bridge Core.
    [JsonPropertyName("rightSlot")]
    public string RightSlot { get; set; } = "major_l";
}

public sealed class BranchTemplateConfig
{
    [JsonPropertyName("originName")]
    public string OriginName { get; set; } = "Awakened Core";

    [JsonPropertyName("originDescription")]
    public string OriginDescription { get; set; } = "The center of your passive atlas. All 12 disciplines radiate from here.";

    [JsonPropertyName("nodes")]
    public List<TemplateNodeSlot> Nodes { get; set; } = new();

    [JsonPropertyName("bridge")]
    public BridgeTemplateConfig? Bridge { get; set; }
}

public sealed class BranchTierSpec
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("effects")]
    public List<PassiveEffectDefinition> Effects { get; set; } = new();
}

public sealed class BridgeNodeSpec
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("branchA")]
    public string BranchA { get; set; } = string.Empty;

    [JsonPropertyName("branchB")]
    public string BranchB { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("isPlaceholder")]
    public bool IsPlaceholder { get; set; }

    [JsonPropertyName("radius")]
    public float? Radius { get; set; }

    [JsonPropertyName("effects")]
    public List<PassiveEffectDefinition> Effects { get; set; } = new();
}

public sealed class NodeOverrideSpec
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("tier")]
    public PassiveNodeTier? Tier { get; set; }

    [JsonPropertyName("isPlaceholder")]
    public bool? IsPlaceholder { get; set; }

    [JsonPropertyName("angleDeg")]
    public float? AngleDeg { get; set; }

    [JsonPropertyName("radius")]
    public float? Radius { get; set; }

    [JsonPropertyName("effects")]
    public List<PassiveEffectDefinition>? Effects { get; set; }
}
