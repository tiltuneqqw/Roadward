using System;
using Godot;

namespace LetTheDeadManTalk.UI;

/// <summary>
/// Persistent root-level screen fader that survives ChangeSceneToFile transitions
/// so scene switches never flash between unloading the old scene and laying out the new one.
/// </summary>
public partial class SceneTransitionFader : CanvasLayer
{
    private enum FadeState
    {
        Idle,
        DelayBeforeFadeOut,
        FadingOut,
        HoldingBlack,
        FadingIn
    }

    public const int FullScreenLayer = 128;
    public const int AutoTransitionLayer = 10;

    private const float MaxStepDelta = 0.05f;
    private const int MinBlackHoldFrames = 2;

    private static SceneTransitionFader? _instance;

    private ColorRect _overlay = null!;
    private FadeState _state = FadeState.Idle;
    private string? _targetScenePath;
    private Action? _beforeSceneChange;
    private float _delayRemaining;
    private float _fadeOutDuration = 0.55f;
    private float _holdBlackDuration = 0.08f;
    private float _fadeInDuration = 0.80f;
    private float _elapsed;
    private int _holdFramesRemaining;

    public static bool IsActive =>
        _instance != null && GodotObject.IsInstanceValid(_instance) && _instance._state != FadeState.Idle;

    public static void TransitionToScene(
        SceneTree tree,
        string? scenePath,
        float delayBeforeFade = 0.0f,
        float fadeOutDuration = 0.55f,
        float holdBlackDuration = 0.08f,
        float fadeInDuration = 0.80f,
        Action? beforeSceneChange = null,
        int overlayLayer = FullScreenLayer)
    {
        SceneTransitionFader fader = EnsureInstance(tree);
        fader.Layer = overlayLayer;
        fader.StartTransition(scenePath, delayBeforeFade, fadeOutDuration, holdBlackDuration, fadeInDuration, beforeSceneChange);
    }

    public static void FadeInFromBlackIfIdle(
        SceneTree tree,
        float holdBlackDuration = 0.08f,
        float fadeInDuration = 0.80f,
        int overlayLayer = FullScreenLayer)
    {
        SceneTransitionFader fader = EnsureInstance(tree);
        if (fader._state != FadeState.Idle)
        {
            return;
        }

        fader.Layer = overlayLayer;
        fader.StartFadeInOnly(holdBlackDuration, fadeInDuration);
    }

    private static SceneTransitionFader EnsureInstance(SceneTree tree)
    {
        if (_instance != null && GodotObject.IsInstanceValid(_instance))
        {
            return _instance;
        }

        SceneTransitionFader? existing = tree.Root.GetNodeOrNull<SceneTransitionFader>("SceneTransitionFader");
        if (existing != null)
        {
            _instance = existing;
            return existing;
        }

        _instance = new SceneTransitionFader
        {
            Name = "SceneTransitionFader",
            Layer = 128,
            ProcessMode = ProcessModeEnum.Always
        };
        tree.Root.CallDeferred(Node.MethodName.AddChild, _instance);
        return _instance;
    }

    public override void _EnterTree()
    {
        _instance = this;
        Layer = 128;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Ready()
    {
        _instance = this;
        Layer = 128;
        ProcessMode = ProcessModeEnum.Always;
        EnsureOverlayReady();
        SyncOverlaySize();
    }

    public override void _ExitTree()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    private void StartTransition(
        string? scenePath,
        float delayBeforeFade,
        float fadeOutDuration,
        float holdBlackDuration,
        float fadeInDuration,
        Action? beforeSceneChange)
    {
        _targetScenePath = scenePath;
        _beforeSceneChange = beforeSceneChange;
        _delayRemaining = Mathf.Max(0.0f, delayBeforeFade);
        _fadeOutDuration = Mathf.Max(0.05f, fadeOutDuration);
        _holdBlackDuration = Mathf.Max(0.0f, holdBlackDuration);
        _fadeInDuration = Mathf.Max(0.05f, fadeInDuration);
        _elapsed = 0.0f;

        EnsureOverlayReady();
        _overlay.Visible = true;
        SetAlpha(0.0f);

        _state = _delayRemaining > 0.0f ? FadeState.DelayBeforeFadeOut : FadeState.FadingOut;
    }

    private void StartFadeInOnly(float holdBlackDuration, float fadeInDuration)
    {
        _targetScenePath = null;
        _beforeSceneChange = null;
        _holdBlackDuration = Mathf.Max(0.0f, holdBlackDuration);
        _fadeInDuration = Mathf.Max(0.05f, fadeInDuration);
        _elapsed = 0.0f;
        _holdFramesRemaining = MinBlackHoldFrames;

        EnsureOverlayReady();
        _overlay.Visible = true;
        SetAlpha(1.0f);
        _state = FadeState.HoldingBlack;
    }

    public override void _Process(double delta)
    {
        if (_state == FadeState.Idle)
        {
            return;
        }

        EnsureOverlayReady();
        SyncOverlaySize();

        float dt = Mathf.Min((float)delta, MaxStepDelta);

        switch (_state)
        {
            case FadeState.DelayBeforeFadeOut:
                _delayRemaining -= dt;
                if (_delayRemaining <= 0.0f)
                {
                    _elapsed = 0.0f;
                    _state = FadeState.FadingOut;
                }
                break;

            case FadeState.FadingOut:
                _elapsed += dt;
                float tOut = Mathf.Clamp(_elapsed / _fadeOutDuration, 0.0f, 1.0f);
                SetAlpha(SmoothStep(tOut));
                if (tOut >= 1.0f)
                {
                    SetAlpha(1.0f);
                    ExecuteSceneChange();
                    _elapsed = 0.0f;
                    _holdFramesRemaining = MinBlackHoldFrames;
                    _state = FadeState.HoldingBlack;
                }
                break;

            case FadeState.HoldingBlack:
                SetAlpha(1.0f);
                if (_holdFramesRemaining > 0)
                {
                    _holdFramesRemaining--;
                    return;
                }

                _elapsed += dt;
                if (_elapsed >= _holdBlackDuration)
                {
                    _elapsed = 0.0f;
                    _state = FadeState.FadingIn;
                }
                break;

            case FadeState.FadingIn:
                _elapsed += dt;
                float tIn = Mathf.Clamp(_elapsed / _fadeInDuration, 0.0f, 1.0f);
                SetAlpha(1.0f - SmoothStep(tIn));
                if (tIn >= 1.0f)
                {
                    SetAlpha(0.0f);
                    _overlay.Visible = false;
                    Layer = FullScreenLayer;
                    _state = FadeState.Idle;
                }
                break;
        }
    }

    private void ExecuteSceneChange()
    {
        Action? callback = _beforeSceneChange;
        _beforeSceneChange = null;
        callback?.Invoke();

        SceneTree? tree = GetTree();
        if (tree == null)
        {
            return;
        }

        if (string.IsNullOrEmpty(_targetScenePath))
        {
            tree.ReloadCurrentScene();
        }
        else
        {
            tree.ChangeSceneToFile(_targetScenePath);
        }
    }

    private void EnsureOverlayReady()
    {
        if (_overlay == null || !IsInstanceValid(_overlay))
        {
            _overlay = new ColorRect
            {
                Name = "FadeRect",
                Color = new Color(0.0f, 0.0f, 0.0f, 0.0f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false
            };
            AddChild(_overlay);
            _overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
    }

    private void SyncOverlaySize()
    {
        Viewport? vp = GetViewport();
        if (vp != null)
        {
            _overlay.Position = Vector2.Zero;
            _overlay.Size = vp.GetVisibleRect().Size;
        }
    }

    private void SetAlpha(float alpha)
    {
        _overlay.Color = new Color(0.0f, 0.0f, 0.0f, Mathf.Clamp(alpha, 0.0f, 1.0f));
    }

    private static float SmoothStep(float t)
    {
        return t * t * (3.0f - 2.0f * t);
    }
}
