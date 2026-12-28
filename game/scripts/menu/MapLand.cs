using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The land as a line drawing: contours, roads, houses, walls and trees. It is only drawn anew
/// when its scale or the land changes. The map of a match also shows the fields, which hide men.
/// </summary>
public partial class MapLand(GameMap map, bool showsFields = false, bool showsHouses = true) : Node2D
{
    private const int MostContours = 34;

    /// <summary>When a metre is smaller than this on the screen, plants are dots instead of signs.</summary>
    private const float SmallScale = 4;

    private static readonly float[] Intervals = [0.35f, 0.5f, 1, 2];

    private const int MainContourEvery = 4;

    /// <summary>How much the four metres around a corner count in each direction.</summary>
    private static readonly float[] Weights = [0.125f, 0.375f, 0.375f, 0.125f];

    private List<Vector2[]> _contours = [];
    private List<Vector2[]> _mainContours = [];
    private List<Vector2[]> _roadEdges = [];
    private List<Vector2[]> _banks = [];
    private ImageTexture? _water;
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
        List<Vector2> contours = [], mainContours = [];
        for (var level = Mathf.CeilToInt(lowest / interval); level * interval < highest; level++)
            Trace(map.VertexHeight, 2, level * interval, level % MainContourEvery == 0 ? mainContours : contours);
        _contours = LineTrace.Join(contours);
        _mainContours = LineTrace.Join(mainContours);
        _roadEdges = TraceEdges(terrain => terrain == Terrain.Road);
        _banks = TraceEdges(terrain => terrain is Terrain.Water or Terrain.Shallows);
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
        DrawLines(_contours, new Color(ink, 0.18f), 1);
        DrawLines(_mainContours, new Color(ink, 0.4f), 1.4f);
        if (_banks.Count > 0)
        {
            DrawTexture(_water ??= PaintWater(), Vector2.Zero);
            DrawLines(_banks, new Color(ink, 0.55f), 1.4f);
        }
        DrawLines(_roadEdges, new Color(ink, 0.5f), 1.4f);
        if (1 / _pixel < SmallScale) DrawTexture(_plants ??= DotPlants(), Vector2.Zero);
        else DrawPlants();
        if (!showsHouses) return;
        foreach (var house in map.Buildings) DrawRect(new Rect2(house.X, house.Z, house.Width, house.Depth), ink);
    }

    /// <summary>Drawn in pixels, because Godot blurs the edges of lines on a scaled canvas.</summary>
    private void DrawLines(List<Vector2[]> lines, Color color, float width)
    {
        DrawSetTransform(Vector2.Zero, 0, Vector2.One * _pixel);
        foreach (var line in lines) DrawPolyline(Array.ConvertAll(line, point => point / _pixel), color, width, true);
        DrawSetTransform(Vector2.Zero);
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

    /// <summary>Water as a picture with a pixel per metre. Drawn larger, its border becomes soft.</summary>
    private ImageTexture PaintWater()
    {
        var image = Image.CreateEmpty(map.Width, map.Depth, false, Image.Format.Rgba8);
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                image.SetPixel(x, z, new Color(MenuStyle.Ink, map[x, z] switch { Terrain.Water => 0.24f, Terrain.Shallows => 0.1f, _ => 0 }));
        return ImageTexture.CreateFromImage(image);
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

    /// <summary>Marching squares: the lines along which something known at the corners of the metres has a certain level.</summary>
    private void Trace(Func<int, int, float> valueAt, int step, float level, List<Vector2> lines)
    {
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
                    float ha = valueAt(a.X, a.Y) - level, hb = valueAt(b.X, b.Y) - level;
                    if (ha > 0 != hb > 0) lines.Add(((Vector2)a).Lerp(b, ha / (ha - hb)));
                }
                if ((lines.Count - start) % 2 == 1) lines.RemoveAt(lines.Count - 1);
            }
        }
    }

    /// <summary>The border around all ground of a kind. Smoothed, or whatever runs aslant would look like a staircase.</summary>
    private List<Vector2[]> TraceEdges(Predicate<Terrain> isInside)
    {
        var shares = new float[(map.Width + 1) * (map.Depth + 1)];
        for (var z = 0; z <= map.Depth; z++)
        {
            for (var x = 0; x <= map.Width; x++)
            {
                var share = 0f;
                for (var dz = 0; dz < 4; dz++)
                {
                    for (var dx = 0; dx < 4; dx++)
                    {
                        // Beyond the map the ground goes on as it is at its border.
                        var cell = new Vector2I(Math.Clamp(x + dx - 2, 0, map.Width - 1), Math.Clamp(z + dz - 2, 0, map.Depth - 1));
                        if (isInside(map[cell.X, cell.Y])) share += Weights[dx] * Weights[dz];
                    }
                }
                shares[z * (map.Width + 1) + x] = share;
            }
        }
        var edges = new List<Vector2>();
        Trace((x, z) => shares[z * (map.Width + 1) + x], 1, 0.5f, edges);
        return LineTrace.Join(edges);
    }
}
