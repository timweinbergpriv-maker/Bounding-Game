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
    private const int MostContours = 34;

    /// <summary>When a metre is smaller than this on the screen, plants are dots instead of signs.</summary>
    private const float SmallScale = 4;

    private static readonly float[] Intervals = [0.35f, 0.5f, 1, 2];

    private const int MainContourEvery = 4;

    private readonly List<Vector2> _contours = [];
    private readonly List<Vector2> _mainContours = [];
    private readonly List<Vector2> _roadEdges = [];
    private readonly List<Vector2> _banks = [];
    private readonly List<(Rect2 Row, bool IsDeep)> _water = [];
    private ImageTexture? _plants;
    private float _pixel = 1;

    public override void _Ready()
    {
        float lowest = float.MaxValue, highest = float.MinValue;
        for (var z = 0; z <= map.Depth; z++)
        {
            for (var x = 0; x <= map.Width; x++)
            {
                lowest = Mathf.Min(lowest, map.VertexHeight(x, z));
                highest = Mathf.Max(highest, map.VertexHeight(x, z));
            }
        }
        // The steeper the land, the more height lies between two lines.
        var interval = Array.Find(Intervals, step => (highest - lowest) / step <= MostContours);
        if (interval == 0) interval = Intervals[^1];
        for (var level = Mathf.CeilToInt(lowest / interval); level * interval < highest; level++)
            Trace(level * interval, level % MainContourEvery == 0 ? _mainContours : _contours);
        TraceEdges(_roadEdges, terrain => terrain == Terrain.Road);
        TraceEdges(_banks, terrain => terrain is Terrain.Water or Terrain.Shallows);
        CollectWater();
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

    private void Renew(int x, int z)
    {
        _plants = null;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var ink = MenuStyle.Ink;
        if (showsFields && 1 / _pixel >= SmallScale) DrawFields(new Color(ink, 0.28f));
        if (_contours.Count > 0) DrawMultiline([.. _contours], new Color(ink, 0.18f), 1 * _pixel, true);
        if (_mainContours.Count > 0) DrawMultiline([.. _mainContours], new Color(ink, 0.4f), 1.4f * _pixel, true);
        foreach (var (row, isDeep) in _water) DrawRect(row, new Color(ink, isDeep ? 0.24f : 0.1f));
        if (_banks.Count > 0) DrawMultiline([.. _banks], new Color(ink, 0.55f), 1.4f * _pixel);
        if (_roadEdges.Count > 0) DrawMultiline([.. _roadEdges], new Color(ink, 0.5f), 1.4f * _pixel);
        if (1 / _pixel < SmallScale) DrawTexture(_plants ??= DotPlants(), Vector2.Zero);
        else DrawPlants();
        foreach (var house in map.Buildings) DrawRect(new Rect2(house.X, house.Z, house.Width, house.Depth), ink);
    }

    private void DrawPlants()
    {
        var ink = MenuStyle.Ink;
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
    }

    /// <summary>Plants and walls as one picture with a pixel per metre.</summary>
    private ImageTexture DotPlants()
    {
        var image = Image.CreateEmpty(map.Width, map.Depth, false, Image.Format.Rgba8);
        for (var z = 0; z < map.Depth; z++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                var strength = map[x, z] switch
                {
                    Terrain.Tree => 0.6f,
                    Terrain.LowWall => 0.7f,
                    Terrain.Hedge => 0.35f,
                    Terrain.Field => 0.07f,
                    _ => 0,
                };
                image.SetPixel(x, z, new Color(MenuStyle.Ink, strength));
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Water row by row, as few rectangles as possible.</summary>
    private void CollectWater()
    {
        for (var z = 0; z < map.Depth; z++)
        {
            var x = 0;
            while (x < map.Width)
            {
                var from = x++;
                var kind = map[from, z];
                if (kind is not (Terrain.Water or Terrain.Shallows)) continue;
                while (x < map.Width && map[x, z] == kind) x++;
                _water.Add((new Rect2(from, z, x - from, 1), kind == Terrain.Water));
            }
        }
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

    /// <summary>The border around all ground of a kind.</summary>
    private void TraceEdges(List<Vector2> edges, Predicate<Terrain> isInside)
    {
        for (var z = 0; z < map.Depth; z++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                if (!isInside(map[x, z])) continue;
                if (IsBeside(x, z - 1)) edges.AddRange([new(x, z), new(x + 1, z)]);
                if (IsBeside(x, z + 1)) edges.AddRange([new(x, z + 1), new(x + 1, z + 1)]);
                if (IsBeside(x - 1, z)) edges.AddRange([new(x, z), new(x, z + 1)]);
                if (IsBeside(x + 1, z)) edges.AddRange([new(x + 1, z), new(x + 1, z + 1)]);
            }
        }

        bool IsBeside(int x, int z) => map.Contains(x, z) && !isInside(map[x, z]);
    }
}
