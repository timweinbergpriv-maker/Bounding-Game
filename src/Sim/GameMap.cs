using System.Numerics;

namespace Bounding.Sim;

public enum Terrain : byte
{
    Grass,
    Field,
    Road,
    LowWall,
    Hedge,
    Tree,
    Building,

    /// <summary>A river, too deep to wade: only a bridge leads across.</summary>
    Water,

    /// <summary>A stream: slow going, and no cover at all.</summary>
    Shallows,
}

/// <summary>Axis-aligned building footprint in cells.</summary>
public readonly record struct Building(int X, int Z, int Width, int Depth, float Height);

/// <summary>
/// A straight bridge with a parapet on both sides, in cells. On the map it is road and low wall,
/// raised to <see cref="DeckHeight"/>; the list tells the view where water flows below.
/// </summary>
public readonly record struct Bridge(int X, int Z, int Width, int Depth)
{
    public const int DeckWidth = 5;

    /// <summary>Of the deck above the water.</summary>
    public const float DeckHeight = 1.1f;

    public Vector2 Centre => new(X + Width / 2f, Z + Depth / 2f);
    public bool RunsAlongX => Depth == DeckWidth + 2;
}

/// <summary>
/// The battlefield as a grid of 1 m cells. Positions are metres: X runs east, Y of a
/// <see cref="Vector2"/> runs south (the view maps it to the 3D Z axis).
/// </summary>
public sealed class GameMap
{
    private static readonly TerrainValues[] TerrainTable =
        [.. Enum.GetValues<Terrain>().Select(terrain => Balance.Default.Terrain[terrain])];

    private readonly Terrain[] _terrain;
    private readonly float[] _heights;
    private readonly float[] _obstacleHeights;
    private readonly float[] _tops;
    [NotSaved] private int[]? _regions;
    [NotSaved] private int[]? _sides;

    public GameMap(int width, int depth)
    {
        Width = width;
        Depth = depth;
        _terrain = new Terrain[width * depth];
        _heights = new float[(width + 1) * (depth + 1)];
        _obstacleHeights = new float[width * depth];
        _tops = new float[width * depth];
    }

    /// <summary>Raised with the cell when something is built or destroyed there.</summary>
    [field: NotSaved]
    public event Action<int, int>? Changed;

    public int Width { get; }
    public int Depth { get; }
    public List<Building> Buildings { get; } = [];
    public List<Bridge> Bridges { get; } = [];
    public List<Vector2> CapturePoints { get; } = [];

    /// <summary>In fog or rain, the distance in metres at which a man can no longer be made out. Without end in clear air.</summary>
    public float Sight { get; init; } = float.PositiveInfinity;

    /// <summary>Height of the surface wherever there is water.</summary>
    public float WaterLevel { get; init; }

    public int Index(int x, int z) => z * Width + x;
    public bool Contains(int x, int z) => x >= 0 && z >= 0 && x < Width && z < Depth;
    public Terrain this[int x, int z] => _terrain[Index(x, z)];
    public Terrain TerrainAt(Vector2 p) => this[Math.Clamp((int)p.X, 0, Width - 1), Math.Clamp((int)p.Y, 0, Depth - 1)];
    public static TerrainValues Values(Terrain terrain) => TerrainTable[(int)terrain];
    public bool IsPassable(int x, int z) => Contains(x, z) && Values(this[x, z]).Passable;
    public bool IsPassable(Vector2 p) => IsPassable((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));

    /// <summary>True for what can be climbed over but is no place to stand or run through.</summary>
    public bool IsBarrier(int x, int z) => Values(this[x, z]) is { Passable: true, Height: > 0.5f };

    public bool IsBarrier(Vector2 p) => IsBarrier(Math.Clamp((int)p.X, 0, Width - 1), Math.Clamp((int)p.Y, 0, Depth - 1));
    public Vector2 Centre(int index) => new(index % Width + 0.5f, index / Width + 0.5f);

    public int CellOf(Vector2 p) =>
        Index(Math.Clamp((int)p.X, 0, Width - 1), Math.Clamp((int)p.Y, 0, Depth - 1));

    /// <summary>Height of what stands on the cell, above the ground.</summary>
    public float ObstacleHeight(int x, int z) => _obstacleHeights[Index(x, z)];

    /// <summary>Nothing in the cell reaches higher than this: its highest corner plus what stands on it.</summary>
    public float TopOf(int x, int z) => _tops[Index(x, z)];

    public void Set(int x, int z, Terrain terrain) => Set(x, z, terrain, Values(terrain).Height);

    /// <summary>Puts something on the cell that is as high as given, such as a building that is still growing.</summary>
    public void Set(int x, int z, Terrain terrain, float height)
    {
        if (!Contains(x, z)) return;
        _terrain[Index(x, z)] = terrain;
        _obstacleHeights[Index(x, z)] = height;
        MeasureTop(x, z);
        _regions = _sides = null;
        Changed?.Invoke(x, z);
    }

    public void Fill(int x, int z, int width, int depth, Terrain terrain)
    {
        for (var cz = z; cz < z + depth; cz++)
            for (var cx = x; cx < x + width; cx++)
                Set(cx, cz, terrain);
    }

    public void AddBuilding(Building building)
    {
        Buildings.Add(building);
        for (var z = building.Z; z < building.Z + building.Depth; z++)
            for (var x = building.X; x < building.X + building.Width; x++)
                Set(x, z, Terrain.Building, building.Height);
    }

    public void SetVertexHeight(int x, int z, float height)
    {
        _heights[z * (Width + 1) + x] = height;
        for (var cz = z - 1; cz <= z; cz++)
            for (var cx = x - 1; cx <= x; cx++)
                if (Contains(cx, cz)) MeasureTop(cx, cz);
    }

    private void MeasureTop(int x, int z) => _tops[Index(x, z)] = _obstacleHeights[Index(x, z)]
        + MathF.Max(MathF.Max(VertexHeight(x, z), VertexHeight(x + 1, z)), MathF.Max(VertexHeight(x, z + 1), VertexHeight(x + 1, z + 1)));

    public float VertexHeight(int x, int z) => _heights[z * (Width + 1) + x];

    /// <summary>Ground height, interpolated between the corners of the cell.</summary>
    public float HeightAt(Vector2 p)
    {
        var x = Math.Clamp(p.X, 0, Width - 0.001f);
        var z = Math.Clamp(p.Y, 0, Depth - 0.001f);
        int ix = (int)x, iz = (int)z;
        float fx = x - ix, fz = z - iz;
        var north = VertexHeight(ix, iz) * (1 - fx) + VertexHeight(ix + 1, iz) * fx;
        var south = VertexHeight(ix, iz + 1) * (1 - fx) + VertexHeight(ix + 1, iz + 1) * fx;
        return north * (1 - fz) + south * fz;
    }

    /// <summary>True when a soldier can walk from one cell to the other at all.</summary>
    public bool AreConnected(int cellA, int cellB)
    {
        var regions = _regions ??= BuildRegions();
        return regions[cellA] != 0 && regions[cellA] == regions[cellB];
    }

    /// <summary>
    /// True when a soldier can walk from one cell to the other without crossing a bridge. What lies
    /// just across a river is near as the crow flies, but a long way off. A bridge belongs to both sides.
    /// </summary>
    public bool AreOnOneSide(int cellA, int cellB)
    {
        if (!AreConnected(cellA, cellB)) return false;
        if (Bridges.Count == 0) return true;
        var sides = _sides ??= BuildRegions(withBridges: false);
        return sides[cellA] == sides[cellB] || sides[cellA] == 0 || sides[cellB] == 0;
    }

    private int[] BuildRegions(bool withBridges = true)
    {
        var regions = new int[_terrain.Length];
        var open = new Queue<int>();
        var next = 0;
        for (var start = 0; start < regions.Length; start++)
        {
            if (regions[start] != 0 || !IsOpen(start % Width, start / Width)) continue;
            regions[start] = ++next;
            open.Enqueue(start);
            while (open.TryDequeue(out var cell))
            {
                int x = cell % Width, z = cell / Width;
                Visit(x - 1, z);
                Visit(x + 1, z);
                Visit(x, z - 1);
                Visit(x, z + 1);
            }
        }
        return regions;

        bool IsOpen(int x, int z) => IsPassable(x, z) && (withBridges || !Bridges.Exists(bridge =>
            x >= bridge.X && z >= bridge.Z && x < bridge.X + bridge.Width && z < bridge.Z + bridge.Depth));

        void Visit(int x, int z)
        {
            if (!IsOpen(x, z) || regions[Index(x, z)] != 0) return;
            regions[Index(x, z)] = next;
            open.Enqueue(Index(x, z));
        }
    }
}
