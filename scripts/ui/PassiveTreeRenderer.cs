using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.UI;

// Pure 2D drawing routines for the radial PoE-style passive tree canvas.
public static class PassiveTreeRenderer
{
    private static readonly Color AllocatedGold = Color.FromHtml("#FFD166");
    private static readonly Color LockedFill = new(0.09f, 0.10f, 0.14f, 0.96f);
    private static readonly Color LockedEdge = new(0.24f, 0.27f, 0.34f, 0.65f);

    public static float GetMaxTreeRadius(PassiveTreeDatabase db)
    {
        float maxR = 200.0f;
        for (int i = 0; i < db.Nodes.Count; i++)
        {
            float d = db.Nodes[i].GetPosition().Length();
            if (d > maxR) maxR = d;
        }
        return maxR;
    }

    public static float GetNodeHitRadius(PassiveNodeTier tier) => tier switch
    {
        PassiveNodeTier.Origin => 32.0f,
        PassiveNodeTier.Core => 26.0f,
        PassiveNodeTier.Crucial => 22.0f,
        PassiveNodeTier.Major => 18.0f,
        _ => 14.0f
    };

    public static void DrawTree(
        Control canvas,
        PassiveTreeDatabase db,
        PlayerProfile profile,
        Func<Vector2, Vector2> toScreen,
        float zoom,
        string? hoveredNodeId)
    {
        DrawBackdropGuides(canvas, db, toScreen, zoom);
        DrawEdges(canvas, db, profile, toScreen, zoom, hoveredNodeId);
        DrawNodes(canvas, db, profile, toScreen, zoom, hoveredNodeId);
        DrawBranchLabels(canvas, db, toScreen, zoom);
    }

    private static void DrawBackdropGuides(Control canvas, PassiveTreeDatabase db, Func<Vector2, Vector2> toScreen, float zoom)
    {
        Vector2 origin = toScreen(Vector2.Zero);
        Color ringCol = new(0.28f, 0.31f, 0.40f, 0.18f);
        float maxR = GetMaxTreeRadius(db);

        var distinctRadii = new HashSet<int>();
        for (int i = 0; i < db.Nodes.Count; i++)
        {
            int r = Mathf.RoundToInt(db.Nodes[i].Radius);
            if (r > 10 && distinctRadii.Add(r))
            {
                canvas.DrawArc(origin, r * zoom, 0.0f, Mathf.Tau, 72, ringCol, 1.0f, antialiased: true);
            }
        }

        float spokeLen = maxR + 48.0f;
        for (int i = 0; i < db.Branches.Count; i++)
        {
            PassiveBranchDefinition branch = db.Branches[i];
            float rad = Mathf.DegToRad(branch.AngleDeg - 90.0f);
            Vector2 dir = new(MathF.Cos(rad), MathF.Sin(rad));
            Color spokeCol = branch.GetColor();
            spokeCol.A = branch.IsPlaceholder ? 0.10f : 0.16f;
            canvas.DrawLine(origin, toScreen(dir * spokeLen), spokeCol, 1.0f, antialiased: true);
        }
    }

    private static void DrawEdges(
        Control canvas,
        PassiveTreeDatabase db,
        PlayerProfile profile,
        Func<Vector2, Vector2> toScreen,
        float zoom,
        string? hoveredNodeId)
    {
        var drawn = new HashSet<string>(StringComparer.Ordinal);
        PassiveTreeState state = profile.PassiveTree;

        for (int i = 0; i < db.Nodes.Count; i++)
        {
            PassiveNodeDefinition a = db.Nodes[i];
            Vector2 posA = toScreen(a.GetPosition());
            bool allocA = state.IsAllocated(a.Id);

            foreach (string neighborId in db.GetNeighbors(a.Id))
            {
                string edgeKey = string.CompareOrdinal(a.Id, neighborId) < 0
                    ? $"{a.Id}|{neighborId}"
                    : $"{neighborId}|{a.Id}";
                if (!drawn.Add(edgeKey)) continue;

                PassiveNodeDefinition? b = db.FindNode(neighborId);
                if (b == null) continue;

                Vector2 posB = toScreen(b.GetPosition());
                bool allocB = state.IsAllocated(b.Id);
                bool hovered = string.Equals(a.Id, hoveredNodeId, StringComparison.Ordinal)
                    || string.Equals(b.Id, hoveredNodeId, StringComparison.Ordinal);

                Color edgeColor;
                float width;
                if (allocA && allocB)
                {
                    edgeColor = AllocatedGold;
                    width = MathF.Max(2.2f, 3.6f * zoom);
                }
                else if (allocA || allocB)
                {
                    edgeColor = hovered
                        ? new Color(1.0f, 0.90f, 0.55f, 0.95f)
                        : new Color(0.62f, 0.58f, 0.44f, 0.78f);
                    width = MathF.Max(1.6f, 2.4f * zoom);
                }
                else
                {
                    edgeColor = hovered ? new Color(0.45f, 0.50f, 0.62f, 0.85f) : LockedEdge;
                    width = MathF.Max(1.0f, 1.5f * zoom);
                }

                canvas.DrawLine(posA, posB, edgeColor, width, antialiased: true);
            }
        }
    }

    private static void DrawNodes(
        Control canvas,
        PassiveTreeDatabase db,
        PlayerProfile profile,
        Func<Vector2, Vector2> toScreen,
        float zoom,
        string? hoveredNodeId)
    {
        PassiveTreeState state = profile.PassiveTree;
        int orbs = PassiveTreeService.GetAvailableOrbs(profile);

        for (int i = 0; i < db.Nodes.Count; i++)
        {
            PassiveNodeDefinition node = db.Nodes[i];
            Vector2 center = toScreen(node.GetPosition());
            float r = GetNodeHitRadius(node.Tier) * zoom;
            bool allocated = state.IsAllocated(node.Id);
            bool reachable = !allocated && PassiveTreeService.IsReachableToAllocate(profile, node.Id);
            bool hovered = string.Equals(node.Id, hoveredNodeId, StringComparison.Ordinal);

            Color primary = db.FindBranch(node.BranchId)?.GetColor() ?? AllocatedGold;
            Color secondary = node.IsBridge
                ? (db.FindBranch(node.SecondaryBranchId)?.GetColor() ?? primary)
                : primary;

            if (node.IsPlaceholder && !allocated)
            {
                primary = primary.Lerp(new Color(0.45f, 0.48f, 0.52f), 0.55f);
                secondary = secondary.Lerp(new Color(0.45f, 0.48f, 0.52f), 0.55f);
            }

            if (hovered)
            {
                canvas.DrawCircle(center, r + 5.5f * zoom, new Color(1.0f, 0.92f, 0.65f, 0.28f));
            }
            else if (reachable && orbs > 0)
            {
                canvas.DrawCircle(center, r + 4.0f * zoom, new Color(primary.R, primary.G, primary.B, 0.22f));
            }

            Color fill = allocated
                ? primary.Darkened(0.32f)
                : (reachable ? primary.Darkened(0.72f) : LockedFill);
            Color border = allocated
                ? AllocatedGold
                : (reachable ? primary : primary.Darkened(0.55f));
            float borderWidth = MathF.Max(1.4f, (allocated ? 2.8f : 1.9f) * zoom);

            DrawNodeShape(canvas, node, center, r, fill, border, primary, secondary, borderWidth, allocated, zoom);
        }
    }

    private static void DrawNodeShape(
        Control canvas,
        PassiveNodeDefinition node,
        Vector2 center,
        float r,
        Color fill,
        Color border,
        Color primary,
        Color secondary,
        float borderWidth,
        bool allocated,
        float zoom)
    {
        if (node.Tier == PassiveNodeTier.Origin)
        {
            canvas.DrawCircle(center, r, new Color(0.14f, 0.12f, 0.09f, 0.98f));
            canvas.DrawArc(center, r, 0.0f, Mathf.Tau, 40, AllocatedGold, MathF.Max(2.5f, 3.4f * zoom), antialiased: true);
            canvas.DrawArc(center, r * 0.72f, 0.0f, Mathf.Tau, 32, new Color(0.95f, 0.78f, 0.36f, 0.75f), MathF.Max(1.4f, 1.8f * zoom), antialiased: true);
            canvas.DrawCircle(center, r * 0.34f, AllocatedGold);
            return;
        }

        if (node.Tier == PassiveNodeTier.Crucial)
        {
            Vector2[] hex = BuildRegularPolygon(center, r, 6, -Mathf.Pi * 0.5f);
            canvas.DrawColoredPolygon(hex, fill);
            DrawClosedLoop(canvas, hex, border, borderWidth);
            if (allocated)
            {
                Vector2[] inner = BuildRegularPolygon(center, r * 0.55f, 6, -Mathf.Pi * 0.5f);
                canvas.DrawColoredPolygon(inner, primary.Lightened(0.20f));
            }
            return;
        }

        if (node.Tier == PassiveNodeTier.Core)
        {
            Vector2[] oct = BuildRegularPolygon(center, r, 8, Mathf.Pi / 8.0f);
            canvas.DrawColoredPolygon(oct, fill);
            if (node.IsBridge)
            {
                float haloR = r + 2.8f * zoom;
                canvas.DrawArc(center, haloR, -Mathf.Pi * 0.5f, Mathf.Pi * 0.5f, 20, primary, borderWidth, antialiased: true);
                canvas.DrawArc(center, haloR, Mathf.Pi * 0.5f, Mathf.Pi * 1.5f, 20, secondary, borderWidth, antialiased: true);
            }
            else
            {
                canvas.DrawArc(center, r + 2.8f * zoom, 0.0f, Mathf.Tau, 32, allocated ? AllocatedGold : primary.Darkened(0.25f), MathF.Max(1.2f, 1.8f * zoom), antialiased: true);
            }
            DrawClosedLoop(canvas, oct, border, borderWidth);
            canvas.DrawCircle(center, r * 0.38f, allocated ? AllocatedGold : primary.Darkened(0.30f));
            return;
        }

        // Minor & Major: circular sockets (Major adds an inner diamond crest).
        canvas.DrawCircle(center, r, fill);
        canvas.DrawArc(center, r, 0.0f, Mathf.Tau, 28, border, borderWidth, antialiased: true);
        if (node.Tier == PassiveNodeTier.Major)
        {
            Vector2[] diamond = BuildRegularPolygon(center, r * 0.52f, 4, 0.0f);
            canvas.DrawColoredPolygon(diamond, allocated ? primary.Lightened(0.25f) : primary.Darkened(0.35f));
        }
        else if (allocated)
        {
            canvas.DrawCircle(center, r * 0.42f, primary.Lightened(0.20f));
        }
    }

    private static void DrawBranchLabels(Control canvas, PassiveTreeDatabase db, Func<Vector2, Vector2> toScreen, float zoom)
    {
        Font? font = ThemeDB.FallbackFont;
        if (font == null) return;

        float labelRadius = GetMaxTreeRadius(db) + 68.0f;
        int fontSize = Mathf.Clamp(Mathf.RoundToInt(14.0f * zoom), 9, 18);
        for (int i = 0; i < db.Branches.Count; i++)
        {
            PassiveBranchDefinition branch = db.Branches[i];
            float rad = Mathf.DegToRad(branch.AngleDeg - 90.0f);
            Vector2 labelCenter = toScreen(new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * labelRadius);
            string text = branch.IsPlaceholder ? $"{branch.ShortName}*" : branch.ShortName;
            Vector2 size = font.GetStringSize(text, HorizontalAlignment.Center, -1, fontSize);
            Color col = branch.GetColor();
            if (branch.IsPlaceholder) col.A = 0.72f;
            canvas.DrawString(font, labelCenter + new Vector2(-size.X * 0.5f, size.Y * 0.35f), text, HorizontalAlignment.Left, -1, fontSize, col);
        }
    }

    private static Vector2[] BuildRegularPolygon(Vector2 center, float radius, int sides, float startAngle)
    {
        var pts = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = startAngle + i * (Mathf.Tau / sides);
            pts[i] = center + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
        }
        return pts;
    }

    private static void DrawClosedLoop(Control canvas, Vector2[] pts, Color color, float width)
    {
        for (int i = 0; i < pts.Length; i++)
        {
            canvas.DrawLine(pts[i], pts[(i + 1) % pts.Length], color, width, antialiased: true);
        }
    }
}
