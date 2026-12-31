using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>How plans look: light over the battlefield, in the dark colour of the own side on the paper of the map.</summary>
public sealed record PlanLook(Color Line, Color FaintText, Color Attack, Color Edge, float EdgeStrength, int FontSize, float SmallestRing, bool IsMap)
{
    public static readonly PlanLook Battlefield = new(MenuStyle.Light, MenuStyle.FaintLight, new("ffcf70"), MenuStyle.Night, 0.75f, 16, 0, IsMap: false);
    public static PlanLook Map => new(SideColors.OwnInk, SideColors.OwnInk, SideColors.OwnInk, MenuStyle.Paper, 0.85f, 14, 6, IsMap: true);
}

/// <summary>
/// Draws plans, over the battlefield and on the map alike. Everything lies on the ground, but
/// lines and words keep their size on the screen. On the map there are no places of single men,
/// and what a squad does where it stands is left to its sign. Project takes a point to the screen
/// or gives null when it is out of view.
/// </summary>
public sealed class PlanPen(CanvasItem canvas, GameMap map, Func<Vector3, Vector2?> project, PlanLook look)
{
    private const float DashPixels = 13;
    private const int MostDashes = 160;
    private const int MostLinesAway = 16;
    private const float GoalRadius = 2.2f;
    private const float SmokeRadius = 5;

    /// <summary>How far the nose on a ring reaches out, in radii.</summary>
    private const float NoseReach = 1.8f;

    private const float Edge = 2.5f;

    private readonly List<Rect2> _taken = [];

    /// <summary>Notes keep clear of the places that are taken already, such as those of the signs.</summary>
    public void Draw(IReadOnlyCollection<PlanSketch> plans, IEnumerable<Rect2> taken, IReadOnlyCollection<ReachSketch> reaches)
    {
        // The selection comes last and so lies on top, but its notes get the best places.
        foreach (var reach in reaches) DrawReach(reach);
        foreach (var plan in plans.OrderBy(plan => plan.IsSelected)) DrawPlan(plan);
        _taken.Clear();
        _taken.AddRange(taken);
        foreach (var note in reaches.SelectMany(reach => reach.Notes)) DrawNote(note, true);
        foreach (var plan in plans.OrderByDescending(plan => plan.IsSelected))
            foreach (var note in plan.Notes.Where(note => !look.IsMap || !note.IsBesideSquad)) DrawNote(note, plan.IsSelected);
    }

    private void DrawPlan(PlanSketch plan)
    {
        var strength = plan.IsSelected ? 1 : 0.8f;
        var width = plan.IsSelected ? 3 : 2.2f;
        foreach (var line in plan.Lines)
        {
            var color = new Color(line.Stroke is PlanStroke.Storm or PlanStroke.Fire ? look.Attack : look.Line, strength);
            var (dash, gap) = line.Stroke switch
            {
                PlanStroke.Way => (1f, 0.7f),
                PlanStroke.Storm => (1f, 0f),
                _ => (0.3f, 0.7f),
            };
            // A line stops at the ring around its end.
            var isStop = plan.Stops.Contains(line.Points[^1]);
            var isRinged = line.Stroke == PlanStroke.Fire || isStop || plan.Goal is { } end && SimVector.Distance(end, line.Points[^1]) < 0.5f;
            DrawDashes(line.Points, isRinged ? RingRadius(line.Points[^1]) * (isStop ? 0.6f : 1) : 0, dash, gap, line.Stroke == PlanStroke.Later ? width * 0.8f : width, color);
            if (line.Stroke is PlanStroke.Storm) DrawHead(line.Points[^2], line.Points[^1], width, color);
            if (line.Stroke is PlanStroke.Fire) DrawRing(line.Points[^1], RingRadius(line.Points[^1]), width, color);
        }
        var white = new Color(look.Line, strength);
        if (plan.Smoke is { } smoke) DrawRing(smoke, SmokeRadius, width, white);
        if (plan.Goal is { } goal)
        {
            var radius = RingRadius(goal);
            DrawRing(goal, radius, width, white);
            // A nose on the ring points where the squad will look.
            var ahead = Formations.Direction(plan.Facing);
            DrawChain([goal + ahead * radius, goal + ahead * radius * NoseReach], width, white);
        }
        foreach (var stop in plan.Stops) DrawRing(stop, RingRadius(stop) * 0.6f, width * 0.8f, white);
        foreach (var man in look.IsMap ? [] : plan.Men)
        {
            if (Project(man) is not { } place) continue;
            canvas.DrawCircle(place, 3.6f, new Color(look.Edge, look.EdgeStrength), true, -1, true);
            canvas.DrawCircle(place, 2.4f, white, true, -1, true);
        }
    }

    /// <summary>
    /// Thin lines only, so that the land stays in view: dashed where the range of a weapon ends,
    /// solid around what lies open to the squad, and the line from it to the mouse.
    /// </summary>
    private void DrawReach(ReachSketch reach)
    {
        const int pieces = 144;
        foreach (var range in reach.Ranges)
        {
            var strokes = new List<Vector2>();
            for (var i = 0; i < pieces; i += 2)
            {
                var (from, to) = (OnRing(i), OnRing(i + 1));
                if (map.Contains((int)from.X, (int)from.Y) && Project(from) is { } a && Project(to) is { } b) strokes.AddRange([a, b]);

                SimVector OnRing(int piece) => reach.Eye + Formations.Direction(piece * Mathf.Tau / pieces) * range;
            }
            Stroke(strokes, 1.8f, new Color(look.Attack, 0.9f));
        }

        var open = new List<Vector2>();
        for (var i = 0; i < reach.Field.Length; i++)
            if (Project(reach.Field[i]) is { } a && Project(reach.Field[(i + 1) % reach.Field.Length]) is { } b) open.AddRange([a, b]);
        Stroke(open, 1.6f, new Color(look.Line, 0.75f));

        if (reach.Aim is not { } aim) return;
        var color = reach.Line == FireLine.Free ? look.Line : look.Attack;
        DrawDashes([reach.Eye, aim], 0, reach.Line == FireLine.Free ? 1 : 0.3f, reach.Line == FireLine.Free ? 0 : 0.7f, 2.2f, color);
    }

    private void Stroke(List<Vector2> strokes, float width, Color color)
    {
        if (strokes.Count == 0) return;
        canvas.DrawMultiline([.. strokes], new Color(look.Edge, look.EdgeStrength * color.A * 0.7f), width + Edge, true);
        canvas.DrawMultiline([.. strokes], color, width, true);
    }

    /// <summary>
    /// Dashes are laid from the end backwards, so that they lie still while the squad walks
    /// along. Their length in metres changes in steps with the distance for the same reason.
    /// </summary>
    private void DrawDashes(SimVector[] points, float skipped, float dash, float gap, float width, Color color)
    {
        var length = 0f;
        for (var i = 1; i < points.Length; i++) length += SimVector.Distance(points[i - 1], points[i]);
        var unit = Mathf.Max(MetresPerDash(points[^1]), length / MostDashes);
        // Without gaps it is one single dash.
        var step = gap > 0 ? (dash + gap) * unit : length;
        var strokes = new List<Vector2>();
        var stretch = points.Length - 1;
        var behind = 0f;
        for (var from = skipped; from < length; from += step)
        {
            var to = gap > 0 ? Mathf.Min(from + dash * unit, length) : length;
            // A dash that goes round a corner bends with it.
            var last = At(from);
            for (var next = from; next < to;)
            {
                next = Mathf.Min(to, Mathf.Min(next + 2, NextCorner(next)));
                var place = At(next);
                if (Project(last) is { } a && Project(place) is { } b) strokes.AddRange([a, b]);
                last = place;
            }
        }
        if (strokes.Count == 0) return;
        canvas.DrawMultiline([.. strokes], new Color(look.Edge, look.EdgeStrength * color.A), width + Edge, true);
        canvas.DrawMultiline([.. strokes], color, width, true);

        float Stretch() => SimVector.Distance(points[stretch - 1], points[stretch]);

        void GoTo(float distance)
        {
            while (stretch > 1 && distance > behind + Stretch())
            {
                behind += Stretch();
                stretch--;
            }
        }

        SimVector At(float distance)
        {
            GoTo(distance);
            return SimVector.Lerp(points[stretch], points[stretch - 1], Mathf.Min(1, (distance - behind) / Mathf.Max(0.001f, Stretch())));
        }

        float NextCorner(float distance)
        {
            var corner = behind + Stretch();
            return corner > distance + 0.01f ? corner : distance + 0.5f;
        }
    }

    private void DrawRing(SimVector centre, float radius, float width, Color color)
    {
        var ring = new SimVector[25];
        for (var i = 0; i < ring.Length; i++) ring[i] = centre + Formations.Direction(i * Mathf.Tau / (ring.Length - 1)) * radius;
        DrawChain(ring, width, color);
    }

    private void DrawHead(SimVector from, SimVector to, float width, Color color)
    {
        var angle = Formations.Facing(to - from);
        var size = 1.6f * MetresPerDash(to);
        DrawChain([to - Formations.Direction(angle + 0.5f) * size, to, to - Formations.Direction(angle - 0.5f) * size], width, color);
    }

    private void DrawChain(SimVector[] points, float width, Color color)
    {
        var places = new Vector2[points.Length];
        for (var i = 0; i < places.Length; i++)
        {
            if (Project(points[i]) is not { } place) return;
            places[i] = place;
        }
        canvas.DrawPolyline(places, new Color(look.Edge, look.EdgeStrength * color.A), width + Edge, true);
        canvas.DrawPolyline(places, color, width, true);
    }

    /// <summary>
    /// On the ground a note stands below its place, on the map beside it. Where it would cover
    /// another one it moves to the next free line.
    /// </summary>
    private void DrawNote(PlanNote note, bool isSelected)
    {
        if (Project(note.Place) is not { } place) return;
        var font = isSelected || look.IsMap ? MenuStyle.Bold : MenuStyle.Regular;
        var text = Words.Of(note.Text);
        var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, look.FontSize);
        var usual = new Rect2(place + (look.IsMap ? new Vector2(NoseReach * RingRadius(note.Place) * (PixelsPerMetre(note.Place) ?? 1) + 5, -size.Y / 2) : new Vector2(-size.X / 2, 14)), size);
        if (!canvas.GetViewportRect().Intersects(usual)) return;
        var box = FreeLine(usual);
        _taken.Add(box);
        // Further away a thin line tells which place is meant.
        if (look.IsMap && Mathf.Abs(box.Position.Y - usual.Position.Y) > size.Y)
            canvas.DrawLine(place, box.Position + new Vector2(-3, size.Y / 2), new Color(look.Line, 0.6f), 1, true);
        var baseline = box.Position + new Vector2(0, font.GetAscent(look.FontSize));
        canvas.DrawStringOutline(font, baseline, text, HorizontalAlignment.Left, -1, look.FontSize, 6, new Color(look.Edge, 0.85f));
        canvas.DrawString(font, baseline, text, HorizontalAlignment.Left, -1, look.FontSize, isSelected ? look.Line : look.FaintText);
    }

    private Rect2 FreeLine(Rect2 usual)
    {
        for (var line = 0; line <= MostLinesAway; line++)
        {
            var down = Vector2.Down * line * (usual.Size.Y + 1);
            if (IsFree(usual.Position + down)) return new Rect2(usual.Position + down, usual.Size);
            // Above a place on the ground is the ring around it.
            if (look.IsMap && IsFree(usual.Position - down)) return new Rect2(usual.Position - down, usual.Size);
        }
        return usual;

        bool IsFree(Vector2 corner) => !_taken.Exists(other => other.Intersects(new Rect2(corner, usual.Size)));
    }

    private Vector2? Project(SimVector place) => project(map.ToWorld(place) + Vector3.Up * 0.1f);

    private float MetresPerDash(SimVector place)
    {
        if (PixelsPerMetre(place) is not { } pixels) return 2;
        const float ratio = 1.5f;
        return Mathf.Clamp(Mathf.Pow(ratio, Mathf.Round(Mathf.Log(DashPixels / Mathf.Max(pixels, 0.01f)) / Mathf.Log(ratio))), 0.2f, 12);
    }

    private float? PixelsPerMetre(SimVector place)
    {
        if (Project(place) is not { } here || Project(place + SimVector.UnitX) is not { } right || Project(place + SimVector.UnitY) is not { } down) return null;
        return Mathf.Max(here.DistanceTo(right), here.DistanceTo(down));
    }

    /// <summary>From far away a ring stays large enough to be seen.</summary>
    private float RingRadius(SimVector place) => Mathf.Max(GoalRadius, look.SmallestRing / Mathf.Max(PixelsPerMetre(place) ?? 1, 0.01f));
}
