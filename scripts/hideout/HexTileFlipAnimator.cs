using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public partial class HexTileFlipAnimator : Node
{
    private const float ColumnDelay = 0.042f;
    private const float TileDuration = 0.34f;
    private const float LiftHeight = 0.11f;
    private const float MaxTiltRad = 1.52f; // ~87 deg (edge-on to overhead camera).

    private sealed class TileAnimState
    {
        public ExpeditionHexTile Tile = null!;
        public HexTileContent NextContent;
        public float Delay;
        public bool Swapped;
        public bool Finished;
    }

    private readonly List<TileAnimState> _states = new(19);
    private float _elapsed;
    private float _totalDuration;
    private int _direction = 1;
    private bool _midpointFired;

    public bool IsAnimating { get; private set; }
    public float WaveProgress => _totalDuration > 0.0f ? Mathf.Clamp(_elapsed / _totalDuration, 0.0f, 1.0f) : 1.0f;

    public event Action? MidpointReached;
    public event Action? WaveCompleted;

    public void StartWave(IReadOnlyList<(ExpeditionHexTile Tile, HexTileContent NextContent)> transitions, int direction)
    {
        if (transitions.Count == 0)
        {
            return;
        }

        _states.Clear();
        _direction = direction < 0 ? -1 : 1;
        _elapsed = 0.0f;
        _midpointFired = false;

        float minX = float.MaxValue;
        float maxX = float.MinValue;
        for (int i = 0; i < transitions.Count; i++)
        {
            float x = transitions[i].Tile.BasePosition.X;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
        }

        float spanX = MathF.Max(0.001f, maxX - minX);
        const float columnCount = 8.0f; // 9 columns (0..8) for HiveRadius = 2.
        float maxDelay = 0.0f;

        for (int i = 0; i < transitions.Count; i++)
        {
            (ExpeditionHexTile tile, HexTileContent next) = transitions[i];
            float normX = (tile.BasePosition.X - minX) / spanX;
            float order = _direction > 0 ? normX : (1.0f - normX);
            float colIndex = MathF.Round(order * columnCount);
            float delay = colIndex * ColumnDelay;
            if (delay > maxDelay) maxDelay = delay;

            _states.Add(new TileAnimState
            {
                Tile = tile,
                NextContent = next,
                Delay = delay
            });
        }

        _totalDuration = maxDelay + TileDuration;
        IsAnimating = true;
    }

    public override void _Process(double delta)
    {
        if (!IsAnimating)
        {
            return;
        }

        _elapsed += (float)delta;

        if (!_midpointFired && _elapsed >= _totalDuration * 0.5f)
        {
            _midpointFired = true;
            MidpointReached?.Invoke();
        }

        bool allFinished = true;
        for (int i = 0; i < _states.Count; i++)
        {
            TileAnimState state = _states[i];
            if (state.Finished)
            {
                continue;
            }

            float localTime = _elapsed - state.Delay;
            if (localTime < 0.0f)
            {
                allFinished = false;
                continue;
            }

            float t = localTime / TileDuration;
            if (t >= 1.0f)
            {
                if (!state.Swapped)
                {
                    state.Tile.ApplyContent(state.NextContent);
                    state.Swapped = true;
                }

                state.Tile.Position = state.Tile.BasePosition;
                state.Tile.Rotation = Vector3.Zero;
                state.Tile.SetPropVisualScaleMultiplier(1.0f);
                state.Finished = true;
                continue;
            }

            allFinished = false;
            float lift = MathF.Sin(t * MathF.PI) * LiftHeight;
            Vector3 basePos = state.Tile.BasePosition;
            state.Tile.Position = new Vector3(basePos.X, basePos.Y + lift, basePos.Z);

            if (t < 0.5f)
            {
                float u = t * 2.0f;
                float easeIn = u * u;
                float angleZ = -_direction * MaxTiltRad * easeIn;
                state.Tile.Rotation = new Vector3(0.0f, 0.0f, angleZ);

                float propMult = 1.0f - Mathf.Clamp((u - 0.20f) / 0.80f, 0.0f, 1.0f);
                state.Tile.SetPropVisualScaleMultiplier(propMult);
            }
            else
            {
                if (!state.Swapped)
                {
                    state.Tile.ApplyContent(state.NextContent);
                    state.Swapped = true;
                }

                float v = (t - 0.5f) * 2.0f;
                float inv = 1.0f - v;
                float easeOut = 1.0f - inv * inv;
                float angleZ = _direction * MaxTiltRad * (1.0f - easeOut);
                state.Tile.Rotation = new Vector3(0.0f, 0.0f, angleZ);

                float popT = Mathf.Clamp(v / 0.85f, 0.0f, 1.0f);
                state.Tile.SetPropVisualScaleMultiplier(EaseOutBack(popT));
            }
        }

        if (allFinished)
        {
            IsAnimating = false;
            WaveCompleted?.Invoke();
        }
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.35f;
        const float c3 = c1 + 1.0f;
        float x = t - 1.0f;
        return MathF.Max(0.0f, 1.0f + c3 * x * x * x + c1 * x * x);
    }
}
