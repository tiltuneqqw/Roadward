using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Entities;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Hideout;

public partial class HideoutHero : CharacterBody3D
{
    public enum HeroState
    {
        Sitting,
        StandingUp,
        SittingDown,
        StandingIdle,
        RunningToTarget
    }

    private const string KnightModelPath = "res://assets/player/Knight.glb";
    private const float ArrivalDistance = 0.42f;

    public HeroState State { get; private set; } = HeroState.Sitting;
    public HideoutStation? TargetStation { get; private set; }

    public event Action? StoodUp;
    public event Action? Seated;

    private NavigationAgent3D _navAgent = null!;
    private Node3D? _knightModel;
    private AnimationPlayer? _animPlayer;
    private float _moveSpeed = 5.5f;
    private float _turnSpeed = 10.0f;
    private float _stateTimer;
    private string _currentAnim = string.Empty;

    private Vector3 _moveDestination;
    private Vector3? _facePointOnArrival;
    private bool _sitAfterArrival;
    private bool _pathNeedsSync;

    public override void _Ready()
    {
        PlayerBalanceConfig cfg = BalanceLoader.Get().Player;
        _moveSpeed = cfg.MoveSpeed;
        _turnSpeed = cfg.TurnSpeed;

        _navAgent = GetNode<NavigationAgent3D>("NavigationAgent3D");
        _navAgent.PathDesiredDistance = 0.55f;
        _navAgent.TargetDesiredDistance = 0.45f;

        PlayerProfileService.ProfileChanged += OnProfileChanged;

        SetupKnightVisual();
        AddChild(ContactShadow.Create(1.35f));
    }

    public override void _ExitTree()
    {
        PlayerProfileService.ProfileChanged -= OnProfileChanged;
    }

    private void OnProfileChanged()
    {
        HeroWeaponVisuals.ApplyEquippedWeapons(_knightModel);
    }

    public void PlaceSeatedAtCampfire(Vector3 sitPos, Vector3 campfirePos)
    {
        GlobalPosition = sitPos;
        SnapFacePoint(campfirePos);
        ResetPhysicsInterpolation();

        TargetStation = null;
        _facePointOnArrival = null;
        _sitAfterArrival = false;
        State = HeroState.Sitting;
        PlayAnim("Sit_Floor_Idle", blend: 0.0f);
    }

    public void PlaceStanding(Vector3 position, Vector3 faceTarget)
    {
        GlobalPosition = position;
        SnapFacePoint(faceTarget);
        ResetPhysicsInterpolation();

        TargetStation = null;
        _facePointOnArrival = null;
        _sitAfterArrival = false;
        State = HeroState.StandingIdle;
        PlayAnim("Idle_A", blend: 0.0f);
    }

    public void PlaceStanding(Vector3 position, float yawRadians)
    {
        GlobalPosition = position;
        Rotation = new Vector3(0.0f, yawRadians, 0.0f);
        ResetPhysicsInterpolation();

        TargetStation = null;
        _facePointOnArrival = null;
        _sitAfterArrival = false;
        State = HeroState.StandingIdle;
        PlayAnim("Idle_A", blend: 0.0f);
    }

    public void StandUp()
    {
        if (State != HeroState.Sitting)
        {
            return;
        }

        State = HeroState.StandingUp;
        if (_animPlayer != null && _animPlayer.HasAnimation("Sit_Floor_StandUp"))
        {
            PlayAnim("Sit_Floor_StandUp", blend: 0.12f, speedScale: 1.0f);
            Animation? anim = _animPlayer.GetAnimation("Sit_Floor_StandUp");
            _stateTimer = anim != null ? (float)anim.Length * 0.92f : 0.85f;
        }
        else
        {
            _stateTimer = 0.2f;
        }
    }

    public void RunToStation(HideoutStation station)
    {
        if (State == HeroState.Sitting || State == HeroState.StandingUp || State == HeroState.SittingDown)
        {
            return;
        }

        TargetStation = station;
        _moveDestination = station.Spec.StandPoint;
        _facePointOnArrival = station.Spec.Position;
        _sitAfterArrival = false;
        StartRunning();
    }

    public void ReturnToCampfireAndSit(Vector3 sitPos, Vector3 campfirePos)
    {
        if (State == HeroState.Sitting || State == HeroState.SittingDown)
        {
            return;
        }

        TargetStation = null;
        _moveDestination = sitPos;
        _facePointOnArrival = campfirePos;
        _sitAfterArrival = true;

        if (HorizontalDistance(GlobalPosition, sitPos) <= ArrivalDistance)
        {
            BeginSittingDown(campfirePos);
            return;
        }

        StartRunning();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        switch (State)
        {
            case HeroState.Sitting:
                Velocity = Vector3.Zero;
                break;

            case HeroState.StandingUp:
                Velocity = Vector3.Zero;
                _stateTimer -= dt;
                if (_stateTimer <= 0.0f)
                {
                    State = HeroState.StandingIdle;
                    PlayAnim("Idle_A", blend: 0.16f);
                    StoodUp?.Invoke();
                }
                break;

            case HeroState.SittingDown:
                Velocity = Vector3.Zero;
                if (_facePointOnArrival.HasValue)
                {
                    FacePoint(_facePointOnArrival.Value, dt);
                }
                _stateTimer -= dt;
                if (_stateTimer <= 0.0f)
                {
                    State = HeroState.Sitting;
                    PlayAnim("Sit_Floor_Idle", blend: 0.14f);
                    Seated?.Invoke();
                }
                break;

            case HeroState.StandingIdle:
                Velocity = Vector3.Zero;
                if (_facePointOnArrival.HasValue)
                {
                    FacePoint(_facePointOnArrival.Value, dt);
                }
                break;

            case HeroState.RunningToTarget:
                TickRunning(dt);
                break;
        }
    }

    private void StartRunning()
    {
        if (HorizontalDistance(GlobalPosition, _moveDestination) <= ArrivalDistance)
        {
            HandleArrival();
            return;
        }

        _pathNeedsSync = true;
        TrySyncNavTarget();
        State = HeroState.RunningToTarget;
        PlayAnim("Running_A", blend: 0.14f);
    }

    private void TrySyncNavTarget()
    {
        Rid navMap = _navAgent.GetNavigationMap();
        if (NavigationServer3D.MapGetIterationId(navMap) == 0)
        {
            return;
        }

        // Project destination onto valid NavMesh so any station/obstacle margin is always respected.
        Vector3 snapped = NavigationServer3D.MapGetClosestPoint(navMap, _moveDestination);
        _moveDestination = new Vector3(snapped.X, 0.0f, snapped.Z);
        _navAgent.TargetPosition = _moveDestination;
        _pathNeedsSync = false;
    }

    private void TickRunning(float dt)
    {
        if (NavigationServer3D.MapGetIterationId(_navAgent.GetNavigationMap()) == 0)
        {
            return;
        }

        if (_pathNeedsSync)
        {
            TrySyncNavTarget();
        }

        if (HorizontalDistance(GlobalPosition, _moveDestination) <= ArrivalDistance)
        {
            HandleArrival();
            return;
        }

        // Advance path query first, then check completion (required by Godot 4 NavigationAgent3D).
        Vector3 nextPoint = _navAgent.GetNextPathPosition();
        if (_navAgent.IsNavigationFinished())
        {
            HandleArrival();
            return;
        }

        Vector3 dir = nextPoint - GlobalPosition;
        dir.Y = 0.0f;
        if (dir.LengthSquared() < 0.001f)
        {
            dir = _moveDestination - GlobalPosition;
            dir.Y = 0.0f;
        }

        if (dir.LengthSquared() < 0.001f)
        {
            HandleArrival();
            return;
        }

        dir = dir.Normalized();
        Velocity = dir * _moveSpeed;
        MoveAndSlide();

        // Generic full-speed wall slide if any vertical obstacle collider is ever grazed at a sharp corner.
        float actualSpeed = new Vector3(Velocity.X, 0.0f, Velocity.Z).Length();
        if (GetSlideCollisionCount() > 0 && actualSpeed < _moveSpeed * 0.70f)
        {
            for (int i = 0; i < GetSlideCollisionCount(); i++)
            {
                Vector3 wallNormal = GetSlideCollision(i).GetNormal();
                wallNormal.Y = 0.0f;
                if (wallNormal.LengthSquared() < 0.01f)
                {
                    continue;
                }

                wallNormal = wallNormal.Normalized();
                Vector3 tangent = dir - wallNormal * dir.Dot(wallNormal);
                if (tangent.LengthSquared() > 0.001f)
                {
                    float remainingSpeed = Mathf.Max(0.0f, _moveSpeed - actualSpeed);
                    Velocity = tangent.Normalized() * remainingSpeed;
                    MoveAndSlide();
                }
                break;
            }
        }

        FacePoint(GlobalPosition + dir, dt);
    }

    private void HandleArrival()
    {
        Velocity = Vector3.Zero;
        MoveAndSlide();

        if (_sitAfterArrival)
        {
            _sitAfterArrival = false;
            BeginSittingDown(HideoutLayout.CampfirePosition);
            return;
        }

        State = HeroState.StandingIdle;
        PlayAnim("Idle_A", blend: 0.15f);
    }

    private void BeginSittingDown(Vector3 campfirePos)
    {
        _facePointOnArrival = campfirePos;
        State = HeroState.SittingDown;
        if (_animPlayer != null && _animPlayer.HasAnimation("Sit_Floor_Down"))
        {
            PlayAnim("Sit_Floor_Down", blend: 0.12f);
            Animation? anim = _animPlayer.GetAnimation("Sit_Floor_Down");
            _stateTimer = anim != null ? (float)anim.Length * 0.90f : 0.7f;
        }
        else
        {
            _stateTimer = 0.15f;
        }
    }

    private void SetupKnightVisual()
    {
        Node3D? visualRoot = GetNodeOrNull<Node3D>("VisualRoot");
        if (visualRoot == null)
        {
            return;
        }

        PackedScene? knightScene = ResourceLoader.Load<PackedScene>(KnightModelPath);
        if (knightScene?.Instantiate() is not Node3D knightModel)
        {
            return;
        }

        foreach (Node oldChild in visualRoot.GetChildren())
        {
            oldChild.QueueFree();
        }

        knightModel.Name = "KnightModel";
        knightModel.RotationDegrees = new Vector3(0.0f, 180.0f, 0.0f);
        knightModel.Scale = Vector3.One * 0.92f;
        visualRoot.AddChild(knightModel);
        _knightModel = knightModel;

        HeroWeaponVisuals.ApplyEquippedWeapons(_knightModel);
        _animPlayer = RigAnimationLoader.AttachMediumAnimations(knightModel);
    }

    private void PlayAnim(string animName, float blend, float speedScale = 1.0f)
    {
        if (_animPlayer == null || !_animPlayer.HasAnimation(animName))
        {
            return;
        }

        if (_currentAnim == animName && _animPlayer.IsPlaying())
        {
            return;
        }

        _animPlayer.SpeedScale = speedScale;
        _animPlayer.Play(animName, customBlend: blend);
        _currentAnim = animName;
    }

    private void SnapFacePoint(Vector3 worldPoint)
    {
        Vector3 dir = worldPoint - GlobalPosition;
        dir.Y = 0.0f;
        if (dir.LengthSquared() < 0.0001f)
        {
            return;
        }

        Rotation = new Vector3(0.0f, MathF.Atan2(-dir.X, -dir.Z), 0.0f);
    }

    private void FacePoint(Vector3 worldPoint, float dt)
    {
        Vector3 dir = worldPoint - GlobalPosition;
        dir.Y = 0.0f;
        if (dir.LengthSquared() < 0.0001f)
        {
            return;
        }

        float targetYaw = MathF.Atan2(-dir.X, -dir.Z);
        float weight = 1.0f - MathF.Exp(-_turnSpeed * dt);
        Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, targetYaw, weight), 0.0f);
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
