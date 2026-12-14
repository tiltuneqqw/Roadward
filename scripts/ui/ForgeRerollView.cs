using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.UI;

public sealed class ForgeRerollView
{
    public Control Root { get; }
    public event Action<ForgeActionResult>? ActionExecuted;

    private readonly VBoxContainer _itemList;
    private readonly StyleBoxFlat _rightPanelStyle;
    private readonly Label _selectedHeader;
    private readonly Label _currentAffixesLabel;
    private readonly OptionButton _stoneSelector;
    private readonly Label _stoneWarningLabel;
    private readonly Button _rollEmptyButton;
    private readonly Button _rerollAllButton;
    private readonly Button _togglePoolButton;
    private readonly Label _possibleAffixesLabel;

    private readonly List<string> _stoneOptionIds = new();
    private string? _selectedInstanceId;
    private string? _selectedStoneId;
    private bool _showPossiblePool;
    private float _flashDuration;
    private float _flashRemaining;
    private Color _flashColor = Colors.White;

    public ForgeRerollView()
    {
        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 12);
        Root = split;

        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(310, 0) };
        leftCol.AddThemeConstantOverride("separation", 6);
        split.AddChild(leftCol);

        var listTitle = new Label { Text = "Select Gear for Affix Reroll" };
        listTitle.AddThemeFontSizeOverride("font_size", 14);
        listTitle.AddThemeColorOverride("font_color", Color.FromHtml("#F2D9B1"));
        leftCol.AddChild(listTitle);

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        leftCol.AddChild(scroll);

        _itemList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _itemList.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(_itemList);

        _rightPanelStyle = InventoryUiTheme.MakePanel(InventoryUiTheme.SlotBg, InventoryUiTheme.SlotEmptyBorder, 2, 12);
        var rightPanel = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        rightPanel.AddThemeStyleboxOverride("panel", _rightPanelStyle);
        split.AddChild(rightPanel);

        var rightBox = new VBoxContainer();
        rightBox.AddThemeConstantOverride("separation", 7);
        rightPanel.AddChild(rightBox);

        _selectedHeader = new Label { Text = "Select an item on the left" };
        _selectedHeader.AddThemeFontSizeOverride("font_size", 17);
        rightBox.AddChild(_selectedHeader);
        rightBox.AddChild(new HSeparator());

        _currentAffixesLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _currentAffixesLabel.AddThemeFontSizeOverride("font_size", 13);
        rightBox.AddChild(_currentAffixesLabel);

        var stoneRow = new HBoxContainer();
        stoneRow.AddThemeConstantOverride("separation", 6);
        var stoneLabel = new Label { Text = "Reroll Stone:", VerticalAlignment = VerticalAlignment.Center };
        stoneLabel.AddThemeFontSizeOverride("font_size", 12);
        stoneLabel.AddThemeColorOverride("font_color", Color.FromHtml("#F2D9B1"));
        _stoneSelector = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
        _stoneSelector.ItemSelected += OnStoneSelected;
        stoneRow.AddChild(stoneLabel);
        stoneRow.AddChild(_stoneSelector);
        rightBox.AddChild(stoneRow);

        _stoneWarningLabel = new Label { Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _stoneWarningLabel.AddThemeFontSizeOverride("font_size", 12);
        _stoneWarningLabel.AddThemeColorOverride("font_color", Color.FromHtml("#FFB84D"));
        rightBox.AddChild(_stoneWarningLabel);

        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 8);
        rightBox.AddChild(btnRow);

        _rollEmptyButton = CreateActionButton("Roll Empty Slots");
        _rollEmptyButton.Pressed += OnRollEmptyPressed;
        btnRow.AddChild(_rollEmptyButton);

        _rerollAllButton = CreateActionButton("Reroll All");
        _rerollAllButton.Pressed += OnRerollAllPressed;
        btnRow.AddChild(_rerollAllButton);

        rightBox.AddChild(new HSeparator());

        _togglePoolButton = new Button
        {
            Text = "▸ Show Possible Affixes (Min–Max)",
            Alignment = HorizontalAlignment.Left,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        _togglePoolButton.AddThemeFontSizeOverride("font_size", 12);
        _togglePoolButton.Pressed += () =>
        {
            _showPossiblePool = !_showPossiblePool;
            RefreshDetails(PlayerProfileService.Profile, PlayerProfileService.Profile.FindEquipmentByInstanceId(_selectedInstanceId));
        };
        rightBox.AddChild(_togglePoolButton);

        _possibleAffixesLabel = new Label
        {
            Visible = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _possibleAffixesLabel.AddThemeFontSizeOverride("font_size", 12);
        _possibleAffixesLabel.AddThemeColorOverride("font_color", InventoryUiTheme.MutedText);
        rightBox.AddChild(_possibleAffixesLabel);
    }

    public void SelectItem(string? instanceId)
    {
        if (_selectedInstanceId != instanceId)
        {
            _selectedInstanceId = instanceId;
            _selectedStoneId = null; // Auto-pick safest recommended stone for the newly selected item.
        }
    }

    public void Tick(float dt)
    {
        if (_flashRemaining <= 0.0f) return;
        _flashRemaining = MathF.Max(0.0f, _flashRemaining - dt);
        float t = _flashDuration > 0.001f ? _flashRemaining / _flashDuration : 0.0f;
        _rightPanelStyle.BorderColor = InventoryUiTheme.SlotEmptyBorder.Lerp(_flashColor, t);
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

        EquipmentInstance? selected = profile.FindEquipmentByInstanceId(_selectedInstanceId);
        if (selected == null)
        {
            selected = owned[0].Item;
            _selectedInstanceId = selected.InstanceId;
            _selectedStoneId = null;
        }

        for (int i = 0; i < owned.Count; i++)
        {
            EquipmentInstance eq = owned[i].Item;
            _itemList.AddChild(BuildItemRow(owned[i].LocationLabel, eq, eq.InstanceId == _selectedInstanceId));
        }

        RefreshDetails(profile, selected);
    }

    private Button BuildItemRow(string locationLabel, EquipmentInstance eq, bool isSelected)
    {
        RerollPreview preview = AffixRollService.GetPreview(eq);
        string icon = !preview.CanReroll ? "—" : preview.HasEmptySlots ? "+" : "✦";
        string status = preview.UnlockedSlots <= 0
            ? "No affix slots (Wooden)"
            : $"Affixes: {preview.FilledSlots}/{preview.UnlockedSlots}";
        string prefix = isSelected ? "▶ " : "  ";

        var btn = new Button
        {
            Text = $"{prefix}{icon} {eq.GetDisplayName()}  [{locationLabel}]\n     {status}",
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, 44),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.AddThemeFontSizeOverride("font_size", 12);

        Color border = isSelected
            ? InventoryUiTheme.SlotSelectedBorder
            : preview.CanReroll ? Color.FromHtml("#78C2E8") : eq.GetMaterialTier().GetColor();
        btn.AddThemeColorOverride("font_color", eq.GetMaterialTier().GetColor());
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeStyleboxOverride("normal", InventoryUiTheme.MakeSlot(border, isSelected, hovered: false));
        btn.AddThemeStyleboxOverride("hover", InventoryUiTheme.MakeSlot(border, isSelected, hovered: true));
        btn.AddThemeStyleboxOverride("pressed", InventoryUiTheme.MakeSlot(InventoryUiTheme.SlotSelectedBorder, true, true));

        string id = eq.InstanceId;
        btn.Pressed += () =>
        {
            SelectItem(id);
            Refresh(PlayerProfileService.Profile);
        };
        return btn;
    }

    private void RefreshDetails(PlayerProfile profile, EquipmentInstance? item)
    {
        if (item == null)
        {
            _selectedHeader.Text = "No equipment owned";
            _currentAffixesLabel.Text = string.Empty;
            _stoneSelector.Clear();
            _stoneSelector.Disabled = true;
            _stoneWarningLabel.Visible = false;
            _rollEmptyButton.Disabled = true;
            _rerollAllButton.Disabled = true;
            _possibleAffixesLabel.Visible = false;
            return;
        }

        RerollPreview preview = AffixRollService.GetPreview(item);
        _selectedHeader.Text = item.GetDisplayName();
        _selectedHeader.AddThemeColorOverride("font_color", item.GetMaterialTier().GetColor());

        var sb = new StringBuilder();
        sb.AppendLine($"Affix Slots: {preview.FilledSlots} / {preview.UnlockedSlots}");
        if (preview.UnlockedSlots <= 0)
        {
            sb.Append("  • Upgrade item to Copper to unlock affix slots.");
        }
        else
        {
            for (int i = 0; i < preview.UnlockedSlots; i++)
            {
                if (i > 0) sb.Append('\n');
                if (i < item.Affixes.Count) sb.Append($"  • {item.Affixes[i].FormatDisplay()}");
                else if (i < preview.EligiblePoolSize) sb.Append("  • [Empty Affix Slot]");
                else sb.Append("  • [Empty — needs more affixes in pool]");
            }
        }
        _currentAffixesLabel.Text = sb.ToString();

        CraftStoneDefinition? activeStone = RebuildStoneSelector(profile, item);
        bool hasStone = activeStone != null;
        if (activeStone != null && AffixRollService.IsStoneOverTierForItem(activeStone, item))
        {
            _stoneWarningLabel.Text = $"⚠ {activeStone.DisplayName} is stronger than needed for {item.GetMaterialTier().DisplayName} gear!";
            _stoneWarningLabel.Visible = true;
        }
        else
        {
            _stoneWarningLabel.Visible = false;
        }

        _rollEmptyButton.Visible = preview.CanReroll && preview.HasEmptySlots;
        _rollEmptyButton.Disabled = !hasStone;
        _rollEmptyButton.Text = hasStone ? $"Roll Empty (1x {activeStone!.Rarity})" : "No Reroll Stones";

        _rerollAllButton.Disabled = !preview.CanReroll || !hasStone;
        _rerollAllButton.Text = !preview.CanReroll
            ? (preview.BlockReason ?? "Unavailable")
            : !hasStone
                ? "No Reroll Stones in Bag"
                : preview.FilledSlots > 0
                    ? $"✦ Reroll All (1x {activeStone!.Rarity})"
                    : $"✦ Roll Affixes (1x {activeStone!.Rarity})";

        _togglePoolButton.Text = _showPossiblePool
            ? "▾ Hide Possible Affixes (Min–Max)"
            : "▸ Show Possible Affixes (Min–Max)";
        _possibleAffixesLabel.Visible = _showPossiblePool;

        if (_showPossiblePool)
        {
            AffixDatabase db = AffixDataLoader.Get();
            List<AffixDefinition> eligible = AffixRollService.GetEligibleAffixes(item);
            if (eligible.Count == 0)
            {
                _possibleAffixesLabel.Text = "No affixes available for this item's tags yet.";
            }
            else
            {
                var poolSb = new StringBuilder();
                for (int i = 0; i < eligible.Count; i++)
                {
                    if (i > 0) poolSb.Append('\n');
                    poolSb.Append($"  • {eligible[i].FormatOverallRangeForItem(item, db, activeStone)}");
                }
                _possibleAffixesLabel.Text = poolSb.ToString();
            }
        }
    }

    private CraftStoneDefinition? RebuildStoneSelector(PlayerProfile profile, EquipmentInstance item)
    {
        List<OwnedRerollStone> ownedStones = AffixRollService.GetOwnedRerollStones(profile);
        _stoneSelector.Clear();
        _stoneOptionIds.Clear();

        if (ownedStones.Count == 0)
        {
            _stoneSelector.AddItem("None in Backpack (farm Expeditions)");
            _stoneSelector.Disabled = true;
            _selectedStoneId = null;
            return null;
        }

        CraftStoneDefinition? recommended = AffixRollService.PickRecommendedStone(profile, item);
        bool keepExisting = !string.IsNullOrWhiteSpace(_selectedStoneId) &&
                            ownedStones.Exists(s => s.Stone.Id == _selectedStoneId);
        if (!keepExisting)
        {
            _selectedStoneId = recommended?.Id ?? ownedStones[0].Stone.Id;
        }

        int selectedIdx = 0;
        for (int i = 0; i < ownedStones.Count; i++)
        {
            CraftStoneDefinition st = ownedStones[i].Stone;
            _stoneOptionIds.Add(st.Id);
            string tag = recommended != null && st.Id == recommended.Id ? " (Recommended)" : string.Empty;
            _stoneSelector.AddItem($"{st.DisplayName} x{ownedStones[i].Count}{tag}");
            if (st.Id == _selectedStoneId)
            {
                selectedIdx = i;
            }
        }

        _stoneSelector.Disabled = false;
        _stoneSelector.Selected = selectedIdx;
        return ownedStones[selectedIdx].Stone;
    }

    private void OnStoneSelected(long idx)
    {
        if (idx >= 0 && idx < _stoneOptionIds.Count)
        {
            _selectedStoneId = _stoneOptionIds[(int)idx];
        }
        RefreshDetails(PlayerProfileService.Profile, PlayerProfileService.Profile.FindEquipmentByInstanceId(_selectedInstanceId));
    }

    private void OnRollEmptyPressed()
    {
        EquipmentInstance? item = PlayerProfileService.Profile.FindEquipmentByInstanceId(_selectedInstanceId);
        if (item == null) return;
        ForgeActionResult res = AffixRollService.TryRollEmptySlots(PlayerProfileService.Profile, item, _selectedStoneId);
        TriggerFlash(res.Ok ? Color.FromHtml("#6EE787") : Color.FromHtml("#FF6B6B"), 0.30f);
        ActionExecuted?.Invoke(res);
    }

    private void OnRerollAllPressed()
    {
        EquipmentInstance? item = PlayerProfileService.Profile.FindEquipmentByInstanceId(_selectedInstanceId);
        if (item == null) return;
        ForgeActionResult res = AffixRollService.TryRerollAll(PlayerProfileService.Profile, item, _selectedStoneId);
        TriggerFlash(res.Ok ? Color.FromHtml("#78C2E8") : Color.FromHtml("#FF6B6B"), 0.35f);
        ActionExecuted?.Invoke(res);
    }

    private void TriggerFlash(Color color, float duration)
    {
        _flashColor = color;
        _flashDuration = duration;
        _flashRemaining = duration;
    }

    private static Button CreateActionButton(string text)
    {
        var btn = new Button
        {
            Text = text,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 38),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.AddThemeFontSizeOverride("font_size", 14);
        return btn;
    }
}
