using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Entities;

namespace LetTheDeadManTalk.Core;

public partial class IsoCameraRig : Node3D
{
    private const int MaxFocusPoints = 8;
    private const float MobCutoutRangeSq = 18.0f * 18.0f;

    [Export]
    public NodePath TargetPath { get; set; } = new();

    [Export]
    public Vector3 CameraOffset { get; set; } = new(17.9f, 18.4f, 17.9f);

    [Export]
    public float CameraFov { get; set; } = 30.0f;

    private enum CameraMode
    {
        FollowIsometric,
        Cinematic,
        TransitionToIsometric,
        TransitionToCinematic
    }

    private Node3D? _target;
    private Camera3D? _camera;
    private readonly List<ShaderMaterial> _occluderMaterials = new();
    private float _followSmoothness = 7.5f;
    private readonly Vector3[] _focusBuffer = new Vector3[MaxFocusPoints];
    private bool _followLocked;
    private float _offsetScale = 1.0f;
    private float _zoomStartScale = 1.0f;
    private float _zoomTargetScale = 1.0f;
    private float _zoomElapsed;
    private float _zoomDuration;

    private CameraMode _mode = CameraMode.FollowIsometric;
    private Vector3 _cinematicCamPos;
    private Vector3 _cinematicLookTarget;
    private float _cinematicFov = 36.0f;
    private float _cinematicSwayAmp;
    private float _cinematicTime;

    private Vector3 _transStartPos;
    private Vector3 _transStartLook;
    private float _transStartFov;
    private float _transElapsed;
    private float _transDuration = 1.4f;
    private Vector3 _currentLookTarget;

    public Camera3D? Camera => _camera;
    public bool IsTransitioning => _mode == CameraMode.TransitionToIsometric || _mode == CameraMode.TransitionToCinematic;

    public void SetFollowLocked(bool locked)
    {
        _followLocked = locked;
    }

    public void SetEntryZoom(float offsetScale)
    {
        _offsetScale = Mathf.Clamp(offsetScale, 0.35f, 2.0f);
        _zoomStartScale = _offsetScale;
        _zoomTargetScale = _offsetScale;
        _zoomDuration = 0.0f;
        if (_camera != null)
        {
            _camera.Position = CameraOffset * _offsetScale;
            _camera.LookAt(GlobalPosition, Vector3.Up);
        }
    }

    public void SmoothZoomToDefault(float duration = 0.85f)
    {
        _zoomStartScale = _offsetScale;
        _zoomTargetScale = 1.0f;
        _zoomElapsed = 0.0f;
        _zoomDuration = MathF.Max(0.1f, duration);
    }

    public void SetCinematicView(Vector3 camWorldPos, Vector3 lookTarget, float fov = 36.0f, float swayAmplitude = 0.14f)
    {
        _cinematicCamPos = camWorldPos;
        _cinematicLookTarget = lookTarget;
        _cinematicFov = fov;
        _cinematicSwayAmp = swayAmplitude;
        _cinematicTime = 0.0f;
        _mode = CameraMode.Cinematic;
        ApplyCameraTransform(camWorldPos, lookTarget, fov);
        UpdateOccluderUniforms();
    }

    public void TransitionToDefaultIsometric(float duration = 1.45f)
    {
        if (_camera == null)
        {
            _mode = CameraMode.FollowIsometric;
            return;
        }

        _transStartPos = _camera.GlobalPosition;
        _transStartLook = _mode == CameraMode.FollowIsometric ? GlobalPosition : _currentLookTarget;
        _transStartFov = _camera.Fov;
        _transElapsed = 0.0f;
        _transDuration = MathF.Max(0.15f, duration);
        _mode = CameraMode.TransitionToIsometric;
    }

    public void TransitionToCinematicView(Vector3 camWorldPos, Vector3 lookTarget, float fov = 36.0f, float duration = 1.15f, float swayAmplitude = 0.14f)
    {
        if (_camera == null)
        {
            SetCinematicView(camWorldPos, lookTarget, fov, swayAmplitude);
            return;
        }

        _cinematicCamPos = camWorldPos;
        _cinematicLookTarget = lookTarget;
        _cinematicFov = fov;
        _cinematicSwayAmp = swayAmplitude;
        _cinematicTime = 0.0f;

        _transStartPos = _camera.GlobalPosition;
        _transStartLook = _mode == CameraMode.FollowIsometric ? GlobalPosition : _currentLookTarget;
        _transStartFov = _camera.Fov;
        _transElapsed = 0.0f;
        _transDuration = MathF.Max(0.15f, duration);
        _mode = CameraMode.TransitionToCinematic;
    }

    public void SetOccluderMaterials(IReadOnlyList<ShaderMaterial> materials)
    {
        _occluderMaterials.Clear();
        for (int i = 0; i < materials.Count; i++)
        {
            _occluderMaterials.Add(materials[i]);
        }
        UpdateOccluderUniforms();
    }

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
        float dt = (float)delta;
        Vector3 targetPos = _target != null && IsInstanceValid(_target)
            ? _target.GetGlobalTransformInterpolated().Origin
            : GlobalPosition;

        switch (_mode)
        {
            case CameraMode.FollowIsometric:
                if (!_followLocked && _target != null && IsInstanceValid(_target))
                {
                    float weight = 1.0f - MathF.Exp(-_followSmoothness * dt);
                    GlobalPosition = GlobalPosition.Lerp(targetPos, weight);
                }
                if (_zoomDuration > 0.0f && _camera != null)
                {
                    _zoomElapsed += dt;
                    float tZoom = Mathf.Clamp(_zoomElapsed / _zoomDuration, 0.0f, 1.0f);
                    float easedZoom = 1.0f - MathF.Pow(1.0f - tZoom, 3.0f);
                    _offsetScale = Mathf.Lerp(_zoomStartScale, _zoomTargetScale, easedZoom);
                    _camera.Position = CameraOffset * _offsetScale;
                    if (tZoom >= 1.0f)
                    {
                        _zoomDuration = 0.0f;
                        _offsetScale = _zoomTargetScale;
                    }
                }
                break;

            case CameraMode.Cinematic:
                _cinematicTime += dt;
                Vector3 sway = new(
                    MathF.Sin(_cinematicTime * 0.45f) * _cinematicSwayAmp,
                    MathF.Sin(_cinematicTime * 0.31f + 1.1f) * (_cinematicSwayAmp * 0.35f),
                    MathF.Cos(_cinematicTime * 0.38f) * (_cinematicSwayAmp * 0.7f));
                ApplyCameraTransform(_cinematicCamPos + sway, _cinematicLookTarget, _cinematicFov);
                break;

            case CameraMode.TransitionToIsometric:
                _transElapsed += dt;
                float tIso = Mathf.Clamp(_transElapsed / _transDuration, 0.0f, 1.0f);
                float easedIso = EaseInOutCubic(tIso);
                Vector3 endPos = targetPos + CameraOffset;
                Vector3 curPos = _transStartPos.Lerp(endPos, easedIso);
                Vector3 curLook = _transStartLook.Lerp(targetPos, easedIso);
                float curFov = Mathf.Lerp(_transStartFov, CameraFov, easedIso);
                GlobalPosition = targetPos;
                ApplyCameraTransform(curPos, curLook, curFov);
                if (tIso >= 1.0f)
                {
                    _mode = CameraMode.FollowIsometric;
                    if (_camera != null)
                    {
                        _camera.Fov = CameraFov;
                        _camera.Position = CameraOffset;
                        _camera.LookAt(GlobalPosition, Vector3.Up);
                    }
                }
                break;

            case CameraMode.TransitionToCinematic:
                _transElapsed += dt;
                float tCin = Mathf.Clamp(_transElapsed / _transDuration, 0.0f, 1.0f);
                float easedCin = EaseInOutCubic(tCin);
                ApplyCameraTransform(
                    _transStartPos.Lerp(_cinematicCamPos, easedCin),
                    _transStartLook.Lerp(_cinematicLookTarget, easedCin),
                    Mathf.Lerp(_transStartFov, _cinematicFov, easedCin));
                if (tCin >= 1.0f)
                {
                    _mode = CameraMode.Cinematic;
                    _cinematicTime = 0.0f;
                }
                break;
        }

        UpdateOccluderUniforms();
    }

    private void ApplyCameraTransform(Vector3 worldPos, Vector3 lookTarget, float fov)
    {
        if (_camera == null)
        {
            return;
        }

        _currentLookTarget = lookTarget;
        _camera.Fov = fov;
        _camera.GlobalPosition = worldPos;
        if (worldPos.DistanceSquaredTo(lookTarget) > 0.001f)
        {
            _camera.LookAt(lookTarget, Vector3.Up);
        }
    }

    private static float EaseInOutCubic(float t)
    {
        return t < 0.5f ? 4.0f * t * t * t : 1.0f - MathF.Pow(-2.0f * t + 2.0f, 3.0f) * 0.5f;
    }

    private void UpdateOccluderUniforms()
    {
        if (_occluderMaterials.Count == 0 || _camera == null)
        {
            return;
        }

        int count = 0;
        Vector3 playerPos = _target != null && IsInstanceValid(_target)
            ? _target.GetGlobalTransformInterpolated().Origin
            : GlobalPosition;
        _focusBuffer[count++] = playerPos + new Vector3(0.0f, 1.0f, 0.0f);

        SceneTree? tree = GetTree();
        if (tree != null)
        {
            foreach (Node node in tree.GetNodesInGroup(Enemy.GroupName))
            {
                if (count >= MaxFocusPoints)
                {
                    break;
                }

                if (node is not Enemy enemy || !IsInstanceValid(enemy) || !enemy.IsAlive)
                {
                    continue;
                }

                if (enemy.GlobalPosition.DistanceSquaredTo(playerPos) <= MobCutoutRangeSq)
                {
                    _focusBuffer[count++] = enemy.GlobalPosition + new Vector3(0.0f, 1.0f, 0.0f);
                }
            }
        }

        Vector3 camPos = _camera.GlobalPosition;
        for (int i = 0; i < _occluderMaterials.Count; i++)
        {
            ShaderMaterial mat = _occluderMaterials[i];
            mat.SetShaderParameter("cam_pos", camPos);
            mat.SetShaderParameter("focus_count", count);
            mat.SetShaderParameter("focus_points", _focusBuffer);
        }
    }
}
