using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Holes, trenches and sandbags on the map, as far as the player knows of them. They belong to
/// the land and stay as quiet as it: a small ring for a hole, a double line for a trench and a
/// row of beads for sandbags, crosses for wire, triangles for tank traps and dots for mines, those of the enemy in his colour. What is still being built is pale.
/// </summary>
public sealed class WorkMarks
{
    private const float Unfinished = 0.4f;

    /// <summary>Whose map it is.</summary>
    public int Player { get; init; }

    private WorkState[] _known = [];
    private List<(Vector2 From, Vector2 To, bool IsDone)> _trenches = [];

    private PlannedWork[] _planned = [];
    private WorkState[] _besidePlanned = [];
    private SiteCourse _course = SiteCourse.Empty;

    /// <summary>What is planned and not built yet: two thin broken lines beside its course, as wide as the thing itself.</summary>
    public void DrawPlanned(CanvasItem canvas, Transform2D view, PlannedWork[] planned, WorkState[] works)
    {
        if (!planned.AsSpan().SequenceEqual(_planned) || !works.AsSpan().SequenceEqual(_besidePlanned))
            (_planned, _besidePlanned, _course) = (planned, works, SiteCourse.Of(planned, works));
        var scale = view.Scale.X;
        var width = Mathf.Max(1.1f, scale * 0.1f);
        var half = Mathf.Max(1.9f / scale, 0.5f);
        foreach (var (row, kind) in _course.Rows)
        {
            var aside = (row.To - row.From).Normalized().Orthogonal() * half;
            if (kind == WorkKind.Dugout) canvas.DrawColoredPolygon([view * (row.From - aside), view * (row.To - aside), view * (row.To + aside), view * (row.From + aside)], new Color(MenuStyle.Ink, 0.22f));
            // A gap in every piece makes the line a broken one.
            foreach (var side in new[] { -aside, aside })
                canvas.DrawLine(view * (row.From.Lerp(row.To, 0.18f) + side), view * (row.From.Lerp(row.To, 0.82f) + side), MenuStyle.Ink, width, true);
            if (!row.GoesOnBefore) canvas.DrawLine(view * (row.From - aside), view * (row.From + aside), MenuStyle.Ink, width, true);
            if (!row.GoesOnAfter) canvas.DrawLine(view * (row.To - aside), view * (row.To + aside), MenuStyle.Ink, width, true);
        }
        foreach (var (middle, size, turn, _) in _course.Squares)
        {
            var corners = SiteCourse.Corners(middle, Mathf.Max(size, 1.9f / scale), turn);
            for (var i = 0; i < 4; i++)
                canvas.DrawDashedLine(view * corners[i], view * corners[(i + 1) % 4], MenuStyle.Ink, width, Mathf.Max(2, scale * 0.6f), antialiased: true);
        }
    }

    public void Draw(CanvasItem canvas, Transform2D view, WorkState[] works)
    {
        if (!works.AsSpan().SequenceEqual(_known))
        {
            _known = works;
            _trenches = Join([.. works.Where(work => work.Kind is WorkKind.Trench or WorkKind.Dugout)]);
        }
        var scale = view.Scale.X;

        // The dark edges of all stretches first, so that the light middle runs through where they meet.
        var width = Mathf.Max(3.4f, scale);
        foreach (var isEdge in (ReadOnlySpan<bool>)[true, false])
            foreach (var (from, to, isDone) in _trenches)
                Stretch(canvas, view * from, view * to, isEdge ? width : width - Mathf.Max(2, scale * 0.3f),
                    isEdge ? InkFor(isDone) : MenuStyle.Paper);

        var nets = works.Where(work => work.Kind == WorkKind.DroneNet).ToArray();
        foreach (var work in works)
        {
            var place = view * Middle(work);
            if (work.Kind == WorkKind.Foxhole)
                canvas.DrawArc(place, Mathf.Max(1.8f, scale * 0.4f), 0, Mathf.Tau, 16, InkFor(IsDone(work)), Mathf.Max(1.2f, scale * 0.12f), true);
            else if (work.Kind == WorkKind.Sandbags)
                canvas.DrawCircle(place, Mathf.Max(1.6f, scale * 0.42f), InkFor(IsDone(work)), true, -1, true);
            else if (work.Kind == WorkKind.GunNest)
                canvas.DrawRect(new Rect2(place - Vector2.One * Mathf.Max(1.6f, scale * 0.5f), Vector2.One * Mathf.Max(3.2f, scale)), InkFor(IsDone(work)));
            else if (work.Kind == WorkKind.Dugout)
            {
                // The roofed stretch of a trench is filled in.
                if (IsDone(work)) canvas.DrawRect(new Rect2(place - Vector2.One * Mathf.Max(1.6f, scale * 0.5f), Vector2.One * Mathf.Max(3.2f, scale)), InkFor(true));
            }
            else if (work.Kind == WorkKind.DroneNet)
                Net(canvas, place, WorkRow.TurnOfNet(work, nets), InkFor(IsDone(work)), scale);
            else if (work.Kind.IsObstacle())
                Obstacle(canvas, place, work, scale);
        }
    }

    /// <summary>The square that a net covers, with its meshes.</summary>
    private static void Net(CanvasItem canvas, Vector2 place, float turn, Color ink, float scale)
    {
        var half = Mathf.Max(4, scale * Balance.Default.Works.NetRadius * 0.85f);
        var fine = Mathf.Max(1, scale * 0.06f);
        for (var i = -2; i <= 2; i++)
        {
            var at = half * i / 2;
            canvas.DrawLine(place + new Vector2(at, -half).Rotated(turn), place + new Vector2(at, half).Rotated(turn), ink, fine, true);
            canvas.DrawLine(place + new Vector2(-half, at).Rotated(turn), place + new Vector2(half, at).Rotated(turn), ink, fine, true);
        }
    }

    private void Obstacle(CanvasItem canvas, Vector2 place, WorkState work, float scale)
    {
        var ink = IsDone(work) && work.Player != Player ? SideColors.EnemyInk : InkFor(IsDone(work));
        var size = Mathf.Max(2.2f, scale * (work.Kind == WorkKind.Wire ? 0.45f : 0.7f));
        var width = Mathf.Max(1.2f, scale * 0.12f);
        switch (work.Kind)
        {
            case WorkKind.Wire:
                canvas.DrawLine(place - new Vector2(size, size), place + new Vector2(size, size), ink, width, true);
                canvas.DrawLine(place - new Vector2(size, -size), place + new Vector2(size, -size), ink, width, true);
                break;
            case WorkKind.TankTrap:
                canvas.DrawColoredPolygon([place + new Vector2(0, -size), place + new Vector2(size, size * 0.8f), place + new Vector2(-size, size * 0.8f)], ink);
                break;
            case WorkKind.TankMine:
                canvas.DrawArc(place, size, 0, Mathf.Tau, 16, ink, width, true);
                canvas.DrawCircle(place, size * 0.45f, ink, true, -1, true);
                break;
            default:
                canvas.DrawCircle(place, size * 0.7f, ink, true, -1, true);
                break;
        }
    }

    /// <summary>The middle of the cell, in metres.</summary>
    private static Vector2 Middle(WorkState work) => new(work.X + 0.5f, work.Z + 0.5f);

    private static bool IsDone(WorkState work) => work.Progress >= 1;

    private static Color InkFor(bool isDone) => isDone ? MenuStyle.Ink : MenuStyle.Paper.Lerp(MenuStyle.Ink, Unfinished);

    /// <summary>A line with round ends, so that stretches grow together at any angle.</summary>
    private static void Stretch(CanvasItem canvas, Vector2 from, Vector2 to, float width, Color color)
    {
        if (from != to) canvas.DrawLine(from, to, color, width, true);
        canvas.DrawCircle(from, width / 2, color, true, -1, true);
        canvas.DrawCircle(to, width / 2, color, true, -1, true);
    }

    /// <summary>The stretches between neighbouring cells. A cell on its own is a stretch without length.</summary>
    private static List<(Vector2 From, Vector2 To, bool IsDone)> Join(WorkState[] trenches)
    {
        var cells = trenches.ToDictionary(work => (work.X, work.Z));
        var stretches = new List<(Vector2, Vector2, bool)>();
        foreach (var work in trenches)
        {
            stretches.Add((Middle(work), Middle(work), IsDone(work)));
            foreach (var (x, z) in (ReadOnlySpan<(int, int)>)[(1, 0), (0, 1), (1, 1), (-1, 1)])
            {
                if (!cells.TryGetValue((work.X + x, work.Z + z), out var next)) continue;
                // Around a corner the way leads over the cell between them.
                if (x != 0 && z != 0 && (cells.ContainsKey((work.X + x, work.Z)) || cells.ContainsKey((work.X, work.Z + z)))) continue;
                stretches.Add((Middle(work), Middle(next), IsDone(work) && IsDone(next)));
            }
        }
        // Pale ones lie below, so that they do not cover what is finished.
        return [.. stretches.OrderBy(stretch => stretch.Item3)];
    }
}
