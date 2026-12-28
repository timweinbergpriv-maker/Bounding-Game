using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Everything on the map that is not land: grid, smoke, shots, ways, orders and one sign for every squad. Single men are not shown.</summary>
public partial class MapMarks(IGameSession session, ArmyView army) : Control
{
    private const float SquadHeight = 24;

    /// <summary>From so many pixels for one metre there is room to write what every squad is doing.</summary>
    private const float ScaleForNotes = 8;

    private readonly SignStack _stack = new();
    private readonly MapShots _shots = new();
    private Transform2D _view = Transform2D.Identity;
    private float _scale = 1;
    private float _seconds;

    /// <summary>The larger the land, the larger the squares.</summary>
    private int GridMetres => session.Map.Width > 300 ? 100 : 50;

    public Planning? Planning { get; set; }

    /// <summary>What is to be shown of the plans of the own squads.</summary>
    public Func<IReadOnlyList<PlanSketch>> Plans { get; set; } = () => [];

    /// <summary>The target of the order that is being given.</summary>
    public SimVector? Target { get; set; }

    /// <summary>Where the men of the order that is being given will stand and look.</summary>
    public IReadOnlyList<(SimVector Place, float Facing)> Preview { get; set; } = [];

    public int? SquadAt(Vector2 screen) => _stack.SquadAt(screen);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        session.Ticked += Collect;
    }

    public override void _ExitTree() => session.Ticked -= Collect;

    /// <summary>Takes the way from metres to the screen.</summary>
    public void Show(Transform2D view)
    {
        _view = view;
        _scale = view.Scale.X;
    }

    public override void _Process(double delta)
    {
        // Shots stand still together with the match.
        if (Planning is not { IsHolding: true }) _shots.Advance((float)delta);
        if (!IsVisibleInTree()) return;
        _seconds = (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawGrid();
        foreach (var cloud in session.Current.Smoke)
        {
            var middle = OnScreen(cloud.Centre.X, cloud.Centre.Z);
            DrawCircle(middle, cloud.Radius * _scale, new Color("8d9089", 0.5f * cloud.Strength), true, -1, true);
            DrawArc(middle, cloud.Radius * _scale, 0, Mathf.Tau, 40, new Color(MenuStyle.Ink, 0.4f * cloud.Strength), 1.2f, true);
        }
        foreach (var point in session.Map.CapturePoints) DrawFlag(OnScreen(point));
        DrawPlans();
        DrawOrder();
        _shots.Draw(this, _view, 1.8f);

        var signs = Situation.Of(session, army, joinsSuspicions: true);
        foreach (var sign in signs.Where(sign => sign.Uncertainty > 0))
        {
            var (middle, radius) = (OnScreen(sign.Place), Mathf.Max(4, sign.Uncertainty * _scale));
            DrawCircle(middle, radius, new Color(MapTroops.Enemy, 0.09f), true, -1, true);
            const int dashes = 20;
            for (var i = 0; i < dashes; i++)
                DrawArc(middle, radius, Mathf.Tau * i / dashes, Mathf.Tau * (i + 0.55f) / dashes, 4, new Color(MapTroops.Enemy, 0.8f), 1.3f, true);
        }
        _stack.Draw(this, signs.Select(sign => (sign, OnScreen(sign.Place))), army.Selected, SquadHeight, isOnPaper: true, _seconds,
            hasAllNotes: _scale >= ScaleForNotes);
        DrawScale();
    }

    private void Collect(Snapshot snapshot)
    {
        // Without a picture nobody sees them, and they would all fly at once later.
        if (!IsVisibleInTree()) return;
        var own = snapshot.Soldiers.Where(man => man.Player == session.Player).Select(man => man.Id).ToHashSet();
        foreach (var shot in snapshot.Events.OfType<ShotEvent>())
            _shots.Add(shot, own.Contains(shot.SoldierId) ? MenuStyle.Ink : MapTroops.Enemy);
    }

    private void DrawGrid()
    {
        int width = session.Map.Width, depth = session.Map.Depth;
        var line = new Color(MenuStyle.Ink, 0.16f);
        for (var x = 0; x <= width; x += GridMetres)
        {
            DrawLine(OnScreen(x, 0), OnScreen(x, depth), line, 1, true);
            if (x < width) Number(x, new Vector2(OnScreen(x + GridMetres / 2f, 0).X, Mathf.Max(OnScreen(0, 0).Y - 8, 68)));
        }
        for (var z = 0; z <= depth; z += GridMetres)
        {
            DrawLine(OnScreen(0, z), OnScreen(width, z), line, 1, true);
            if (z < depth) Number(z, new Vector2(Mathf.Min(OnScreen(width, 0).X + 16, Size.X - 16), OnScreen(0, z + GridMetres / 2f).Y + 5));
        }
        DrawPolyline([OnScreen(0, 0), OnScreen(width, 0), OnScreen(width, depth), OnScreen(0, depth), OnScreen(0, 0)], new Color(MenuStyle.Ink, 0.7f), 1.4f, true);

        // Every square is called by its column and row, as on a map with a military grid.
        void Number(int metres, Vector2 place) => DrawString(MenuStyle.Bold, place - new Vector2(20, 0), $"{metres / GridMetres + 1:00}", HorizontalAlignment.Center, 40, 13, Written(place));
    }

    private void DrawFlag(Vector2 foot)
    {
        var top = foot + Vector2.Up * 20;
        DrawColoredPolygon([top, top + new Vector2(14, 5), top + new Vector2(0, 10)], MenuStyle.Ink);
        DrawLine(foot, top, MenuStyle.Ink, 1.6f, true);
        DrawArc(foot, 3, 0, Mathf.Tau, 14, MenuStyle.Ink, 1.4f, true);
    }

    /// <summary>The ways, goals and orders that are shown at the moment. The places of single men stay out of it.</summary>
    private void DrawPlans()
    {
        var written = new List<Vector2>();
        foreach (var plan in Plans())
        {
            foreach (var line in plan.Lines)
            {
                Vector2[] way = [.. line.Points.Select(OnScreen)];
                if (line.Stroke == PlanStroke.Storm) Arrow(way[0], way[^1], MenuStyle.Ink);
                else Dashes(way, new Color(MenuStyle.Ink, line.Stroke == PlanStroke.Way ? 0.9f : 0.55f));
            }
            if (plan.Goal is { } goal)
            {
                DrawArc(OnScreen(goal), 6, 0, Mathf.Tau, 20, MenuStyle.Ink, 1.8f, true);
                var ahead = _view.BasisXform(Vector2.FromAngle(plan.Facing)).Normalized();
                DrawLine(OnScreen(goal) + ahead * 6, OnScreen(goal) + ahead * 13, MenuStyle.Ink, 1.8f, true);
            }
            // What a squad does where it stands is written at its sign.
            foreach (var note in plan.Notes.Where(note => !note.IsBesideSquad))
            {
                var place = OnScreen(note.Place) + new Vector2(12, -6);
                while (written.Any(other => Mathf.Abs(other.Y - place.Y) < 17 && Mathf.Abs(other.X - place.X) < 140)) place += Vector2.Up * 18;
                written.Add(place);
                DrawStringOutline(MenuStyle.Bold, place, note.Text, fontSize: 15, size: 6, modulate: MenuStyle.Paper);
                DrawString(MenuStyle.Bold, place, note.Text, fontSize: 15, modulate: MenuStyle.Ink);
            }
        }
    }

    /// <summary>The order that is being given.</summary>
    private void DrawOrder()
    {
        foreach (var (place, facing) in Preview) Post(place, facing);
        if (Target is { } aim)
        {
            DrawArc(OnScreen(aim), 11, 0, Mathf.Tau, 30, MenuStyle.Paper, 5, true);
            DrawArc(OnScreen(aim), 11, 0, Mathf.Tau, 30, MenuStyle.Ink, 2.2f, true);
        }

        void Post(SimVector place, float facing)
        {
            var forward = _view.BasisXform(Vector2.FromAngle(facing)).Normalized() * Mathf.Max(4, 0.7f * _scale);
            var side = forward.Orthogonal() * 0.75f;
            var middle = OnScreen(place);
            DrawColoredPolygon([middle + forward, middle - forward + side, middle - forward - side], new Color(MenuStyle.Ink, 0.7f));
        }
    }

    /// <summary>Dark on the paper, light on the table beside it.</summary>
    private Color Written(Vector2 place)
    {
        var land = _view.AffineInverse() * place;
        var isOnPaper = land.X >= 0 && land.Y >= 0 && land.X <= session.Map.Width && land.Y <= session.Map.Depth;
        return isOnPaper ? new Color(MenuStyle.Ink, 0.7f) : MenuStyle.FaintLight;
    }

    /// <summary>A bar that tells the scale, and an arrow to the north.</summary>
    private void DrawScale()
    {
        var metres = new[] { 100, 50, 20, 10 }.FirstOrDefault(metres => metres * _scale < 220, 5);
        var length = metres * _scale;
        var right = new Vector2(Size.X - 24, Size.Y - 74);
        var left = right + Vector2.Left * length;
        var color = Written(left);
        DrawPolyline([left + Vector2.Up * 6, left, right, right + Vector2.Up * 6], color, 1.6f, true);
        DrawString(MenuStyle.Bold, left + new Vector2(0, -8), $"{metres} m", HorizontalAlignment.Center, length, 13, color);
        var foot = right + new Vector2(-6, -34);
        color = Written(foot);
        DrawLine(foot, foot + Vector2.Up * 26, color, 1.6f, true);
        DrawColoredPolygon([foot + new Vector2(0, -34), foot + new Vector2(5, -22), foot + new Vector2(-5, -22)], color);
        DrawString(MenuStyle.Bold, foot + new Vector2(-10, -38), "N", HorizontalAlignment.Center, 20, 14, color);
    }

    private void Dashes(Vector2[] way, Color color)
    {
        for (var i = 1; i < way.Length; i++) DrawDashedLine(way[i - 1], way[i], color, 1.8f, 8, true, true);
    }

    private void Arrow(Vector2 from, Vector2 to, Color color)
    {
        var forward = from.DirectionTo(to) * 11;
        var side = forward.Orthogonal() * 0.5f;
        DrawLine(from, to - forward * 0.8f, color, 1.8f, true);
        DrawColoredPolygon([to, to - forward + side, to - forward - side], color);
    }

    private Vector2 OnScreen(float x, float z) => _view * new Vector2(x, z);
    private Vector2 OnScreen(SimVector place) => OnScreen(place.X, place.Y);
    private Vector2 OnScreen(Vector3 place) => OnScreen(place.X, place.Z);
}
