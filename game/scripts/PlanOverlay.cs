using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Draws the plans of the own squads over the battlefield. Everything lies on the ground, but the
/// lines keep their width on the screen, so that they can be read from any height.
/// </summary>
public partial class PlanOverlay(IGameSession session, CameraRig camera, BattleViews views, SquadPlans plans, Func<bool> showsAll) : CanvasLayer
{
    /// <summary>Plans follow the simulation, which takes 20 steps a second.</summary>
    private const double SecondsBetweenSketches = 0.05;

    private readonly Sheet _sheet = new(session.Map, camera) { MouseFilter = Control.MouseFilterEnum.Ignore };
    private double _untilSketch;

    /// <summary>The plans as they were last worked out. The map shows them in its own way.</summary>
    public IReadOnlyList<PlanSketch> Current => _sheet.Plans;

    public override void _Ready()
    {
        // Below the overlay with the squad list and the map.
        Layer = 0;
        AddChild(_sheet);
        _sheet.SetAnchorsPreset(Control.LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        _untilSketch -= delta;
        if (_untilSketch <= 0)
        {
            _untilSketch = SecondsBetweenSketches;
            _sheet.Plans = plans.Sketch(showsAll());
        }
        Visible = views.Share < 0.5f;
        if (Visible) _sheet.QueueRedraw();
    }

    private sealed partial class Sheet(GameMap map, CameraRig camera) : Control
    {
        private const float DashPixels = 13;
        private const int MostDashes = 160;
        private const int FontSize = 16;
        private const float GoalRadius = 2.2f;
        private const float SmokeRadius = 5;
        private const float Edge = 2.5f;

        private static readonly Color Dark = new(MenuStyle.Night, 0.75f);
        private static readonly Color Attack = new("ffcf70");

        private readonly List<Rect2> _taken = [];

        public List<PlanSketch> Plans { get; set; } = [];

        public override void _Draw()
        {
            // The selection comes last and so lies on top, but its notes get the best places.
            foreach (var plan in Plans.OrderBy(plan => plan.IsSelected)) DrawPlan(plan);
            _taken.Clear();
            foreach (var plan in Plans.OrderByDescending(plan => plan.IsSelected))
                foreach (var note in plan.Notes) DrawNote(note, plan.IsSelected);
        }

        private void DrawPlan(PlanSketch plan)
        {
            var strength = plan.IsSelected ? 1 : 0.8f;
            var width = plan.IsSelected ? 3 : 2.2f;
            foreach (var line in plan.Lines)
            {
                var color = new Color(line.Stroke is PlanStroke.Storm or PlanStroke.Fire ? Attack : MenuStyle.Light, strength);
                var (dash, gap) = line.Stroke switch
                {
                    PlanStroke.Way => (1f, 0.7f),
                    PlanStroke.Storm => (1f, 0f),
                    _ => (0.3f, 0.7f),
                };
                // A line stops at the ring around its end.
                var isRinged = line.Stroke == PlanStroke.Fire || plan.Goal is { } end && SimVector.Distance(end, line.Points[^1]) < 0.5f;
                DrawDashes(line.Points, isRinged ? GoalRadius : 0, dash, gap, line.Stroke == PlanStroke.Later ? width * 0.8f : width, color);
                if (line.Stroke is PlanStroke.Storm) DrawHead(line.Points[^2], line.Points[^1], width, color);
                if (line.Stroke is PlanStroke.Fire) DrawRing(line.Points[^1], GoalRadius, width, color);
            }
            var white = new Color(MenuStyle.Light, strength);
            if (plan.Smoke is { } smoke) DrawRing(smoke, SmokeRadius, width, white);
            if (plan.Goal is { } goal)
            {
                DrawRing(goal, GoalRadius, width, white);
                // A nose on the ring points where the squad will look.
                var ahead = Formations.Direction(plan.Facing);
                DrawChain([goal + ahead * GoalRadius, goal + ahead * (GoalRadius + 1.8f)], width, white);
            }
            foreach (var man in plan.Men)
            {
                if (Project(man) is not { } place) continue;
                DrawCircle(place, 3.6f, Dark, true, -1, true);
                DrawCircle(place, 2.4f, white, true, -1, true);
            }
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
            DrawMultiline([.. strokes], new Color(Dark, Dark.A * color.A), width + Edge, true);
            DrawMultiline([.. strokes], color, width, true);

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
            DrawPolyline(places, new Color(Dark, Dark.A * color.A), width + Edge, true);
            DrawPolyline(places, color, width, true);
        }

        /// <summary>Notes that would cover each other move down, one below the other.</summary>
        private void DrawNote(PlanNote note, bool isSelected)
        {
            if (Project(note.Place) is not { } place) return;
            var font = isSelected ? MenuStyle.Bold : MenuStyle.Regular;
            var size = font.GetStringSize(note.Text, HorizontalAlignment.Left, -1, FontSize);
            var box = new Rect2(place + new Vector2(-size.X / 2, 14), size);
            if (!GetViewportRect().Intersects(box)) return;
            for (var i = 0; i < Plans.Count && _taken.Find(other => box.Intersects(other)) is { Size.X: > 0 } above; i++)
                box.Position = new Vector2(box.Position.X, above.End.Y + 1);
            _taken.Add(box);
            var baseline = box.Position + new Vector2(0, font.GetAscent(FontSize));
            DrawStringOutline(font, baseline, note.Text, HorizontalAlignment.Left, -1, FontSize, 6, new Color(MenuStyle.Night, 0.85f));
            DrawString(font, baseline, note.Text, HorizontalAlignment.Left, -1, FontSize, isSelected ? MenuStyle.Light : MenuStyle.FaintLight);
        }

        private Vector2? Project(SimVector place)
        {
            var point = map.ToWorld(place) + Vector3.Up * 0.1f;
            return camera.IsBehind(point) ? null : camera.ToScreen(point);
        }

        private float MetresPerDash(SimVector place)
        {
            if (Project(place) is not { } here || Project(place + SimVector.UnitX) is not { } right || Project(place + SimVector.UnitY) is not { } down) return 2;
            var pixels = Mathf.Max(here.DistanceTo(right), here.DistanceTo(down));
            const float ratio = 1.5f;
            return Mathf.Clamp(Mathf.Pow(ratio, Mathf.Round(Mathf.Log(DashPixels / Mathf.Max(pixels, 0.01f)) / Mathf.Log(ratio))), 0.2f, 12);
        }
    }
}
