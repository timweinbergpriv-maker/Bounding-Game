using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The land as a line drawing: contours, roads, houses, walls and trees. It is only drawn anew
/// when its scale or the land changes. The map of a match also shows the fields, which hide men.
/// </summary>
public partial class MapLand(GameMap map, bool showsFields = false) : Node2D
{
    private const float ContourInterval = 0.35f;
    private const int MainContourEvery = 4;

    private readonly List<Vector2> _contours = [];
    private readonly List<Vector2> _mainContours = [];
    private readonly List<Vector2> _roadEdges = [];
    private float _pixel = 1;

    public override void _Ready()
    {
        for (var level = -16; level <= 16; level++)
            Trace(level * ContourInterval, level % MainContourEvery == 0 ? _mainContours : _contours);
        TraceRoads();
        map.Changed += Renew;
    }

    public override void _ExitTree() => map.Changed -= Renew;

    /// <summary>Takes the way from metres to the screen.</summary>
    public void Show(Transform2D view)
    {
        Transform = view;
        var pixel = 1 / view.Scale.X;
        if (Mathf.IsEqualApprox(pixel, _pixel)) return;
        _pixel = pixel;
        QueueRedraw();
    }

    private void Renew(int x, int z) => QueueRedraw();

    public override void _Draw()
    {
        var ink = MenuStyle.Ink;
        if (showsFields) DrawFields(new Color(ink, 0.28f));
        DrawMultiline([.. _contours], new Color(ink, 0.18f), 1 * _pixel, true);
        DrawMultiline([.. _mainContours], new Color(ink, 0.4f), 1.4f * _pixel, true);
        DrawMultiline([.. _roadEdges], new Color(ink, 0.5f), 1.4f * _pixel);
        for (var z = 0; z < map.Depth; z++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                switch (map[x, z])
                {
                    case Terrain.Tree:
                        DrawArc(new Vector2(x + 0.5f, z + 0.5f), 1.5f, 0, Mathf.Tau, 28, new Color(ink, 0.5f), 1.3f * _pixel, true);
                        break;
                    case Terrain.LowWall:
                        DrawRect(new Rect2(x, z, 1, 1), new Color(ink, 0.7f));
                        break;
                    case Terrain.Hedge:
                        DrawRect(new Rect2(x, z, 1, 1), new Color(ink, 0.3f));
                        break;
                }
            }
        }
        foreach (var house in map.Buildings) DrawRect(new Rect2(house.X, house.Z, house.Width, house.Depth), ink);
    }

    /// <summary>Rows of short strokes, as on a topographic map.</summary>
    private void DrawFields(Color color)
    {
        var strokes = new List<Vector2>();
        for (var z = 0; z < map.Depth; z++)
            for (var x = z / 2 % 2 * 2; x < map.Width; x += 4)
                if (z % 2 == 0 && map[x, z] == Terrain.Field) strokes.AddRange([new(x, z + 0.5f), new(x + 1.6f, z + 0.5f)]);
        if (strokes.Count > 0) DrawMultiline([.. strokes], color, 1.2f * _pixel);
    }

    /// <summary>Marching squares over the heights of the map.</summary>
    private void Trace(float level, List<Vector2> lines)
    {
        const int step = 2;
        Span<Vector2I> corners = stackalloc Vector2I[4];
        for (var z = 0; z < map.Depth; z += step)
        {
            for (var x = 0; x < map.Width; x += step)
            {
                (corners[0], corners[1], corners[2], corners[3]) = (new(x, z), new(x + step, z), new(x + step, z + step), new(x, z + step));
                var start = lines.Count;
                for (var i = 0; i < 4; i++)
                {
                    Vector2I a = corners[i], b = corners[(i + 1) % 4];
                    float ha = map.VertexHeight(a.X, a.Y) - level, hb = map.VertexHeight(b.X, b.Y) - level;
                    if (ha > 0 != hb > 0) lines.Add(((Vector2)a).Lerp(b, ha / (ha - hb)));
                }
                if ((lines.Count - start) % 2 == 1) lines.RemoveAt(lines.Count - 1);
            }
        }
    }

    private void TraceRoads()
    {
        for (var z = 0; z < map.Depth; z++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                if (map[x, z] != Terrain.Road) continue;
                if (IsBeside(x, z - 1)) _roadEdges.AddRange([new(x, z), new(x + 1, z)]);
                if (IsBeside(x, z + 1)) _roadEdges.AddRange([new(x, z + 1), new(x + 1, z + 1)]);
                if (IsBeside(x - 1, z)) _roadEdges.AddRange([new(x, z), new(x, z + 1)]);
                if (IsBeside(x + 1, z)) _roadEdges.AddRange([new(x + 1, z), new(x + 1, z + 1)]);
            }
        }

        bool IsBeside(int x, int z) => map.Contains(x, z) && map[x, z] != Terrain.Road;
    }
}
