using Godot;

namespace LetTheDeadManTalk.Core;

public partial class ArenaNavigationBaker : NavigationRegion3D
{
    [Export]
    public float AgentRadius { get; set; } = 0.55f;

    [Export]
    public float AgentHeight { get; set; } = 2.0f;

    public override void _Ready()
    {
        if (NavigationMesh == null)
        {
            NavigationMesh = new NavigationMesh();
        }

        NavigationMesh.AgentRadius = AgentRadius;
        NavigationMesh.AgentHeight = AgentHeight;
        NavigationMesh.AgentMaxSlope = 45.0f;
        NavigationMesh.CellSize = 0.25f;
        NavigationMesh.CellHeight = 0.25f;
        NavigationMesh.GeometryParsedGeometryType = NavigationMesh.ParsedGeometryType.StaticColliders;
        NavigationMesh.GeometrySourceGeometryMode = NavigationMesh.SourceGeometryMode.RootNodeChildren;

        // Bake synchronously at startup so pathfinding is ready on the first physics tick.
        BakeNavigationMesh(false);
    }
}
