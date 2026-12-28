using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The battlefield as a line drawing: contours, houses, trees and two teams that advance by turns.</summary>
public partial class MapBackdrop : Control
{
    private readonly GameMap _map = VillageMatch.CreateMap();
    private readonly List<Vector2> _contours = [];
    private readonly List<Vector2> _mainContours = [];
    private Land _land = null!;
    private double _time;

    private float PixelsPerMetre => Mathf.Max(Size.X * 0.0046f, Size.Y * 0.0078f);
    private Vector2 Origin => new Vector2(Size.X * 0.69f, Size.Y * 0.5f) - new Vector2(92, 96) * PixelsPerMetre;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        for (var level = -16; level <= 16; level++) Trace(level * 0.35f, level % 4 == 0 ? _mainContours : _contours);
        _land = new Land(this);
        AddChild(_land);
        _land.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Resized += () => _land.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        // The teams on the road: one runs past the other and then waits.
        var scale = PixelsPerMetre;
        DrawRect(new Rect2(Vector2.Zero, Size), MenuStyle.Paper);
        DrawSetTransform(Origin, 0, new Vector2(scale, scale));
        const float bound = 9;
        for (var team = 0; team < 2; team++)
        {
            var turn = _time / 3 - team;
            var done = Math.Floor(turn / 2);
            var within = Mathf.SmoothStep(0, 1, Mathf.Clamp((float)(turn - done * 2), 0, 1));
            var x = 30 + (float)((done + within) * bound * 2 + team * bound + bound * 40) % 170;
            for (var i = 0; i < 5; i++)
            {
                var back = x - i * bound * 2;
                if (back < 30) break;
                DrawRect(new Rect2(back, 98 + team * 2.3f, bound - 0.8f, 0.8f), new Color(MenuStyle.Ink, i == 0 ? 1 : 0.55f - i * 0.1f));
            }
        }
    }

    /// <summary>Marching squares over the heights of the map.</summary>
    private void Trace(float level, List<Vector2> lines)
    {
        const int step = 2;
        for (var z = 0; z < _map.Depth; z += step)
        {
            for (var x = 0; x < _map.Width; x += step)
            {
                Span<Vector2I> corners = [new(x, z), new(x + step, z), new(x + step, z + step), new(x, z + step)];
                var start = lines.Count;
                for (var i = 0; i < 4; i++)
                {
                    Vector2I a = corners[i], b = corners[(i + 1) % 4];
                    float ha = _map.VertexHeight(a.X, a.Y) - level, hb = _map.VertexHeight(b.X, b.Y) - level;
                    if (ha > 0 != hb > 0) lines.Add(((Vector2)a).Lerp(b, ha / (ha - hb)));
                }
                if ((lines.Count - start) % 2 == 1) lines.RemoveAt(lines.Count - 1);
            }
        }
    }

    /// <summary>The part that never moves, drawn once.</summary>
    private partial class Land(MapBackdrop owner) : Control
    {
        public override void _Draw()
        {
            var map = owner._map;
            var scale = owner.PixelsPerMetre;
            var ink = MenuStyle.Ink;
            DrawSetTransform(owner.Origin, 0, new Vector2(scale, scale));
            DrawMultiline([.. owner._contours], new Color(ink, 0.2f), 1 / scale, true);
            DrawMultiline([.. owner._mainContours], new Color(ink, 0.42f), 1.4f / scale, true);
            for (var z = 0; z < map.Depth; z++)
            {
                for (var x = 0; x < map.Width; x++)
                {
                    var centre = new Vector2(x + 0.5f, z + 0.5f);
                    switch (map[x, z])
                    {
                        case Terrain.Tree:
                            DrawArc(centre, 1.5f, 0, Mathf.Tau, 20, new Color(ink, 0.6f), 1.2f / scale, true);
                            break;
                        case Terrain.LowWall or Terrain.Hedge:
                            DrawRect(new Rect2(x, z, 1, 1), new Color(ink, map[x, z] == Terrain.Hedge ? 0.35f : 0.7f));
                            break;
                    }
                }
            }
            foreach (var (from, to) in new[] { (new Vector2(0, 97), new Vector2(200, 97)), (new(0, 102), new(200, 102)), (new(97, 0), new(97, 200)), (new(102, 0), new(102, 200)) })
                DrawLine(from, to, new Color(ink, 0.5f), 1.4f / scale, true);
            foreach (var house in map.Buildings) DrawRect(new Rect2(house.X, house.Z, house.Width, house.Depth), ink);
        }
    }
}
