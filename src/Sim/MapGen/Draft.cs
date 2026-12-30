using System.Numerics;

namespace Bounding.Sim;

/// <summary>A place where people live, with the radius its houses keep to.</summary>
internal sealed record Site(Vector2 Centre, float Radius, PlaceKind Kind, PlaceSide Side);

internal enum PlaceKind
{
    Farm,
    Village,
    Town,
}

/// <summary>Whether a place lies on the main road to the north or south border.</summary>
internal enum PlaceSide
{
    Elsewhere,
    North,
    South,
}

/// <summary>A map in the making: what the steps of the generator pass on to each other.</summary>
internal sealed class Draft
{
    private const float FarAway = 1000;

    private readonly Terrain[] _ground;
    private readonly float[] _roadDistance;
    private readonly float[] _waterDistance;
    private readonly bool[] _isYard;

    public Draft(MapSettings settings, uint seed) : this((int)settings.Size, seed) => Settings = settings;

    /// <summary>For a map that is laid out by hand instead of from settings.</summary>
    public Draft(int size, uint seed)
    {
        Seed = seed;
        Size = size;
        _ground = new Terrain[Size * Size];
        Heights = new float[(Size + 1) * (Size + 1)];
        _roadDistance = new float[Size * Size];
        _waterDistance = new float[(Size + 1) * (Size + 1)];
        _isYard = new bool[Size * Size];
        Array.Fill(_roadDistance, FarAway);
        Array.Fill(_waterDistance, FarAway);
    }

    public MapSettings Settings { get; } = MapSettings.Default;

    /// <summary>The seed of this attempt.</summary>
    public uint Seed { get; }
    public int Size { get; }

    /// <summary>Of the corners of the cells.</summary>
    public float[] Heights { get; }
    public float WaterLevel { get; set; }
    public Scenery Scenery { get; set; }
    public List<CoveredArea> Covers { get; } = [];

    public List<Site> Sites { get; } = [];
    public List<Building> Buildings { get; } = [];
    public List<Bridge> Bridges { get; } = [];

    public Terrain this[int x, int z]
    {
        get => _ground[z * Size + x];
        set => _ground[z * Size + x] = value;
    }

    public bool Contains(int x, int z) => x >= 0 && z >= 0 && x < Size && z < Size;
    public ref float Height(int x, int z) => ref Heights[z * (Size + 1) + x];

    public float HeightAt(Vector2 p) =>
        Height(Math.Clamp((int)(p.X + 0.5f), 0, Size), Math.Clamp((int)(p.Y + 0.5f), 0, Size));

    /// <summary>Metres to the edge of the nearest road, 0 on it. Exact up to about 12 m.</summary>
    public ref float RoadDistance(int x, int z) => ref _roadDistance[z * Size + x];

    /// <summary>Metres from the corner of a cell to the middle of the nearest river or stream.</summary>
    public ref float WaterDistance(int x, int z) => ref _waterDistance[z * (Size + 1) + x];

    /// <summary>True on the ground that a wall or hedge encloses for a house. The generator marks it, a map made by hand does not.</summary>
    public ref bool IsYard(int x, int z) => ref _isYard[z * Size + x];

    /// <summary>Like <see cref="WaterDistance"/>, for places between the corners and outside of the map.</summary>
    public float WaterDistanceAt(Vector2 p) =>
        WaterDistance(Math.Clamp((int)(p.X + 0.5f), 0, Size), Math.Clamp((int)(p.Y + 0.5f), 0, Size));

    /// <summary>0 deep inside a settlement, 1 at its edge, more outside.</summary>
    public float SettlementDistance(float x, float z)
    {
        var nearest = FarAway;
        foreach (var site in Sites) nearest = MathF.Min(nearest, Vector2.Distance(site.Centre, new Vector2(x, z)) / site.Radius);
        return nearest;
    }

    public bool IsOpen(int x, int z) => Contains(x, z) && this[x, z] is Terrain.Grass or Terrain.Field;

    /// <summary>True when nothing but grass lies in the rectangle.</summary>
    public bool IsFree(int x, int z, int width, int depth)
    {
        if (x < 0 || z < 0 || x + width > Size || z + depth > Size) return false;
        for (var cz = z; cz < z + depth; cz++)
            for (var cx = x; cx < x + width; cx++)
                if (this[cx, cz] != Terrain.Grass) return false;
        return true;
    }

    /// <summary>True when the terrain lies in one of the cells up to the given number of steps away.</summary>
    public bool IsNear(int x, int z, int reach, Terrain terrain)
    {
        for (var cz = Math.Max(0, z - reach); cz <= Math.Min(Size - 1, z + reach); cz++)
            for (var cx = Math.Max(0, x - reach); cx <= Math.Min(Size - 1, x + reach); cx++)
                if (this[cx, cz] == terrain) return true;
        return false;
    }

    /// <summary>Every house stands on level ground that runs out into the slope around it.</summary>
    public void LevelBuildings()
    {
        const int fringe = 5;
        var levels = new List<float>();
        var isLevel = new bool[Heights.Length];
        foreach (var house in Buildings)
        {
            var sum = 0f;
            for (var z = house.Z; z <= house.Z + house.Depth; z++)
                for (var x = house.X; x <= house.X + house.Width; x++)
                    sum += Height(x, z);
            levels.Add(sum / ((house.Width + 1) * (house.Depth + 1)));
        }
        for (var i = 0; i < levels.Count; i++)
        {
            var house = Buildings[i];
            for (var z = house.Z; z <= house.Z + house.Depth; z++)
            {
                for (var x = house.X; x <= house.X + house.Width; x++)
                {
                    Height(x, z) = levels[i];
                    isLevel[z * (Size + 1) + x] = true;
                }
            }
        }
        for (var i = 0; i < levels.Count; i++)
        {
            var house = Buildings[i];
            for (var z = Math.Max(0, house.Z - fringe); z <= Math.Min(Size, house.Z + house.Depth + fringe); z++)
            {
                for (var x = Math.Max(0, house.X - fringe); x <= Math.Min(Size, house.X + house.Width + fringe); x++)
                {
                    if (isLevel[z * (Size + 1) + x]) continue;
                    var dx = Math.Max(Math.Max(house.X - x, x - house.X - house.Width), 0);
                    var dz = Math.Max(Math.Max(house.Z - z, z - house.Z - house.Depth), 0);
                    var share = MathF.Max(0, 1 - (Math.Max(dx, dz) - 1) / (float)fringe);
                    Height(x, z) += (levels[i] - Height(x, z)) * share;
                }
            }
        }
    }

    /// <summary>Plants on open ground, but keeps roads and doors clear and leaves room between the trunks.</summary>
    public void Plant(int x, int z, Terrain plant)
    {
        if (!IsOpen(x, z) || RoadDistance(x, z) < 1.2f || IsNear(x, z, 2, Terrain.Building)) return;
        if (plant == Terrain.Tree && (IsNear(x, z, 1, Terrain.Tree) || IsNear(x, z, 1, Terrain.LowWall))) return;
        this[x, z] = plant;
    }

    /// <summary>In the draft the whole house counts as built up; its rooms are laid out with the finished map.</summary>
    public void Put(Building building)
    {
        Buildings.Add(building);
        for (var z = building.Z; z < building.Z + building.Depth; z++)
            for (var x = building.X; x < building.X + building.Width; x++)
                this[x, z] = Terrain.Building;
    }

    /// <summary>Writes the finished draft down as a map.</summary>
    public GameMap ToMap()
    {
        var map = new GameMap(Size, Size) { WaterLevel = WaterLevel, Scenery = Scenery, Covers = [.. Covers] };
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, Height(x, z));
        for (var z = 0; z < Size; z++)
            for (var x = 0; x < Size; x++)
                if (this[x, z] is not (Terrain.Grass or Terrain.Building)) map.Set(x, z, this[x, z]);
        foreach (var building in Buildings) map.AddBuilding(building);
        map.Bridges.AddRange(Bridges);
        return map;
    }
}
