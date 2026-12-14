using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Hideout;

namespace LetTheDeadManTalk.UI;

public partial class HideoutHud : CanvasLayer
{
	public event Action<HideoutStation>? StationBadgeClicked;
	public event Action<HideoutStation?>? StationBadgeHovered;
	public event Action? ReturnToCampfireRequested;
	public event Action? InventoryRequested;
	public event Action? PassiveTreeRequested;

	private readonly List<StationBadgeEntry> _badges = new();
	private Camera3D? _camera;

	private Control _root = null!;
	private Control _badgesLayer = null!;
	private PanelContainer _stationPopup = null!;
	private Label _popupTitle = null!;
	private Label _popupSubtitle = null!;
	private Label _popupBody = null!;
	private Button _popupCloseButton = null!;
	private Button _popupActionButton = null!;

	private const float PopupFadeInDuration = 0.25f;
	private const float PopupFadeOutDuration = 0.16f;
	private const float PopupBaseTop = -192.0f;
	private const float PopupBaseBottom = -24.0f;
	private const float PopupSlideOffset = 18.0f;

	private HideoutStation? _activePopupStation;
	private bool _popupOpen;
	private float _popupAnimT;
	private float _targetAlpha;
	private float _currentAlpha;

	public override void _Ready()
	{
		Layer = 15;

		_root = new Control
		{
			Name = "HideoutHudRoot",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false
		};
		_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);

		_badgesLayer = new Control
		{
			Name = "StationBadges",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_badgesLayer.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(_badgesLayer);

		BuildTopControls();
		BuildStationPopup();
	}

	public void Initialize(IReadOnlyList<HideoutStation> stations, Camera3D? camera)
	{
		_camera = camera;
		_badges.Clear();
		foreach (Node child in _badgesLayer.GetChildren())
		{
			child.QueueFree();
		}

		for (int i = 0; i < stations.Count; i++)
		{
			HideoutStation station = stations[i];
			StationBadgeEntry entry = CreateBadge(station);
			_badges.Add(entry);
			_badgesLayer.AddChild(entry.Button);
		}
	}

	public void SetHideoutVisible(bool visible)
	{
		_targetAlpha = visible ? 1.0f : 0.0f;
		if (!visible)
		{
			CloseStationPanel();
		}
	}

	public void ShowImmediate()
	{
		_targetAlpha = 1.0f;
		_currentAlpha = 1.0f;
		_root.Modulate = Colors.White;
		_root.Visible = true;
	}

	public void SetHighlightedStation(HideoutStation? hovered, HideoutStation? selected)
	{
		for (int i = 0; i < _badges.Count; i++)
		{
			StationBadgeEntry entry = _badges[i];
			bool isHighlighted = entry.Station == hovered || entry.Station == selected;
			entry.ApplyStyle(isHighlighted);
		}
	}

	public void ShowStationPanel(HideoutStation station)
	{
		_activePopupStation = station;
		HideoutStationSpec spec = station.Spec;

		_popupTitle.Text = spec.DisplayName;
		_popupTitle.Modulate = spec.AccentColor;
		_popupSubtitle.Text = spec.Subtitle;
		_popupBody.Text = "Station UI is coming in the next milestone.";
		_popupActionButton.Visible = false;

		_popupOpen = true;
		_popupAnimT = 0.0f;
		_stationPopup.Visible = true;
		ApplyPopupAnimState(0.0f);
	}

	public void CloseStationPanel()
	{
		_activePopupStation = null;
		_popupOpen = false;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		float speed = _targetAlpha > _currentAlpha ? 3.0f : 4.0f;
		_currentAlpha = Mathf.MoveToward(_currentAlpha, _targetAlpha, dt * speed);
		_root.Modulate = new Color(1.0f, 1.0f, 1.0f, _currentAlpha);
		_root.Visible = _currentAlpha > 0.01f;

		UpdatePopupAnimation(dt);

		if (!_root.Visible || _camera == null || !IsInstanceValid(_camera))
		{
			return;
		}

		for (int i = 0; i < _badges.Count; i++)
		{
			StationBadgeEntry entry = _badges[i];
			Vector3 worldPos = entry.Station.WorldLabelAnchor;
			bool behind = _camera.IsPositionBehind(worldPos);
			entry.Button.Visible = !behind;
			if (behind)
			{
				continue;
			}

			Vector2 screenPos = _camera.UnprojectPosition(worldPos);
			Vector2 size = entry.Button.Size;
			entry.Button.Position = new Vector2(screenPos.X - size.X * 0.5f, screenPos.Y - size.Y);
		}
	}

	private void UpdatePopupAnimation(float dt)
	{
		if (_stationPopup == null)
		{
			return;
		}

		float target = _popupOpen ? 1.0f : 0.0f;
		if (MathF.Abs(_popupAnimT - target) < 0.001f)
		{
			_popupAnimT = target;
			_stationPopup.Visible = _popupOpen;
			return;
		}

		float duration = _popupOpen ? PopupFadeInDuration : PopupFadeOutDuration;
		_popupAnimT = Mathf.MoveToward(_popupAnimT, target, dt / duration);
		ApplyPopupAnimState(_popupAnimT);
		_stationPopup.Visible = _popupAnimT > 0.01f;
	}

	private void ApplyPopupAnimState(float t)
	{
		float eased = 1.0f - MathF.Pow(1.0f - Mathf.Clamp(t, 0.0f, 1.0f), 3.0f);
		float ySlide = (1.0f - eased) * PopupSlideOffset;
		_stationPopup.OffsetTop = PopupBaseTop + ySlide;
		_stationPopup.OffsetBottom = PopupBaseBottom + ySlide;
		_stationPopup.Modulate = new Color(1.0f, 1.0f, 1.0f, eased);

		bool interactive = _popupOpen && t >= 0.99f;
		Control.MouseFilterEnum filter = interactive ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
		_stationPopup.MouseFilter = filter;
		if (_popupCloseButton != null)
		{
			_popupCloseButton.Disabled = !interactive;
			_popupCloseButton.MouseFilter = filter;
		}
		if (_popupActionButton != null)
		{
			_popupActionButton.Disabled = !interactive;
			_popupActionButton.MouseFilter = filter;
		}
	}

	private StationBadgeEntry CreateBadge(HideoutStation station)
	{
		HideoutStationSpec spec = station.Spec;
		var button = new Button
		{
			Text = $"  {spec.DisplayName}  ",
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand,
			CustomMinimumSize = new Vector2(128.0f, 34.0f)
		};
		button.AddThemeFontSizeOverride("font_size", 15);
		button.AddThemeColorOverride("font_color", Color.FromHtml("#F8EDD4"));
		button.AddThemeColorOverride("font_hover_color", Colors.White);

		StyleBoxFlat normalStyle = BuildBadgeStyle(new Color(0.08f, 0.09f, 0.11f, 0.80f), new Color(spec.AccentColor.R, spec.AccentColor.G, spec.AccentColor.B, 0.72f), 2);
		StyleBoxFlat highlightStyle = BuildBadgeStyle(new Color(0.16f, 0.14f, 0.12f, 0.94f), spec.AccentColor, 3);

		var entry = new StationBadgeEntry(station, button, normalStyle, highlightStyle);
		entry.ApplyStyle(highlighted: false);

		button.MouseEntered += () => StationBadgeHovered?.Invoke(station);
		button.MouseExited += () => StationBadgeHovered?.Invoke(null);
		button.Pressed += () => StationBadgeClicked?.Invoke(station);
		return entry;
	}

	private void BuildTopControls()
	{
		var campfireButton = new Button
		{
			Text = "Campfire Menu",
			Position = new Vector2(18.0f, 18.0f),
			CustomMinimumSize = new Vector2(138.0f, 36.0f),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		campfireButton.AddThemeFontSizeOverride("font_size", 14);
		campfireButton.AddThemeColorOverride("font_color", Color.FromHtml("#EFE2C4"));
		campfireButton.AddThemeStyleboxOverride("normal", BuildBadgeStyle(new Color(0.08f, 0.09f, 0.11f, 0.76f), new Color(0.84f, 0.65f, 0.34f, 0.65f), 1));
		campfireButton.AddThemeStyleboxOverride("hover", BuildBadgeStyle(new Color(0.16f, 0.13f, 0.10f, 0.90f), Color.FromHtml("#F5C96B"), 2));
		campfireButton.Pressed += () => ReturnToCampfireRequested?.Invoke();
		_root.AddChild(campfireButton);

		var inventoryButton = new Button
		{
			Text = "Inventory (I)",
			Position = new Vector2(166.0f, 18.0f),
			CustomMinimumSize = new Vector2(126.0f, 36.0f),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		inventoryButton.AddThemeFontSizeOverride("font_size", 14);
		inventoryButton.AddThemeColorOverride("font_color", Color.FromHtml("#EFE2C4"));
		inventoryButton.AddThemeStyleboxOverride("normal", BuildBadgeStyle(new Color(0.08f, 0.09f, 0.11f, 0.76f), new Color(0.84f, 0.65f, 0.34f, 0.65f), 1));
		inventoryButton.AddThemeStyleboxOverride("hover", BuildBadgeStyle(new Color(0.16f, 0.13f, 0.10f, 0.90f), Color.FromHtml("#F5C96B"), 2));
		inventoryButton.Pressed += () => InventoryRequested?.Invoke();
		_root.AddChild(inventoryButton);

		var passiveButton = new Button
		{
			Text = "Passives (P)",
			Position = new Vector2(302.0f, 18.0f),
			CustomMinimumSize = new Vector2(126.0f, 36.0f),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		passiveButton.AddThemeFontSizeOverride("font_size", 14);
		passiveButton.AddThemeColorOverride("font_color", Color.FromHtml("#EFE2C4"));
		passiveButton.AddThemeStyleboxOverride("normal", BuildBadgeStyle(new Color(0.08f, 0.09f, 0.11f, 0.76f), new Color(0.78f, 0.49f, 1.00f, 0.70f), 1));
		passiveButton.AddThemeStyleboxOverride("hover", BuildBadgeStyle(new Color(0.16f, 0.12f, 0.20f, 0.90f), Color.FromHtml("#C77DFF"), 2));
		passiveButton.Pressed += () => PassiveTreeRequested?.Invoke();
		_root.AddChild(passiveButton);
	}

	private void BuildStationPopup()
	{
		_stationPopup = new PanelContainer
		{
			AnchorLeft = 0.5f,
			AnchorRight = 0.5f,
			AnchorTop = 1.0f,
			AnchorBottom = 1.0f,
			OffsetLeft = -195.0f,
			OffsetRight = 195.0f,
			OffsetTop = -192.0f,
			OffsetBottom = -24.0f,
			Visible = false
		};
		_stationPopup.AddThemeStyleboxOverride("panel", BuildBadgeStyle(new Color(0.08f, 0.09f, 0.12f, 0.90f), new Color(0.85f, 0.70f, 0.42f, 0.80f), 2, contentMargin: 16));

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 6);

		var header = new HBoxContainer();
		_popupTitle = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_popupTitle.AddThemeFontSizeOverride("font_size", 22);

		_popupCloseButton = new Button
		{
			Text = "X",
			CustomMinimumSize = new Vector2(30.0f, 28.0f),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		_popupCloseButton.Pressed += CloseStationPanel;

		header.AddChild(_popupTitle);
		header.AddChild(_popupCloseButton);

		_popupSubtitle = new Label { Modulate = new Color(0.80f, 0.78f, 0.72f) };
		_popupSubtitle.AddThemeFontSizeOverride("font_size", 13);

		_popupBody = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
		_popupBody.AddThemeFontSizeOverride("font_size", 14);

		_popupActionButton = new Button
		{
			Text = "Open",
			CustomMinimumSize = new Vector2(0.0f, 38.0f),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand,
			Visible = false
		};
		_popupActionButton.AddThemeFontSizeOverride("font_size", 16);
		_popupActionButton.AddThemeStyleboxOverride("normal", BuildBadgeStyle(new Color(0.11f, 0.34f, 0.42f, 0.92f), Color.FromHtml("#5CE2F8"), 2));
		_popupActionButton.AddThemeStyleboxOverride("hover", BuildBadgeStyle(new Color(0.15f, 0.45f, 0.55f, 0.96f), Colors.White, 2));

		vbox.AddChild(header);
		vbox.AddChild(_popupSubtitle);
		vbox.AddChild(new HSeparator());
		vbox.AddChild(_popupBody);
		vbox.AddChild(_popupActionButton);
		_stationPopup.AddChild(vbox);
		_root.AddChild(_stationPopup);
	}

	private static StyleBoxFlat BuildBadgeStyle(Color bg, Color border, int borderWidth, int contentMargin = 8)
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
			ContentMarginLeft = contentMargin,
			ContentMarginRight = contentMargin,
			ContentMarginTop = contentMargin * 0.5f,
			ContentMarginBottom = contentMargin * 0.5f
		};
	}

	private sealed class StationBadgeEntry
	{
		public HideoutStation Station { get; }
		public Button Button { get; }
		private readonly StyleBoxFlat _normal;
		private readonly StyleBoxFlat _highlight;

		public StationBadgeEntry(HideoutStation station, Button button, StyleBoxFlat normal, StyleBoxFlat highlight)
		{
			Station = station;
			Button = button;
			_normal = normal;
			_highlight = highlight;
		}

		public void ApplyStyle(bool highlighted)
		{
			StyleBoxFlat active = highlighted ? _highlight : _normal;
			Button.AddThemeStyleboxOverride("normal", active);
			Button.AddThemeStyleboxOverride("hover", _highlight);
			Button.AddThemeStyleboxOverride("pressed", _highlight);
		}
	}
}
