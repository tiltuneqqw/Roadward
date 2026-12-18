using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Entities;
using LetTheDeadManTalk.Hideout;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.UI;

public partial class MapRunHud : CanvasLayer
{
	private const float ForfeitFadeStartTime = 0.55f;
	private const float ForfeitFadeDuration = 0.45f;
	private const float MapClearFadeStartTime = 1.1f;
	private const float MapClearFadeDuration = 0.9f;

	private PanelContainer _hudPanel = null!;
	private VBoxContainer _hudBodyBox = null!;
	private Button _hudCollapseButton = null!;
	private bool _hudCollapsed;

	private Label _headerLabel = null!;
	private Label _progressLabel = null!;
	private Label _equipmentLabel = null!;
	private Label _skillsLabel = null!;
	private Label _passiveBuffsLabel = null!;
	private Label _lootLabel = null!;
	private Button _passiveButton = null!;
	private ProgressBar _xpBar = null!;
	private Label _xpLabel = null!;
	private Label _timerLabel = null!;
	private Button _forfeitButton = null!;
	private InventoryWindowUi _inventoryWindow = null!;
	private PassiveTreeWindowUi _passiveTreeWindow = null!;

	private MapRunContext? _context;
	private SkillController? _skills;
	private PlayerInventory? _inventory;
	private PassiveCombatRuntime? _passiveRuntime;
	private float _restartTimer = -1.0f;
	private string _restartReason = "MAP CLEARED!";
	private bool _isForfeiting;
	private bool _isAdvancingToNextMap;
	private double _runElapsedSeconds;
	private bool _timerRunning = true;
	private int _lastDisplayedSecond = -1;

	private readonly List<SkillCooldownInfo> _cooldownBuffer = new();
	private readonly StringBuilder _skillTextBuilder = new();
	private int _goldTotal;
	private readonly Dictionary<string, (string Name, int Qty)> _stoneTotals = new();

	public override void _Ready()
	{
		Layer = 20;
		_hudPanel = new PanelContainer
		{
			Position = new Vector2(16, 16),
			CustomMinimumSize = new Vector2(280, 0)
		};

		var style = new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.09f, 0.11f, 0.5f),
			CornerRadiusTopLeft = 6,
			CornerRadiusTopRight = 6,
			CornerRadiusBottomLeft = 6,
			CornerRadiusBottomRight = 6,
			ContentMarginLeft = 12,
			ContentMarginRight = 12,
			ContentMarginTop = 10,
			ContentMarginBottom = 10
		};
		_hudPanel.AddThemeStyleboxOverride("panel", style);

		var rootBox = new VBoxContainer();
		rootBox.AddThemeConstantOverride("separation", 6);

		var topRow = new HBoxContainer();
		topRow.AddThemeConstantOverride("separation", 4);
		var debugBadge = new Label
		{
			Text = "[DEBUG HUD]",
			Modulate = new Color(1.0f, 0.82f, 0.35f),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		var bagButton = new Button
		{
			Text = "Bag (I)",
			FocusMode = Control.FocusModeEnum.None
		};
		bagButton.Pressed += () =>
		{
			_passiveTreeWindow.Close();
			_inventoryWindow.Toggle();
		};
		_passiveButton = new Button
		{
			Text = "Tree (P)",
			FocusMode = Control.FocusModeEnum.None
		};
		_passiveButton.Pressed += () =>
		{
			if (!PassiveTreeService.IsTreeUnlocked(PlayerProfileService.Profile)) return;
			_inventoryWindow.Close();
			_passiveTreeWindow.Toggle();
		};
		var resetButton = new Button
		{
			Text = "Next Map",
			FocusMode = Control.FocusModeEnum.None
		};
		resetButton.Pressed += OnResetPressed;
		_hudCollapseButton = new Button
		{
			Text = "-",
			CustomMinimumSize = new Vector2(26.0f, 24.0f),
			FocusMode = Control.FocusModeEnum.None
		};
		_hudCollapseButton.Pressed += ToggleHudCollapsed;

		topRow.AddChild(debugBadge);
		topRow.AddChild(bagButton);
		topRow.AddChild(_passiveButton);
		topRow.AddChild(resetButton);
		topRow.AddChild(_hudCollapseButton);

		_hudBodyBox = new VBoxContainer();
		_hudBodyBox.AddThemeConstantOverride("separation", 4);

		_equipmentLabel = new Label { Text = "-" };
		_skillsLabel = new Label { Text = "-" };
		_passiveBuffsLabel = new Label
		{
			Text = "None",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			Modulate = new Color(0.68f, 0.70f, 0.76f)
		};
		_lootLabel = new Label();

		AddCollapsibleSection(_hudBodyBox, "Equipment", _equipmentLabel, startExpanded: true);
		_hudBodyBox.AddChild(new HSeparator());
		AddCollapsibleSection(_hudBodyBox, "Skills", _skillsLabel, startExpanded: true);
		_hudBodyBox.AddChild(new HSeparator());
		AddCollapsibleSection(_hudBodyBox, "Buffs", _passiveBuffsLabel, startExpanded: true);
		_hudBodyBox.AddChild(new HSeparator());
		AddCollapsibleSection(_hudBodyBox, "Loot", _lootLabel, startExpanded: true);

		rootBox.AddChild(topRow);
		rootBox.AddChild(_hudBodyBox);

		_hudPanel.AddChild(rootBox);
		AddChild(_hudPanel);
		AddChild(DebugTestPanel.Create());

		BuildBottomOverlay();
		BuildTopTimer();
		BuildForfeitButton();
		SceneTransitionFader.FadeInFromBlackIfIdle(
			GetTree(),
			holdBlackDuration: 0.08f,
			fadeInDuration: 0.80f,
			overlayLayer: SceneTransitionFader.AutoTransitionLayer);

		_inventoryWindow = PersistentUiRegistry.GetInventory(GetTree());
		_passiveTreeWindow = PersistentUiRegistry.GetPassiveTree(GetTree());
		PersistentUiRegistry.GetProgressionBanner(GetTree());

		PlayerProfileService.ProfileChanged += RefreshProgressionHud;
		PlayerProfileService.ExperienceGained += OnExperienceGained;

		RefreshLootTotals();
		RefreshProgressionHud();
	}

	public override void _ExitTree()
	{
		PlayerProfileService.ProfileChanged -= RefreshProgressionHud;
		PlayerProfileService.ExperienceGained -= OnExperienceGained;
	}

	private void OnExperienceGained(ExperienceGainResult _)
	{
		RefreshProgressionHud();
	}

	private void BuildBottomOverlay()
	{
		var bottomBox = new VBoxContainer
		{
			Name = "BottomRunInfo",
			AnchorLeft = 0.5f,
			AnchorRight = 0.5f,
			AnchorTop = 1.0f,
			AnchorBottom = 1.0f,
			GrowHorizontal = Control.GrowDirection.Both,
			GrowVertical = Control.GrowDirection.Begin,
			OffsetBottom = -16.0f,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		bottomBox.AddThemeConstantOverride("separation", 2);

		_progressLabel = CreateBottomTextLabel("Pack: -", 16, Color.FromHtml("#FFE39A"));
		_headerLabel = CreateBottomTextLabel("Loading map...", 15, Colors.White);

		var xpHolder = new Control
		{
			CustomMinimumSize = new Vector2(460.0f, 20.0f),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_xpBar = new ProgressBar
		{
			MinValue = 0.0,
			MaxValue = 100.0,
			Value = 0.0,
			ShowPercentage = false,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_xpBar.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_xpBar.AddThemeStyleboxOverride("background", new StyleBoxFlat
		{
			BgColor = new Color(0.06f, 0.07f, 0.11f, 0.84f),
			BorderColor = new Color(0.32f, 0.42f, 0.56f, 0.65f),
			BorderWidthLeft = 1,
			BorderWidthRight = 1,
			BorderWidthTop = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 5,
			CornerRadiusTopRight = 5,
			CornerRadiusBottomLeft = 5,
			CornerRadiusBottomRight = 5
		});
		_xpBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat
		{
			BgColor = Color.FromHtml("#4CC9F0"),
			CornerRadiusTopLeft = 4,
			CornerRadiusTopRight = 4,
			CornerRadiusBottomLeft = 4,
			CornerRadiusBottomRight = 4
		});
		_xpLabel = new Label
		{
			Text = "Lv.1  |  0 / 120 XP (0%)",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_xpLabel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_xpLabel.AddThemeFontSizeOverride("font_size", 12);
		_xpLabel.AddThemeColorOverride("font_color", Colors.White);
		_xpLabel.AddThemeConstantOverride("outline_size", 4);
		_xpLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.04f, 0.06f, 0.95f));
		xpHolder.AddChild(_xpBar);
		xpHolder.AddChild(_xpLabel);

		bottomBox.AddChild(xpHolder);
		bottomBox.AddChild(_headerLabel);
		bottomBox.AddChild(_progressLabel);
		AddChild(bottomBox);
	}

	private void BuildTopTimer()
	{
		var timerPanel = new PanelContainer
		{
			Name = "TopRunTimer",
			AnchorLeft = 0.5f,
			AnchorRight = 0.5f,
			AnchorTop = 0.0f,
			AnchorBottom = 0.0f,
			GrowHorizontal = Control.GrowDirection.Both,
			OffsetTop = 14.0f,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		timerPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.06f, 0.07f, 0.11f, 0.72f),
			BorderColor = new Color(0.55f, 0.48f, 0.34f, 0.55f),
			BorderWidthLeft = 1,
			BorderWidthRight = 1,
			BorderWidthTop = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 7,
			CornerRadiusTopRight = 7,
			CornerRadiusBottomLeft = 7,
			CornerRadiusBottomRight = 7,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 4,
			ContentMarginBottom = 4
		});

		_timerLabel = new Label
		{
			Text = "00:00",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_timerLabel.AddThemeFontSizeOverride("font_size", 20);
		_timerLabel.AddThemeColorOverride("font_color", Color.FromHtml("#F5E8C8"));
		_timerLabel.AddThemeConstantOverride("outline_size", 4);
		_timerLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.04f, 0.06f, 0.94f));

		timerPanel.AddChild(_timerLabel);
		AddChild(timerPanel);
		UpdateTimerLabel(force: true);
	}

	private static Label CreateBottomTextLabel(string text, int fontSize, Color color)
	{
		var label = new Label
		{
			Text = text,
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		label.AddThemeFontSizeOverride("font_size", fontSize);
		label.AddThemeColorOverride("font_color", color);
		label.AddThemeConstantOverride("outline_size", 5);
		label.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.04f, 0.06f, 0.92f));
		return label;
	}

	private void AddCollapsibleSection(VBoxContainer parent, string title, Control content, bool startExpanded)
	{
		content.Visible = startExpanded;
		var toggleBtn = new Button
		{
			Text = startExpanded ? $"▾ {title}" : $"▸ {title}",
			Flat = true,
			Alignment = HorizontalAlignment.Left,
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		toggleBtn.AddThemeColorOverride("font_color", new Color(0.95f, 0.84f, 0.54f));
		toggleBtn.AddThemeColorOverride("font_hover_color", Colors.White);
		toggleBtn.Pressed += () =>
		{
			content.Visible = !content.Visible;
			toggleBtn.Text = content.Visible ? $"▾ {title}" : $"▸ {title}";
			_hudPanel.Size = new Vector2(_hudPanel.CustomMinimumSize.X, 0.0f);
		};

		parent.AddChild(toggleBtn);
		parent.AddChild(content);
	}

	private void ToggleHudCollapsed()
	{
		_hudCollapsed = !_hudCollapsed;
		_hudBodyBox.Visible = !_hudCollapsed;
		_hudCollapseButton.Text = _hudCollapsed ? "+" : "-";
		_hudPanel.Size = new Vector2(_hudPanel.CustomMinimumSize.X, 0.0f);
	}

	private void BuildForfeitButton()
	{
		_forfeitButton = new Button
		{
			Name = "ForfeitButton",
			Text = "Forfeit",
			AnchorLeft = 1.0f,
			AnchorRight = 1.0f,
			AnchorTop = 1.0f,
			AnchorBottom = 1.0f,
			OffsetLeft = -168.0f,
			OffsetRight = -22.0f,
			OffsetTop = -66.0f,
			OffsetBottom = -22.0f,
			CustomMinimumSize = new Vector2(146.0f, 44.0f),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		_forfeitButton.AddThemeFontSizeOverride("font_size", 16);
		_forfeitButton.AddThemeColorOverride("font_color", Color.FromHtml("#F5DFC6"));
		_forfeitButton.AddThemeColorOverride("font_hover_color", Colors.White);
		_forfeitButton.AddThemeColorOverride("font_disabled_color", new Color(0.70f, 0.64f, 0.58f, 0.80f));
		_forfeitButton.AddThemeStyleboxOverride("normal", BuildActionButtonStyle(new Color(0.14f, 0.08f, 0.09f, 0.84f), new Color(0.80f, 0.38f, 0.34f, 0.78f), 2));
		_forfeitButton.AddThemeStyleboxOverride("hover", BuildActionButtonStyle(new Color(0.24f, 0.11f, 0.12f, 0.94f), Color.FromHtml("#F06B5E"), 2));
		_forfeitButton.AddThemeStyleboxOverride("pressed", BuildActionButtonStyle(new Color(0.18f, 0.09f, 0.10f, 0.96f), Color.FromHtml("#F06B5E"), 2));
		_forfeitButton.AddThemeStyleboxOverride("disabled", BuildActionButtonStyle(new Color(0.10f, 0.08f, 0.09f, 0.68f), new Color(0.52f, 0.34f, 0.32f, 0.50f), 1));
		_forfeitButton.Pressed += OnForfeitPressed;
		AddChild(_forfeitButton);
	}

	private static StyleBoxFlat BuildActionButtonStyle(Color bg, Color border, int borderWidth)
	{
		return new StyleBoxFlat
		{
			BgColor = bg,
			BorderColor = border,
			BorderWidthLeft = borderWidth,
			BorderWidthRight = borderWidth,
			BorderWidthTop = borderWidth,
			BorderWidthBottom = borderWidth,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomLeft = 8,
			CornerRadiusBottomRight = 8,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 6,
			ContentMarginBottom = 6
		};
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventKey key || !key.Pressed || key.Echo)
		{
			return;
		}

		if (key.Keycode == Key.I)
		{
			_passiveTreeWindow.Close();
			_inventoryWindow.Toggle();
		}
		else if (key.Keycode == Key.P)
		{
			if (!PassiveTreeService.IsTreeUnlocked(PlayerProfileService.Profile))
			{
				return;
			}
			_inventoryWindow.Close();
			_passiveTreeWindow.Toggle();
		}
		else if (key.Keycode == Key.Escape)
		{
			if (_passiveTreeWindow.IsOpen) _passiveTreeWindow.Close();
			else if (_inventoryWindow.IsOpen) _inventoryWindow.Close();
		}
	}

	private void OnForfeitPressed()
	{
		if (_isForfeiting || _isAdvancingToNextMap)
		{
			return;
		}

		_isForfeiting = true;
		_timerRunning = false;
		UpdateTimerLabel(force: true);
		_restartTimer = -1.0f;
		_forfeitButton.Disabled = true;
		_forfeitButton.Text = "Retreating...";
		_progressLabel.Text = "Retreating to Hideout...";
		PlayerProfileService.SaveOnly();

		if (_context?.PlayerNode is Player player && IsInstanceValid(player))
		{
			player.StartForfeitRetreat();
		}

		SceneTransitionFader.TransitionToScene(
			GetTree(),
			"res://scenes/Hideout.tscn",
			delayBeforeFade: ForfeitFadeStartTime,
			fadeOutDuration: ForfeitFadeDuration,
			holdBlackDuration: 0.05f,
			fadeInDuration: 0.40f,
			beforeSceneChange: () =>
			{
				PersistentUiRegistry.CloseAll();
				ExpeditionLaunchConfig.Clear();
				HideoutController.SkipWelcomeMenuOnNextLoad = true;
			},
			overlayLayer: SceneTransitionFader.FullScreenLayer);
	}

	private void OnResetPressed()
	{
		if (_isForfeiting)
		{
			return;
		}

		_restartTimer = -1.0f;
		SceneTransitionFader.TransitionToScene(
			GetTree(),
			scenePath: null,
			delayBeforeFade: 0.0f,
			fadeOutDuration: 0.40f,
			holdBlackDuration: 0.08f,
			fadeInDuration: 0.80f,
			overlayLayer: SceneTransitionFader.AutoTransitionLayer);
	}

	public void BindRun(MapRunContext context)
	{
		_context = context;
		string riverTag = context.HasRiver ? " + River" : string.Empty;
		string locationName = string.IsNullOrWhiteSpace(context.BiomeName)
			? context.MapName
			: $"{context.BiomeName}{riverTag}";
		_headerLabel.Text = $"{locationName} ({context.TimeOfDay})  |  Lv.{context.MapLevel}  |  Diff x{context.Difficulty:0.0}  |  Seed {context.Seed}";
	}

	public void BindEquipment(PlayerInventory inventory, PlayerBalanceConfig fallback)
	{
		_inventory = inventory;
		string mainName = inventory.MainHandInstance?.GetDisplayName() ?? "Empty";
		string offName = inventory.OffHandInstance?.GetDisplayName() ?? "Empty";
		AggregatedPlayerStats agg = inventory.GetAggregatedStats(fallback);
		EffectiveWeaponStats stats = agg.Weapon;
		EffectiveDefenseStats def = agg.Defense;

		var lines = new List<string>
		{
			$"Main Hand: {mainName}",
			$"Off Hand: {offName}"
		};
		if (stats.MaxDamage > 0 || stats.PrimaryDamageType == DamageType.Physical)
			lines.Add($"Physical DMG: {stats.MinDamage}-{stats.MaxDamage}");
		if (stats.ElementalMaxDamage > 0 || stats.PrimaryDamageType == DamageType.Magical)
			lines.Add($"Elemental DMG: {stats.ElementalMinDamage}-{stats.ElementalMaxDamage}");
		lines.Add($"Attack Speed: {stats.AttackSpeed:0.00}");
		lines.Add($"Crit Chance: {stats.CritChancePercent:0.#}%");
		lines.Add($"Crit Damage: {stats.CritDamagePercent:0.#}%");
		lines.Add($"Back Attack: x{stats.BackAttackDamageMultiplier:0.##}");
		lines.Add($"Block Chance: {stats.BlockChancePercent:0.#}%");
		lines.Add($"Armor: {def.TotalArmor} ({def.ArmorReductionPercent:0.#}%)");
		lines.Add($"Evasion: {def.TotalEvasion} ({def.EvasionChancePercent:0.#}%)");
		lines.Add($"Phantom Veil: {def.MaxPhantomVeil}");
		lines.Add($"Move Speed: {agg.MoveSpeed:0.00}");
		lines.Add($"Cooldown Recovery: +{agg.CooldownRecoveryPercent:0.#}%");
		lines.Add($"Area of Effect: +{agg.AreaOfEffectPercent:0.#}%");
		_equipmentLabel.Text = string.Join("\n", lines);
	}

	public void BindSkills(SkillController skills)
	{
		_skills = skills;
		RefreshSkills();
	}

	public void BindPassiveRuntime(PassiveCombatRuntime runtime)
	{
		_passiveRuntime = runtime;
		RefreshPassiveBuffs();
	}

	public void SetActivePack(MobPack pack)
	{
		if (_context == null)
		{
			return;
		}

		_progressLabel.Text = pack.IsBossPack
			? $"BOSS: {pack.PackName}"
			: $"Pack {pack.PackIndex}/{_context.TotalNormalPacks}: {pack.PackName}";
	}

	public void SetMapCleared()
	{
		if (_isForfeiting || _isAdvancingToNextMap)
		{
			return;
		}

		_isAdvancingToNextMap = true;
		_timerRunning = false;
		UpdateTimerLabel(force: true);
		_restartTimer = -1.0f;
		_forfeitButton.Disabled = true;
		PlayerProfileService.SaveOnly();

		bool unlockedNext = _context != null && PlayerProfileService.UnlockUpToLevel(_context.MapLevel + 1);
		_progressLabel.Text = unlockedNext
			? $"MAP CLEARED! Lv.{_context!.MapLevel + 1} Unlocked! Advancing..."
			: "MAP CLEARED! Advancing...";

		SceneTransitionFader.TransitionToScene(
			GetTree(),
			scenePath: null,
			delayBeforeFade: MapClearFadeStartTime,
			fadeOutDuration: MapClearFadeDuration,
			holdBlackDuration: 0.08f,
			fadeInDuration: 0.75f,
			overlayLayer: SceneTransitionFader.AutoTransitionLayer);
	}

	public void SetPlayerDefeated()
	{
		if (_isForfeiting || _isAdvancingToNextMap)
		{
			return;
		}

		_timerRunning = false;
		UpdateTimerLabel(force: true);
		_restartReason = "DEFEATED!";
		_restartTimer = 3.0f;
		PlayerProfileService.SaveOnly();
		UpdateRestartLabel();
	}

	public override void _Process(double delta)
	{
		if (_timerRunning && !_isForfeiting && !_isAdvancingToNextMap)
		{
			_runElapsedSeconds += delta;
			UpdateTimerLabel();
		}

		if (_skills != null)
		{
			RefreshSkills();
		}

		if (_passiveRuntime != null)
		{
			RefreshPassiveBuffs();
		}

		if (_isForfeiting || _restartTimer < 0.0f)
		{
			return;
		}

		_restartTimer -= (float)delta;
		if (_restartTimer <= 0.0f)
		{
			_restartTimer = -1.0f;
			SceneTransitionFader.TransitionToScene(
				GetTree(),
				scenePath: null,
				delayBeforeFade: 0.0f,
				fadeOutDuration: 0.45f,
				holdBlackDuration: 0.08f,
				fadeInDuration: 0.75f,
				overlayLayer: SceneTransitionFader.AutoTransitionLayer);
			return;
		}

		UpdateRestartLabel();
	}

	public void RecordLootPickedUp(LootDropResult drop)
	{
		if (drop.Kind is LootDropKind.CraftStone or LootDropKind.UpgradeCurrency or LootDropKind.PassiveOrb)
		{
			int prev = _stoneTotals.TryGetValue(drop.ItemId, out var existing) ? existing.Qty : 0;
			_stoneTotals[drop.ItemId] = (drop.DisplayName, prev + drop.Quantity);
		}
		else if (string.Equals(drop.ItemId, "gold", System.StringComparison.OrdinalIgnoreCase))
		{
			_goldTotal += drop.Quantity;
		}

		RefreshLootTotals();
	}

	private void RefreshSkills()
	{
		if (_skills == null)
		{
			return;
		}

		_skills.FillCooldowns(_cooldownBuffer, _inventory);
		_skillTextBuilder.Clear();

		for (int i = 0; i < _cooldownBuffer.Count; i++)
		{
			SkillCooldownInfo info = _cooldownBuffer[i];
			if (!info.IsWeaponAvailable)
			{
				continue;
			}

			if (_skillTextBuilder.Length > 0)
			{
				_skillTextBuilder.Append('\n');
			}

			if (info.RemainingCooldown <= 0.01f)
			{
				_skillTextBuilder.Append($"{info.DisplayName}: READY");
			}
			else
			{
				_skillTextBuilder.Append($"{info.DisplayName}: {info.RemainingCooldown:0.0}s");
			}
		}

		_skillsLabel.Text = _skillTextBuilder.Length > 0 ? _skillTextBuilder.ToString() : "None";
	}

	private void RefreshPassiveBuffs()
	{
		string summary = _passiveRuntime?.FormatHudSummary() ?? string.Empty;
		if (string.IsNullOrEmpty(summary))
		{
			_passiveBuffsLabel.Text = "None";
			_passiveBuffsLabel.Modulate = new Color(0.68f, 0.70f, 0.76f);
		}
		else
		{
			_passiveBuffsLabel.Text = summary;
			_passiveBuffsLabel.Modulate = Color.FromHtml("#D8A6FF");
		}
	}

	private void UpdateRestartLabel()
	{
		int secondsLeft = Mathf.CeilToInt(_restartTimer);
		_progressLabel.Text = $"{_restartReason} Restarting in {secondsLeft}s...";
	}

	private void RefreshLootTotals()
	{
		var sb = new StringBuilder();
		sb.Append($"Gold: {_goldTotal}");
		foreach (var entry in _stoneTotals.Values)
		{
			sb.Append($"\n  + {entry.Name} x{entry.Qty}");
		}
		_lootLabel.Text = sb.ToString();
	}

	private void RefreshProgressionHud()
	{
		if (_passiveButton == null || _xpBar == null || _xpLabel == null)
		{
			return;
		}

		PlayerProfile profile = PlayerProfileService.Profile;
		profile.EnsureInitialized();

		bool treeUnlocked = PassiveTreeService.IsTreeUnlocked(profile);
		int availablePoints = PassiveTreeService.GetAvailablePoints(profile);
		_passiveButton.Visible = treeUnlocked;
		_passiveButton.Text = availablePoints > 0 ? $"Tree (P) [+{availablePoints}]" : "Tree (P)";
		_passiveButton.Modulate = availablePoints > 0 ? Color.FromHtml("#E6B8FF") : Colors.White;

		int level = profile.Progression.Level;
		int maxLevel = ProgressionDataLoader.Get().MaxLevel;
		if (level >= maxLevel)
		{
			_xpBar.MaxValue = 1.0;
			_xpBar.Value = 1.0;
			_xpLabel.Text = $"Lv.{level} (MAX)  |  Total XP: {ProgressionService.FormatXp(profile.Progression.TotalXpEarned)}";
		}
		else
		{
			long req = ProgressionService.GetXpRequiredForNextLevel(level);
			long cur = profile.Progression.CurrentXp;
			double pct = req > 0 ? Math.Clamp((double)cur * 100.0 / req, 0.0, 100.0) : 0.0;
			_xpBar.MaxValue = Math.Max(1.0, req);
			_xpBar.Value = Math.Clamp(cur, 0L, req);
			_xpLabel.Text = $"Lv.{level}  |  {ProgressionService.FormatXp(cur)} / {ProgressionService.FormatXp(req)} XP ({pct:0.#}%)";
		}
	}

	private void UpdateTimerLabel(bool force = false)
	{
		if (_timerLabel == null)
		{
			return;
		}

		int totalSeconds = Math.Max(0, (int)_runElapsedSeconds);
		if (!force && totalSeconds == _lastDisplayedSecond)
		{
			return;
		}

		_lastDisplayedSecond = totalSeconds;
		int hours = totalSeconds / 3600;
		int minutes = (totalSeconds % 3600) / 60;
		int seconds = totalSeconds % 60;
		_timerLabel.Text = hours > 0
			? $"{hours}:{minutes:00}:{seconds:00}"
			: $"{minutes:00}:{seconds:00}";
	}
}
