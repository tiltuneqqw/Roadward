using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Entities;

namespace LetTheDeadManTalk.UI;

public partial class MapRunHud : CanvasLayer
{
    private Label _headerLabel = null!;
    private Label _progressLabel = null!;
    private Label _lootLabel = null!;

    private MapRunContext? _context;
    private readonly Dictionary<string, int> _totals = new()
    {
        ["copper"] = 0,
        ["silver"] = 0,
        ["gold"] = 0
    };

    public override void _Ready()
    {
        var panel = new PanelContainer
        {
            Position = new Vector2(16, 16),
            CustomMinimumSize = new Vector2(300, 0)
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
        vbox.AddThemeConstantOverride("separation", 6);

        _headerLabel = new Label { Text = "Loading map..." };
        _progressLabel = new Label { Text = "Pack: -" };
        _lootLabel = new Label();

        vbox.AddChild(_headerLabel);
        vbox.AddChild(_progressLabel);
        vbox.AddChild(new HSeparator());
        vbox.AddChild(_lootLabel);

        panel.AddChild(vbox);
        AddChild(panel);
        RefreshLootTotals();
    }

    public void BindRun(MapRunContext context)
    {
        _context = context;
        _headerLabel.Text = $"{context.MapName} | Lv.{context.MapLevel} | Diff x{context.Difficulty:0.0}";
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
        _progressLabel.Text = "MAP CLEARED! (Boss defeated)";
    }

    public void RecordLootPickedUp(LootDropResult drop)
    {
        _totals[drop.ItemId] = _totals.GetValueOrDefault(drop.ItemId) + drop.Quantity;
        RefreshLootTotals();
    }

    private void RefreshLootTotals()
    {
        _lootLabel.Text =
            $"Copper: {_totals.GetValueOrDefault("copper")}\n" +
            $"Silver: {_totals.GetValueOrDefault("silver")}\n" +
            $"Gold: {_totals.GetValueOrDefault("gold")}";
    }
}
