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

    private Label _headerLabel = null!;
    private Label _progressLabel = null!;
    private Label _equipmentLabel = null!;
    private Label _skillsLabel = null!;
    private Label _passiveBuffsLabel = null!;
    private Label _lootLabel = null!;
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

    private readonly List<SkillCooldownInfo> _cooldownBuffer = new();
    private readonly StringBuilder _skillTextBuilder = new();
    private int _goldTotal;
    private readonly Dictionary<string, (string Name, int Qty)> _stoneTotals = new();

    public override void _Ready()
    {
        var panel = new PanelContainer
        {
            Position = new Vector2(16, 16),
            CustomMinimumSize = new Vector2(270, 0)
        };

        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.11f, 0.78f),
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 10,
            ContentMarginBottom = 10
        };
        panel.AddThemeStyleboxOverride("panel", style);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 5);

        var topRow = new HBoxContainer();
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
        var passiveButton = new Button
        {
            Text = "Tree (P)",
            FocusMode = Control.FocusModeEnum.None
        };
        passiveButton.Pressed += () =>
        {
            _inventoryWindow.Close();
            _passiveTreeWindow.Toggle();
        };
        var resetButton = new Button
        {
            Text = "Next Map",
            FocusMode = Control.FocusModeEnum.None
        };
        resetButton.Pressed += OnResetPressed;
        topRow.AddChild(debugBadge);
        topRow.AddChild(bagButton);
        topRow.AddChild(passiveButton);
        topRow.AddChild(resetButton);

        _headerLabel = new Label { Text = "Loading map..." };
        _progressLabel = new Label { Text = "Pack: -" };
        _equipmentLabel = new Label { Text = "Gear: -" };
        _skillsLabel = new Label { Text = "Skills: -" };
        _passiveBuffsLabel = new Label
        {
            Visible = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = Color.FromHtml("#D8A6FF")
        };
        _lootLabel = new Label();

        vbox.AddChild(topRow);
        vbox.AddChild(_headerLabel);
        vbox.AddChild(_progressLabel);
        vbox.AddChild(new HSeparator());
        vbox.AddChild(_equipmentLabel);
        vbox.AddChild(new HSeparator());
        vbox.AddChild(_skillsLabel);
        vbox.AddChild(_passiveBuffsLabel);
        vbox.AddChild(new HSeparator());
        vbox.AddChild(_lootLabel);

        panel.AddChild(vbox);
        AddChild(panel);
        AddChild(DebugTestPanel.Create());

        BuildForfeitButton();
        SceneTransitionFader.FadeInFromBlackIfIdle(GetTree(), holdBlackDuration: 0.08f, fadeInDuration: 0.80f);

        _inventoryWindow = new InventoryWindowUi { Name = "RunInventoryWindow" };
        AddChild(_inventoryWindow);

        _passiveTreeWindow = new PassiveTreeWindowUi { Name = "RunPassiveTreeWindow" };
        AddChild(_passiveTreeWindow);

        RefreshLootTotals();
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
        _restartTimer = -1.0f;
        _forfeitButton.Disabled = true;
        _forfeitButton.Text = "Retreating...";
        _progressLabel.Text = "Retreating to Hideout...";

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
                ExpeditionLaunchConfig.Clear();
                HideoutController.SkipWelcomeMenuOnNextLoad = true;
            });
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
            fadeInDuration: 0.80f);
    }

    public void BindRun(MapRunContext context)
    {
        _context = context;
        string riverTag = context.HasRiver ? " + River" : string.Empty;
        string locationName = string.IsNullOrWhiteSpace(context.BiomeName)
            ? context.MapName
            : $"{context.BiomeName}{riverTag}";
        _headerLabel.Text =
            $"{locationName} ({context.TimeOfDay})\n" +
            $"Lv.{context.MapLevel} | Diff x{context.Difficulty:0.0} | Seed {context.Seed}";
    }

    public void BindEquipment(PlayerInventory inventory, PlayerBalanceConfig fallback)
    {
        _inventory = inventory;
        string mainName = inventory.MainHandInstance?.GetDisplayName() ?? "Empty";
        string offName = inventory.OffHandInstance?.GetDisplayName() ?? "Empty";
        AggregatedPlayerStats agg = inventory.GetAggregatedStats(fallback);
        EffectiveWeaponStats stats = agg.Weapon;
        EffectiveDefenseStats def = agg.Defense;

        _equipmentLabel.Text =
            $"Main: {mainName} | Off: {offName}\n" +
            $"DMG {stats.MinDamage}-{stats.MaxDamage} | AS {stats.AttackSpeed:0.00} | Crit {stats.CritChancePercent:0.#}% | Back x{stats.BackAttackDamageMultiplier:0.#}\n" +
            $"Blk {stats.BlockChancePercent:0.#}% | ARM {def.TotalArmor} ({def.ArmorReductionPercent:0.#}%) | EVA {def.TotalEvasion} ({def.EvasionChancePercent:0.#}%) | Veil {def.MaxPhantomVeil}\n" +
            $"MS {agg.MoveSpeed:0.00} | CDR +{agg.CooldownRecoveryPercent:0.#}% | AoE +{agg.AreaOfEffectPercent:0.#}%";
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
        _restartTimer = -1.0f;
        _forfeitButton.Disabled = true;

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
            fadeInDuration: 0.75f);
    }

    public void SetPlayerDefeated()
    {
        if (_isForfeiting || _isAdvancingToNextMap)
        {
            return;
        }

        _restartReason = "DEFEATED!";
        _restartTimer = 3.0f;
        UpdateRestartLabel();
    }

    public override void _Process(double delta)
    {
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
            GetTree().ReloadCurrentScene();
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
        _skillTextBuilder.Append("Skills:");

        for (int i = 0; i < _cooldownBuffer.Count; i++)
        {
            SkillCooldownInfo info = _cooldownBuffer[i];
            _skillTextBuilder.Append('\n');
            if (!info.IsWeaponAvailable)
            {
                _skillTextBuilder.Append($"{info.DisplayName}: LOCKED (Weapon)");
            }
            else if (info.RemainingCooldown <= 0.01f)
            {
                _skillTextBuilder.Append($"{info.DisplayName}: READY");
            }
            else
            {
                _skillTextBuilder.Append($"{info.DisplayName}: {info.RemainingCooldown:0.0}s");
            }
        }

        _skillsLabel.Text = _skillTextBuilder.ToString();
    }

    private void RefreshPassiveBuffs()
    {
        string summary = _passiveRuntime?.FormatHudSummary() ?? string.Empty;
        _passiveBuffsLabel.Visible = !string.IsNullOrEmpty(summary);
        if (_passiveBuffsLabel.Visible)
        {
            _passiveBuffsLabel.Text = $"Passives: {summary}";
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
        sb.Append($"Run Loot — Gold: {_goldTotal}");
        foreach (var entry in _stoneTotals.Values)
        {
            sb.Append($"\n  + {entry.Name} x{entry.Qty}");
        }
        _lootLabel.Text = sb.ToString();
    }
}
