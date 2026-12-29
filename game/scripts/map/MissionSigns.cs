using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Missions on the map, drawn like the control measures of the NATO standard APP-6: a front of
/// arcs that bulge towards the enemy, the ring with the letter S for "secure", and the objective
/// with the arrow of the attack. Everything here is in points of the screen.
/// </summary>
public static class MissionSigns
{
    private const float ArcPixels = 15;
    private const int ArcSteps = 8;
    private const int RingSteps = 72;
    private const float ArrowPixels = 11;
    private const int FontSize = 15;

    /// <summary>The gap between the arrow of the attack and the sign of the squad it starts from.</summary>
    private const float SquadRoom = 24;

    /// <summary>The same for an arrow to the right, where the name of the squad stands.</summary>
    private const float NameRoom = 68;
    private const float ShortestArrow = 24;

    /// <summary>A line to hold. Without a known front it stays a plain line.</summary>
    /// <param name="ahead">The way to the enemy, of any length.</param>
    public static void DrawFront(CanvasItem canvas, Vector2[] line, Vector2? ahead, Color color, Color edge, float width)
    {
        if (line.Length < 2) return;
        if (ahead is not { } front || front.IsZeroApprox())
        {
            Stroke(canvas, line, color, edge, width);
            return;
        }
        var feet = Spread(line);
        var arcs = new List<Vector2> { feet[0] };
        for (var i = 1; i < feet.Length; i++)
        {
            var half = (feet[i] - feet[i - 1]) / 2;
            var middle = feet[i - 1] + half;
            var bulge = half.Orthogonal();
            if (bulge.Dot(front) < 0) bulge = -bulge;
            for (var step = 1; step <= ArcSteps; step++)
            {
                var (sin, cos) = MathF.SinCos(MathF.PI * step / ArcSteps);
                arcs.Add(middle - half * cos + bulge * sin);
            }
        }
        Stroke(canvas, [.. arcs], color, edge, width);
    }

    /// <summary>An area to secure: a ring that ends in an arrow, with an S in its line.</summary>
    public static void DrawSecure(CanvasItem canvas, Vector2 centre, float radius, Color color, Color edge, float width)
    {
        const float Start = -Mathf.Pi / 2;
        var letterRoom = MathF.Min(FontSize * 0.75f / radius, 0.8f);
        var arrowRoom = MathF.Min(ArrowPixels * 1.4f / radius, 0.8f);
        // Clockwise from the letter at the top almost to it again, where the arrow points at the gap.
        var ring = Arc(centre, radius, Start + letterRoom, Start + Mathf.Tau - letterRoom - arrowRoom);
        Stroke(canvas, ring, color, edge, width);
        DrawHead(canvas, ring[^1], ring[^1] - ring[^2], color, edge, width);
        Write(canvas, "S", centre + Vector2.Up * radius, color, edge);
    }

    /// <summary>An objective: a closed ring with OBJ in its line.</summary>
    public static void DrawObjective(CanvasItem canvas, Vector2 centre, float radius, Color color, Color edge, float width)
    {
        const float Start = -Mathf.Pi / 2;
        var letterRoom = MathF.Min(FontSize * 1.25f / radius, 1.2f);
        Stroke(canvas, Arc(centre, radius, Start + letterRoom, Start + Mathf.Tau - letterRoom), color, edge, width);
        Write(canvas, "OBJ", centre + Vector2.Up * radius, color, edge);
    }

    /// <summary>The direction of the attack, from a squad to the edge of its objective. Nothing when the squad is close.</summary>
    public static void DrawAttack(CanvasItem canvas, Vector2 squad, Vector2 centre, float radius, Color color, Color edge, float width)
    {
        var way = squad.DirectionTo(centre);
        var crossesName = way.X > 0 && MathF.Abs(way.Y) < 0.35f;
        var (from, to) = (squad + way * (crossesName ? NameRoom : SquadRoom), centre - way * (radius + 4));
        if ((to - from).Dot(way) < ShortestArrow) return;
        Stroke(canvas, [from, to], color, edge, width);
        DrawHead(canvas, to, way, color, edge, width);
    }

    private static void DrawHead(CanvasItem canvas, Vector2 tip, Vector2 way, Color color, Color edge, float width)
    {
        var back = -way.Normalized() * ArrowPixels;
        Stroke(canvas, [tip + back.Rotated(0.6f), tip, tip + back.Rotated(-0.6f)], color, edge, width);
    }

    private static void Stroke(CanvasItem canvas, Vector2[] points, Color color, Color edge, float width)
    {
        canvas.DrawPolyline(points, new Color(edge, edge.A * color.A), width + 2.5f, true);
        canvas.DrawPolyline(points, color, width, true);
    }

    private static Vector2[] Arc(Vector2 centre, float radius, float from, float to) =>
        [.. Enumerable.Range(0, RingSteps + 1).Select(i => centre + Vector2.FromAngle(Mathf.Lerp(from, to, i / (float)RingSteps)) * radius)];

    /// <summary>Text with its middle at that point.</summary>
    private static void Write(CanvasItem canvas, string text, Vector2 middle, Color color, Color edge)
    {
        text = Words.Of(text);
        var font = MenuStyle.Bold;
        var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize);
        var baseline = middle + new Vector2(-size.X / 2, (font.GetAscent(FontSize) - font.GetDescent(FontSize)) / 2);
        canvas.DrawStringOutline(font, baseline, text, HorizontalAlignment.Left, -1, FontSize, 5, new Color(edge, edge.A * color.A));
        canvas.DrawString(font, baseline, text, HorizontalAlignment.Left, -1, FontSize, color);
    }

    /// <summary>Points in even steps along the line, both ends among them, so that the arcs are all alike.</summary>
    private static Vector2[] Spread(Vector2[] line)
    {
        var length = 0f;
        for (var i = 1; i < line.Length; i++) length += line[i - 1].DistanceTo(line[i]);
        var parts = Math.Max(1, Mathf.RoundToInt(length / ArcPixels));
        var feet = new Vector2[parts + 1];
        (feet[0], feet[^1]) = (line[0], line[^1]);
        var (stretch, passed) = (1, 0f);
        for (var part = 1; part < parts; part++)
        {
            var wanted = length * part / parts;
            while (stretch < line.Length - 1 && passed + line[stretch - 1].DistanceTo(line[stretch]) < wanted)
                passed += line[stretch - 1].DistanceTo(line[stretch++]);
            feet[part] = line[stretch - 1].MoveToward(line[stretch], wanted - passed);
        }
        return feet;
    }
}
