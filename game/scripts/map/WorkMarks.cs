using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Holes, trenches and sandbags on the map, as far as the player knows of them. They belong to
/// the land and stay as quiet as it: a small ring for a hole, a double line for a trench and a
/// row of beads for sandbags. What is still being built is pale.
/// </summary>
public sealed class WorkMarks
{
    private const float Unfinished = 0.4f;

    private WorkState[] _known = [];
    private List<(Vector2 From, Vector2 To, bool IsDone)> _trenches = [];

    public void Draw(CanvasItem canvas, Transform2D view, WorkState[] works)
    {
        if (!works.AsSpan().SequenceEqual(_known))
        {
            _known = works;
            _trenches = Join([.. works.Where(work => work.Kind == WorkKind.Trench)]);
        }
        var scale = view.Scale.X;

        // The dark edges of all stretches first, so that the light middle runs through where they meet.
        var width = Mathf.Max(3.4f, scale);
        foreach (var isEdge in (ReadOnlySpan<bool>)[true, false])
            foreach (var (from, to, isDone) in _trenches)
                Stretch(canvas, view * from, view * to, isEdge ? width : width - Mathf.Max(2, scale * 0.3f),
                    isEdge ? InkFor(isDone) : MenuStyle.Paper);

        foreach (var work in works)
        {
            var place = view * Middle(work);
            if (work.Kind == WorkKind.Foxhole)
                canvas.DrawArc(place, Mathf.Max(1.8f, scale * 0.4f), 0, Mathf.Tau, 16, InkFor(IsDone(work)), Mathf.Max(1.2f, scale * 0.12f), true);
            else if (work.Kind == WorkKind.Sandbags)
                canvas.DrawCircle(place, Mathf.Max(1.6f, scale * 0.42f), InkFor(IsDone(work)), true, -1, true);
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
