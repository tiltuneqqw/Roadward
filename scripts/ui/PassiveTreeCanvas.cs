using System;
using Godot;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.UI;

// Interactive pan/zoom canvas for the radial passive tree.
public partial class PassiveTreeCanvas : Control
{
    public event Action<PassiveNodeDefinition?>? NodeHovered;
    public event Action<PassiveNodeDefinition>? NodeAllocateRequested;
    public event Action<PassiveNodeDefinition>? NodeRespecRequested;

    private const float MinZoom = 0.20f;
    private const float MaxZoom = 2.20f;
    private const float ZoomStep = 1.12f;
    private const float DragThresholdPx = 6.0f;

    private Vector2 _panOffset = Vector2.Zero;
    private float _zoom = 0.72f;
    private bool _pointerDown;
    private bool _isDragging;
    private MouseButton _dragButton;
    private Vector2 _pressPos;
    private Vector2 _lastMousePos;
    private string? _hoveredNodeId;

    public override void _Ready()
    {
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
    }

    public void ResetView()
    {
        _panOffset = Vector2.Zero;
        Vector2 size = Size;
        if (size.X > 100.0f && size.Y > 100.0f)
        {
            float maxR = PassiveTreeRenderer.GetMaxTreeRadius(PassiveTreeDataLoader.Get());
            float diameter = (maxR + 135.0f) * 2.0f;
            float fit = MathF.Min(size.X, size.Y) / diameter;
            _zoom = Mathf.Clamp(fit, MinZoom, 1.15f);
        }
        else
        {
            _zoom = 0.62f;
        }
        QueueRedraw();
    }

    public void AdjustZoom(float factor)
    {
        ApplyZoomAround(Size * 0.5f, factor);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            HandleMouseButton(mb);
        }
        else if (@event is InputEventMouseMotion mm)
        {
            HandleMouseMotion(mm);
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.05f, 0.06f, 0.09f, 0.98f), filled: true);
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        PlayerProfile profile = PlayerProfileService.Profile;
        profile.EnsureInitialized();
        PassiveTreeRenderer.DrawTree(this, db, profile, TreeToScreen, _zoom, _hoveredNodeId);
    }

    private void HandleMouseButton(InputEventMouseButton mb)
    {
        if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
        {
            ApplyZoomAround(mb.Position, ZoomStep);
            AcceptEvent();
            return;
        }

        if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
        {
            ApplyZoomAround(mb.Position, 1.0f / ZoomStep);
            AcceptEvent();
            return;
        }

        if (mb.ButtonIndex is MouseButton.Left or MouseButton.Middle)
        {
            if (mb.Pressed)
            {
                _pointerDown = true;
                _isDragging = false;
                _dragButton = mb.ButtonIndex;
                _pressPos = mb.Position;
                _lastMousePos = mb.Position;
                AcceptEvent();
                return;
            }

            if (_pointerDown && mb.ButtonIndex == _dragButton)
            {
                bool wasDragging = _isDragging;
                _pointerDown = false;
                _isDragging = false;
                MouseDefaultCursorShape = _hoveredNodeId != null ? CursorShape.PointingHand : CursorShape.Arrow;

                if (!wasDragging && mb.ButtonIndex == MouseButton.Left)
                {
                    PassiveNodeDefinition? hit = HitTestNode(mb.Position);
                    if (hit != null)
                    {
                        NodeAllocateRequested?.Invoke(hit);
                    }
                }
                AcceptEvent();
                return;
            }
        }

        if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
        {
            PassiveNodeDefinition? hit = HitTestNode(mb.Position);
            if (hit != null)
            {
                NodeRespecRequested?.Invoke(hit);
            }
            AcceptEvent();
        }
    }

    private void HandleMouseMotion(InputEventMouseMotion mm)
    {
        if (_pointerDown)
        {
            if (!_isDragging && mm.Position.DistanceTo(_pressPos) >= DragThresholdPx)
            {
                _isDragging = true;
                MouseDefaultCursorShape = CursorShape.Move;
            }

            if (_isDragging)
            {
                _panOffset += mm.Position - _lastMousePos;
                _lastMousePos = mm.Position;
                QueueRedraw();
                return;
            }
        }

        _lastMousePos = mm.Position;
        PassiveNodeDefinition? hit = HitTestNode(mm.Position);
        string? nextId = hit?.Id;
        if (!string.Equals(nextId, _hoveredNodeId, StringComparison.Ordinal))
        {
            _hoveredNodeId = nextId;
            MouseDefaultCursorShape = hit != null ? CursorShape.PointingHand : CursorShape.Arrow;
            NodeHovered?.Invoke(hit);
            QueueRedraw();
        }
    }

    private void ApplyZoomAround(Vector2 screenPoint, float factor)
    {
        float nextZoom = Mathf.Clamp(_zoom * factor, MinZoom, MaxZoom);
        if (MathF.Abs(nextZoom - _zoom) < 0.0001f) return;

        Vector2 treeBefore = ScreenToTree(screenPoint);
        _zoom = nextZoom;
        Vector2 screenAfter = TreeToScreen(treeBefore);
        _panOffset += screenPoint - screenAfter;
        QueueRedraw();
    }

    private Vector2 TreeToScreen(Vector2 treePos)
    {
        return Size * 0.5f + _panOffset + treePos * _zoom;
    }

    private Vector2 ScreenToTree(Vector2 screenPos)
    {
        return (screenPos - Size * 0.5f - _panOffset) / MathF.Max(0.01f, _zoom);
    }

    private PassiveNodeDefinition? HitTestNode(Vector2 screenPos)
    {
        Vector2 treePos = ScreenToTree(screenPos);
        PassiveTreeDatabase db = PassiveTreeDataLoader.Get();
        PassiveNodeDefinition? best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < db.Nodes.Count; i++)
        {
            PassiveNodeDefinition node = db.Nodes[i];
            float r = PassiveTreeRenderer.GetNodeHitRadius(node.Tier) + 5.0f;
            float distSq = treePos.DistanceSquaredTo(node.GetPosition());
            if (distSq <= r * r && distSq < bestDistSq)
            {
                best = node;
                bestDistSq = distSq;
            }
        }

        return best;
    }
}
