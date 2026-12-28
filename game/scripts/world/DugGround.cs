using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The shape of ground that has been dug out: a hole or a trench with steep sides and the thrown-up
/// earth around it. Cells next to each other grow into one trench. The ground itself is left out
/// there (see ground.gdshader), its edge is hidden below the bank of earth.
/// </summary>
public sealed class DugGround(GameMap map)
{
    /// <summary>From the middle line of a trench to where the bank of earth ends, in metres.</summary>
    private const float Reach = 1.5f;
    private const float HalfWidth = 0.5f;
    private const float Slope = 0.17f;
    private const float BankHeight = 0.2f;
    private const int CutsPerMetre = 8;

    private static readonly Color Floor = new("5a4936");
    private static readonly Color Side = new("77624a");
    private static readonly Color Bank = new("93795a");

    private readonly Dictionary<(int X, int Z), float> _depths = [];
    private readonly FastNoiseLite _bumps = new() { Seed = 3, Frequency = 0.9f, FractalOctaves = 3 };

    /// <summary>Sets how deep a cell is by now. Returns false when that changes nothing.</summary>
    public bool Dig(int x, int z, float depth)
    {
        if (_depths.TryGetValue((x, z), out var before) && Mathf.IsEqualApprox(before, depth)) return false;
        _depths[(x, z)] = depth;
        return true;
    }

    public bool Remove(int x, int z) => _depths.Remove((x, z));

    /// <summary>How far the ground lies above or below the untouched land there.</summary>
    public float OffsetAt(float x, float z)
    {
        if (_depths.Count == 0) return 0;
        var offset = OffsetAt(x, z, out var distance);
        return distance < HalfWidth + Slope ? offset : Mathf.Max(0, offset);
    }

    private float OffsetAt(float x, float z, out float distance)
    {
        distance = Nearest(x, z, out var depth);
        if (distance >= Reach + 0.5f) return -0.06f;
        var rough = _bumps.GetNoise2D(x, z);
        distance += rough * 0.09f;
        // Deep work throws up more earth, but even a scratch is seen.
        var heap = BankHeight * Mathf.Clamp(0.45f + depth, 0, 1.15f) * (1 + 0.7f * _bumps.GetNoise2D(x + 50, z));
        var bank = Mathf.SmoothStep(HalfWidth + Slope * 0.6f, HalfWidth + Slope + 0.16f, distance) * (1 - Mathf.SmoothStep(0.95f, Reach + rough * 0.3f, distance));
        var hole = 1 - Mathf.SmoothStep(HalfWidth - 0.03f, HalfWidth + Slope, distance);
        var trodden = 0.05f * _bumps.GetNoise2D(x * 2, z * 2);
        return heap * bank - (depth + trodden) * hole - 0.06f * Mathf.SmoothStep(1.1f, Reach, distance);
    }

    /// <summary>Distance to the middle line of the nearest trench, and how deep that is.</summary>
    private float Nearest(float x, float z, out float depth)
    {
        var place = new Vector2(x, z);
        var nearest = float.PositiveInfinity;
        depth = 0;
        int cellX = Mathf.FloorToInt(x), cellZ = Mathf.FloorToInt(z);
        for (var cz = cellZ - 2; cz <= cellZ + 2; cz++)
        {
            for (var cx = cellX - 2; cx <= cellX + 2; cx++)
            {
                if (!_depths.TryGetValue((cx, cz), out var here)) continue;
                var from = new Vector2(cx + 0.5f, cz + 0.5f);
                Try(from.DistanceTo(place), here, ref nearest, ref depth);
                Follow(1, 0, ref nearest, ref depth);
                Follow(0, 1, ref nearest, ref depth);
                // Straight across a corner only where there is no way around it.
                if (!_depths.ContainsKey((cx + 1, cz)) && !_depths.ContainsKey((cx, cz + 1))) Follow(1, 1, ref nearest, ref depth);
                if (!_depths.ContainsKey((cx - 1, cz)) && !_depths.ContainsKey((cx, cz + 1))) Follow(-1, 1, ref nearest, ref depth);

                void Follow(int stepX, int stepZ, ref float nearest, ref float depth)
                {
                    if (!_depths.TryGetValue((cx + stepX, cz + stepZ), out var there)) return;
                    var way = new Vector2(stepX, stepZ);
                    var share = Mathf.Clamp((place - from).Dot(way) / way.LengthSquared(), 0, 1);
                    Try((from + way * share).DistanceTo(place), Mathf.Lerp(here, there, share), ref nearest, ref depth);
                }
            }
        }
        return nearest;

        static void Try(float distance, float depthThere, ref float nearest, ref float depth)
        {
            if (distance >= nearest) return;
            (nearest, depth) = (distance, depthThere);
        }
    }

    /// <summary>The dug ground inside a square of cells, or null where nothing has been dug.</summary>
    public ArrayMesh? Build(int left, int top, int size, Material material)
    {
        var sketch = new MeshSketch();
        var isEmpty = true;
        const int row = CutsPerMetre + 1;
        const int wide = CutsPerMetre + 3;
        var offsets = new float[wide * wide];
        var distances = new float[wide * wide];
        for (var z = top; z < top + size; z++)
        {
            for (var x = left; x < left + size; x++)
            {
                if (!IsNear(x, z)) continue;
                isEmpty = false;
                for (var i = 0; i < offsets.Length; i++)
                    offsets[i] = HeightAt(x + (i % wide - 1f) / CutsPerMetre, z + (i / wide - 1f) / CutsPerMetre, out distances[i]);
                var first = 0;
                for (var i = 0; i < row * row; i++)
                {
                    int column = i % row, line = i / row;
                    var at = (line + 1) * wide + column + 1;
                    var (px, pz) = (x + (float)column / CutsPerMetre, z + (float)line / CutsPerMetre);
                    var normal = new Vector3(offsets[at - 1] - offsets[at + 1], 2f / CutsPerMetre, offsets[at - wide] - offsets[at + wide]);
                    sketch.Paint = PaintOf(offsets[at] - map.SurfaceAt(new(px, pz)), distances[at]);
                    var corner = sketch.Vertex(new Vector3(px, offsets[at], pz), normal);
                    if (i == 0) first = corner;
                }
                for (var i = 0; i < CutsPerMetre * CutsPerMetre; i++)
                {
                    int column = i % CutsPerMetre, line = i / CutsPerMetre;
                    var at = (line + 1) * wide + column + 1;
                    if (distances[at] > Reach && distances[at + 1] > Reach && distances[at + wide] > Reach && distances[at + wide + 1] > Reach) continue;
                    var corner = first + line * row + column;
                    sketch.Triangle(corner, corner + 1, corner + row);
                    sketch.Triangle(corner + 1, corner + row + 1, corner + row);
                }
            }
        }
        return isEmpty ? null : sketch.Build(material);

        float HeightAt(float x, float z, out float distance) => map.SurfaceAt(new(x, z)) + OffsetAt(x, z, out distance);
    }

    private static Color PaintOf(float offset, float distance) =>
        distance > HalfWidth + Slope * 0.7f ? Bank : Bank.Lerp(Side, Mathf.Clamp(-offset * 4, 0, 1)).Lerp(Floor, Mathf.SmoothStep(0.3f, 1.2f, -offset));

    private bool IsNear(int x, int z)
    {
        for (var cz = z - 2; cz <= z + 2; cz++)
            for (var cx = x - 2; cx <= x + 2; cx++)
                if (_depths.ContainsKey((cx, cz))) return true;
        return false;
    }
}
