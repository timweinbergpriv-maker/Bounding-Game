using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>What is drawn of a thing until the camera is that many metres away.</summary>
public readonly record struct Detail(Mesh Mesh, float Until, bool CastsShadow = true);

/// <summary>What stands in one square, in the layout of a MultiMesh, and everything that draws it.</summary>
public sealed record Tile((int X, int Z) Square, float[] Buffer, MultiMesh[] Shown);

/// <summary>
/// Things that can be taken away one by one. It remembers where they stand: asking a MultiMesh for its places
/// makes the game wait for the graphics card, each time for as long as a whole picture takes.
/// </summary>
public sealed class Standing(float tileSize)
{
    private const int Size = 12, SizeWithColor = 16;

    private readonly Dictionary<(int, int), List<Tile>> _tiles = [];

    public float TileSize => tileSize;

    public void Add(IEnumerable<Tile> tiles)
    {
        foreach (var tile in tiles)
        {
            if (!_tiles.TryGetValue(tile.Square, out var known)) _tiles[tile.Square] = known = [];
            known.Add(tile);
        }
    }

    /// <summary>Takes away everything that stands on the cell. Returns how many there were.</summary>
    public int Remove(int x, int z)
    {
        if (!_tiles.TryGetValue((Mathf.FloorToInt(x / tileSize), Mathf.FloorToInt(z / tileSize)), out var tiles)) return 0;
        var removed = 0;
        foreach (var tile in tiles)
        {
            var buffer = tile.Buffer;
            var size = tile.Shown[0].UseColors ? SizeWithColor : Size;
            var isChanged = false;
            for (var i = 0; i < buffer.Length; i += size)
            {
                // The origin is the last value of each row. Without a size there is nothing to see.
                if (buffer[i + 5] == 0 || Mathf.FloorToInt(buffer[i + 3]) != x || Mathf.FloorToInt(buffer[i + 11]) != z) continue;
                for (var row = 0; row < 3; row++) buffer.AsSpan(i + row * 4, 3).Clear();
                isChanged = true;
                removed++;
            }
            if (!isChanged) continue;
            foreach (var many in tile.Shown) many.Buffer = buffer;
        }
        return removed;
    }
}

/// <summary>Draws one mesh at many places at once.</summary>
public static class Scatter
{
    /// <summary>
    /// So many times farther than usual everything keeps its fine detail. For scenes whose camera is close to the ground, set before
    /// the landscape is built. In a battle it stays at one.
    /// </summary>
    public static float Closeness { get; set; } = 1;

    /// <summary>
    /// Splits the places into square tiles. What is out of the picture is then skipped, and tiles far
    /// away take a simpler mesh or none. The details run from near to far. Returns what has been drawn, for <see cref="Standing"/>.
    /// </summary>
    public static List<Tile> InTiles(
        Node3D parent, IReadOnlyList<Transform3D> places, IReadOnlyList<Color>? colors, float tileSize, params Detail[] details)
    {
        var tiles = new Dictionary<(int, int), List<int>>();
        for (var i = 0; i < places.Count; i++)
        {
            var key = (Mathf.FloorToInt(places[i].Origin.X / tileSize), Mathf.FloorToInt(places[i].Origin.Z / tileSize));
            if (!tiles.TryGetValue(key, out var tile)) tiles[key] = tile = [];
            tile.Add(i);
        }
        var drawn = new List<Tile>();
        foreach (var (square, tile) in tiles)
        {
            var shown = new List<MultiMesh>();
            var buffer = Write(tile, places, colors);
            var from = 0f;
            foreach (var detail in details)
            {
                var many = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    UseColors = colors is not null,
                    Mesh = detail.Mesh,
                    InstanceCount = tile.Count,
                    Buffer = buffer,
                };
                shown.Add(many);
                parent.AddChild(new MultiMeshInstance3D
                {
                    Multimesh = many,
                    VisibilityRangeBegin = from,
                    VisibilityRangeEnd = float.IsFinite(detail.Until) ? detail.Until * Closeness : 0,
                    CastShadow = detail.CastsShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                });
                from = detail.Until * Closeness;
            }
            drawn.Add(new Tile(square, buffer, [.. shown]));
        }
        return drawn;
    }

    /// <summary>The memory layout of a MultiMesh: three rows of the transform, then the colour.</summary>
    private static float[] Write(IReadOnlyList<int> tile, IReadOnlyList<Transform3D> places, IReadOnlyList<Color>? colors)
    {
        var size = colors is null ? 12 : 16;
        var buffer = new float[tile.Count * size];
        for (var i = 0; i < tile.Count; i++)
        {
            var (basis, origin) = (places[tile[i]].Basis, places[tile[i]].Origin);
            var slot = buffer.AsSpan(i * size, size);
            for (var row = 0; row < 3; row++)
            {
                slot[row * 4] = basis.X[row];
                slot[row * 4 + 1] = basis.Y[row];
                slot[row * 4 + 2] = basis.Z[row];
                slot[row * 4 + 3] = origin[row];
            }
            if (colors is null) continue;
            var color = colors[tile[i]];
            (slot[12], slot[13], slot[14], slot[15]) = (color.R, color.G, color.B, color.A);
        }
        return buffer;
    }
}