using System;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.UI;

public partial class SkillHitboxDebugVisual : Node3D
{
    private const float LifetimeSeconds = 0.85f;
    private const float GroundY = 0.08f;
    private const int Segments = 36;

    private float _elapsed;
    private StandardMaterial3D _fillMat = null!;
    private StandardMaterial3D _outlineMat = null!;
    private float _baseFillAlpha;

    public static void SpawnSector(
        Node parent,
        Vector3 origin,
        Vector3 forward,
        float radius,
        float coneAngleDeg,
        Color color)
    {
        if (!DebugTestState.ShowSkillHitboxes || radius <= 0.05f)
        {
            return;
        }

        Vector3 dir = forward;
        dir.Y = 0.0f;
        dir = dir.LengthSquared() > 0.0001f ? dir.Normalized() : Vector3.Forward;
        float yaw = MathF.Atan2(dir.X, dir.Z);

        var node = new SkillHitboxDebugVisual
        {
            Name = "DebugSkillHitbox",
            _baseFillAlpha = 0.24f
        };
        node.BuildSectorMeshes(radius, coneAngleDeg, color);
        parent.AddChild(node);
        node.GlobalPosition = new Vector3(origin.X, GroundY, origin.Z);
        node.Rotation = new Vector3(0.0f, yaw, 0.0f);
    }

    public static void SpawnDashLine(
        Node parent,
        Vector3 startPos,
        Vector3 endPos,
        float halfWidth,
        Color color)
    {
        if (!DebugTestState.ShowSkillHitboxes)
        {
            return;
        }

        Vector3 delta = endPos - startPos;
        delta.Y = 0.0f;
        float length = MathF.Max(0.25f, delta.Length());
        Vector3 dir = delta.LengthSquared() > 0.0001f ? delta / length : Vector3.Forward;
        float yaw = MathF.Atan2(dir.X, dir.Z);

        var node = new SkillHitboxDebugVisual
        {
            Name = "DebugStabHitbox",
            _baseFillAlpha = 0.28f
        };
        node.BuildRectMeshes(halfWidth, length, color);
        parent.AddChild(node);
        node.GlobalPosition = new Vector3(startPos.X, GroundY, startPos.Z);
        node.Rotation = new Vector3(0.0f, yaw, 0.0f);
    }

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;
        float t = Mathf.Clamp(_elapsed / LifetimeSeconds, 0.0f, 1.0f);
        float fade = 1.0f - t * t;

        Color f = _fillMat.AlbedoColor;
        f.A = _baseFillAlpha * fade;
        _fillMat.AlbedoColor = f;

        Color o = _outlineMat.AlbedoColor;
        o.A = 0.92f * fade;
        _outlineMat.AlbedoColor = o;

        if (t >= 1.0f)
        {
            QueueFree();
        }
    }

    private void BuildSectorMeshes(float radius, float coneAngleDeg, Color color)
    {
        CreateMaterials(color);
        bool isFullCircle = coneAngleDeg >= 359.0f;
        float halfRad = isFullCircle ? MathF.PI : Mathf.DegToRad(coneAngleDeg * 0.5f);

        var fillMesh = new ImmediateMesh();
        fillMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < Segments; i++)
        {
            float a0 = Mathf.Lerp(-halfRad, halfRad, i / (float)Segments);
            float a1 = Mathf.Lerp(-halfRad, halfRad, (i + 1) / (float)Segments);
            fillMesh.SurfaceAddVertex(Vector3.Zero);
            fillMesh.SurfaceAddVertex(new Vector3(MathF.Sin(a0) * radius, 0.0f, MathF.Cos(a0) * radius));
            fillMesh.SurfaceAddVertex(new Vector3(MathF.Sin(a1) * radius, 0.0f, MathF.Cos(a1) * radius));
        }
        fillMesh.SurfaceEnd();

        var outlineMesh = new ImmediateMesh();
        outlineMesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
        if (!isFullCircle)
        {
            outlineMesh.SurfaceAddVertex(Vector3.Zero);
        }
        for (int i = 0; i <= Segments; i++)
        {
            float a = Mathf.Lerp(-halfRad, halfRad, i / (float)Segments);
            outlineMesh.SurfaceAddVertex(new Vector3(MathF.Sin(a) * radius, 0.02f, MathF.Cos(a) * radius));
        }
        if (!isFullCircle)
        {
            outlineMesh.SurfaceAddVertex(Vector3.Zero);
        }
        outlineMesh.SurfaceEnd();

        AttachMeshes(fillMesh, outlineMesh);
    }

    private void BuildRectMeshes(float halfW, float length, Color color)
    {
        CreateMaterials(color);

        Vector3 bl = new(-halfW, 0.0f, 0.0f);
        Vector3 br = new(halfW, 0.0f, 0.0f);
        Vector3 fl = new(-halfW, 0.0f, length);
        Vector3 fr = new(halfW, 0.0f, length);

        var fillMesh = new ImmediateMesh();
        fillMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        fillMesh.SurfaceAddVertex(bl); fillMesh.SurfaceAddVertex(br); fillMesh.SurfaceAddVertex(fr);
        fillMesh.SurfaceAddVertex(bl); fillMesh.SurfaceAddVertex(fr); fillMesh.SurfaceAddVertex(fl);
        fillMesh.SurfaceEnd();

        var outlineMesh = new ImmediateMesh();
        outlineMesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
        outlineMesh.SurfaceAddVertex(bl + Vector3.Up * 0.02f);
        outlineMesh.SurfaceAddVertex(br + Vector3.Up * 0.02f);
        outlineMesh.SurfaceAddVertex(fr + Vector3.Up * 0.02f);
        outlineMesh.SurfaceAddVertex(fl + Vector3.Up * 0.02f);
        outlineMesh.SurfaceAddVertex(bl + Vector3.Up * 0.02f);
        outlineMesh.SurfaceEnd();

        AttachMeshes(fillMesh, outlineMesh);
    }

    private void CreateMaterials(Color color)
    {
        _fillMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
            AlbedoColor = new Color(color.R, color.G, color.B, _baseFillAlpha)
        };
        _outlineMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,
            AlbedoColor = new Color(color.R, color.G, color.B, 0.92f)
        };
    }

    private void AttachMeshes(Mesh fill, Mesh outline)
    {
        AddChild(new MeshInstance3D
        {
            Mesh = fill,
            MaterialOverride = _fillMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        AddChild(new MeshInstance3D
        {
            Mesh = outline,
            MaterialOverride = _outlineMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
