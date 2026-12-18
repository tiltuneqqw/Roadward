using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.UI;

public partial class InventoryWindowUi : CanvasLayer
{
    public bool IsOpen => _root != null && _root.Visible;
    public event Action? Closed;

    private readonly Dictionary<EquipmentSlotType, Button> _equipButtons = new();
    private readonly List<Button> _bagButtons = new();

    private Control _root = null!;
    private Label _progressionLabel = null!;
    private Label _currencyLabel = null!;
    private Label _statsLabel = null!;
    private Label _inspectorLabel = null!;

    private int? _selectedBagIndex;
    private EquipmentSlotType? _selectedEquipSlot;

    public override void _Ready()
    {
        Layer = 30;
        BuildUi();
        PlayerProfileService.ProfileChanged += Refresh;
        PlayerProfileService.ExperienceGained += OnExperienceGained;
        Refresh();
    }

    public override void _ExitTree()
    {
        PlayerProfileService.ProfileChanged -= Refresh;
        PlayerProfileService.ExperienceGained -= OnExperienceGained;
    }

    private void OnExperienceGained(ExperienceGainResult _)
    {
        if (IsOpen)
        {
            Refresh();
        }
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        ClearSelection();
        _root.Visible = true;
        Refresh();
    }

    public void Close()
    {
        if (_root == null || !_root.Visible) return;
        ClearSelection();
        _root.Visible = false;
        Closed?.Invoke();
    }

    private void ClearSelection()
    {
        _selectedBagIndex = null;
        _selectedEquipSlot = null;
    }

    private void BuildUi()
    {
        _root = new Control { Name = "InventoryWindowRoot", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f, 0.45f), MouseFilter = Control.MouseFilterEnum.Stop };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var window = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -270.0f,
            OffsetRight = 270.0f,
            OffsetTop = -342.0f,
            OffsetBottom = 342.0f
        };
        window.AddThemeStyleboxOverride("panel", InventoryUiTheme.MakePanel(margin: 14));
        _root.AddChild(window);

        var mainBox = new VBoxContainer();
        mainBox.AddThemeConstantOverride("separation", 8);
        window.AddChild(mainBox);

        BuildHeader(mainBox);
        BuildEquipmentAndStatsSection(mainBox);

        _progressionLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _progressionLabel.AddThemeFontSizeOverride("font_size", 12);
        _progressionLabel.AddThemeColorOverride("font_color", Color.FromHtml("#98E2FF"));
        mainBox.AddChild(_progressionLabel);

        _currencyLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _currencyLabel.AddThemeFontSizeOverride("font_size", 13);
        _currencyLabel.AddThemeColorOverride("font_color", InventoryUiTheme.GoldText);
        mainBox.AddChild(_currencyLabel);
        mainBox.AddChild(new HSeparator());

        BuildBackpackGrid(mainBox);

        _inspectorLabel = new Label
        {
            Text = "LMB: Select / Move / Swap   |   RMB: Quick Equip / Unequip",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0.0f, 54.0f)
        };
        _inspectorLabel.AddThemeFontSizeOverride("font_size", 12);
        _inspectorLabel.AddThemeColorOverride("font_color", InventoryUiTheme.MutedText);
        mainBox.AddChild(_inspectorLabel);
    }

    private void BuildHeader(VBoxContainer parent)
    {
        var header = new HBoxContainer();
        var title = new Label { Text = "CHARACTER & BACKPACK (I)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 18);
        title.AddThemeColorOverride("font_color", Color.FromHtml("#F5DFB0"));

        var closeBtn = new Button { Text = "X", CustomMinimumSize = new Vector2(30, 28), FocusMode = Control.FocusModeEnum.None };
        closeBtn.Pressed += Close;

        header.AddChild(title);
        header.AddChild(closeBtn);
        parent.AddChild(header);
    }

    private void BuildEquipmentAndStatsSection(VBoxContainer parent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        parent.AddChild(row);

        var equipGrid = new GridContainer { Columns = 3 };
        equipGrid.AddThemeConstantOverride("h_separation", 6);
        equipGrid.AddThemeConstantOverride("v_separation", 6);
        row.AddChild(equipGrid);

        EquipmentSlotType?[] paperdollLayout =
        {
            null,                        EquipmentSlotType.Helmet, null,
            EquipmentSlotType.MainHand,  EquipmentSlotType.Chest,  EquipmentSlotType.OffHand,
            EquipmentSlotType.Gloves,    EquipmentSlotType.Pants,  EquipmentSlotType.Boots
        };

        for (int i = 0; i < paperdollLayout.Length; i++)
        {
            if (!paperdollLayout[i].HasValue)
            {
                equipGrid.AddChild(new Control { CustomMinimumSize = new Vector2(88, 52) });
                continue;
            }

            EquipmentSlotType slot = paperdollLayout[i]!.Value;
            Button btn = CreateSlotButton(new Vector2(88, 52));
            btn.GuiInput += ev => OnEquipSlotInput(slot, ev);
            btn.MouseEntered += () => UpdateInspectorForEquip(slot);
            _equipButtons[slot] = btn;
            equipGrid.AddChild(btn);
        }

        _statsLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center
        };
        _statsLabel.AddThemeFontSizeOverride("font_size", 12);
        row.AddChild(_statsLabel);
    }

    private void BuildBackpackGrid(VBoxContainer parent)
    {
        var grid = new GridContainer { Columns = BackpackGrid.DefaultColumns };
        grid.AddThemeConstantOverride("h_separation", 5);
        grid.AddThemeConstantOverride("v_separation", 5);
        parent.AddChild(grid);

        int capacity = BackpackGrid.DefaultColumns * BackpackGrid.DefaultRows;
        for (int i = 0; i < capacity; i++)
        {
            int idx = i;
            Button btn = CreateSlotButton(new Vector2(78, 54));
            btn.GuiInput += ev => OnBagSlotInput(idx, ev);
            btn.MouseEntered += () => UpdateInspectorForBag(idx);
            _bagButtons.Add(btn);
            grid.AddChild(btn);
        }
    }

    private static Button CreateSlotButton(Vector2 minSize)
    {
        var btn = new Button
        {
            CustomMinimumSize = minSize,
            FocusMode = Control.FocusModeEnum.None,
            ClipText = true,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.AddThemeFontSizeOverride("font_size", 11);
        return btn;
    }

    private void OnEquipSlotInput(EquipmentSlotType slot, InputEvent ev)
    {
        if (ev is not InputEventMouseButton mb || !mb.Pressed) return;
        PlayerProfile profile = PlayerProfileService.Profile;

        if (mb.ButtonIndex == MouseButton.Right)
        {
            EquipmentInstance? prev = profile.GetEquipped(slot);
            if (profile.TryUnequipToBackpack(slot))
            {
                ClearSelection();
                PlayerProfileService.SaveAndNotify();
                if (prev != null) _inspectorLabel.Text = $"Unequipped {prev.GetDisplayName()} to Backpack.";
            }
            else if (prev != null)
            {
                _inspectorLabel.Text = "Cannot unequip: Backpack is full.";
            }
            return;
        }

        if (mb.ButtonIndex != MouseButton.Left) return;

        if (_selectedBagIndex.HasValue)
        {
            if (profile.TryEquipFromBackpack(_selectedBagIndex.Value, slot))
            {
                ClearSelection();
                PlayerProfileService.SaveAndNotify();
                return;
            }
        }

        if (_selectedEquipSlot == slot)
        {
            ClearSelection();
        }
        else if (profile.GetEquipped(slot) != null)
        {
            _selectedBagIndex = null;
            _selectedEquipSlot = slot;
        }
        Refresh();
    }

    private void OnBagSlotInput(int index, InputEvent ev)
    {
        if (ev is not InputEventMouseButton mb || !mb.Pressed) return;
        PlayerProfile profile = PlayerProfileService.Profile;

        if (mb.ButtonIndex == MouseButton.Right)
        {
            BackpackSlotItem? before = profile.Backpack.GetSlot(index);
            if (profile.TryEquipFromBackpack(index))
            {
                ClearSelection();
                PlayerProfileService.SaveAndNotify();
                if (before?.Equipment != null)
                {
                    _inspectorLabel.Text = $"Equipped {before.Equipment.GetDisplayName()} ({before.Equipment.GetPreferredEquipSlot()}).";
                }
            }
            else if (before?.Equipment != null)
            {
                _inspectorLabel.Text = $"Cannot equip {before.Equipment.GetDisplayName()} (slot mismatch or bag full).";
            }
            return;
        }

        if (mb.ButtonIndex != MouseButton.Left) return;

        if (_selectedEquipSlot.HasValue)
        {
            if (profile.TryUnequipToBackpack(_selectedEquipSlot.Value, index))
            {
                ClearSelection();
                PlayerProfileService.SaveAndNotify();
                return;
            }
        }

        if (_selectedBagIndex.HasValue)
        {
            if (_selectedBagIndex.Value == index)
            {
                ClearSelection();
                Refresh();
                return;
            }

            if (profile.Backpack.TryMoveOrSwap(_selectedBagIndex.Value, index))
            {
                ClearSelection();
                PlayerProfileService.SaveAndNotify();
                return;
            }
        }

        if (profile.Backpack.GetSlot(index) != null)
        {
            _selectedEquipSlot = null;
            _selectedBagIndex = index;
        }
        Refresh();
    }

    public void Refresh()
    {
        if (_root == null) return;
        PlayerProfile profile = PlayerProfileService.Profile;
        profile.EnsureInitialized();

        int charLevel = profile.Progression.Level;
        int maxCharLevel = ProgressionDataLoader.Get().MaxLevel;
        string xpText = charLevel >= maxCharLevel
            ? $"Lv.{charLevel} (MAX)"
            : FormatProgressionLine(profile, charLevel);
        string bonusSummary = ProgressionService.FormatLevelBonusesSummary(profile);
        string ptsSuffix = PassiveTreeService.IsTreeUnlocked(profile)
            ? $"  |  Passive Points: {PassiveTreeService.GetAvailablePoints(profile)}"
            : string.Empty;
        _progressionLabel.Text = string.IsNullOrEmpty(bonusSummary)
            ? $"{xpText}{ptsSuffix}"
            : $"{xpText}{ptsSuffix}\nLevel Bonuses: {bonusSummary}";

        _currencyLabel.Text = InventoryUiTheme.FormatCurrency(profile.Currency);

        AggregatedPlayerStats stats = PlayerStatsAggregator.Compute(profile, BalanceLoader.Get().Player);
        var dmgLines = new System.Text.StringBuilder();
        if (stats.Weapon.MaxDamage > 0 || stats.Weapon.PrimaryDamageType == DamageType.Physical)
            dmgLines.Append($"Physical Damage: {stats.Weapon.MinDamage}-{stats.Weapon.MaxDamage}");
        if (stats.Weapon.ElementalMaxDamage > 0 || stats.Weapon.PrimaryDamageType == DamageType.Magical)
        {
            if (dmgLines.Length > 0) dmgLines.Append(" | ");
            dmgLines.Append($"Elemental Damage: {stats.Weapon.ElementalMinDamage}-{stats.Weapon.ElementalMaxDamage}");
        }

        _statsLabel.Text =
            $"Max Health: {stats.MaxHp} | Move Speed: {stats.MoveSpeed:0.00}\n" +
            $"{dmgLines}\n" +
            $"Attack Speed: {stats.Weapon.AttackSpeed:0.00} | Crit Chance: {stats.Weapon.CritChancePercent:0.#}% | Crit Damage: {stats.Weapon.CritDamagePercent:0.#}%\n" +
            $"Cooldown Recovery: +{stats.CooldownRecoveryPercent:0.#}% | Area of Effect: +{stats.AreaOfEffectPercent:0.#}%\n" +
            $"Armor: {stats.Defense.TotalArmor} ({stats.Defense.ArmorReductionPercent:0.#}%) | Block Chance: {stats.Weapon.BlockChancePercent:0.#}%\n" +
            $"Evasion: {stats.Defense.TotalEvasion} | Phantom Veil: {stats.Defense.MaxPhantomVeil}";

        foreach (var (slot, btn) in _equipButtons)
        {
            EquipmentInstance? eq = profile.GetEquipped(slot);
            bool sel = _selectedEquipSlot == slot;
            if (eq == null)
            {
                btn.Text = $"{slot}\n—";
                btn.TooltipText = $"Empty {slot} slot";
                ApplySlotStyle(btn, InventoryUiTheme.SlotEmptyBorder, sel);
                btn.AddThemeColorOverride("font_color", InventoryUiTheme.MutedText);
            }
            else
            {
                MaterialTierDefinition tier = eq.GetMaterialTier();
                btn.Text = $"{slot}\n{tier.DisplayName}\n{eq.GetShortTag()}";
                btn.TooltipText = InventoryUiTheme.BuildEquipmentTooltip(eq);
                ApplySlotStyle(btn, tier.GetColor(), sel);
                btn.AddThemeColorOverride("font_color", tier.GetColor());
            }
        }

        for (int i = 0; i < _bagButtons.Count; i++)
        {
            Button btn = _bagButtons[i];
            BackpackSlotItem? item = profile.Backpack.GetSlot(i);
            bool sel = _selectedBagIndex == i;

            if (item == null)
            {
                btn.Text = string.Empty;
                btn.TooltipText = "Empty slot";
                ApplySlotStyle(btn, InventoryUiTheme.SlotEmptyBorder, sel);
            }
            else if (item.ItemType == BackpackItemType.Equipment && item.Equipment != null)
            {
                MaterialTierDefinition tier = item.Equipment.GetMaterialTier();
                btn.Text = $"{tier.DisplayName}\n{item.Equipment.GetShortTag()}";
                btn.TooltipText = InventoryUiTheme.BuildEquipmentTooltip(item.Equipment);
                ApplySlotStyle(btn, tier.GetColor(), sel);
                btn.AddThemeColorOverride("font_color", tier.GetColor());
            }
            else if (item.ItemType == BackpackItemType.UpgradeCurrency)
            {
                UpgradeCurrencyDefinition? upg = UpgradeCurrencyDataLoader.Get().FindById(item.StackItemId);
                Color col = upg?.GetColor() ?? Colors.White;
                btn.Text = $"{upg?.ShortLabel ?? "UPG"}\nx{item.Quantity}";
                btn.TooltipText = InventoryUiTheme.BuildUpgradeCurrencyTooltip(upg, item.Quantity);
                ApplySlotStyle(btn, col, sel);
                btn.AddThemeColorOverride("font_color", col);
            }
            else if (item.ItemType == BackpackItemType.PassiveOrb)
            {
                PassiveOrbConfig orb = PassiveTreeDataLoader.Get().Config.OrbItem;
                Color col = orb.GetColor();
                btn.Text = $"{orb.ShortLabel}\nx{item.Quantity}";
                btn.TooltipText = InventoryUiTheme.BuildPassiveOrbTooltip(orb, item.Quantity);
                ApplySlotStyle(btn, col, sel);
                btn.AddThemeColorOverride("font_color", col);
            }
            else
            {
                CraftStoneDefinition? stone = CraftStoneDataLoader.Get().FindById(item.StackItemId);
                Color col = stone?.GetColor() ?? Colors.White;
                btn.Text = $"{stone?.Rarity.ToString() ?? "Stone"}\nx{item.Quantity}";
                btn.TooltipText = InventoryUiTheme.BuildCraftStoneTooltip(stone, item.Quantity);
                ApplySlotStyle(btn, col, sel);
                btn.AddThemeColorOverride("font_color", col);
            }
        }
    }

    private void UpdateInspectorForEquip(EquipmentSlotType slot)
    {
        EquipmentInstance? eq = PlayerProfileService.Profile.GetEquipped(slot);
        _inspectorLabel.Text = eq != null
            ? InventoryUiTheme.BuildEquipmentTooltip(eq).Replace('\n', ' ')
            : $"Empty {slot} slot. LMB select item or RMB in bag to equip.";
    }

    private void UpdateInspectorForBag(int index)
    {
        BackpackSlotItem? slot = PlayerProfileService.Profile.Backpack.GetSlot(index);
        if (slot == null)
        {
            _inspectorLabel.Text = "LMB: Select / Move / Swap   |   RMB: Quick Equip / Unequip";
            return;
        }

        if (slot.ItemType == BackpackItemType.Equipment && slot.Equipment != null)
        {
            _inspectorLabel.Text = InventoryUiTheme.BuildEquipmentTooltip(slot.Equipment).Replace('\n', ' ');
        }
        else if (slot.ItemType == BackpackItemType.UpgradeCurrency)
        {
            _inspectorLabel.Text = InventoryUiTheme.BuildUpgradeCurrencyTooltip(
                UpgradeCurrencyDataLoader.Get().FindById(slot.StackItemId),
                slot.Quantity).Replace('\n', ' ');
        }
        else if (slot.ItemType == BackpackItemType.PassiveOrb)
        {
            _inspectorLabel.Text = InventoryUiTheme.BuildPassiveOrbTooltip(
                PassiveTreeDataLoader.Get().Config.OrbItem,
                slot.Quantity).Replace('\n', ' ');
        }
        else
        {
            _inspectorLabel.Text = InventoryUiTheme.BuildCraftStoneTooltip(
                CraftStoneDataLoader.Get().FindById(slot.StackItemId),
                slot.Quantity).Replace('\n', ' ');
        }
    }

    private static void ApplySlotStyle(Button btn, Color borderColor, bool selected)
    {
        btn.AddThemeStyleboxOverride("normal", InventoryUiTheme.MakeSlot(borderColor, selected, hovered: false));
        btn.AddThemeStyleboxOverride("hover", InventoryUiTheme.MakeSlot(borderColor, selected, hovered: true));
        btn.AddThemeStyleboxOverride("pressed", InventoryUiTheme.MakeSlot(borderColor, selected: true, hovered: true));
    }

    private static string FormatProgressionLine(PlayerProfile profile, int level)
    {
        long req = ProgressionService.GetXpRequiredForNextLevel(level);
        long cur = profile.Progression.CurrentXp;
        double pct = req > 0L ? Math.Clamp((double)cur * 100.0 / req, 0.0, 100.0) : 0.0;
        return $"Lv.{level}  |  XP: {ProgressionService.FormatXp(cur)} / {ProgressionService.FormatXp(req)} ({pct:0.#}%)";
    }
}
