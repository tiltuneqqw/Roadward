using System;
using Godot;

namespace LetTheDeadManTalk.UI;

public partial class ExpeditionBoardUi : CanvasLayer
{
    public event Action? BackRequested;

    private const float FadeDuration = 0.25f;

    private Control _root = null!;
    private Button _backBtn = null!;
    private bool _visibleTarget;
    private float _alpha;

    public bool IsTransitioning => _visibleTarget && _alpha < 0.99f;

    public override void _Ready()
    {
        Layer = 18;

        _root = new Control
        {
            Name = "ExpeditionUiRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        BuildBackButton();
        BuildControlsHint();
    }

    public void SetBoardVisible(bool visible)
    {
        _visibleTarget = visible;
        if (visible)
        {
            _root.Visible = true;
        }
        SyncInputLock();
    }

    public override void _Process(double delta)
    {
        float target = _visibleTarget ? 1.0f : 0.0f;
        if (MathF.Abs(_alpha - target) < 0.005f)
        {
            _alpha = target;
            _root.Modulate = new Color(1.0f, 1.0f, 1.0f, _alpha);
            _root.Visible = _alpha > 0.01f;
            SyncInputLock();
            return;
        }

        _alpha = Mathf.MoveToward(_alpha, target, (float)delta / FadeDuration);
        _root.Modulate = new Color(1.0f, 1.0f, 1.0f, _alpha);
        _root.Visible = _alpha > 0.01f;
        SyncInputLock();
    }

    private void SyncInputLock()
    {
        if (_backBtn == null) return;
        bool interactive = _visibleTarget && _alpha >= 0.99f;
        _backBtn.Disabled = !interactive;
        _backBtn.MouseFilter = interactive ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
    }

    private void BuildBackButton()
    {
        _backBtn = new Button
        {
            Text = "Back (Esc)",
            Position = new Vector2(20.0f, 18.0f),
            CustomMinimumSize = new Vector2(118.0f, 38.0f),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        _backBtn.AddThemeFontSizeOverride("font_size", 15);
        _backBtn.AddThemeColorOverride("font_color", Color.FromHtml("#F6E7C8"));
        _backBtn.AddThemeStyleboxOverride("normal", MakeBoxStyle(new Color(0.08f, 0.09f, 0.12f, 0.84f), Color.FromHtml("#D69E45"), 2));
        _backBtn.AddThemeStyleboxOverride("hover", MakeBoxStyle(new Color(0.18f, 0.14f, 0.10f, 0.94f), Color.FromHtml("#FFD074"), 2));
        _backBtn.Pressed += () => BackRequested?.Invoke();
        _root.AddChild(_backBtn);
    }

    private void BuildControlsHint()
    {
        var hintPanel = new PanelContainer
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -278.0f,
            OffsetRight = -18.0f,
            OffsetTop = -96.0f,
            OffsetBottom = -18.0f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        hintPanel.AddThemeStyleboxOverride("panel", MakeBoxStyle(
            new Color(0.07f, 0.08f, 0.10f, 0.78f),
            new Color(0.84f, 0.68f, 0.38f, 0.55f),
            1,
            margin: 12));

        var hintLabel = new Label
        {
            Text = "Level: LMB +1  |  RMB -1\nDifficulty: LMB / RMB cycle\nClick START hexes to begin",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        hintLabel.AddThemeFontSizeOverride("font_size", 13);
        hintLabel.AddThemeColorOverride("font_color", Color.FromHtml("#EADEC4"));

        hintPanel.AddChild(hintLabel);
        _root.AddChild(hintPanel);
    }

    private static StyleBoxFlat MakeBoxStyle(Color bg, Color border, int borderWidth, int margin = 8)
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
            ContentMarginLeft = margin,
            ContentMarginRight = margin,
            ContentMarginTop = margin * 0.6f,
            ContentMarginBottom = margin * 0.6f
        };
    }
}
