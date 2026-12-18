using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.UI;

public partial class ProgressionBannerUi : CanvasLayer
{
    private readonly record struct MilestoneBannerEntry(
        string Title,
        string Body,
        Color AccentColor,
        float DurationSeconds,
        bool ShowOpenTreeButton
    );

    private readonly Queue<MilestoneBannerEntry> _queue = new();

    private PanelContainer _panel = null!;
    private StyleBoxFlat _panelStyle = null!;
    private Label _titleLabel = null!;
    private Label _bodyLabel = null!;
    private Button _openTreeButton = null!;

    private MilestoneBannerEntry? _active;
    private float _remainingSeconds;
    private float _fadeAlpha;

    public override void _Ready()
    {
        Layer = 28;
        BuildUi();
        PlayerProfileService.ExperienceGained += OnExperienceGained;
        PlayerProfileService.BossPassiveRewardClaimed += OnBossPassiveRewardClaimed;
    }

    public override void _ExitTree()
    {
        PlayerProfileService.ExperienceGained -= OnExperienceGained;
        PlayerProfileService.BossPassiveRewardClaimed -= OnBossPassiveRewardClaimed;
    }

    private void OnExperienceGained(ExperienceGainResult res)
    {
        if (!res.UnlockedPassiveTree)
        {
            return;
        }

        _queue.Enqueue(new MilestoneBannerEntry(
            Title: "PASSIVE TREE UNLOCKED!",
            Body: "You reached Lv.2 and earned your first Passive Point. Press [P] to open the Passive Skill Tree! Every level grants +1 Passive Point.",
            AccentColor: Color.FromHtml("#C77DFF"),
            DurationSeconds: 7.0f,
            ShowOpenTreeButton: true));
    }

    private void OnBossPassiveRewardClaimed(int bossLevel, int amount, bool showExplanation)
    {
        if (!showExplanation)
        {
            return;
        }

        _queue.Enqueue(new MilestoneBannerEntry(
            Title: $"BOSS MILESTONE: +{amount} PASSIVE POINTS!",
            Body: $"Defeating Boss Lv.{bossLevel} grants +{amount} Passive Points! Every subsequent new Boss level grants +1 Passive Point (+2 every 5th level).",
            AccentColor: Color.FromHtml("#FFD166"),
            DurationSeconds: 8.5f,
            ShowOpenTreeButton: true));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (!_active.HasValue && _queue.Count > 0)
        {
            _active = _queue.Dequeue();
            _remainingSeconds = _active.Value.DurationSeconds;
            ApplyEntry(_active.Value);
            _panel.Visible = true;
        }

        if (!_active.HasValue)
        {
            if (_fadeAlpha > 0.001f)
            {
                _fadeAlpha = Mathf.MoveToward(_fadeAlpha, 0.0f, dt * 4.5f);
                _panel.Modulate = new Color(1.0f, 1.0f, 1.0f, _fadeAlpha);
                if (_fadeAlpha <= 0.001f)
                {
                    _panel.Visible = false;
                }
            }
            return;
        }

        _remainingSeconds -= dt;
        float targetAlpha = _remainingSeconds > 0.45f ? 1.0f : 0.0f;
        _fadeAlpha = Mathf.MoveToward(_fadeAlpha, targetAlpha, dt * 3.8f);
        _panel.Modulate = new Color(1.0f, 1.0f, 1.0f, _fadeAlpha);

        if (_remainingSeconds <= 0.0f && _fadeAlpha <= 0.01f)
        {
            _active = null;
            _panel.Visible = false;
        }
    }

    private void ApplyEntry(in MilestoneBannerEntry entry)
    {
        _titleLabel.Text = entry.Title;
        _titleLabel.AddThemeColorOverride("font_color", entry.AccentColor);
        _bodyLabel.Text = entry.Body;
        _panelStyle.BorderColor = entry.AccentColor;
        _openTreeButton.Visible = entry.ShowOpenTreeButton && PassiveTreeService.IsTreeUnlocked(PlayerProfileService.Profile);
    }

    private void DismissCurrent()
    {
        _active = null;
        _remainingSeconds = 0.0f;
    }

    private void OnOpenTreePressed()
    {
        DismissCurrent();
        PersistentUiRegistry.GetInventory(GetTree()).Close();
        PersistentUiRegistry.GetPassiveTree(GetTree()).Open();
    }

    private void BuildUi()
    {
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.07f, 0.11f, 0.92f),
            BorderColor = Color.FromHtml("#C77DFF"),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 10,
            ContentMarginBottom = 10
        };

        _panel = new PanelContainer
        {
            Name = "ProgressionMilestoneBanner",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -270.0f,
            OffsetRight = 270.0f,
            OffsetTop = 64.0f,
            Visible = false
        };
        _panel.AddThemeStyleboxOverride("panel", _panelStyle);
        AddChild(_panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        _panel.AddChild(root);

        var header = new HBoxContainer();
        _titleLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 16);

        var closeBtn = new Button
        {
            Text = "X",
            CustomMinimumSize = new Vector2(26.0f, 24.0f),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        closeBtn.Pressed += DismissCurrent;

        header.AddChild(_titleLabel);
        header.AddChild(closeBtn);
        root.AddChild(header);

        _bodyLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _bodyLabel.AddThemeFontSizeOverride("font_size", 13);
        _bodyLabel.AddThemeColorOverride("font_color", Color.FromHtml("#EFEAE0"));
        root.AddChild(_bodyLabel);

        _openTreeButton = new Button
        {
            Text = "Open Passive Tree (P)",
            CustomMinimumSize = new Vector2(180.0f, 30.0f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            Visible = false
        };
        _openTreeButton.AddThemeFontSizeOverride("font_size", 13);
        _openTreeButton.Pressed += OnOpenTreePressed;
        root.AddChild(_openTreeButton);
    }
}
