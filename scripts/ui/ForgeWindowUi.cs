using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.UI;

public partial class ForgeWindowUi : CanvasLayer
{
    private enum ForgeSection { Craft, Upgrade }

    public bool IsOpen => _root != null && _root.Visible;
    public event Action? Closed;

    private Control _root = null!;
    private Label _currencyLabel = null!;
    private Button _craftTabBtn = null!;
    private Button _upgradeTabBtn = null!;
    private Control _craftSection = null!;
    private VBoxContainer _recipeList = null!;
    private ForgeUpgradeView _upgradeView = null!;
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
        _upgradeView.Tick((float)delta);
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

        BuildCraftSection(mainBox);
        _upgradeView = new ForgeUpgradeView();
        _upgradeView.ActionExecuted += ShowFeedback;
        mainBox.AddChild(_upgradeView.Root);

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

        _craftTabBtn = CreateTabButton("Craft Base Gear");
        _craftTabBtn.Pressed += () => SetActiveSection(ForgeSection.Craft);

        _upgradeTabBtn = CreateTabButton("Upgrade Gear");
        _upgradeTabBtn.Pressed += () => SetActiveSection(ForgeSection.Upgrade);

        tabRow.AddChild(_craftTabBtn);
        tabRow.AddChild(_upgradeTabBtn);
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

    private void BuildCraftSection(VBoxContainer parent)
    {
        var box = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);
        _craftSection = box;
        parent.AddChild(box);

        string craftTier = MaterialDataLoader.Get().GetBaseCraftTier().DisplayName;
        var heading = new Label { Text = $"Craft New {craftTier} Gear (placed into Backpack)" };
        heading.AddThemeFontSizeOverride("font_size", 14);
        heading.AddThemeColorOverride("font_color", Color.FromHtml("#F2D9B1"));
        box.AddChild(heading);

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        box.AddChild(scroll);

        _recipeList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _recipeList.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_recipeList);
    }

    private void SetActiveSection(ForgeSection section)
    {
        if (section != ForgeSection.Upgrade)
        {
            _upgradeView.StopHold();
        }
        _activeSection = section;
        _craftSection.Visible = section == ForgeSection.Craft;
        _upgradeView.Root.Visible = section == ForgeSection.Upgrade;
        ApplyTabStyle(_craftTabBtn, section == ForgeSection.Craft);
        ApplyTabStyle(_upgradeTabBtn, section == ForgeSection.Upgrade);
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

        string craftTier = MaterialDataLoader.Get().GetBaseCraftTier().DisplayName;
        int readyCount = _upgradeView.CountUpgradeReadyItems(profile);
        _craftTabBtn.Text = $"CRAFT ({craftTier})";
        _upgradeTabBtn.Text = readyCount > 0 ? $"UPGRADE  (▲ {readyCount})" : "UPGRADE";

        RebuildRecipes(profile);
        _upgradeView.Refresh(profile);
        SetActiveSection(_activeSection);
    }

    private void RebuildRecipes(PlayerProfile profile)
    {
        foreach (Node child in _recipeList.GetChildren())
        {
            child.QueueFree();
        }

        List<ForgeRecipe> recipes = ForgeService.GetCraftableRecipes();
        for (int i = 0; i < recipes.Count; i++)
        {
            ForgeRecipe recipe = recipes[i];
            bool canAfford = profile.Currency.CanAfford(recipe.Cost);

            var row = new PanelContainer();
            Color border = canAfford ? Color.FromHtml("#D9824B") : InventoryUiTheme.SlotEmptyBorder;
            row.AddThemeStyleboxOverride("panel", InventoryUiTheme.MakePanel(InventoryUiTheme.SlotBg, border, 1, 9));

            var hbox = new HBoxContainer();
            var info = new Label
            {
                Text = $"{recipe.DisplayName}  [{recipe.SlotLabel}]\n{recipe.BaseStatsSummary}   |   Cost: {recipe.Cost.FormatShort()}",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            info.AddThemeFontSizeOverride("font_size", 13);

            var craftBtn = new Button
            {
                Text = canAfford ? $"Craft ({recipe.Cost.FormatShort()})" : $"Need {recipe.Cost.FormatShort()}",
                CustomMinimumSize = new Vector2(128, 36),
                Disabled = !canAfford,
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand
            };
            craftBtn.Pressed += () =>
            {
                ForgeActionResult res = ForgeService.TryCraftBaseItem(PlayerProfileService.Profile, recipe);
                ShowFeedback(res);
                if (res.Item != null)
                {
                    _upgradeView.SelectItem(res.Item.InstanceId);
                }
            };

            hbox.AddChild(info);
            hbox.AddChild(craftBtn);
            row.AddChild(hbox);
            _recipeList.AddChild(row);
        }
    }

    private void ShowFeedback(ForgeActionResult result)
    {
        _feedbackLabel.Text = result.Message;
        Color color = result.Outcome switch
        {
            ForgeOutcomeKind.CritUpgrade => Color.FromHtml("#FF9BFF"),
            ForgeOutcomeKind.GuaranteedUpgrade or ForgeOutcomeKind.Crafted => Color.FromHtml("#6EE787"),
            ForgeOutcomeKind.NormalStrike => Color.FromHtml("#FFD080"),
            _ => Color.FromHtml("#FF6B6B")
        };
        _feedbackLabel.AddThemeColorOverride("font_color", color);
    }
}
