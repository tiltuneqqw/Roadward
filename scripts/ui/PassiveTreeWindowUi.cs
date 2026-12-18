using System;
using Godot;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.UI;

public partial class PassiveTreeWindowUi : CanvasLayer
{
    public bool IsOpen => _root != null && _root.Visible;
    public event Action? Closed;

    private Control _root = null!;
    private PassiveTreeCanvas _canvas = null!;
    private Label _orbsLabel = null!;
    private Label _goldLabel = null!;
    private Label _pointsLabel = null!;
    private Label _coresLabel = null!;
    private Label _nodeTitleLabel = null!;
    private Label _nodeBodyLabel = null!;
    private Label _statusLabel = null!;

    private PassiveNodeDefinition? _hoveredNode;

    public override void _Ready()
    {
        Layer = 32;
        BuildUi();
        PlayerProfileService.ProfileChanged += Refresh;
        Refresh();
    }

    public override void _ExitTree()
    {
        PlayerProfileService.ProfileChanged -= Refresh;
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (!PassiveTreeService.IsTreeUnlocked(PlayerProfileService.Profile))
        {
            return;
        }
        _root.Visible = true;
        _statusLabel.Text = "Drag: Pan  |  Wheel: Zoom  |  LMB: Allocate (1 Point)  |  RMB: Remove (Gold)";
        Refresh();
        CallDeferred(nameof(DeferredResetView));
    }

    public void Close()
    {
        if (_root == null || !_root.Visible) return;
        _root.Visible = false;
        _hoveredNode = null;
        Closed?.Invoke();
    }

    private void DeferredResetView()
    {
        _canvas?.ResetView();
    }

    private void BuildUi()
    {
        _root = new Control { Name = "PassiveTreeWindowRoot", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.01f, 0.02f, 0.04f, 0.72f), MouseFilter = Control.MouseFilterEnum.Stop };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var window = new PanelContainer
        {
            AnchorLeft = 0.04f,
            AnchorRight = 0.96f,
            AnchorTop = 0.04f,
            AnchorBottom = 0.96f
        };
        window.AddThemeStyleboxOverride("panel", InventoryUiTheme.MakePanel(margin: 12));
        _root.AddChild(window);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);
        window.AddChild(vbox);

        BuildHeader(vbox);

        var canvasFrame = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        canvasFrame.AddThemeStyleboxOverride("panel", InventoryUiTheme.MakePanel(new Color(0.04f, 0.05f, 0.08f, 1.0f), new Color(0.42f, 0.36f, 0.24f, 0.75f), 1, 2));
        vbox.AddChild(canvasFrame);

        _canvas = new PassiveTreeCanvas
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _canvas.NodeHovered += OnNodeHovered;
        _canvas.NodeAllocateRequested += OnAllocateRequested;
        _canvas.NodeRespecRequested += OnRespecRequested;
        canvasFrame.AddChild(_canvas);

        BuildInspectorBar(vbox);
    }

    private void BuildHeader(VBoxContainer parent)
    {
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 14);

        var title = new Label { Text = "PASSIVE SKILL TREE (P)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 18);
        title.AddThemeColorOverride("font_color", Color.FromHtml("#F5DFB0"));

        _orbsLabel = new Label();
        _orbsLabel.AddThemeFontSizeOverride("font_size", 14);
        _orbsLabel.AddThemeColorOverride("font_color", PassiveTreeDataLoader.Get().Config.OrbItem.GetColor());

        _goldLabel = new Label();
        _goldLabel.AddThemeFontSizeOverride("font_size", 14);
        _goldLabel.AddThemeColorOverride("font_color", InventoryUiTheme.GoldText);

        _pointsLabel = new Label();
        _pointsLabel.AddThemeFontSizeOverride("font_size", 13);
        _pointsLabel.AddThemeColorOverride("font_color", InventoryUiTheme.MutedText);

        _coresLabel = new Label();
        _coresLabel.AddThemeFontSizeOverride("font_size", 13);
        _coresLabel.AddThemeColorOverride("font_color", Color.FromHtml("#FFD166"));

        var zoomOutBtn = MakeHeaderButton("-", () => _canvas.AdjustZoom(0.85f));
        var zoomInBtn = MakeHeaderButton("+", () => _canvas.AdjustZoom(1.18f));
        var centerBtn = MakeHeaderButton("Center", () => _canvas.ResetView());
        var resetBtn = MakeHeaderButton("Reset", OnResetAllPressed);
        var reloadBtn = MakeHeaderButton("Reload", OnReloadJsonPressed);
        var closeBtn = MakeHeaderButton("X", Close);

        header.AddChild(title);
        header.AddChild(_orbsLabel);
        header.AddChild(_goldLabel);
        header.AddChild(_pointsLabel);
        header.AddChild(_coresLabel);
        header.AddChild(zoomOutBtn);
        header.AddChild(zoomInBtn);
        header.AddChild(centerBtn);
        header.AddChild(resetBtn);
        header.AddChild(reloadBtn);
        header.AddChild(closeBtn);
        parent.AddChild(header);
    }

    private void BuildInspectorBar(VBoxContainer parent)
    {
        // Fixed-height footer panel prevents the tree canvas from resizing or shifting when hovering different nodes.
        var footer = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0.0f, 98.0f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkEnd,
            ClipContents = true
        };
        footer.AddThemeStyleboxOverride("panel", InventoryUiTheme.MakePanel(new Color(0.05f, 0.06f, 0.09f, 0.96f), new Color(0.42f, 0.36f, 0.24f, 0.65f), 1, 8));

        var box = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        box.AddThemeConstantOverride("separation", 3);

        _nodeTitleLabel = new Label
        {
            Text = "Hover any node to inspect",
            ClipText = true,
            CustomMinimumSize = new Vector2(0.0f, 22.0f)
        };
        _nodeTitleLabel.AddThemeFontSizeOverride("font_size", 15);
        _nodeTitleLabel.AddThemeColorOverride("font_color", Color.FromHtml("#F8E5B8"));

        _nodeBodyLabel = new Label
        {
            Text = "Every character level grants +1 Passive Point. Boss Lv.5 grants +3; subsequent bosses grant +1 (+2 every 5th level).",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = true,
            CustomMinimumSize = new Vector2(0.0f, 40.0f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _nodeBodyLabel.AddThemeFontSizeOverride("font_size", 13);
        _nodeBodyLabel.AddThemeColorOverride("font_color", Colors.White);

        _statusLabel = new Label
        {
            ClipText = true,
            CustomMinimumSize = new Vector2(0.0f, 18.0f)
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 12);
        _statusLabel.AddThemeColorOverride("font_color", InventoryUiTheme.MutedText);

        box.AddChild(_nodeTitleLabel);
        box.AddChild(_nodeBodyLabel);
        box.AddChild(_statusLabel);
        footer.AddChild(box);
        parent.AddChild(footer);
    }

    private static Button MakeHeaderButton(string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(text.Length <= 1 ? 30 : 66, 28),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.Pressed += onPressed;
        return btn;
    }

    private void OnNodeHovered(PassiveNodeDefinition? node)
    {
        _hoveredNode = node;
        RefreshInspector();
    }

    private void OnAllocateRequested(PassiveNodeDefinition node)
    {
        PassiveActionResult res = PassiveTreeService.TryAllocate(PlayerProfileService.Profile, node.Id);
        _statusLabel.Text = res.Message;
        _statusLabel.AddThemeColorOverride("font_color", res.Success ? Color.FromHtml("#7CE8A8") : Color.FromHtml("#F08A7E"));
        Refresh();
    }

    private void OnRespecRequested(PassiveNodeDefinition node)
    {
        PassiveActionResult res = PassiveTreeService.TryRespec(PlayerProfileService.Profile, node.Id);
        _statusLabel.Text = res.Message;
        _statusLabel.AddThemeColorOverride("font_color", res.Success ? Color.FromHtml("#FFD166") : Color.FromHtml("#F08A7E"));
        Refresh();
    }

    private void OnResetAllPressed()
    {
        PassiveActionResult res = PassiveTreeService.TryResetAll(PlayerProfileService.Profile);
        _statusLabel.Text = res.Message;
        _statusLabel.AddThemeColorOverride("font_color", res.Success ? Color.FromHtml("#FFD166") : Color.FromHtml("#F08A7E"));
        Refresh();
    }

    private void OnReloadJsonPressed()
    {
        PassiveTreeDatabase db = PassiveTreeDataLoader.Reload();
        _hoveredNode = null;
        PlayerProfileService.Profile.EnsureInitialized();
        PlayerProfileService.NotifyChanged();
        _canvas.ResetView();
        _statusLabel.Text = $"Reloaded data/passive_tree.json ({db.Branches.Count} branches, {db.Nodes.Count} nodes).";
        _statusLabel.AddThemeColorOverride("font_color", Color.FromHtml("#7CE8A8"));
        Refresh();
    }

    public void Refresh()
    {
        if (_root == null) return;
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        PlayerProfile profile = PlayerProfileService.Profile;
        profile.EnsureInitialized();

        if (!PassiveTreeService.IsTreeUnlocked(profile) && IsOpen)
        {
            Close();
            return;
        }

        int points = PassiveTreeService.GetAvailablePoints(profile);
        int spent = profile.PassiveTree.GetSpentPointCount(db.Config.OriginNodeId);
        int usedCores = PassiveCoreLimitSolver.CountAllocatedCores(db, profile.PassiveTree);
        int maxCores = PassiveCoreLimitSolver.GetMaxCoreSlots(db);

        _orbsLabel.Text = $"Passive Points: {points}";
        _goldLabel.Text = $"Gold: {profile.Currency.Gold}";
        _pointsLabel.Text = $"Allocated: {spent}";
        _coresLabel.Text = $"Cores: {usedCores}/{maxCores}";

        RefreshInspector();
        _canvas.QueueRedraw();
    }

    private void RefreshInspector()
    {
        if (_hoveredNode == null)
        {
            _nodeTitleLabel.Text = "Hover any node to inspect";
            _nodeTitleLabel.AddThemeColorOverride("font_color", Color.FromHtml("#F8E5B8"));
            _nodeBodyLabel.Text = "Every character level grants +1 Passive Point. Boss Lv.5 grants +3; subsequent bosses grant +1 (+2 every 5th level).";
            return;
        }

        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        PlayerProfile profile = PlayerProfileService.Profile;
        PassiveBranchDefinition? primary = db.FindBranch(_hoveredNode.BranchId);
        PassiveBranchDefinition? secondary = _hoveredNode.IsBridge ? db.FindBranch(_hoveredNode.SecondaryBranchId) : null;

        string branchTag = secondary != null
            ? $"{primary?.DisplayName ?? _hoveredNode.BranchId} / {secondary.DisplayName} (Shared Core)"
            : (primary?.DisplayName ?? "Center");
        string tierTag = _hoveredNode.Tier.ToString().ToUpperInvariant();
        string placeholderTag = _hoveredNode.IsPlaceholder ? " [PLACEHOLDER]" : string.Empty;

        _nodeTitleLabel.Text = $"{_hoveredNode.Name}  [{tierTag}]{placeholderTag}  —  {branchTag}   (id: {_hoveredNode.Id}, a:{_hoveredNode.AngleDeg:0.#}°, r:{_hoveredNode.Radius:0.#})";
        _nodeTitleLabel.AddThemeColorOverride("font_color", primary?.GetColor() ?? Color.FromHtml("#FFD166"));

        string actionHint;
        if (_hoveredNode.Tier == PassiveNodeTier.Origin)
        {
            actionHint = "Starting root node (always active).";
        }
        else if (profile.PassiveTree.IsAllocated(_hoveredNode.Id))
        {
            int goldCost = db.Config.GetRespecGoldCost(_hoveredNode.Tier);
            string costText = goldCost > 0 ? $"for {goldCost} Gold" : "(Free)";
            actionHint = PassiveTreeService.CanRespec(profile, _hoveredNode.Id, out _, out string respecReason)
                ? $"ALLOCATED  |  RMB: Remove {costText} (refunds 1 Passive Point)."
                : $"ALLOCATED  |  Cannot remove: {respecReason}";
        }
        else if (PassiveTreeService.CanAllocate(profile, _hoveredNode.Id, out string allocReason))
        {
            actionHint = $"AVAILABLE  |  LMB: Allocate (costs 1 Passive Point).";
        }
        else
        {
            actionHint = $"LOCKED  |  {allocReason}";
        }

        _nodeBodyLabel.Text = $"{_hoveredNode.Description}\n{actionHint}";
    }
}
