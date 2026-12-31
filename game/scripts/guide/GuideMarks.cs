using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Shows the places a script talks about, in the 3D view and on the map alike: a ring with a name, or an arrow at
/// the edge when the place is out of the picture.
/// </summary>
public partial class GuideMarks(GameMap map, CameraRig camera, BattleViews views) : Control
{
    private const int FontSize = 16;
    private const int RingPoints = 40;

    /// <summary>The overlay covers the edges: left, top, right and bottom.</summary>
    private static readonly Vector4 Covered = new(90, 120, 470, 100);

    private IReadOnlyList<Mark> _marks = [];
    private readonly List<Rect2> _names = [];
    private double _time;

    // On the paper of the map white would not be seen.
    private Color Line => MenuStyle.Light.Lerp(MenuStyle.Ink, views.Share);
    private Color Edge => new(MenuStyle.Night.Lerp(MenuStyle.Paper, views.Share), 0.75f);

    public void Show(IReadOnlyList<Mark> marks) => _marks = marks;

    public override void _Process(double delta)
    {
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        _names.Clear();
        foreach (var mark in _marks) DrawMark(mark);
    }

    private void DrawMark(Mark mark)
    {
        var centre = map.ToWorld(mark.Place) + Vector3.Up * 0.2f;
        var isAhead = !views.IsBehind(centre);
        var screen = isAhead ? views.ToScreen(centre) : Vector2.Zero;
        if (!isAhead || !GetViewportRect().Grow(-10).HasPoint(screen))
        {
            DrawArrow(mark, centre);
            return;
        }

        // Breathing, so that it is found at once and not taken for the goal of a squad.
        var radius = mark.Radius * (1 + 0.05f * Mathf.Sin((float)_time * 3));
        var ring = new Vector2[RingPoints + 1];
        for (var i = 0; i <= RingPoints; i++)
        {
            var place = mark.Place + Formations.Direction(i * Mathf.Tau / RingPoints) * radius;
            var point = map.ToWorld(place) + Vector3.Up * 0.2f;
            if (views.IsBehind(point)) return;
            ring[i] = views.ToScreen(point);
        }
        DrawPolyline(ring, Edge, 7, true);
        DrawPolyline(ring, Line, 3.5f, true);
        if (mark.Name is { } name) DrawName(name, new Vector2(screen.X, ring.Max(point => point.Y) + 8));
    }

    private void DrawArrow(Mark mark, Vector3 centre)
    {
        var size = GetViewportRect().Size;
        var free = new Rect2(Covered.X, Covered.Y, size.X - Covered.X - Covered.Z, size.Y - Covered.Y - Covered.W);
        var middle = free.GetCenter();
        var direction = (views.IsMap ? views.ToScreen(centre) - middle : Bearing(centre)).Normalized();
        if (direction == Vector2.Zero) return;
        // As far from the middle as the free part of the picture goes in that direction.
        var reach = Mathf.Min(free.Size.X / 2 / Mathf.Max(0.001f, Mathf.Abs(direction.X)), free.Size.Y / 2 / Mathf.Max(0.001f, Mathf.Abs(direction.Y)));
        var tip = middle + direction * reach;
        var side = direction.Orthogonal() * 11;
        Vector2[] arrow = [tip - direction * 18 + side, tip, tip - direction * 18 - side];
        DrawPolyline(arrow, Edge, 9, true);
        DrawPolyline(arrow, Line, 4.5f, true);
        if (mark.Name is { } name) DrawName(name, tip - direction * 34 + new Vector2(0, -10));
    }

    /// <summary>Where a place lies seen from the middle of the picture, also when it is behind the camera.</summary>
    private Vector2 Bearing(Vector3 place)
    {
        var looks = camera.Looks;
        var way = new Vector3(place.X - looks.X, 0, place.Z - looks.Z).Rotated(Vector3.Up, -looks.Yaw);
        return new Vector2(way.X, way.Z);
    }

    /// <summary>Below the names already there, when two places lie in the same direction.</summary>
    private void DrawName(string name, Vector2 top)
    {
        name = Words.Of(name);
        var width = MenuStyle.Bold.GetStringSize(name, HorizontalAlignment.Left, -1, FontSize).X;
        var area = new Rect2(top.X - width / 2, top.Y, width, FontSize + 4);
        while (_names.Exists(name => name.Intersects(area))) area.Position += Vector2.Down * area.Size.Y;
        _names.Add(area);
        var place = new Vector2(area.Position.X, area.Position.Y + MenuStyle.Bold.GetAscent(FontSize));
        DrawStringOutline(MenuStyle.Bold, place, name, HorizontalAlignment.Left, -1, FontSize, 7, Edge);
        DrawString(MenuStyle.Bold, place, name, HorizontalAlignment.Left, -1, FontSize, Line);
    }
}
