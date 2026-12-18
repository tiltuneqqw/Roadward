using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Entities.Skills;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities;

public partial class Player : CharacterBody3D
{
	public const float CollisionRadius = 0.45f;
	private const string KnightModelPath = "res://assets/player/Knight.glb";
	private const float EntryRunSpeedMultiplier = 2f;
	private const float EntryRunAnimSpeedScale = 1.5f;
	private const float MapClearRunSpeedMultiplier = 1.5f;
	private const float MapClearRunAnimSpeedScale = 1.25f;

	public int MaxHp { get; private set; } = 100;
	public int CurrentHp { get; private set; } = 100;
	public bool IsDead { get; private set; }
	public int MaxPhantomVeil { get; private set; }
	public int CurrentPhantomVeil => Mathf.FloorToInt(_phantomVeilFloat);
	public PlayerInventory Inventory { get; } = new();
	public SkillController Skills { get; } = new();
	public PassiveCombatRuntime PassiveRuntime { get; } = new();
	public Enemy? CurrentTarget => _currentTarget;

	private PlayerBalanceConfig _config = new();
	private NavigationAgent3D _navAgent = null!;
	private Node3D? _visualRoot;
	private Node3D? _knightModel;
	private WorldHealthBar? _healthBar;
	private AnimationPlayer? _animPlayer;
	private float _actionAnimTimer;
	private string _currentLocomotionAnim = string.Empty;
	private float _phantomVeilFloat;
	private float _veilRechargeDelayTimer;
	private float _hpRegenRemainder;

	private IReadOnlyList<MobPack> _packs = Array.Empty<MobPack>();
	private MapRunHud? _hud;
	private IsoCameraRig? _cameraRig;
	private int _currentPackIndex;
	private bool _runCompleted;

	private Vector3 _entrySpawnPosition;
	private Vector3 _retreatTargetPosition;
	private Vector3 _exitTargetPosition;
	private Vector3 _startPointPosition;
	private Vector3 _entryForwardDir = new(0.0f, 0.0f, -1.0f);
	private bool _isEnteringMap;
	private bool _isForfeiting;
	private bool _isAdvancingToNextMap;

	private Enemy? _currentTarget;
	private Enemy? _pendingAttackTarget;
	private Vector3 _lastMoveTrackPos;
	private float _attackWindupTimer;
	private float _attackRecoveryTimer;
	private float _attackTimer;
	private float _retargetTimer;

	public override void _Ready()
	{
		_config = BalanceLoader.Get().Player;
		Inventory.EnsureProfileLoaded();
		Inventory.ExternalModifiersProvider = () => PassiveRuntime.ActiveModifiers;
		Skills.Initialize();
		_navAgent = GetNode<NavigationAgent3D>("NavigationAgent3D");

		_navAgent.PathDesiredDistance = 0.45f;
		_navAgent.TargetDesiredDistance = 0.45f;

		AggregatedPlayerStats stats = Inventory.GetAggregatedStats(_config);
		MaxHp = stats.MaxHp;
		CurrentHp = MaxHp;
		MaxPhantomVeil = stats.Defense.MaxPhantomVeil;
		_phantomVeilFloat = MaxPhantomVeil;

		PlayerProfileService.ProfileChanged += OnProfileChanged;

		SetupKnightVisual();

		_healthBar = WorldHealthBar.Create(new Vector3(0.0f, 2.45f, 0.0f), 1.25f, new Color(0.24f, 0.82f, 0.40f), includeVeilBar: true);
		_healthBar.SetHealth(CurrentHp, MaxHp);
		_healthBar.SetPhantomVeil(CurrentPhantomVeil, MaxPhantomVeil);
		AddChild(_healthBar);

		AddChild(ContactShadow.Create(1.35f));
		AddChild(ActiveSkillScanDebug.Create(this));
	}

	public override void _ExitTree()
	{
		PlayerProfileService.ProfileChanged -= OnProfileChanged;
	}

	private bool IsBowEquipped => Inventory.MainHand?.Type == WeaponType.Bow;
	private bool IsMagicRangedEquipped => Inventory.MainHand?.Type is WeaponType.OneHandStaff or WeaponType.TwoHandStaff;
	private bool IsTotemEquipped => Inventory.MainHand?.Type == WeaponType.TwoHandTotem;
	private bool IsRangedWeaponEquipped => IsBowEquipped || IsMagicRangedEquipped || IsTotemEquipped;
	public bool HasAuraEligibleWeapon => Inventory.MainHand?.Type is WeaponType.TwoHandTotem or WeaponType.TwoHandStaff;
	private bool IsTotemAuraActive => DebugTestState.TotemAuraEnabled && HasAuraEligibleWeapon;

	private void OnProfileChanged()
	{
		SyncDynamicStats(healDelta: false);
		HeroWeaponVisuals.ApplyEquippedWeapons(_knightModel);
	}

	private void SyncDynamicStats(bool healDelta)
	{
		AggregatedPlayerStats stats = Inventory.GetAggregatedStats(_config);
		int prevMaxHp = MaxHp;
		int prevMaxVeil = MaxPhantomVeil;

		MaxHp = stats.MaxHp;
		if (healDelta && MaxHp > prevMaxHp && !IsDead)
		{
			CurrentHp += MaxHp - prevMaxHp;
		}
		CurrentHp = Mathf.Clamp(CurrentHp, 0, GetHpCap(stats));

		MaxPhantomVeil = stats.Defense.MaxPhantomVeil;
		if (healDelta && MaxPhantomVeil > prevMaxVeil && !IsDead)
		{
			_phantomVeilFloat += MaxPhantomVeil - prevMaxVeil;
		}
		_phantomVeilFloat = Mathf.Min(_phantomVeilFloat, MaxPhantomVeil);

		_healthBar?.SetHealth(CurrentHp, MaxHp);
		_healthBar?.SetPhantomVeil(CurrentPhantomVeil, MaxPhantomVeil);
		_hud?.BindEquipment(Inventory, _config);
	}

	public float GetEffectiveSkillRadius(float baseRadius)
	{
		float aoePct = Inventory.GetAggregatedStats(_config).AreaOfEffectPercent;
		return MathF.Max(0.25f, baseRadius * (1.0f + aoePct / 100.0f));
	}

	public float GetSqrtAoeScaledRange(float baseRange)
	{
		float aoePct = Inventory.GetAggregatedStats(_config).AreaOfEffectPercent;
		float aoeMult = MathF.Sqrt(MathF.Max(0.25f, 1.0f + aoePct / 100.0f));
		return MathF.Max(0.5f, baseRange * aoeMult);
	}

	public float GetEffectiveBowAttackRange() => GetSqrtAoeScaledRange(_config.BowAttackRange);

	public float GetEffectiveProjectileRange()
	{
		return MathF.Max(GetEffectiveBowAttackRange(), GetSqrtAoeScaledRange(_config.ProjectileRange));
	}

	public void OnSkillUsed()
	{
		ApplyPassiveTrigger(PassiveTriggerType.OnSkillUse);
	}

	private int GetHpCap(AggregatedPlayerStats agg) =>
		agg.RegenOvercapMultiplier > 1.0f ? Mathf.RoundToInt(MaxHp * agg.RegenOvercapMultiplier) : MaxHp;

	public void DealDamageToEnemy(
		Enemy target,
		int damage,
		bool isCrit,
		string source,
		DamageType damageType,
		bool isBasicAttack = false)
	{
		bool wasAlive = target.IsAlive;
		AggregatedPlayerStats agg = Inventory.GetAggregatedStats(_config);
		bool bypassBlock = isCrit && agg.CritBypassesBlock;
		target.TakeDamage(damage, _config.OneShotStub, isCrit, source, damageType, bypassBlock);

		if (!IsDead && wasAlive && damage > 0 && agg.LifeLeechPercent > 0.0f)
		{
			float healMult = MathF.Max(0.1f, 1.0f + agg.HealEffectivenessPercent / 100.0f);
			float leechAmount = damage * (agg.LifeLeechPercent / 100.0f) * healMult;
			int hpCap = GetHpCap(agg);
			if (agg.InstantLeechAndBloodlust)
			{
				if (CurrentHp < hpCap)
				{
					int instantHeal = Math.Max(1, Mathf.RoundToInt(leechAmount));
					CurrentHp = Mathf.Min(hpCap, CurrentHp + instantHeal);
					_healthBar?.SetHealth(CurrentHp, MaxHp);
				}
			}
			else
			{
				PassiveRuntime.AddLeechPool(leechAmount, 2.0f);
			}
		}

		ApplyPassiveTrigger(PassiveTriggerType.OnHit);

		if (isBasicAttack)
		{
			ApplyPassiveTrigger(PassiveTriggerType.OnAttack);
		}

		if (isCrit)
		{
			ApplyPassiveTrigger(PassiveTriggerType.OnCrit);
		}

		if (wasAlive && !target.IsAlive)
		{
			ApplyPassiveTrigger(PassiveTriggerType.OnKill);
		}
	}

	private void ApplyPassiveTrigger(PassiveTriggerType trigger)
	{
		PassiveTriggerOutcome outcome = PassiveRuntime.HandleTrigger(PlayerProfileService.Profile, trigger);
		if (outcome.CooldownReductionSeconds > 0.0f)
		{
			Skills.ReduceAllCooldowns(outcome.CooldownReductionSeconds);
		}

		if (!IsDead && outcome.SacrificeHpPercent > 0.0f && CurrentHp > 1)
		{
			int cost = Math.Max(1, Mathf.RoundToInt(MaxHp * (outcome.SacrificeHpPercent / 100.0f)));
			CurrentHp = Mathf.Max(1, CurrentHp - cost);
			_healthBar?.SetHealth(CurrentHp, MaxHp);
		}

		if (!IsDead && outcome.RestoreHpPercent > 0.0f)
		{
			AggregatedPlayerStats agg = Inventory.GetAggregatedStats(_config);
			int hpCap = GetHpCap(agg);
			if (CurrentHp < hpCap)
			{
				float healMult = MathF.Max(0.1f, 1.0f + agg.HealEffectivenessPercent / 100.0f);
				int heal = Math.Max(1, Mathf.RoundToInt(MaxHp * (outcome.RestoreHpPercent / 100.0f) * healMult));
				CurrentHp = Mathf.Min(hpCap, CurrentHp + heal);
				_healthBar?.SetHealth(CurrentHp, MaxHp);
			}
		}

		if (!IsDead && outcome.RestoreVeilPercent > 0.0f && MaxPhantomVeil > 0 && _phantomVeilFloat < MaxPhantomVeil)
		{
			float gain = MaxPhantomVeil * (outcome.RestoreVeilPercent / 100.0f);
			_phantomVeilFloat = Mathf.Min(MaxPhantomVeil, _phantomVeilFloat + gain);
			_healthBar?.SetPhantomVeil(CurrentPhantomVeil, MaxPhantomVeil);
		}

		if (outcome.BuffsChanged)
		{
			SyncDynamicStats(healDelta: true);
		}
	}

	public void SetVisualSpinYaw(float yawRadians)
	{
		if (_visualRoot != null)
		{
			_visualRoot.Rotation = new Vector3(0.0f, yawRadians, 0.0f);
		}
	}

	public void PlayActionAnimation(string animName, float speedScale = 1.0f, bool restart = false)
	{
		if (_animPlayer == null || !_animPlayer.HasAnimation(animName))
		{
			return;
		}

		_animPlayer.SpeedScale = Mathf.Max(0.25f, speedScale);
		if (restart)
		{
			_animPlayer.Stop();
		}
		_animPlayer.Play(animName, customBlend: restart ? 0.05 : 0.08);
		Animation? anim = _animPlayer.GetAnimation(animName);
		_actionAnimTimer = anim != null ? (float)(anim.Length / _animPlayer.SpeedScale) * 0.85f : 0.35f;
		_currentLocomotionAnim = string.Empty;
	}

	private void SetupKnightVisual()
	{
		_visualRoot = GetNodeOrNull<Node3D>("VisualRoot");
		if (_visualRoot == null)
		{
			return;
		}

		PackedScene? knightScene = ResourceLoader.Load<PackedScene>(KnightModelPath);
		if (knightScene?.Instantiate() is not Node3D knightModel)
		{
			return;
		}

		foreach (Node oldChild in _visualRoot.GetChildren())
		{
			oldChild.QueueFree();
		}

		knightModel.Name = "KnightModel";
		// KayKit models face +Z; rotate 180 deg so Knight faces -Z (Player forward).
		knightModel.RotationDegrees = new Vector3(0.0f, 180.0f, 0.0f);
		knightModel.Scale = Vector3.One * 0.92f;
		_visualRoot.AddChild(knightModel);
		_knightModel = knightModel;

		HeroWeaponVisuals.ApplyEquippedWeapons(_knightModel);

		_animPlayer = RigAnimationLoader.AttachMediumAnimations(knightModel);
		UpdateLocomotionAnimation(isMoving: false);
	}

	private void UpdateLocomotionAnimation(bool isMoving)
	{
		if (_animPlayer == null || _actionAnimTimer > 0.0f)
		{
			return;
		}

		string desired = isMoving
			? "Running_A"
			: (IsBowEquipped && _animPlayer.HasAnimation("Ranged_Bow_Idle") ? "Ranged_Bow_Idle" : "Idle_A");
		if (_currentLocomotionAnim == desired || !_animPlayer.HasAnimation(desired))
		{
			return;
		}

		_animPlayer.SpeedScale = 1.0f;
		_animPlayer.Play(desired, customBlend: 0.14);
		_currentLocomotionAnim = desired;
	}

	public IncomingHitResult TakeDamage(int rawAmount, string? source = null, DamageType damageType = DamageType.Physical)
	{
		if (IsDead)
		{
			return new IncomingHitResult(false, false, 0, 0, 0);
		}

		AggregatedPlayerStats agg = Inventory.GetAggregatedStats(_config);
		float guardLessDmg = PassiveRuntime.PeekGuardLessDamagePercent();
		IncomingHitResult result = DefenseCalculator.ResolveIncomingHit(
			rawAmount,
			agg.Defense,
			CurrentPhantomVeil,
			damageType,
			agg.Weapon.BlockChancePercent,
			agg.LuckyEvasion,
			agg.FailedEvasionDrRatioPercent,
			guardLessDmg);

		Node spawnParent = GetTree().CurrentScene ?? GetParent();
		Vector3 popupPos = GlobalPosition + new Vector3(0.0f, 2.55f, 0.0f);

		if (result.Evaded)
		{
			FloatingDamageNumber.SpawnText(spawnParent, popupPos, "Evade!", new Color(0.76f, 0.94f, 1.0f), 40);
			ApplyPassiveTrigger(PassiveTriggerType.OnEvade);
			return result;
		}

		if (result.Blocked)
		{
			FloatingDamageNumber.SpawnText(spawnParent, popupPos, "Blocked!", new Color(0.92f, 0.94f, 1.0f), 42);
			ApplyPassiveTrigger(PassiveTriggerType.OnBlock);
			if (!Skills.IsBusy && _pendingAttackTarget == null)
			{
				PlayActionAnimation("Melee_Block_Hit", 1.25f);
			}
			return result;
		}

		if (PassiveRuntime.ConsumeGuardStacks())
		{
			SyncDynamicStats(healDelta: false);
		}
		ApplyPassiveTrigger(PassiveTriggerType.OnHitTaken);

		if (result.MitigatedDamage > 0 && agg.DamageTakenRecoupPercent > 0.0f)
		{
			float healMult = MathF.Max(0.1f, 1.0f + agg.HealEffectivenessPercent / 100.0f);
			PassiveRuntime.AddRecoupPool(result.MitigatedDamage * (agg.DamageTakenRecoupPercent / 100.0f) * healMult, 4.0f);
		}

		_veilRechargeDelayTimer = ArmorDataLoader.Get().Formulas.VeilRechargeDelaySeconds;

		if (result.VeilAbsorbed > 0)
		{
			_phantomVeilFloat = Mathf.Max(0.0f, _phantomVeilFloat - result.VeilAbsorbed);
			_healthBar?.SetPhantomVeil(CurrentPhantomVeil, MaxPhantomVeil);
		}

		if (result.HpDamage > 0)
		{
			CurrentHp = Mathf.Max(0, CurrentHp - result.HpDamage);
			_healthBar?.SetHealth(CurrentHp, MaxHp);
			FloatingDamageNumber.SpawnText(spawnParent, popupPos, $"-{result.MitigatedDamage}", new Color(1.0f, 0.34f, 0.34f), 44);
		}
		else if (result.VeilAbsorbed > 0)
		{
			FloatingDamageNumber.SpawnText(spawnParent, popupPos, $"-{result.VeilAbsorbed}", new Color(0.45f, 0.88f, 1.0f), 42);
		}

		if (CurrentHp <= 0)
		{
			Die();
		}

		return result;
	}

	private void Die()
	{
		IsDead = true;
		Skills.CancelActive(this);
		_pendingAttackTarget = null;
		_attackRecoveryTimer = 0.0f;
		Velocity = Vector3.Zero;
		GlobalPosition = new Vector3(GlobalPosition.X, 0.0f, GlobalPosition.Z);

		if (_animPlayer != null && _animPlayer.HasAnimation("Death_A"))
		{
			_animPlayer.SpeedScale = 1.0f;
			_animPlayer.Play("Death_A", customBlend: 0.10);
		}

		if (!_isForfeiting)
		{
			_hud?.SetPlayerDefeated();
		}
	}

	public void StartMapRun(
		IReadOnlyList<MobPack> packs,
		MapRunHud? hud,
		Vector3? entrySpawnPosition = null,
		Vector3? startPointPosition = null,
		IsoCameraRig? cameraRig = null,
		Vector3? retreatTargetPosition = null,
		Vector3? exitTargetPosition = null)
	{
		_packs = packs;
		_hud = hud;
		_cameraRig = cameraRig;
		PassiveRuntime.ResetForNewZone();
		SyncDynamicStats(healDelta: false);
		_currentPackIndex = 0;
		_runCompleted = packs.Count == 0;
		_currentTarget = null;
		_isForfeiting = false;
		_isAdvancingToNextMap = false;
		_lastMoveTrackPos = GlobalPosition;

		_entrySpawnPosition = entrySpawnPosition ?? GlobalPosition;
		_retreatTargetPosition = retreatTargetPosition ?? _entrySpawnPosition;
		_exitTargetPosition = exitTargetPosition ?? GlobalPosition;
		_startPointPosition = startPointPosition ?? GlobalPosition;
		Vector3 delta = _startPointPosition - _entrySpawnPosition;
		delta.Y = 0.0f;
		if (delta.LengthSquared() > 0.25f)
		{
			_entryForwardDir = delta.Normalized();
			_isEnteringMap = true;
			UpdateLocomotionAnimation(isMoving: true);
		}
		else
		{
			_isEnteringMap = false;
			_cameraRig?.SetFollowLocked(false);
		}

		_hud?.BindEquipment(Inventory, _config);
		_hud?.BindSkills(Skills);
		_hud?.BindPassiveRuntime(PassiveRuntime);
		NotifyCurrentPack();
	}

	public void StartForfeitRetreat()
	{
		if (IsDead || _isForfeiting || _isAdvancingToNextMap)
		{
			return;
		}

		_isForfeiting = true;
		_isEnteringMap = false;
		Skills.CancelActive(this);
		_pendingAttackTarget = null;
		_currentTarget = null;
		_attackRecoveryTimer = 0.0f;
		_actionAnimTimer = 0.0f;
		_currentLocomotionAnim = string.Empty;
		if (_animPlayer != null)
		{
			_animPlayer.SpeedScale = 1.0f;
		}
		_cameraRig?.SetFollowLocked(false);
		_cameraRig?.SmoothZoomToDefault(0.55f);
	}

	/// <summary>
	/// Completes the current map objective and seamlessly runs forward along the continuing road into the next map.
	/// </summary>
	public void CompleteMapRunAndAdvance()
	{
		if (IsDead || _isForfeiting || _isAdvancingToNextMap)
		{
			return;
		}

		_runCompleted = true;
		_isAdvancingToNextMap = true;
		_currentTarget = null;
		_pendingAttackTarget = null;
		_attackRecoveryTimer = 0.0f;
		_actionAnimTimer = 0.0f;
		_currentLocomotionAnim = string.Empty;
		Skills.CancelActive(this);
		_hud?.SetMapCleared();
	}

	public override void _PhysicsProcess(double delta)
	{
		if (IsDead)
		{
			return;
		}

		float dt = (float)delta;
		UpdateTimers(dt);

		float proximityRadius = PassiveTreeService.GetEffectMoveDistance(PlayerProfileService.Profile, PassiveEffectKind.MoreMoveSpeedWhenNoEnemyNearby);
		bool noEnemyNearby = proximityRadius > 0.0f && IsNoEnemyWithinRadius(proximityRadius);
		if (PassiveRuntime.SetNoEnemyNearby(PlayerProfileService.Profile, noEnemyNearby))
		{
			SyncDynamicStats(healDelta: false);
		}

		if (_isForfeiting)
		{
			UpdateForfeitRetreat(dt);
			return;
		}

		if (_isAdvancingToNextMap)
		{
			UpdateMapAdvanceRun(dt);
			return;
		}

		if (_isEnteringMap)
		{
			UpdateMapEntryRun(dt);
			_lastMoveTrackPos = GlobalPosition;
			if (_isEnteringMap)
			{
				return;
			}
		}

		Vector3 moveDelta = GlobalPosition - _lastMoveTrackPos;
		moveDelta.Y = 0.0f;
		float movedMeters = moveDelta.Length();
		_lastMoveTrackPos = GlobalPosition;
		bool movedThisFrame = movedMeters > 0.005f && movedMeters < 15.0f;
		bool moveStateChanged = PassiveRuntime.SetMoving(PlayerProfileService.Profile, movedThisFrame);
		bool moveDistChanged = movedMeters > 0.001f && movedMeters < 15.0f
			&& PassiveRuntime.RecordMovementDistance(PlayerProfileService.Profile, movedMeters);
		if (moveStateChanged || moveDistChanged)
		{
			SyncDynamicStats(healDelta: false);
		}

		TotemAuraEffect.SyncForPlayer(this, _config);

		Skills.Tick(dt, this, _config);

		if (Skills.IsBusyBlockingMovement)
		{
			return;
		}

		bool noWindupMoveCast = Inventory.GetAggregatedStats(_config).NoWindupAndCastWhileMoving;

		if (_pendingAttackTarget != null)
		{
			UpdateBasicAttackWindup(dt);
			return;
		}

		if (!noWindupMoveCast && _attackRecoveryTimer > 0.0f)
		{
			StopMovement();
			return;
		}

		if (_runCompleted || _packs.Count == 0)
		{
			StopMovement();
			return;
		}

		// Wait until NavigationServer3D has synced the baked map NavMesh.
		if (NavigationServer3D.MapGetIterationId(_navAgent.GetNavigationMap()) == 0)
		{
			return;
		}

		AdvancePackIfCleared();
		if (_runCompleted)
		{
			StopMovement();
			return;
		}

		MobPack activePack = _packs[_currentPackIndex];
		RefreshTargetInPack(activePack);

		if (!IsValidTarget(_currentTarget))
		{
			StopMovement();
			return;
		}

		float centerDistance = HorizontalDistance(GlobalPosition, _currentTarget!.GlobalPosition);
		float edgeDistance = Mathf.Max(0.0f, centerDistance - (CollisionRadius + _currentTarget.CollisionRadius));

		// Auto-cast Leap (4-7m) or Cleave (<=3m) whenever ready.
		if (Skills.TryAutoCast(this, _config, _currentTarget, centerDistance))
		{
			if (Skills.IsBusyBlockingMovement)
			{
				StopMovement();
				return;
			}
		}

		bool auraOrTotem = IsTotemEquipped || IsTotemAuraActive;
		bool isRanged = IsRangedWeaponEquipped;
		float effectiveRange = auraOrTotem
			? _config.TotemAttackRange
			: (isRanged ? GetEffectiveBowAttackRange() : _config.AttackRange);
		float effectiveDistance = isRanged ? centerDistance : edgeDistance;

		if (effectiveDistance <= effectiveRange)
		{
			StopMovement();
			FacePoint(_currentTarget.GlobalPosition, dt);
			if (!auraOrTotem)
			{
				TryAttack(_currentTarget);
			}
			return;
		}

		MoveTowardPoint(_currentTarget.GlobalPosition, dt);
	}

	private void AdvancePackIfCleared()
	{
		while (_currentPackIndex < _packs.Count && _packs[_currentPackIndex].IsCleared)
		{
			_currentPackIndex++;
			_currentTarget = null;

			if (_currentPackIndex >= _packs.Count)
			{
				CompleteMapRunAndAdvance();
				return;
			}

			NotifyCurrentPack();
		}
	}

	private void NotifyCurrentPack()
	{
		if (_hud == null || _currentPackIndex >= _packs.Count)
		{
			return;
		}

		_hud.SetActivePack(_packs[_currentPackIndex]);
	}

	private void UpdateTimers(float dt)
	{
		if (_attackTimer > 0.0f)
		{
			_attackTimer = Mathf.Max(0.0f, _attackTimer - dt);
		}

		if (_retargetTimer > 0.0f)
		{
			_retargetTimer = Mathf.Max(0.0f, _retargetTimer - dt);
		}

		if (_actionAnimTimer > 0.0f)
		{
			_actionAnimTimer = Mathf.Max(0.0f, _actionAnimTimer - dt);
		}

		if (_attackRecoveryTimer > 0.0f)
		{
			_attackRecoveryTimer = Mathf.Max(0.0f, _attackRecoveryTimer - dt);
		}

		AggregatedPlayerStats agg = Inventory.GetAggregatedStats(_config);
		float regenSpeedMult = MathF.Max(0.25f, 1.0f + agg.HpRegenSpeedPercent / 100.0f);
		if (PassiveRuntime.Tick(dt, PlayerProfileService.Profile, out float hotHealMaxHpPct, out float leechHealFlat, regenSpeedMult, agg.CooldownRecoveryPercent))
		{
			SyncDynamicStats(healDelta: false);
		}

		UpdateHealthRegen(dt, hotHealMaxHpPct, leechHealFlat);
		UpdatePhantomVeilRecharge(dt);
	}

	private void UpdateHealthRegen(float dt, float passiveHotMaxHpPct = 0.0f, float leechHealFlat = 0.0f)
	{
		AggregatedPlayerStats agg = Inventory.GetAggregatedStats(_config);
		int hpCap = GetHpCap(agg);
		float healMult = MathF.Max(0.1f, 1.0f + agg.HealEffectivenessPercent / 100.0f);
		float baseHeal = agg.HpRegenPerSecond * dt * healMult;
		float hotHeal = passiveHotMaxHpPct > 0.0f ? MaxHp * (passiveHotMaxHpPct / 100.0f) * healMult : 0.0f;
		float totalHeal = baseHeal + hotHeal + leechHealFlat;

		if (IsDead || CurrentHp >= hpCap || totalHeal <= 0.0f)
		{
			_hpRegenRemainder = 0.0f;
			return;
		}

		_hpRegenRemainder += totalHeal;
		int heal = Mathf.FloorToInt(_hpRegenRemainder);
		if (heal <= 0)
		{
			return;
		}

		_hpRegenRemainder -= heal;
		CurrentHp = Mathf.Min(hpCap, CurrentHp + heal);
		_healthBar?.SetHealth(CurrentHp, MaxHp);
	}

	private void UpdatePhantomVeilRecharge(float dt)
	{
		if (MaxPhantomVeil <= 0 || _phantomVeilFloat >= MaxPhantomVeil)
		{
			return;
		}

		if (_veilRechargeDelayTimer > 0.0f)
		{
			_veilRechargeDelayTimer = Mathf.Max(0.0f, _veilRechargeDelayTimer - dt);
			return;
		}

		float flatPerSec = Inventory.GetAggregatedStats(_config).VeilRegenPerSecond;
		int prevInt = CurrentPhantomVeil;
		_phantomVeilFloat = Mathf.Min(MaxPhantomVeil, _phantomVeilFloat + flatPerSec * dt);
		if (CurrentPhantomVeil != prevInt)
		{
			_healthBar?.SetPhantomVeil(CurrentPhantomVeil, MaxPhantomVeil);
		}
	}

	private void RefreshTargetInPack(MobPack pack)
	{
		if (IsValidTarget(_currentTarget) && _retargetTimer > 0.0f)
		{
			return;
		}

		_currentTarget = pack.FindNearestAliveMember(GlobalPosition);
		_retargetTimer = _config.RetargetInterval;
	}

	private void UpdateMapEntryRun(float dt)
	{
		Vector3 toStart = _startPointPosition - GlobalPosition;
		toStart.Y = 0.0f;
		if (toStart.Dot(_entryForwardDir) <= 0.0f || toStart.LengthSquared() <= 0.25f)
		{
			_isEnteringMap = false;
			if (_animPlayer != null)
			{
				_animPlayer.SpeedScale = 1.0f;
			}
			_cameraRig?.SetFollowLocked(false);
			_cameraRig?.SmoothZoomToDefault(0.85f);
			return;
		}

		Vector3 direction = toStart.Normalized();
		float moveSpeed = Inventory.GetAggregatedStats(_config).MoveSpeed * EntryRunSpeedMultiplier;
		Velocity = direction * moveSpeed;
		MoveAndSlide();
		FacePoint(_startPointPosition, dt);
		UpdateLocomotionAnimation(isMoving: true);
		if (_animPlayer != null)
		{
			_animPlayer.SpeedScale = EntryRunAnimSpeedScale;
		}
	}

	private void UpdateForfeitRetreat(float dt)
	{
		if (HorizontalDistance(GlobalPosition, _retreatTargetPosition) <= 0.6f)
		{
			StopMovement();
			return;
		}

		if (NavigationServer3D.MapGetIterationId(_navAgent.GetNavigationMap()) == 0)
		{
			Vector3 direct = _retreatTargetPosition - GlobalPosition;
			direct.Y = 0.0f;
			if (direct.LengthSquared() < 0.001f)
			{
				StopMovement();
				return;
			}

			Vector3 dir = direct.Normalized();
			float moveSpeed = Inventory.GetAggregatedStats(_config).MoveSpeed * EntryRunSpeedMultiplier;
			Velocity = dir * moveSpeed;
			MoveAndSlide();
			FacePoint(_retreatTargetPosition, dt);
			UpdateLocomotionAnimation(isMoving: true);
			if (_animPlayer != null)
			{
				_animPlayer.SpeedScale = EntryRunAnimSpeedScale;
			}
			return;
		}

		MoveTowardPoint(_retreatTargetPosition, dt, EntryRunSpeedMultiplier);
		if (_animPlayer != null)
		{
			_animPlayer.SpeedScale = EntryRunAnimSpeedScale;
		}
	}

	private void UpdateMapAdvanceRun(float dt)
	{
		if (HorizontalDistance(GlobalPosition, _exitTargetPosition) <= 0.6f)
		{
			StopMovement();
			return;
		}

		MoveTowardPoint(_exitTargetPosition, dt, MapClearRunSpeedMultiplier);
		if (_animPlayer != null)
		{
			_animPlayer.SpeedScale = MapClearRunAnimSpeedScale;
		}
	}

	private void MoveTowardPoint(Vector3 destination, float dt, float speedMultiplier = 1.0f)
	{
		_navAgent.TargetPosition = destination;
		Vector3 nextPoint = _navAgent.IsNavigationFinished()
			? destination
			: _navAgent.GetNextPathPosition();

		Vector3 direction = nextPoint - GlobalPosition;
		direction.Y = 0.0f;

		// Fallback directly toward destination if NavMesh stopped slightly short of AttackRange.
		if (direction.LengthSquared() < 0.01f)
		{
			direction = destination - GlobalPosition;
			direction.Y = 0.0f;
		}

		if (direction.LengthSquared() < 0.001f)
		{
			StopMovement();
			return;
		}

		direction = direction.Normalized();
		float moveSpeed = Inventory.GetAggregatedStats(_config).MoveSpeed * speedMultiplier;
		Velocity = direction * moveSpeed;
		MoveAndSlide();
		FacePoint(GlobalPosition + direction, dt);
		UpdateLocomotionAnimation(isMoving: true);
	}

	private void StopMovement()
	{
		Velocity = Vector3.Zero;
		MoveAndSlide();
		UpdateLocomotionAnimation(isMoving: false);
	}

	private void TryAttack(Enemy target)
	{
		if (IsTotemEquipped || IsTotemAuraActive || _attackTimer > 0.0f || !Skills.CanAct || _pendingAttackTarget != null)
		{
			return;
		}

		AggregatedPlayerStats agg = Inventory.GetAggregatedStats(_config);
		EffectiveWeaponStats stats = agg.Weapon;
		float attackSpeed = Mathf.Max(0.1f, stats.AttackSpeed);
		if (IsMagicRangedEquipped && Inventory.MainHand?.Element == WeaponElement.Fire)
		{
			attackSpeed = Mathf.Max(0.1f, attackSpeed * MathF.Max(0.15f, _config.FireCastSpeedMultiplier));
		}

		float windup = agg.NoWindupAndCastWhileMoving ? 0.0f : _config.AttackWindupSeconds / attackSpeed;
		if (!agg.NoWindupAndCastWhileMoving)
		{
			if (IsBowEquipped)
			{
				PlayBowDrawAnimation(attackSpeed, windup);
			}
			else if (IsMagicRangedEquipped)
			{
				string castAnim = _animPlayer != null && _animPlayer.HasAnimation("Ranged_Magic_Shoot")
					? "Ranged_Magic_Shoot"
					: "Ranged_Magic_Spellcasting";
				PlayActionAnimation(castAnim, Mathf.Clamp(attackSpeed * 1.15f, 0.8f, 2.2f), restart: true);
			}
			else
			{
				PlayActionAnimation("Melee_1H_Attack_Chop", Mathf.Clamp(attackSpeed, 0.8f, 1.8f));
			}
		}

		if (windup > 0.005f)
		{
			_pendingAttackTarget = target;
			_attackWindupTimer = windup;
			return;
		}

		ResolveBasicAttackHit(target, attackSpeed);
	}

	private void UpdateBasicAttackWindup(float dt)
	{
		StopMovement();

		if (IsValidTarget(_pendingAttackTarget))
		{
			FacePoint(_pendingAttackTarget!.GlobalPosition, dt);
		}

		_attackWindupTimer -= dt;
		if (_attackWindupTimer > 0.0f)
		{
			return;
		}

		Enemy? target = _pendingAttackTarget;
		_pendingAttackTarget = null;

		if (!IsValidTarget(target))
		{
			return;
		}

		float attackSpeed = Mathf.Max(0.1f, Inventory.GetEffectiveStats(_config).AttackSpeed);
		ResolveBasicAttackHit(target!, attackSpeed);
	}

	public void TriggerAttackRecovery(float attackSpeed)
	{
		float recovery = _config.AttackRecoverySeconds / Mathf.Max(0.1f, attackSpeed);
		_attackRecoveryTimer = Mathf.Max(_attackRecoveryTimer, recovery);
	}

	private void PlayBowDrawAnimation(float attackSpeed, float windupSeconds)
	{
		if (_animPlayer == null)
		{
			return;
		}

		string drawAnim = _animPlayer.HasAnimation("Ranged_Bow_Draw")
			? "Ranged_Bow_Draw"
			: "Ranged_2H_Aiming";
		Animation? clip = _animPlayer.HasAnimation(drawAnim) ? _animPlayer.GetAnimation(drawAnim) : null;
		float speedScale = clip != null && windupSeconds > 0.05f
			? Mathf.Clamp((float)clip.Length / windupSeconds, 0.85f, 4.0f)
			: Mathf.Clamp(attackSpeed, 0.85f, 2.5f);
		PlayActionAnimation(drawAnim, speedScale, restart: true);
	}

	private void PlayBowReleaseAnimation(float attackSpeed)
	{
		if (_animPlayer == null)
		{
			return;
		}

		string releaseAnim = _animPlayer.HasAnimation("Ranged_Bow_Release")
			? "Ranged_Bow_Release"
			: "Ranged_2H_Shoot";
		PlayActionAnimation(releaseAnim, Mathf.Clamp(attackSpeed * 1.8f, 1.1f, 3.5f), restart: true);
	}

	private void ResolveBasicAttackHit(Enemy target, float attackSpeed)
	{
		if (IsTotemEquipped || IsTotemAuraActive)
		{
			return;
		}

		Node scene = GetTree().CurrentScene ?? GetParent();
		AggregatedPlayerStats agg = Inventory.GetAggregatedStats(_config);

		if (IsBowEquipped)
		{
			PlayBowReleaseAnimation(attackSpeed);
			Vector3 toTarget = target.GlobalPosition - GlobalPosition;
			toTarget.Y = 0.0f;
			Vector3 aimDir = toTarget.LengthSquared() > 0.0001f
				? toTarget.Normalized()
				: -GlobalTransform.Basis.Z.Normalized();
			Vector3 muzzleOrigin = GlobalPosition + aimDir * 0.45f;
			PlayerProjectile.SpawnVolley(scene, this, _config, muzzleOrigin, target, agg);

			_attackTimer = 1.0f / attackSpeed;
			Skills.TriggerGlobalDelay(attackSpeed);
			TriggerAttackRecovery(attackSpeed);
			return;
		}

		if (IsMagicRangedEquipped)
		{
			WeaponElement element = Inventory.MainHand?.Element ?? WeaponElement.None;
			if (element == WeaponElement.Fire)
			{
				attackSpeed = Mathf.Max(0.1f, attackSpeed * MathF.Max(0.15f, _config.FireCastSpeedMultiplier));
			}

			if (element == WeaponElement.Lightning)
			{
				MagicAttackResolver.FireLightningArc(scene, this, _config, target, agg);
			}
			else
			{
				Vector3 toTarget = target.GlobalPosition - GlobalPosition;
				toTarget.Y = 0.0f;
				Vector3 aimDir = toTarget.LengthSquared() > 0.0001f
					? toTarget.Normalized()
					: -GlobalTransform.Basis.Z.Normalized();
				Vector3 muzzleOrigin = GlobalPosition + aimDir * 0.55f;
				PlayerProjectile.SpawnMagicVolley(scene, this, _config, muzzleOrigin, target, agg, element);
			}

			_attackTimer = 1.0f / attackSpeed;
			Skills.TriggerGlobalDelay(attackSpeed);
			TriggerAttackRecovery(attackSpeed);
			return;
		}

		DamageType primaryType = agg.Weapon.PrimaryDamageType;
		bool isBackAttack = target.IsBackAttackFrom(GlobalPosition);
		int damage = Inventory.RollDamage(_config, out bool isCrit, isBackAttack);
		AttackSlashVfx.SpawnBasicSlash(scene, GlobalPosition, target.GlobalPosition, isCrit);
		string source = isBackAttack ? "Attack Back" : "Attack";
		DealDamageToEnemy(target, damage, isCrit, source, primaryType, isBasicAttack: true);

		if (primaryType == DamageType.Physical && agg.MeleeSplashDamagePercent > 0.0f)
		{
			float splashRadius = GetEffectiveSkillRadius(2.2f);
			int splashDmg = Math.Max(1, Mathf.RoundToInt(damage * (agg.MeleeSplashDamagePercent / 100.0f)));
			Vector3 hitOrigin = target.GlobalPosition;
			foreach (Node node in scene.GetTree().GetNodesInGroup(Enemy.GroupName))
			{
				if (node is not Enemy other || other == target || !IsInstanceValid(other) || !other.IsAlive)
				{
					continue;
				}
				float maxDist = splashRadius + other.CollisionRadius;
				if (HorizontalDistance(hitOrigin, other.GlobalPosition) <= maxDist)
				{
					DealDamageToEnemy(other, splashDmg, isCrit: false, "Splash", DamageType.Physical, isBasicAttack: false);
				}
			}
		}

		_attackTimer = 1.0f / attackSpeed;
		Skills.TriggerGlobalDelay(attackSpeed);
		TriggerAttackRecovery(attackSpeed);
	}

	private bool IsNoEnemyWithinRadius(float radius)
	{
		float maxSq = radius * radius;
		foreach (Node node in GetTree().GetNodesInGroup(Enemy.GroupName))
		{
			if (node is not Enemy enemy || !IsInstanceValid(enemy) || !enemy.IsAlive)
			{
				continue;
			}

			float dx = enemy.GlobalPosition.X - GlobalPosition.X;
			float dz = enemy.GlobalPosition.Z - GlobalPosition.Z;
			if (dx * dx + dz * dz <= maxSq)
			{
				return false;
			}
		}
		return true;
	}

	private void FacePoint(Vector3 worldPoint, float dt)
	{
		Vector3 flatDir = worldPoint - GlobalPosition;
		flatDir.Y = 0.0f;
		if (flatDir.LengthSquared() < 0.0001f)
		{
			return;
		}

		float targetYaw = MathF.Atan2(-flatDir.X, -flatDir.Z);
		float turnSpeed = Inventory.GetAggregatedStats(_config).TurnSpeed;
		float weight = 1.0f - MathF.Exp(-turnSpeed * dt);
		float newYaw = Mathf.LerpAngle(Rotation.Y, targetYaw, weight);
		Rotation = new Vector3(0.0f, newYaw, 0.0f);
	}

	private static bool IsValidTarget(Enemy? enemy)
	{
		return enemy != null && IsInstanceValid(enemy) && enemy.IsAlive;
	}

	private static float HorizontalDistance(Vector3 a, Vector3 b)
	{
		float dx = a.X - b.X;
		float dz = a.Z - b.Z;
		return MathF.Sqrt(dx * dx + dz * dz);
	}
}
