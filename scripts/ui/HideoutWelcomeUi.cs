using System;
using Godot;

namespace LetTheDeadManTalk.UI;

public partial class HideoutWelcomeUi : CanvasLayer
{
    public event Action? PlayPressed;

    private Control _root = null!;
    private Button _playButton = null!;
    private float _targetAlpha = 1.0f;
    private float _currentAlpha = 1.0f;

    public override void _Ready()
    {
        Layer = 20;

        _root = new Control
        {
            Name = "WelcomeRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        BuildTitleHeader();
        BuildPlayButton();
    }

    public void FadeOut()
    {
        _targetAlpha = 0.0f;
        _playButton.Disabled = true;
    }

    public void HideImmediate()
    {
        _targetAlpha = 0.0f;
        _currentAlpha = 0.0f;
        _playButton.Disabled = true;
        _root.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);
        _root.Visible = false;
    }

    public void FadeIn()
    {
        _targetAlpha = 1.0f;
        _root.Visible = true;
        _playButton.Disabled = false;
    }

    public override void _Process(double delta)
    {
        if (MathF.Abs(_currentAlpha - _targetAlpha) < 0.005f)
        {
            _currentAlpha = _targetAlpha;
            _root.Modulate = new Color(1.0f, 1.0f, 1.0f, _currentAlpha);
            _root.Visible = _currentAlpha > 0.01f;
            return;
        }

        float speed = _targetAlpha < _currentAlpha ? 3.2f : 2.2f;
        _currentAlpha = Mathf.MoveToward(_currentAlpha, _targetAlpha, (float)delta * speed);
        _root.Modulate = new Color(1.0f, 1.0f, 1.0f, _currentAlpha);
        _root.Visible = _currentAlpha > 0.01f;
        bool interactive = _targetAlpha >= 0.99f && _currentAlpha >= 0.99f;
        _playButton.Disabled = !interactive;
        _playButton.MouseFilter = interactive ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
    }

    private void BuildTitleHeader()
    {
        var headerBox = new VBoxContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -340.0f,
            OffsetRight = 340.0f,
            OffsetTop = 52.0f,
            OffsetBottom = 160.0f,
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        headerBox.AddThemeConstantOverride("separation", 8);

        var title = new Label
        {
            Text = "LET THE DEAD MAN TALK",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        title.AddThemeFontSizeOverride("font_size", 42);
        title.AddThemeColorOverride("font_color", Color.FromHtml("#F7E6C4"));
        title.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.05f, 0.03f, 0.92f));
        title.AddThemeConstantOverride("outline_size", 8);

        var divider = new ColorRect
        {
            CustomMinimumSize = new Vector2(240.0f, 2.0f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            Color = new Color(0.92f, 0.72f, 0.34f, 0.78f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };

        headerBox.AddChild(title);
        headerBox.AddChild(divider);
        _root.AddChild(headerBox);
    }

    private void BuildPlayButton()
    {
        var btnHolder = new CenterContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -150.0f,
            OffsetRight = 150.0f,
            OffsetTop = -142.0f,
            OffsetBottom = -62.0f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };

        _playButton = new Button
        {
            Text = "PLAY",
            CustomMinimumSize = new Vector2(236.0f, 62.0f),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        _playButton.AddThemeFontSizeOverride("font_size", 26);
        _playButton.AddThemeColorOverride("font_color", Color.FromHtml("#FFF4DA"));
        _playButton.AddThemeColorOverride("font_hover_color", Color.FromHtml("#FFFFFF"));
        _playButton.AddThemeColorOverride("font_pressed_color", Color.FromHtml("#F5D082"));

        _playButton.AddThemeStyleboxOverride("normal", CreatePlayStyle(
            bg: new Color(0.11f, 0.09f, 0.08f, 0.84f),
            border: Color.FromHtml("#D69E45"),
            borderWidth: 2));
        _playButton.AddThemeStyleboxOverride("hover", CreatePlayStyle(
            bg: new Color(0.22f, 0.14f, 0.08f, 0.92f),
            border: Color.FromHtml("#FFD074"),
            borderWidth: 3));
        _playButton.AddThemeStyleboxOverride("pressed", CreatePlayStyle(
            bg: new Color(0.16f, 0.10f, 0.06f, 0.95f),
            border: Color.FromHtml("#F2B854"),
            borderWidth: 2));

        _playButton.Pressed += () => PlayPressed?.Invoke();
        btnHolder.AddChild(_playButton);
        _root.AddChild(btnHolder);
    }

    private static StyleBoxFlat CreatePlayStyle(Color bg, Color border, int borderWidth)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, 0.45f),
            ShadowSize = 8
        };
    }
}
