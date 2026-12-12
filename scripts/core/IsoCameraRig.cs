using System;
using Godot;

namespace LetTheDeadManTalk.Core;

public partial class IsoCameraRig : Node3D
{
    [Export]
    public NodePath TargetPath { get; set; } = new();

    [Export]
    public Vector3 CameraOffset { get; set; } = new(12.0f, 17.0f, 12.0f);

    [Export]
    public float CameraFov { get; set; } = 30.0f;

    private Node3D? _target;
    private Camera3D? _camera;
    private float _followSmoothness = 7.5f;

    public override void _Ready()
    {
        _followSmoothness = BalanceLoader.Get().Camera.FollowSmoothness;
        _camera = GetNodeOrNull<Camera3D>("Camera3D");

        if (!TargetPath.IsEmpty)
        {
            _target = GetNodeOrNull<Node3D>(TargetPath);
        }

        if (_camera != null)
        {
            _camera.Projection = Camera3D.ProjectionType.Perspective;
            _camera.Fov = CameraFov;
            _camera.Position = CameraOffset;
            _camera.LookAt(GlobalPosition, Vector3.Up);
        }

        if (_target != null)
        {
            GlobalPosition = _target.GlobalPosition;
        }
    }

    public override void _Process(double delta)
    {
        if (_target == null || !IsInstanceValid(_target))
        {
            return;
        }

        float weight = 1.0f - MathF.Exp(-_followSmoothness * (float)delta);
        GlobalPosition = GlobalPosition.Lerp(_target.GlobalPosition, weight);
    }
}
