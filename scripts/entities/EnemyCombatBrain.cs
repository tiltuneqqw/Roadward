using System;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Entities;

public sealed class EnemyCombatBrain
{
    private enum State { Idle, WakingUp, Combat, AttackWindup, Dying }

    private const float TurnSpeed = 9.0f;
    private const float SeparationRadius = 1.45f;
    private const float SeparationWeight = 1.35f;
    private const float DeathAnimDuration = 0.85f;

    private readonly Enemy _owner;
    private readonly MobTemplate _template;
    private readonly MapRunContext _runContext;
    private readonly MobPack? _pack;
    private readonly AnimationPlayer? _animPlayer;
    private readonly string _initialIdleAnim;

    private State _state = State.Idle;
    private float _stateTimer;
    private float _attackCooldown;
    private float _stunRemaining;
    private string _currentLoopAnim = string.Empty;

    public EnemyCombatBrain(
        Enemy owner,
        MobTemplate template,
        MapRunContext runContext,
        MobPack? pack,
        AnimationPlayer? animPlayer,
        string initialIdleAnim)
    {
        _owner = owner;
        _template = template;
        _runContext = runContext;
        _pack = pack;
        _animPlayer = animPlayer;
        _initialIdleAnim = initialIdleAnim;
    }

    public void OnPackAggroed()
    {
        if (_state != State.Idle)
        {
            return;
        }

        if (string.Equals(_initialIdleAnim, "Sit_Floor_Idle", StringComparison.OrdinalIgnoreCase)
            && _animPlayer != null
            && _animPlayer.HasAnimation("Sit_Floor_StandUp"))
        {
            _state = State.WakingUp;
            _animPlayer.SpeedScale = 1.4f;
            _animPlayer.Play("Sit_Floor_StandUp", customBlend: 0.10);
            Animation? anim = _animPlayer.GetAnimation("Sit_Floor_StandUp");
            _stateTimer = anim != null ? (float)(anim.Length / 1.4f) * 0.85f : 0.55f;
            _currentLoopAnim = string.Empty;
            return;
        }

        _state = State.Combat;
        _attackCooldown = (float)GD.RandRange(0.15, 0.45);
    }

    public void OnBlockedHit()
    {
        if (_state == State.Dying || _animPlayer == null || !_animPlayer.HasAnimation("Melee_Block_Hit"))
        {
            return;
        }

        if (_state != State.AttackWindup)
        {
            _animPlayer.SpeedScale = 1.2f;
            _animPlayer.Play("Melee_Block_Hit", customBlend: 0.06);
            _currentLoopAnim = string.Empty;
        }
    }

    public void ApplyStun(float durationSeconds)
    {
        if (_state == State.Dying || durationSeconds <= 0.0f)
        {
            return;
        }

        _stunRemaining = MathF.Max(_stunRemaining, durationSeconds);
        if (_state == State.AttackWindup)
        {
            _state = State.Combat;
            PlayLoopAnim("Skeletons_Idle");
        }
    }

    public void OnDied()
    {
        _state = State.Dying;
        _stateTimer = DeathAnimDuration;
        _owner.Velocity = Vector3.Zero;

        if (_animPlayer != null)
        {
            string deathAnim = _animPlayer.HasAnimation("Skeletons_Death") ? "Skeletons_Death" : "Death_A";
            if (_animPlayer.HasAnimation(deathAnim))
            {
                _animPlayer.SpeedScale = 1.15f;
                _animPlayer.Play(deathAnim, customBlend: 0.08);
            }
        }
    }

    public void PhysicsTick(float dt)
    {
        if (_attackCooldown > 0.0f)
        {
            _attackCooldown = Mathf.Max(0.0f, _attackCooldown - dt);
        }

        if (_state == State.Dying)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0.0f)
            {
                _owner.QueueFree();
            }
            return;
        }

        Player? player = _runContext.PlayerNode as Player;
        if (player == null || !GodotObject.IsInstanceValid(player) || player.IsDead)
        {
            _owner.Velocity = Vector3.Zero;
            if (_state != State.Idle)
            {
                PlayLoopAnim("Skeletons_Idle");
            }
            return;
        }

        if (_stunRemaining > 0.0f)
        {
            _stunRemaining = Mathf.Max(0.0f, _stunRemaining - dt);
            _owner.Velocity = Vector3.Zero;
            _owner.MoveAndSlide();
            return;
        }

        switch (_state)
        {
            case State.Idle:
                TickIdle(player);
                break;
            case State.WakingUp:
                FacePoint(player.GlobalPosition, dt);
                _stateTimer -= dt;
                if (_stateTimer <= 0.0f)
                {
                    _state = State.Combat;
                }
                break;
            case State.Combat:
                TickCombat(player, dt);
                break;
            case State.AttackWindup:
                TickAttackWindup(player, dt);
                break;
        }
    }

    private void TickIdle(Player player)
    {
        float distSq = HorizontalDistSq(_owner.GlobalPosition, player.GlobalPosition);
        float aggroR = _template.AggroRadius;
        if (distSq <= aggroR * aggroR)
        {
            if (_pack != null)
            {
                _pack.TriggerPackAggro();
            }
            else
            {
                OnPackAggroed();
            }
        }
    }

    private void TickCombat(Player player, float dt)
    {
        float centerDist = MathF.Sqrt(HorizontalDistSq(_owner.GlobalPosition, player.GlobalPosition));
        float effectiveDist = _template.IsRanged
            ? centerDist
            : Mathf.Max(0.0f, centerDist - (Player.CollisionRadius + _owner.CollisionRadius));

        if (effectiveDist <= _template.AttackRange)
        {
            _owner.Velocity = Vector3.Zero;
            _owner.MoveAndSlide();
            FacePoint(player.GlobalPosition, dt);

            if (_attackCooldown <= 0.0f)
            {
                StartAttack(player);
            }
            else
            {
                PlayLoopAnim("Skeletons_Idle");
            }
            return;
        }

        // Move toward player with gentle separation from sibling pack members.
        Vector3 toPlayer = player.GlobalPosition - _owner.GlobalPosition;
        toPlayer.Y = 0.0f;
        Vector3 desiredDir = toPlayer.LengthSquared() > 0.001f ? toPlayer.Normalized() : Vector3.Zero;
        Vector3 sep = ComputeSeparation();
        Vector3 moveDir = desiredDir + sep * SeparationWeight;
        moveDir.Y = 0.0f;

        if (moveDir.LengthSquared() > 0.001f)
        {
            moveDir = moveDir.Normalized();
            _owner.Velocity = moveDir * _template.MoveSpeed;
            _owner.MoveAndSlide();
            FacePoint(_owner.GlobalPosition + moveDir, dt);
            string moveAnim = _template.Rarity == MobRarity.Magic ? "Running_A" : "Skeletons_Walking";
            PlayLoopAnim(moveAnim);
        }
    }

    private void StartAttack(Player player)
    {
        _state = State.AttackWindup;
        float speed = Mathf.Max(0.1f, _owner.EffectiveAttackSpeed);
        _stateTimer = _template.AttackWindupSeconds / speed;
        _currentLoopAnim = string.Empty;

        FacePoint(player.GlobalPosition, 1.0f);

        if (_animPlayer != null)
        {
            string attackAnim = SelectAttackAnimation();
            if (_animPlayer.HasAnimation(attackAnim))
            {
                _animPlayer.SpeedScale = Mathf.Clamp(speed * 1.15f, 0.75f, 1.8f);
                _animPlayer.Play(attackAnim, customBlend: 0.08);
            }
        }
    }

    private void TickAttackWindup(Player player, float dt)
    {
        _owner.Velocity = Vector3.Zero;
        _owner.MoveAndSlide();
        FacePoint(player.GlobalPosition, dt);

        _stateTimer -= dt;
        if (_stateTimer > 0.0f)
        {
            return;
        }

        _state = State.Combat;
        _attackCooldown = 1.0f / Mathf.Max(0.1f, _owner.EffectiveAttackSpeed);

        if (_template.IsRanged)
        {
            Node scene = _owner.GetTree().CurrentScene ?? _owner.GetParent();
            Vector3 muzzle = _owner.GlobalPosition + new Vector3(0.0f, 1.35f * _template.Scale, 0.0f);
            Color orbColor = Color.FromHtml(_template.ProjectileColorHex);
            EnemyProjectile.Spawn(
                scene,
                muzzle,
                player,
                _owner.EffectiveAttackDamage,
                _owner.DisplayName,
                _template.DamageType,
                _template.ProjectileModelPath,
                orbColor
            );
            return;
        }

        // Melee hit connects if player is still within reach (+0.45m grace).
        float centerDist = MathF.Sqrt(HorizontalDistSq(_owner.GlobalPosition, player.GlobalPosition));
        float edgeDist = Mathf.Max(0.0f, centerDist - (Player.CollisionRadius + _owner.CollisionRadius));
        if (edgeDist <= _template.AttackRange + 0.45f)
        {
            player.TakeDamage(_owner.EffectiveAttackDamage, _owner.DisplayName, _template.DamageType);
        }
    }

    private Vector3 ComputeSeparation()
    {
        if (_pack == null)
        {
            return Vector3.Zero;
        }

        Vector3 push = Vector3.Zero;
        float sepSq = SeparationRadius * SeparationRadius;
        for (int i = 0; i < _pack.Members.Count; i++)
        {
            Enemy other = _pack.Members[i];
            if (other == _owner || !GodotObject.IsInstanceValid(other) || !other.IsAlive)
            {
                continue;
            }

            Vector3 diff = _owner.GlobalPosition - other.GlobalPosition;
            diff.Y = 0.0f;
            float dSq = diff.LengthSquared();
            if (dSq > 0.0001f && dSq < sepSq)
            {
                float d = MathF.Sqrt(dSq);
                push += (diff / d) * (1.0f - d / SeparationRadius);
            }
        }

        return push;
    }

    private string SelectAttackAnimation()
    {
        if (_template.Rarity == MobRarity.Boss) return "Ranged_Magic_Shoot";
        if (_template.IsRanged) return "Ranged_2H_Shoot";
        if (_template.Rarity == MobRarity.Magic) return "Melee_1H_Attack_Slice_Horizontal";
        return "Melee_1H_Attack_Chop";
    }

    private void PlayLoopAnim(string animName)
    {
        if (_animPlayer == null || _currentLoopAnim == animName || !_animPlayer.HasAnimation(animName))
        {
            return;
        }

        _animPlayer.SpeedScale = 1.0f;
        _animPlayer.Play(animName, customBlend: 0.14);
        _currentLoopAnim = animName;
    }

    private void FacePoint(Vector3 worldPoint, float dt)
    {
        Vector3 flatDir = worldPoint - _owner.GlobalPosition;
        flatDir.Y = 0.0f;
        if (flatDir.LengthSquared() < 0.0001f)
        {
            return;
        }

        // KayKit skeleton models face +Z.
        float targetYaw = MathF.Atan2(flatDir.X, flatDir.Z);
        float weight = 1.0f - MathF.Exp(-TurnSpeed * dt);
        _owner.Rotation = new Vector3(0.0f, Mathf.LerpAngle(_owner.Rotation.Y, targetYaw, weight), 0.0f);
    }

    private static float HorizontalDistSq(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }
}
