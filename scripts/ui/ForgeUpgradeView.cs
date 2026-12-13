using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.UI;

public sealed class ForgeUpgradeView
{
    private const float HoldInitialDelay = 0.24f;
    private const float HoldRepeatInterval = 0.11f;

    public Control Root { get; }
    public event Action<ForgeActionResult>? ActionExecuted;

    private readonly VBoxContainer _itemList;
    private readonly PanelContainer _rightPanel;
    private readonly StyleBoxFlat _rightPanelStyle;
    private readonly Label _selectedHeader;
    private readonly Label _upgradeDetailsLabel;
    private readonly ProgressBar _progressBar;
    private readonly StyleBoxFlat _progressFillStyle;
    private readonly Label _progressTextLabel;
    private readonly Label _strikeMetaLabel;
    private readonly Button _forgeButton;
    private readonly Label _outcomeBanner;
    private readonly Label _affixPlaceholderLabel;

    private string? _selectedInstanceId;
    private bool _mouseHolding;
    private bool _keyHolding;
    private float _holdTimer;

    private float _flashDuration;
    private float _flashRemaining;
    private Color _flashColor = Colors.White;

    public ForgeUpgradeView()
    {
        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 12);
        Root = split;

        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(310, 0) };
        leftCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(leftCol);

        var listTitle = new Label { Text = "Your Gear  (▲ = Can Forge)" };
        listTitle.AddThemeFontSizeOverride("font_size", 14);
        listTitle.AddThemeColorOverride("font_color", Color.FromHtml("#F2D9B1"));
        leftCol.AddChild(listTitle);

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        leftCol.AddChild(scroll);

        _itemList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _itemList.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(_itemList);

        _rightPanelStyle = InventoryUiTheme.MakePanel(InventoryUiTheme.SlotBg, InventoryUiTheme.SlotEmptyBorder, 2, 12);
        _rightPanel = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _rightPanel.AddThemeStyleboxOverride("panel", _rightPanelStyle);
        split.AddChild(_rightPanel);

        var rightBox = new VBoxContainer();
        rightBox.AddThemeConstantOverride("separation", 8);
        _rightPanel.AddChild(rightBox);

        _selectedHeader = new Label { Text = "Select an item on the left" };
        _selectedHeader.AddThemeFontSizeOverride("font_size", 17);
        rightBox.AddChild(_selectedHeader);
        rightBox.AddChild(new HSeparator());

        _upgradeDetailsLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _upgradeDetailsLabel.AddThemeFontSizeOverride("font_size", 13);
        rightBox.AddChild(_upgradeDetailsLabel);

        // Progress bar with centered strike count & percent overlay.
        var barHost = new Control { CustomMinimumSize = new Vector2(0, 28) };
        rightBox.AddChild(barHost);

        _progressFillStyle = new StyleBoxFlat
        {
            BgColor = Color.FromHtml("#E08B3C"),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        };
        var barBg = InventoryUiTheme.MakePanel(new Color(0.06f, 0.07f, 0.10f, 0.95f), new Color(0.45f, 0.42f, 0.36f, 0.85f), 1, 2);

        _progressBar = new ProgressBar { MinValue = 0, MaxValue = 10, Value = 0, ShowPercentage = false };
        _progressBar.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _progressBar.AddThemeStyleboxOverride("background", barBg);
        _progressBar.AddThemeStyleboxOverride("fill", _progressFillStyle);
        barHost.AddChild(_progressBar);

        _progressTextLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _progressTextLabel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _progressTextLabel.AddThemeFontSizeOverride("font_size", 13);
        _progressTextLabel.AddThemeColorOverride("font_color", Colors.White);
        barHost.AddChild(_progressTextLabel);

        _strikeMetaLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _strikeMetaLabel.AddThemeFontSizeOverride("font_size", 13);
        _strikeMetaLabel.AddThemeColorOverride("font_color", InventoryUiTheme.GoldText);
        rightBox.AddChild(_strikeMetaLabel);

        _forgeButton = new Button
        {
            Text = "⚒ Forge Strike (Click / Hold / Space)",
            CustomMinimumSize = new Vector2(0, 42),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        _forgeButton.AddThemeFontSizeOverride("font_size", 14);
        _forgeButton.ButtonDown += OnButtonDown;
        _forgeButton.ButtonUp += StopMouseHold;
        _forgeButton.MouseExited += StopMouseHold;
        rightBox.AddChild(_forgeButton);

        _outcomeBanner = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(0, 22),
            Text = "Hold button or [Space] to continuously hammer"
        };
        _outcomeBanner.AddThemeFontSizeOverride("font_size", 13);
        _outcomeBanner.AddThemeColorOverride("font_color", InventoryUiTheme.MutedText);
        rightBox.AddChild(_outcomeBanner);

        rightBox.AddChild(new HSeparator());

        _affixPlaceholderLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _affixPlaceholderLabel.AddThemeFontSizeOverride("font_size", 12);
        _affixPlaceholderLabel.AddThemeColorOverride("font_color", InventoryUiTheme.MutedText);
        rightBox.AddChild(_affixPlaceholderLabel);
    }

    public void SelectItem(string? instanceId) => _selectedInstanceId = instanceId;

    public void StopHold()
    {
        _mouseHolding = false;
        _keyHolding = false;
        _holdTimer = 0.0f;
    }

    public void SetKeyHold(bool pressed)
    {
        if (pressed)
        {
            if (!_keyHolding)
            {
                _keyHolding = true;
                _holdTimer = HoldInitialDelay;
                ExecuteSingleStrike();
            }
        }
        else
        {
            _keyHolding = false;
        }
    }

    public void Tick(float dt)
    {
        if (_flashRemaining > 0.0f)
        {
            _flashRemaining = MathF.Max(0.0f, _flashRemaining - dt);
            float t = _flashDuration > 0.001f ? _flashRemaining / _flashDuration : 0.0f;
            _rightPanelStyle.BorderColor = InventoryUiTheme.SlotEmptyBorder.Lerp(_flashColor, t);
            _progressFillStyle.BgColor = Color.FromHtml("#E08B3C").Lerp(_flashColor, t * 0.85f);
            _outcomeBanner.Scale = Vector2.One * (1.0f + t * 0.06f);
        }

        if (!_mouseHolding && !_keyHolding)
        {
            return;
        }

        if (_forgeButton.Disabled)
        {
            StopHold();
            return;
        }

        _holdTimer -= dt;
        if (_holdTimer <= 0.0f)
        {
            _holdTimer = HoldRepeatInterval;
            ExecuteSingleStrike();
        }
    }

    public int CountUpgradeReadyItems(PlayerProfile profile)
    {
        List<(string LocationLabel, EquipmentInstance Item)> owned = profile.GetAllOwnedEquipment();
        int ready = 0;
        for (int i = 0; i < owned.Count; i++)
        {
            UpgradePreview preview = ForgeService.GetUpgradePreview(owned[i].Item);
            if (preview.CanUpgrade && preview.CostPerStrike != null && profile.Currency.CanAfford(preview.CostPerStrike))
            {
                ready++;
            }
        }
        return ready;
    }

    public void Refresh(PlayerProfile profile)
    {
        foreach (Node child in _itemList.GetChildren())
        {
            child.QueueFree();
        }

        List<(string LocationLabel, EquipmentInstance Item)> owned = profile.GetAllOwnedEquipment();
        if (owned.Count == 0)
        {
            _selectedInstanceId = null;
            RefreshDetails(profile, null);
            return;
        }

        EquipmentInstance? selectedItem = profile.FindEquipmentByInstanceId(_selectedInstanceId);
        if (selectedItem == null)
        {
            selectedItem = owned[0].Item;
            _selectedInstanceId = selectedItem.InstanceId;
        }

        for (int i = 0; i < owned.Count; i++)
        {
            EquipmentInstance eq = owned[i].Item;
            _itemList.AddChild(BuildItemRow(profile, owned[i].LocationLabel, eq, eq.InstanceId == _selectedInstanceId));
        }

        RefreshDetails(profile, selectedItem);
    }

    private Button BuildItemRow(PlayerProfile profile, string locationLabel, EquipmentInstance eq, bool isSelected)
    {
        UpgradePreview preview = ForgeService.GetUpgradePreview(eq);
        bool canAfford = preview.CanUpgrade && preview.CostPerStrike != null && profile.Currency.CanAfford(preview.CostPerStrike);

        string icon = !preview.CanUpgrade ? "★" : canAfford ? "▲" : "△";
        string progressSuffix = preview.CanUpgrade && preview.CurrentStrikes > 0
            ? $" [{preview.CurrentStrikes}/{preview.MaxStrikes}]"
            : string.Empty;
        string statusTag = !preview.CanUpgrade
            ? "MAX TIER"
            : canAfford
                ? $"→ {preview.NextTier!.DisplayName}{progressSuffix}  ({preview.CostPerStrike!.FormatShort()}/hit)"
                : $"Need {preview.CostPerStrike!.FormatShort()}/hit{progressSuffix}";
        string prefix = isSelected ? "▶ " : "  ";

        var btn = new Button
        {
            Text = $"{prefix}{icon} {eq.GetDisplayName()}  [{locationLabel}]\n     {statusTag}",
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, 44),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.AddThemeFontSizeOverride("font_size", 12);

        Color border = isSelected
            ? InventoryUiTheme.SlotSelectedBorder
            : canAfford ? Color.FromHtml("#5CE07E") : eq.GetMaterialTier().GetColor();
        Color textColor = canAfford ? Color.FromHtml("#A6F7B8") : eq.GetMaterialTier().GetColor();

        btn.AddThemeColorOverride("font_color", textColor);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeStyleboxOverride("normal", InventoryUiTheme.MakeSlot(border, isSelected, hovered: false));
        btn.AddThemeStyleboxOverride("hover", InventoryUiTheme.MakeSlot(border, isSelected, hovered: true));
        btn.AddThemeStyleboxOverride("pressed", InventoryUiTheme.MakeSlot(InventoryUiTheme.SlotSelectedBorder, true, true));

        string id = eq.InstanceId;
        btn.Pressed += () =>
        {
            StopHold();
            _selectedInstanceId = id;
            Refresh(PlayerProfileService.Profile);
        };
        return btn;
    }

    private void RefreshDetails(PlayerProfile profile, EquipmentInstance? item)
    {
        if (item == null)
        {
            _selectedHeader.Text = "No equipment owned";
            _upgradeDetailsLabel.Text = "Switch to the Craft section to forge a Copper item.";
            _progressBar.MaxValue = 1;
            _progressBar.Value = 0;
            _progressTextLabel.Text = "—";
            _strikeMetaLabel.Text = string.Empty;
            _forgeButton.Text = "Forge Strike";
            _forgeButton.Disabled = true;
            _affixPlaceholderLabel.Text = string.Empty;
            return;
        }

        UpgradePreview preview = ForgeService.GetUpgradePreview(item);
        _selectedHeader.Text = item.GetDisplayName();
        _selectedHeader.AddThemeColorOverride("font_color", preview.CurrentTier.GetColor());

        if (!preview.CanUpgrade || preview.NextTier == null || preview.CostPerStrike == null)
        {
            _upgradeDetailsLabel.Text =
                $"Material Tier: {preview.CurrentTier.DisplayName} (MAX TIER)\n" +
                $"Stats: {FormatStatsSummary(item, preview.CurrentTier)}\n" +
                $"Affix Slots: {item.UnlockedAffixSlots}   |   Max Affix Tier: T{preview.CurrentTier.MaxAffixTier}";
            _progressBar.MaxValue = 1;
            _progressBar.Value = 1;
            _progressTextLabel.Text = "MAX TIER";
            _strikeMetaLabel.Text = string.Empty;
            _forgeButton.Text = "Max Tier Reached";
            _forgeButton.Disabled = true;
        }
        else
        {
            _upgradeDetailsLabel.Text =
                $"Tier: {preview.CurrentTier.DisplayName}  →  {preview.NextTier.DisplayName}\n" +
                $"Stats: {FormatStatsSummary(item, preview.CurrentTier)}  →  {FormatStatsSummary(item, preview.NextTier)}\n" +
                $"Affix Slots: {item.UnlockedAffixSlots} → {preview.UnlockedSlotsAfter}   |   Max Affix Tier: T{preview.CurrentTier.MaxAffixTier} → T{preview.MaxAffixTierAfter}";

            _progressBar.MaxValue = preview.MaxStrikes;
            _progressBar.Value = preview.CurrentStrikes;
            _progressTextLabel.Text = $"{preview.CurrentStrikes} / {preview.MaxStrikes}  ({preview.ProgressPercent:0}%)";
            _strikeMetaLabel.Text = $"Crit-Up Chance: {preview.CritUpgradeChance * 100.0f:0.#}%   |   Cost per Strike: {preview.CostPerStrike.FormatShort()}";

            bool canAfford = profile.Currency.CanAfford(preview.CostPerStrike);
            _forgeButton.Text = canAfford
                ? $"⚒ Forge Strike ({preview.CostPerStrike.FormatShort()})  —  Hold or [Space]"
                : $"Need {preview.CostPerStrike.FormatShort()} per Strike";
            _forgeButton.Disabled = !canAfford;
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Affix Slots (Placeholders: {item.Affixes.Count}/{item.UnlockedAffixSlots}):");
        if (item.UnlockedAffixSlots == 0)
        {
            sb.Append("  • Forge to Copper to unlock 1st affix slot.");
        }
        else
        {
            for (int i = 0; i < item.UnlockedAffixSlots; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(i < item.Affixes.Count ? $"  • {item.Affixes[i].FormatDisplay()}" : "  • [Empty Affix Slot - Placeholder]");
            }
        }
        _affixPlaceholderLabel.Text = sb.ToString();
    }

    private void OnButtonDown()
    {
        if (_forgeButton.Disabled) return;
        _mouseHolding = true;
        _holdTimer = HoldInitialDelay;
        ExecuteSingleStrike();
    }

    private void StopMouseHold() => _mouseHolding = false;

    private void ExecuteSingleStrike()
    {
        PlayerProfile profile = PlayerProfileService.Profile;
        EquipmentInstance? item = profile.FindEquipmentByInstanceId(_selectedInstanceId);
        if (item == null)
        {
            StopHold();
            return;
        }

        ForgeActionResult result = ForgeService.TryUpgradeItem(profile, item);
        ApplyVisualFeedback(result);
        ActionExecuted?.Invoke(result);

        // Stop auto-repeat cleanly on error or tier-up so player never accidentally spends next tier's currency.
        if (!result.Ok || result.Outcome is ForgeOutcomeKind.CritUpgrade or ForgeOutcomeKind.GuaranteedUpgrade)
        {
            StopHold();
        }
    }

    private void ApplyVisualFeedback(ForgeActionResult result)
    {
        switch (result.Outcome)
        {
            case ForgeOutcomeKind.NormalStrike:
                TriggerFlash(Color.FromHtml("#FFB84D"), 0.16f);
                _outcomeBanner.Text = result.Message;
                _outcomeBanner.AddThemeColorOverride("font_color", Color.FromHtml("#FFD080"));
                break;
            case ForgeOutcomeKind.CritUpgrade:
                TriggerFlash(Color.FromHtml("#F06EFF"), 0.55f);
                _outcomeBanner.Text = "✦ INSTANT CRIT-UP! ✦";
                _outcomeBanner.AddThemeColorOverride("font_color", Color.FromHtml("#FF9BFF"));
                break;
            case ForgeOutcomeKind.GuaranteedUpgrade:
                TriggerFlash(Color.FromHtml("#5CE07E"), 0.48f);
                _outcomeBanner.Text = "★ GUARANTEED TIER UPGRADE! ★";
                _outcomeBanner.AddThemeColorOverride("font_color", Color.FromHtml("#7CF59D"));
                break;
            default:
                TriggerFlash(Color.FromHtml("#FF6B6B"), 0.25f);
                _outcomeBanner.Text = result.Message;
                _outcomeBanner.AddThemeColorOverride("font_color", Color.FromHtml("#FF7B7B"));
                break;
        }
    }

    private void TriggerFlash(Color color, float duration)
    {
        _flashColor = color;
        _flashDuration = duration;
        _flashRemaining = duration;
    }

    private static string FormatStatsSummary(EquipmentInstance item, MaterialTierDefinition tier)
    {
        if (item.Kind == EquipmentKind.Weapon)
        {
            EffectiveWeaponStats w = item.ComputeScaledWeaponStats(tier);
            return w.BlockChancePercent > 0.0f ? $"Block {w.BlockChancePercent:0.#}%" : $"DMG {w.MinDamage}-{w.MaxDamage}";
        }

        (int arm, int eva, int veil) = item.ComputeScaledArmorStats(tier);
        return arm > 0 ? $"ARM +{arm}" : eva > 0 ? $"EVA +{eva}" : $"Veil +{veil}";
    }
}
