using System;
using Godot;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.UI;

public partial class ForgeWindowUi : CanvasLayer
{
    private enum ForgeSection { Upgrade, Reroll }

    public bool IsOpen => _root != null && _root.Visible;
    public event Action? Closed;

    private Control _root = null!;
    private Label _currencyLabel = null!;
    private Button _upgradeTabBtn = null!;
    private Button _rerollTabBtn = null!;
    private ForgeUpgradeView _upgradeView = null!;
    private ForgeRerollView _rerollView = null!;
    private Label _feedbackLabel = null!;

    private ForgeSection _activeSection = ForgeSection.Upgrade;

    public override void _Ready()
    {
        Layer = 28;
        BuildUi();
        PlayerProfileService.ProfileChanged += Refresh;
        Refresh();
    }

    public override void _ExitTree()
    {
        PlayerProfileService.ProfileChanged -= Refresh;
    }

    public void Open()
    {
        _root.Visible = true;
        _feedbackLabel.Text = "Click, hold the Forge button, or press/hold [Space] to hammer upgrades.";
        _feedbackLabel.AddThemeColorOverride("font_color", InventoryUiTheme.MutedText);
        Refresh();
    }

    public void Close()
    {
        if (!_root.Visible) return;
        _upgradeView.StopHold();
        _root.Visible = false;
        Closed?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (!IsOpen) return;
        float dt = (float)delta;
        _upgradeView.Tick(dt);
        _rerollView.Tick(dt);
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsOpen || _activeSection != ForgeSection.Upgrade) return;
        if (@event is InputEventKey key && key.Keycode == Key.Space && !key.Echo)
        {
            _upgradeView.SetKeyHold(key.Pressed);
            GetViewport().SetInputAsHandled();
        }
    }

    private void BuildUi()
    {
        _root = new Control { Name = "ForgeWindowRoot", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f, 0.48f), MouseFilter = Control.MouseFilterEnum.Stop };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var window = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -380.0f,
            OffsetRight = 380.0f,
            OffsetTop = -295.0f,
            OffsetBottom = 295.0f
        };
        window.AddThemeStyleboxOverride("panel", InventoryUiTheme.MakePanel(border: Color.FromHtml("#FF7D3B"), margin: 14));
        _root.AddChild(window);

        var mainBox = new VBoxContainer();
        mainBox.AddThemeConstantOverride("separation", 8);
        window.AddChild(mainBox);

        BuildHeader(mainBox);
        BuildTabs(mainBox);
        mainBox.AddChild(new HSeparator());

        _upgradeView = new ForgeUpgradeView();
        _upgradeView.ActionExecuted += ShowFeedback;
        mainBox.AddChild(_upgradeView.Root);

        _rerollView = new ForgeRerollView();
        _rerollView.ActionExecuted += ShowFeedback;
        mainBox.AddChild(_rerollView.Root);

        _feedbackLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 26) };
        _feedbackLabel.AddThemeFontSizeOverride("font_size", 13);
        mainBox.AddChild(_feedbackLabel);

        SetActiveSection(ForgeSection.Upgrade);
    }

    private void BuildHeader(VBoxContainer parent)
    {
        var header = new HBoxContainer();
        var title = new Label { Text = "FORGE", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", Color.FromHtml("#FFA65C"));

        _currencyLabel = new Label { VerticalAlignment = VerticalAlignment.Center };
        _currencyLabel.AddThemeFontSizeOverride("font_size", 13);
        _currencyLabel.AddThemeColorOverride("font_color", InventoryUiTheme.GoldText);

        var closeBtn = new Button { Text = "X", CustomMinimumSize = new Vector2(30, 28), FocusMode = Control.FocusModeEnum.None };
        closeBtn.Pressed += Close;

        header.AddChild(title);
        header.AddChild(_currencyLabel);
        header.AddChild(new Control { CustomMinimumSize = new Vector2(12, 0) });
        header.AddChild(closeBtn);
        parent.AddChild(header);
    }

    private void BuildTabs(VBoxContainer parent)
    {
        var tabRow = new HBoxContainer();
        tabRow.AddThemeConstantOverride("separation", 8);
        parent.AddChild(tabRow);

        _upgradeTabBtn = CreateTabButton("Upgrade Gear");
        _upgradeTabBtn.Pressed += () => SetActiveSection(ForgeSection.Upgrade);

        _rerollTabBtn = CreateTabButton("Reroll Affixes");
        _rerollTabBtn.Pressed += () => SetActiveSection(ForgeSection.Reroll);

        tabRow.AddChild(_upgradeTabBtn);
        tabRow.AddChild(_rerollTabBtn);
    }

    private static Button CreateTabButton(string text)
    {
        var btn = new Button
        {
            Text = text,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 36),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.AddThemeFontSizeOverride("font_size", 14);
        return btn;
    }

    private void SetActiveSection(ForgeSection section)
    {
        if (section != ForgeSection.Upgrade)
        {
            _upgradeView.StopHold();
        }
        _activeSection = section;
        _upgradeView.Root.Visible = section == ForgeSection.Upgrade;
        _rerollView.Root.Visible = section == ForgeSection.Reroll;
        ApplyTabStyle(_upgradeTabBtn, section == ForgeSection.Upgrade);
        ApplyTabStyle(_rerollTabBtn, section == ForgeSection.Reroll);
    }

    private static void ApplyTabStyle(Button btn, bool active)
    {
        Color border = active ? Color.FromHtml("#FFA65C") : InventoryUiTheme.SlotEmptyBorder;
        Color bg = active ? new Color(0.20f, 0.14f, 0.10f, 0.96f) : InventoryUiTheme.SlotBg;
        btn.AddThemeStyleboxOverride("normal", InventoryUiTheme.MakePanel(bg, border, active ? 2 : 1, 6));
        btn.AddThemeStyleboxOverride("hover", InventoryUiTheme.MakePanel(InventoryUiTheme.SlotHoverBg, border, 2, 6));
        btn.AddThemeColorOverride("font_color", active ? Colors.White : InventoryUiTheme.MutedText);
    }

    private void Refresh()
    {
        if (_root == null) return;
        PlayerProfile profile = PlayerProfileService.Profile;
        _currencyLabel.Text = InventoryUiTheme.FormatCurrency(profile.Currency);

        int readyCount = _upgradeView.CountUpgradeReadyItems(profile);
        _upgradeTabBtn.Text = readyCount > 0 ? $"UPGRADE  (▲ {readyCount})" : "UPGRADE";
        _rerollTabBtn.Text = "REROLL AFFIXES";

        _upgradeView.Refresh(profile);
        _rerollView.Refresh(profile);
        SetActiveSection(_activeSection);
    }

    private void ShowFeedback(ForgeActionResult result)
    {
        _feedbackLabel.Text = result.Message;
        Color color = result.Outcome switch
        {
            ForgeOutcomeKind.InstantUpgrade => Color.FromHtml("#FF9BFF"),
            ForgeOutcomeKind.GuaranteedUpgrade or ForgeOutcomeKind.Crafted => Color.FromHtml("#6EE787"),
            ForgeOutcomeKind.NormalStrike => Color.FromHtml("#FFD080"),
            _ => Color.FromHtml("#FF6B6B")
        };
        _feedbackLabel.AddThemeColorOverride("font_color", color);
    }
}
