using Godot;

namespace LetTheDeadManTalk.Core;

public partial class ArenaNavigationBaker : NavigationRegion3D
{
    [Export]
    public float AgentRadius { get; set; } = 0.55f;

    [Export]
    public float AgentHeight { get; set; } = 2.0f;

    [Export]
    public float CellSize { get; set; } = 0.25f;

    [Export]
    public float EdgeMaxError { get; set; } = 1.3f;

    [Export]
    public bool BakeOnReady { get; set; }

    public override void _Ready()
    {
        if (BakeOnReady)
        {
            BakeNow();
        }
    }

    public void BakeNow()
    {
        if (NavigationMesh == null)
        {
            NavigationMesh = new NavigationMesh();
        }

        NavigationMesh.AgentRadius = AgentRadius;
        NavigationMesh.AgentHeight = AgentHeight;
        NavigationMesh.AgentMaxSlope = 45.0f;
        NavigationMesh.CellSize = CellSize;
        NavigationMesh.CellHeight = 0.25f;
        NavigationMesh.EdgeMaxError = EdgeMaxError;
        NavigationMesh.GeometryParsedGeometryType = NavigationMesh.ParsedGeometryType.StaticColliders;
        NavigationMesh.GeometrySourceGeometryMode = NavigationMesh.SourceGeometryMode.RootNodeChildren;

        // Bake synchronously so pathfinding is ready on the first physics tick.
        BakeNavigationMesh(false);
    }
}
