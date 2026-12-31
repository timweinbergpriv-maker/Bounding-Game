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

    /// <summary>The wall of a house, or all of a house that cannot be entered.</summary>
    Building,

    /// <summary>A river, too deep to wade: only a bridge leads across.</summary>
    Water,

    /// <summary>A stream: slow going, and no cover at all.</summary>
    Shallows,

    /// <summary>The inside of a house.</summary>
    Floor,

    /// <summary>A doorway in a wall.</summary>
    Door,

    /// <summary>A window on the ground floor. A man can stand at it, but only gets there from inside.</summary>
    Window,

    Sandbags,

    /// <summary>A hole blown into the wall of a house that still stands.</summary>
    Breach,

    /// <summary>What is left of a house or a wall: slow going, and cover for a man who lies down.</summary>
    Rubble,

    /// <summary>A piece of house wall that still stands in the rubble, about as high as a garden wall.</summary>
    Stump,

    FallenTree,

    /// <summary>Coils of barbed wire. One sees and shoots through it, but getting across takes time.</summary>
    Wire,

    /// <summary>A steel hedgehog: men climb past it, no vehicle gets by.</summary>
    TankTrap,

    /// <summary>The stairs in a house. Nobody walks through below them; the way up leads over them.</summary>
    Stairs,
}

/// <summary>What a mine is laid against. Men do not set off one that is meant for vehicles.</summary>
public enum MineKind : byte
{
    Men,
    Vehicles,
}

public enum OpeningKind : byte
{
    Door,
    Window,

    /// <summary>A hole blown into the wall, from the floor up.</summary>
    Breach,
}

/// <summary>A door, window or hole: the wall cell it is in and the storey, counted from 0.</summary>
public readonly record struct Opening(int X, int Z, OpeningKind Kind, int Storey = 0);

/// <summary>
/// A house: its footprint in cells and the height of its walls. Without openings it is a solid
/// block. With them, the outer ring of cells is the wall and the rest can be entered.
/// </summary>
public sealed record Building(int X, int Z, int Width, int Depth, float Height)
{
    /// <summary>From one floor to the next.</summary>
    public const float StoreyHeight = 3;

    public const float DoorTop = 2;
    public const float WindowSill = 0.9f;
    public const float WindowTop = 2.1f;
    public const float BreachTop = 2.4f;

    /// <summary>How far the walls of a house with a roof to walk on stand above that roof.</summary>
    public const float ParapetHeight = 0.9f;

    private const float DamagedFrom = 0.08f;
    private const float ShatteredFrom = 0.5f;

    [field: IfMissing(HouseLook.Farmhouse)]
    public HouseLook Look { get; init; }

    /// <summary>1 or 2.</summary>
    public int Storeys { get; init; } = 1;

    /// <summary>The way to the upper floor. Null in a house without one, and in those of matches saved before there were any.</summary>
    public Stairs? Stairs { get; init; }

    /// <summary>
    /// True where the upper floor is the flat roof itself. Nothing is over it, the outer walls go on
    /// as a parapet, with a place to fire from over every window below, and the walls between the rooms end under it.
    /// </summary>
    [field: IfMissing(false)]
    public bool HasTerrace { get; init; }

    /// <summary>How high the wall in a cell stands above the ground floor.</summary>
    internal float WallTopAt(int x, int z) => HasTerrace && Outward(x, z) == (0, 0) ? StoreyHeight : Height;

    /// <summary>What a cell of the upper floor is to somebody who walks there: a floor, a doorway, a window to stand at, or closed.</summary>
    public Terrain UpstairsAt(int x, int z)
    {
        if (Stairs is not { } stairs || !Contains(x, z)) return Terrain.Building;
        var (outX, outZ) = Outward(x, z);
        if (!IsWall(x, z) || HasTerrace && (outX, outZ) == (0, 0)) return stairs.Covers(x, z) ? Terrain.Stairs : Terrain.Floor;
        foreach (var opening in Openings)
        {
            if ((opening.X, opening.Z) != (x, z)) continue;
            // Doors and holes in the walls between rooms are the same upstairs.
            if ((outX, outZ) == (0, 0)) return Terrain.Door;
            if (opening is { Storey: 1, Kind: OpeningKind.Window } && !stairs.Covers(x - outX, z - outZ)) return Terrain.Window;
        }
        return Terrain.Building;
    }

    /// <summary>The cells of every room of the upper floor.</summary>
    internal (int X, int Z)[][] UpperRooms()
    {
        var left = new HashSet<(int X, int Z)>();
        for (var z = Z; z < Z + Depth; z++)
            for (var x = X; x < X + Width; x++)
                if (UpstairsAt(x, z) == Terrain.Floor) left.Add((x, z));
        var rooms = new List<(int X, int Z)[]>();
        while (left.Count > 0)
        {
            var first = left.MinBy(cell => (cell.Z, cell.X));
            var room = new List<(int X, int Z)> { first };
            left.Remove(first);
            for (var i = 0; i < room.Count; i++)
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    if (left.Remove((room[i].X + dx, room[i].Z + dz))) room.Add((room[i].X + dx, room[i].Z + dz));
            rooms.Add([.. room]);
        }
        return [.. rooms];
    }

    /// <summary>False where no step leads from one cell of the upper floor to the next. Windows are reached from the room behind them.</summary>
    public bool CanStepUpstairs(Vector2 from, Vector2 to)
    {
        int fromX = (int)MathF.Floor(from.X), fromZ = (int)MathF.Floor(from.Y), toX = (int)MathF.Floor(to.X), toZ = (int)MathF.Floor(to.Y);
        var goal = UpstairsAt(toX, toZ);
        if (goal is Terrain.Building or Terrain.Stairs) return false;
        if (fromX == toX && fromZ == toZ) return true;
        var start = UpstairsAt(fromX, fromZ);
        return (start != Terrain.Window || goal == Terrain.Floor) && (goal != Terrain.Window || start == Terrain.Floor);
    }

    public Opening[] Openings { get; internal set; } = [];

    /// <summary>Cells of walls between rooms, the same on every storey. Their doors are openings.</summary>
    public (int X, int Z)[] InnerWalls { get; init; } = [];

    /// <summary>Height of the ground floor. The ground under an enterable house is level.</summary>
    public float Floor { get; internal set; }

    /// <summary>The cells of every room on the ground floor.</summary>
    public (int X, int Z)[][] Rooms { get; internal set; } = [];

    /// <summary>From 0 for a sound house to 1 for one that has fallen in.</summary>
    public float Damage { get; internal set; }

    public HouseCondition Condition => ConditionAt(Damage);

    public static HouseCondition ConditionAt(float damage) =>
        damage >= 1 ? HouseCondition.Ruin
        : damage >= ShatteredFrom ? HouseCondition.Shattered
        : damage >= DamagedFrom ? HouseCondition.Damaged
        : HouseCondition.Intact;

    public bool IsEnterable => Openings.Length > 0 && Condition != HouseCondition.Ruin;

    /// <summary>Two houses are the same when they are built the same, not when they are the same object.</summary>
    public bool Equals(Building? other) =>
        other is not null && (X, Z, Width, Depth, Height, Storeys, Damage) == (other.X, other.Z, other.Width, other.Depth, other.Height, other.Storeys, other.Damage)
        && Openings.SequenceEqual(other.Openings) && InnerWalls.SequenceEqual(other.InnerWalls);

    public override int GetHashCode() => HashCode.Combine(X, Z, Width, Depth, Height, Storeys, Openings.Length);
    public bool Contains(int x, int z) => x >= X && z >= Z && x < X + Width && z < Z + Depth;
    public bool Contains(Vector2 p) => Contains((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));

    /// <summary>True for the outer ring and the walls between rooms, whatever openings they have.</summary>
    public bool IsWall(int x, int z) =>
        x == X || z == Z || x == X + Width - 1 || z == Z + Depth - 1 || InnerWalls.Contains((x, z));

    /// <summary>The way out of a cell in the outer wall, or (0, 0) for a cell that is not in it.</summary>
    public (int X, int Z) Outward(int x, int z) =>
        x == X ? (-1, 0) : x == X + Width - 1 ? (1, 0) : z == Z ? (0, -1) : z == Z + Depth - 1 ? (0, 1) : (0, 0);

    /// <summary>
    /// What a cell turns into when the house falls in. Corners stand longest, and here and there a
    /// piece of the outer wall. It follows from the place alone, so that everyone sees the same ruin.
    /// </summary>
    public Terrain RemainsAt(int x, int z)
    {
        if (Outward(x, z) == (0, 0)) return Terrain.Rubble;
        var isCorner = (x == X || x == X + Width - 1) && (z == Z || z == Z + Depth - 1);
        return isCorner || (uint)(x / 2 * 73856093 ^ z / 2 * 19349663) % 100 < 45 ? Terrain.Stump : Terrain.Rubble;
    }

    /// <summary>Lower and upper edge of an opening of this house above its ground floor. Over the parapet of a roof nothing is in the way.</summary>
    public (float Bottom, float Top) GapOf(Opening opening) =>
        HasTerrace && opening.Storey > 0 ? (StoreyHeight + ParapetHeight, StoreyHeight + 100) : Gap(opening);

    /// <summary>Lower and upper edge of an opening above the ground floor.</summary>
    public static (float Bottom, float Top) Gap(Opening opening)
    {
        var floor = opening.Storey * StoreyHeight;
        return opening.Kind switch
        {
            OpeningKind.Door => (floor, floor + DoorTop),
            OpeningKind.Breach => (floor, floor + BreachTop),
            _ => (floor + WindowSill, floor + WindowTop),
        };
    }
}

/// <summary>
/// A straight bridge with a parapet on both sides, in cells. On the map it is road and low wall,
/// raised to <see cref="DeckHeight"/>; the list tells the view where water flows below.
/// </summary>
public readonly record struct Bridge(int X, int Z, int Width, int Depth)
{
    public const int DeckWidth = 5;

    /// <summary>So much of either end stays on the bank when it is blown up.</summary>
    public const int EndLength = 4;

    /// <summary>Of the deck above the water.</summary>
    public const float DeckHeight = 1.1f;

    public Vector2 Centre => new(X + Width / 2f, Z + Depth / 2f);
    public bool RunsAlongX => Depth == DeckWidth + 2;

    /// <summary>The middle of the road where it comes onto the bridge, on the first or the last bank.</summary>
    public Vector2 End(bool isLast) => RunsAlongX ? new(isLast ? X + Width - 0.5f : X + 0.5f, Centre.Y) : new(Centre.X, isLast ? Z + Depth - 0.5f : Z + 0.5f);

    public float DistanceTo(Vector2 place) => Vector2.Distance(place, Vector2.Clamp(place, new(X, Z), new(X + Width, Z + Depth)));

    /// <summary>Metres to the part between the banks, which falls when the bridge is blown up.</summary>
    public float DistanceToSpan(Vector2 place)
    {
        var bank = RunsAlongX ? new Vector2(EndLength, 0) : new Vector2(0, EndLength);
        return Vector2.Distance(place, Vector2.Clamp(place, new Vector2(X, Z) + bank, new Vector2(X + Width, Z + Depth) - bank));
    }

    public bool IsOnSpan(Vector2 place) => DistanceToSpan(place) <= 0;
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
    private readonly Building?[] _houses;
    private readonly (float Bottom, float Top)[]?[] _gaps;
    private readonly float[] _dug;

    /// <summary>Which players know of a mine in the cell: a bit for each, those against vehicles four further up.</summary>
    [IfMissing(From = nameof(NoMines))] private readonly byte[] _mines;

    /// <summary>The cells that were road when the match began, or null before that.</summary>
    [IfMissing] private int[]? _roads;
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
        _houses = new Building?[width * depth];
        _gaps = new (float, float)[]?[width * depth];
        _dug = new float[width * depth];
        _mines = new byte[width * depth];
    }

    /// <summary>Raised with the cell when something is built or destroyed there.</summary>
    [field: NotSaved]
    public event Action<int, int>? Changed;

    /// <summary>Everything about one cell that can change during a match.</summary>
    internal readonly record struct CellState(Terrain Terrain, float ObstacleHeight, float Top, float Dug, byte Mines, bool HasHouse, (float Bottom, float Top)[]? Gaps, Vector4 Corners);

    internal CellState Read(int cell) => new(_terrain[cell], _obstacleHeights[cell], _tops[cell], _dug[cell], _mines[cell], _houses[cell] is not null, _gaps[cell],
        new(VertexHeight(cell % Width, cell / Width), VertexHeight(cell % Width + 1, cell / Width), VertexHeight(cell % Width, cell / Width + 1), VertexHeight(cell % Width + 1, cell / Width + 1)));

    /// <summary>Brings a cell of a copy up to the state of the original. No house comes up during a match, they only go.</summary>
    internal void Write(int cell, CellState state)
    {
        if (GroundOf(_terrain[cell]) != GroundOf(state.Terrain)) _regions = _sides = null;
        (_terrain[cell], _obstacleHeights[cell], _tops[cell], _dug[cell], _mines[cell], _gaps[cell])
            = (state.Terrain, state.ObstacleHeight, state.Top, state.Dug, state.Mines, state.Gaps);
        if (!state.HasHouse) _houses[cell] = null;
        // Only bridges change them, when they fall and when they are mended.
        var corner = cell / Width * (Width + 1) + cell % Width;
        (_heights[corner], _heights[corner + 1], _heights[corner + Width + 1], _heights[corner + Width + 2]) = (state.Corners.X, state.Corners.Y, state.Corners.Z, state.Corners.W);
        Changed?.Invoke(cell % Width, cell / Width);
    }

    /// <summary>A map of its own in the same state, with its own houses.</summary>
    internal GameMap Copy()
    {
        var copy = new GameMap(Width, Depth) { Conditions = Conditions, Weather = Weather, Sight = Sight, WaterLevel = WaterLevel, Scenery = Scenery, Covers = Covers, _roads = _roads };
        var houses = new Dictionary<Building, Building>(ReferenceEqualityComparer.Instance);
        foreach (var house in Buildings) copy.Buildings.Add(houses[house] = house with { });
        copy.Bridges.AddRange(Bridges);
        copy.CapturePoints.AddRange(CapturePoints);
        _terrain.CopyTo(copy._terrain, 0);
        _heights.CopyTo(copy._heights, 0);
        _obstacleHeights.CopyTo(copy._obstacleHeights, 0);
        _tops.CopyTo(copy._tops, 0);
        _gaps.CopyTo(copy._gaps, 0);
        _dug.CopyTo(copy._dug, 0);
        _mines.CopyTo(copy._mines, 0);
        for (var cell = 0; cell < _houses.Length; cell++)
            if (_houses[cell] is { } house) copy._houses[cell] = houses[house];
        return copy;
    }

    public int Width { get; }
    public int Depth { get; }
    public List<Building> Buildings { get; } = [];
    public List<Bridge> Bridges { get; } = [];
    public List<Vector2> CapturePoints { get; } = [];

    /// <summary>In fog or rain, the distance in metres at which a man can no longer be made out. Without end in clear air.</summary>
    public float Sight { get => MathF.Min(field, Weather.Sight); init; } = float.PositiveInfinity;

    /// <summary>Time of day and weather. To be set before a match begins on the map.</summary>
    public Conditions Conditions
    {
        get;
        set => (field, Weather) = (value, new WeatherState(value.Weather));
    }

    /// <summary>The weather just now. It only differs from that of the conditions when these are changing.</summary>
    [field: IfMissing(From = nameof(SteadyWeather))]
    public WeatherState Weather { get; internal set; }

    /// <summary>For a map beside the one the match runs on: what the weather there has become.</summary>
    public void Show(WeatherState weather) => Weather = weather;

    private WeatherState SteadyWeather() => new(Conditions.Weather);

    public Scenery Scenery { get; init; }

    /// <summary>True when snow lies on the ground: on a winter map always, elsewhere when it snows.</summary>
    public bool HasSnow => Scenery == Scenery.Winter || Conditions.Weather == Bounding.Sim.Weather.Snow;

    /// <summary>
    /// True where a man on foot has to wade through snow. On roads it is trodden down, a frozen lake is swept bare by the wind,
    /// and in a hole or trench it has been shovelled out.
    /// </summary>
    public bool IsSnowy(int x, int z) => HasSnow && Contains(x, z) && this[x, z] is Terrain.Grass or Terrain.Field
        && _dug[Index(x, z)] == 0 && !IsCovered(Covering.Ice, x + 0.5f, z + 0.5f);

    /// <summary>How fast a man gets on there, as a share of his speed on open grass.</summary>
    public float SpeedAt(Vector2 p)
    {
        int x = Math.Clamp((int)p.X, 0, Width - 1), z = Math.Clamp((int)p.Y, 0, Depth - 1);
        return Values(this[x, z]).Speed * (IsSnowy(x, z) ? Balance.Default.Movement.SnowSpeed : 1);
    }

    /// <summary>Where cobbles or ice lie on the ground.</summary>
    [field: IfMissing(From = nameof(NoCovers))]
    public CoveredArea[] Covers { get; init; } = [];

    private CoveredArea[] NoCovers() => [];

    public bool IsCovered(Covering covering, float x, float z)
    {
        foreach (var area in Covers)
            if (area.Covering == covering && area.Holds(x, z)) return true;
        return false;
    }

    /// <summary>Height of the surface wherever there is water.</summary>
    public float WaterLevel { get; init; }

    public int Index(int x, int z) => z * Width + x;
    public bool Contains(int x, int z) => x >= 0 && z >= 0 && x < Width && z < Depth;
    public Terrain this[int x, int z] => _terrain[Index(x, z)];
    public Terrain TerrainAt(Vector2 p) => this[Math.Clamp((int)p.X, 0, Width - 1), Math.Clamp((int)p.Y, 0, Depth - 1)];
    public static TerrainValues Values(Terrain terrain) => TerrainTable[(int)terrain];
    public bool IsPassable(int x, int z) => Contains(x, z) && Values(this[x, z]).Passable;
    public bool IsPassable(Vector2 p) => IsPassable((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));

    /// <summary>True for a window a man can stand at.</summary>
    public bool IsPost(int x, int z) => Contains(x, z) && this[x, z] == Terrain.Window;

    /// <summary>
    /// False where no step leads from one cell to its neighbour although both can be stood on:
    /// a window is reached and left through the room behind it.
    /// </summary>
    public bool CanStep(int fromX, int fromZ, int toX, int toZ)
    {
        if (!IsPassable(toX, toZ)) return false;
        if (fromX == toX && fromZ == toZ) return true;
        return (!IsPost(fromX, fromZ) || IsRoom(toX, toZ)) && (!IsPost(toX, toZ) || IsRoom(fromX, fromZ));
    }

    public bool CanStep(Vector2 from, Vector2 to) =>
        CanStep((int)MathF.Floor(from.X), (int)MathF.Floor(from.Y), (int)MathF.Floor(to.X), (int)MathF.Floor(to.Y));

    public bool IsRoom(int x, int z) => Contains(x, z) && this[x, z] == Terrain.Floor;

    /// <summary>True between the walls of a house, also where the stairs are.</summary>
    public bool IsIndoors(int x, int z) => Contains(x, z) && this[x, z] is Terrain.Floor or Terrain.Stairs;

    /// <summary>The enterable house the cell belongs to, with its walls, or null.</summary>
    public Building? HouseAt(int x, int z) => Contains(x, z) ? _houses[Index(x, z)] : null;

    public Building? HouseAt(Vector2 p) => HouseAt((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));

    /// <summary>The place itself, or the nearest one in front of the wall when it lies in a house.</summary>
    public Vector2 Outside(Vector2 p)
    {
        if (HouseAt(p) is not { } house) return p;
        float west = p.X - house.X, east = house.X + house.Width - p.X, north = p.Y - house.Z, south = house.Z + house.Depth - p.Y;
        var least = MathF.Min(MathF.Min(west, east), MathF.Min(north, south));
        return least == west ? new Vector2(house.X - 0.5f, p.Y)
            : least == east ? new Vector2(house.X + house.Width + 0.5f, p.Y)
            : least == north ? new Vector2(p.X, house.Z - 0.5f)
            : new Vector2(p.X, house.Z + house.Depth + 0.5f);
    }

    /// <summary>The openings in a wall cell as heights above the ground floor, or null for none.</summary>
    public (float Bottom, float Top)[]? GapsAt(int x, int z) => _gaps[Index(x, z)];

    /// <summary>How high the cell covers a man behind it: up to the sill of a window, not at all in a doorway.</summary>
    public float CoverHeight(int x, int z)
    {
        var lowest = ObstacleHeight(x, z);
        if (_gaps[Index(x, z)] is { } gaps)
            foreach (var gap in gaps) lowest = MathF.Min(lowest, gap.Bottom);
        return lowest;
    }

    /// <summary>How deep the cell has been dug out, in metres.</summary>
    public float DugAt(int x, int z) => Contains(x, z) ? _dug[Index(x, z)] : 0;

    /// <summary>Digs a hole or a stretch of trench. The ground of the cell then lies that much lower.</summary>
    public void Dig(int x, int z, float depth)
    {
        if (!Contains(x, z) || _dug[Index(x, z)] >= depth) return;
        _dug[Index(x, z)] = depth;
        Changed?.Invoke(x, z);
    }

    /// <summary>The ground is as if nobody had ever dug here.</summary>
    internal void FillIn(int x, int z)
    {
        if (DugAt(x, z) == 0) return;
        _dug[Index(x, z)] = 0;
        Changed?.Invoke(x, z);
    }

    /// <summary>
    /// From now on <see cref="Roads"/> stays as it is, whatever is put on a road. To be called as the match begins: who loads
    /// it or joins later has to find the same roads as the others, also where an obstacle stands on one.
    /// </summary>
    public void KeepRoads() => _roads ??= FindRoads();

    /// <summary>The cells of all roads.</summary>
    internal IReadOnlyList<int> Roads => _roads ?? FindRoads();

    private int[] FindRoads() => [.. Enumerable.Range(0, _terrain.Length).Where(cell => _terrain[cell] == Terrain.Road)];

    /// <summary>True where a spade gets into the ground.</summary>
    public bool CanDig(int x, int z) => Contains(x, z) && this[x, z] is Terrain.Grass or Terrain.Field;

    /// <summary>From now on the player knows of a mine in the cell, or knows that it is gone.</summary>
    public void Mark(int x, int z, MineKind kind, int player, bool isThere)
    {
        var bit = (byte)MineBit(kind, player);
        var marks = (byte)(isThere ? _mines[Index(x, z)] | bit : _mines[Index(x, z)] & ~bit);
        if (marks == _mines[Index(x, z)]) return;
        _mines[Index(x, z)] = marks;
        Changed?.Invoke(x, z);
    }

    private byte[] NoMines() => new byte[Width * Depth];

    public bool IsMineKnown(int cell, MineKind kind, int player) => (_mines[cell] & MineBit(kind, player)) != 0;

    /// <summary>All marks of a cell, to be tested with <see cref="MineBit"/>.</summary>
    internal byte MinesAt(int x, int z) => Contains(x, z) ? _mines[Index(x, z)] : (byte)0;

    internal static int MineBit(MineKind kind, int player) => 1 << (player + (kind == MineKind.Vehicles ? 4 : 0));

    /// <summary>
    /// What no vehicle gets through or over: houses and what still stands of them, water, tank traps and the
    /// parapets of bridges. Everything else it drives over or pushes down.
    /// </summary>
    public bool StopsVehicles(int x, int z)
    {
        if (!Contains(x, z)) return false;
        var terrain = this[x, z];
        return terrain switch
        {
            Terrain.Building or Terrain.Water or Terrain.TankTrap or Terrain.Stump => true,
            Terrain.LowWall => IsOnBridge(x, z),
            _ => _houses[Index(x, z)] is not null,
        };
    }

    /// <summary>Whether a bridge has been blown up, so that only its ends are left on the banks.</summary>
    public bool IsDown(Bridge bridge) => this[(int)bridge.Centre.X, (int)bridge.Centre.Y] == Terrain.Water;

    /// <summary>Drops the part of a bridge that spans the river into the water.</summary>
    public void BringDown(Bridge bridge)
    {
        for (var z = bridge.Z; z < bridge.Z + bridge.Depth; z++)
            for (var x = bridge.X; x < bridge.X + bridge.Width; x++)
                if (IsSpan(bridge, x, z)) Set(x, z, Terrain.Water);
        Raise(bridge, WaterLevel - BrokenDepth);
    }

    /// <summary>Closes the gap in a bridge again, with a deck and parapets as before.</summary>
    public void PutUp(Bridge bridge)
    {
        Raise(bridge, WaterLevel + Bridge.DeckHeight);
        for (var z = bridge.Z; z < bridge.Z + bridge.Depth; z++)
        {
            for (var x = bridge.X; x < bridge.X + bridge.Width; x++)
            {
                if (IsSpan(bridge, x, z)) Set(x, z, SpanAt(bridge, x, z, isDown: false));
            }
        }
    }

    /// <summary>What a cell of the span is while the bridge stands or lies in the river: for whoever draws what a player knows of it.</summary>
    public static Terrain SpanAt(Bridge bridge, int x, int z, bool isDown) => isDown ? Terrain.Water
        : (bridge.RunsAlongX ? z == bridge.Z || z == bridge.Z + bridge.Depth - 1 : x == bridge.X || x == bridge.X + bridge.Width - 1) ? Terrain.LowWall : Terrain.Road;

    private void Raise(Bridge bridge, float height)
    {
        for (var z = bridge.Z; z <= bridge.Z + bridge.Depth; z++)
            for (var x = bridge.X; x <= bridge.X + bridge.Width; x++)
                if (IsSpan(bridge, x, z) && (bridge.RunsAlongX ? IsSpan(bridge, x - 1, z) : IsSpan(bridge, x, z - 1))) SetVertexHeight(x, z, height);
    }

    public IEnumerable<int> CellsOfSpan(Bridge bridge)
    {
        for (var z = bridge.Z; z < bridge.Z + bridge.Depth; z++)
            for (var x = bridge.X; x < bridge.X + bridge.Width; x++)
                if (IsSpan(bridge, x, z)) yield return Index(x, z);
    }

    /// <summary>Whether one would still get from one end of a bridge to the other without it.</summary>
    public bool HasWayAround(Bridge bridge)
    {
        var regions = BuildRegions([bridge]);
        // The ends themselves are closed in this, so the ground right in front of them counts.
        var ahead = bridge.RunsAlongX ? Vector2.UnitX : Vector2.UnitY;
        int first = CellOf(bridge.End(false) - ahead), last = CellOf(bridge.End(true) + ahead);
        return regions[first] != 0 && regions[first] == regions[last];
    }

    private const float BrokenDepth = 1;

    /// <summary>Whether the cell belongs to the part of a bridge that does not rest on a bank.</summary>
    public static bool IsSpan(Bridge bridge, int x, int z)
    {
        var (along, length) = bridge.RunsAlongX ? (x - bridge.X, bridge.Width) : (z - bridge.Z, bridge.Depth);
        return along >= Bridge.EndLength && along < length - Bridge.EndLength;
    }

    private bool IsOnBridge(int x, int z)
    {
        foreach (var bridge in Bridges)
            if (x >= bridge.X && z >= bridge.Z && x < bridge.X + bridge.Width && z < bridge.Z + bridge.Depth) return true;
        return false;
    }

    /// <summary>True for what can be climbed over but is no place to stand or run through.</summary>
    public bool IsBarrier(int x, int z) => this[x, z] == Terrain.Wire || Values(this[x, z]) is { Passable: true, Height: > 0.5f };

    /// <summary>The way out of a door or window in an outer wall, or (0, 0) elsewhere.</summary>
    public (int X, int Z) OutwardOf(int x, int z) =>
        _gaps[Index(x, z)] is null ? (0, 0) : _houses[Index(x, z)]!.Outward(x, z);

    public bool IsBarrier(Vector2 p) => IsBarrier(Math.Clamp((int)p.X, 0, Width - 1), Math.Clamp((int)p.Y, 0, Depth - 1));
    public Vector2 Centre(int index) => new(index % Width + 0.5f, index / Width + 0.5f);

    public int CellOf(Vector2 p) =>
        Index(Math.Clamp((int)p.X, 0, Width - 1), Math.Clamp((int)p.Y, 0, Depth - 1));

    /// <summary>Height of what stands on the cell, above the ground.</summary>
    public float ObstacleHeight(int x, int z) => _obstacleHeights[Index(x, z)];

    /// <summary>How far from the middle of his cell a man stands who is right behind sandbags or a low wall.</summary>
    public const float SnugMetres = 0.25f;

    /// <summary>
    /// The place in the same cell that is right at the sandbags or the wall on that side, or the
    /// place itself when there is none straight ahead. A man in the middle of his cell is too far off to lay his rifle on them.
    /// </summary>
    public Vector2 Snug(Vector2 place, Vector2 towards)
    {
        int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
        if (!Contains(x, z) || towards.LengthSquared() < 0.0001f || DugAt(x, z) > 0) return place;
        var step = Vector2.Normalize(towards);
        bool IsLow(int cx, int cz) => Contains(cx, cz) && this[cx, cz] is Terrain.Sandbags or Terrain.LowWall;
        int stepX = MathF.Abs(step.X) > 0.38f ? MathF.Sign(step.X) : 0, stepZ = MathF.Abs(step.Y) > 0.38f ? MathF.Sign(step.Y) : 0;
        var shift = new Vector2(stepX != 0 && IsLow(x + stepX, z) ? stepX : 0, stepZ != 0 && IsLow(x, z + stepZ) ? stepZ : 0);
        return shift == Vector2.Zero ? place : new Vector2(x + 0.5f, z + 0.5f) + shift * SnugMetres;
    }

    /// <summary>True for a place right at sandbags or a wall, as <see cref="Snug"/> gives it.</summary>
    public bool IsSnug(Vector2 place)
    {
        var middle = new Vector2(MathF.Floor(place.X) + 0.5f, MathF.Floor(place.Y) + 0.5f);
        var off = place - middle;
        if (off.LengthSquared() < 0.0001f) return false;
        var snug = Snug(middle, off);
        return snug != middle && Vector2.DistanceSquared(snug, place) < 0.0001f;
    }

    /// <summary>Nothing in the cell reaches higher than this: its highest corner plus what stands on it.</summary>
    public float TopOf(int x, int z) => _tops[Index(x, z)];

    public void Set(int x, int z, Terrain terrain) => Set(x, z, terrain, Values(terrain).Height);

    /// <summary>Puts something on the cell that is as high as given, such as a building that is still growing.</summary>
    public void Set(int x, int z, Terrain terrain, float height)
    {
        if (!Contains(x, z)) return;
        // A building that only grows or a hedge that is gone closes no way and opens none.
        if (GroundOf(this[x, z]) != GroundOf(terrain)) _regions = _sides = null;
        _terrain[Index(x, z)] = terrain;
        _obstacleHeights[Index(x, z)] = height;
        MeasureTop(x, z);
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
        if (!building.IsEnterable)
        {
            for (var z = building.Z; z < building.Z + building.Depth; z++)
                for (var x = building.X; x < building.X + building.Width; x++)
                    Set(x, z, Terrain.Building, building.Height);
            return;
        }

        Level(building);
        for (var z = building.Z; z < building.Z + building.Depth; z++)
        {
            for (var x = building.X; x < building.X + building.Width; x++)
            {
                if (!Contains(x, z)) continue;
                _houses[Index(x, z)] = building;
                if (building.IsWall(x, z)) Set(x, z, Terrain.Building, building.WallTopAt(x, z));
                else Set(x, z, building.Stairs?.Covers(x, z) == true ? Terrain.Stairs : Terrain.Floor);
            }
        }
        foreach (var group in building.Openings.GroupBy(opening => (opening.X, opening.Z)))
        {
            var (x, z) = group.Key;
            if (!Contains(x, z) || !building.IsWall(x, z)) continue;
            _gaps[Index(x, z)] = [.. group.Select(building.GapOf)];
            var below = group.Where(opening => opening.Storey == 0).Select(opening => (OpeningKind?)opening.Kind).FirstOrDefault();
            // Nobody gets to a window behind the stairs. Eyes and bullets still pass.
            var (outX, outZ) = building.Outward(x, z);
            if (below == OpeningKind.Window && building.Stairs?.Covers(x - outX, z - outZ) == true) continue;
            if (below is { } kind) Set(x, z, kind == OpeningKind.Door ? Terrain.Door : Terrain.Window, building.WallTopAt(x, z));
        }
        building.Rooms = FindRooms(building);
    }

    /// <summary>Turns what stands on the cell into what is left of it after an explosion.</summary>
    public void Wreck(int x, int z)
    {
        if (!Contains(x, z)) return;
        if (_houses[Index(x, z)] is { } house)
        {
            if (house.IsWall(x, z)) Breach(house, x, z);
            return;
        }
        switch (this[x, z])
        {
            case Terrain.LowWall: Set(x, z, Terrain.Rubble); break;
            case Terrain.Hedge: Set(x, z, Terrain.Grass); break;
            case Terrain.Tree: Set(x, z, Terrain.FallenTree); break;
        }
    }

    /// <summary>
    /// Brings a map up to what a player has just seen of the damage. For the map of a guest in a
    /// network match; the one the simulation works with changes by itself.
    /// </summary>
    public void Show(WreckState wreck)
    {
        if (wreck.Kind == WreckKind.Cell)
        {
            if (Contains(wreck.X, wreck.Z) && this[wreck.X, wreck.Z] != Terrain.Breach) Wreck(wreck.X, wreck.Z);
        }
        else if (wreck.Kind == WreckKind.Bridge)
        {
            foreach (var bridge in Bridges.Where(bridge => bridge.X == wreck.X && bridge.Z == wreck.Z))
                if (wreck.Damage >= 1) BringDown(bridge);
                else PutUp(bridge);
        }
        else if (Buildings.Find(house => house.X == wreck.X && house.Z == wreck.Z) is { } house && house.Damage < wreck.Damage)
        {
            if (wreck.Damage >= 1) Collapse(house);
            else house.Damage = wreck.Damage;
        }
    }

    private void Breach(Building house, int x, int z)
    {
        house.Openings = [.. house.Openings.Where(o => (o.X, o.Z) != (x, z) || o.Storey > 0), new Opening(x, z, OpeningKind.Breach)];
        _gaps[Index(x, z)] = [.. house.Openings.Where(o => (o.X, o.Z) == (x, z)).Select(house.GapOf)];
        Set(x, z, Terrain.Breach, house.WallTopAt(x, z));
    }

    /// <summary>The house falls in: from now on its place is open ground full of rubble.</summary>
    public void Collapse(Building house)
    {
        house.Damage = 1;
        for (var z = house.Z; z < house.Z + house.Depth; z++)
            for (var x = house.X; x < house.X + house.Width; x++)
                if (Contains(x, z)) (_houses[Index(x, z)], _gaps[Index(x, z)]) = (null, null);
        for (var z = house.Z; z < house.Z + house.Depth; z++)
            for (var x = house.X; x < house.X + house.Width; x++)
                Set(x, z, house.RemainsAt(x, z));
    }

    private (int X, int Z)[][] FindRooms(Building building)
    {
        var rooms = new List<(int X, int Z)[]>();
        var seen = new HashSet<(int, int)>();
        for (var z = building.Z; z < building.Z + building.Depth; z++)
        {
            for (var x = building.X; x < building.X + building.Width; x++)
            {
                if (!IsRoom(x, z) || !seen.Add((x, z))) continue;
                var room = new List<(int X, int Z)>();
                var open = new Queue<(int X, int Z)>([(x, z)]);
                while (open.TryDequeue(out var cell))
                {
                    room.Add(cell);
                    foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        if (IsRoom(cell.X + dx, cell.Z + dz) && seen.Add((cell.X + dx, cell.Z + dz))) open.Enqueue((cell.X + dx, cell.Z + dz));
                }
                rooms.Add([.. room]);
            }
        }
        return [.. rooms];
    }

    /// <summary>Makes the ground under a house level, at its mean height.</summary>
    private void Level(Building building)
    {
        var sum = 0f;
        var count = 0;
        for (var z = building.Z; z <= building.Z + building.Depth; z++)
        {
            for (var x = building.X; x <= building.X + building.Width; x++)
            {
                if (x < 0 || z < 0 || x > Width || z > Depth) continue;
                sum += VertexHeight(x, z);
                count++;
            }
        }
        building.Floor = count == 0 ? 0 : sum / count;
        for (var z = building.Z; z <= building.Z + building.Depth; z++)
            for (var x = building.X; x <= building.X + building.Width; x++)
                if (x >= 0 && z >= 0 && x <= Width && z <= Depth) SetVertexHeight(x, z, building.Floor);
    }

    public void SetVertexHeight(int x, int z, float height)
    {
        _heights[z * (Width + 1) + x] = height;
        for (var cz = z - 1; cz <= z; cz++)
            for (var cx = x - 1; cx <= x; cx++)
                if (Contains(cx, cz))
                {
                    MeasureTop(cx, cz);
                    // The cells beside a bridge that falls or is mended change as well, although the ground on them stays what it is.
                    Changed?.Invoke(cx, cz);
                }
    }

    private void MeasureTop(int x, int z) => _tops[Index(x, z)] = MathF.Max(_obstacleHeights[Index(x, z)], _houses[Index(x, z)]?.Height ?? 0)
        + MathF.Max(MathF.Max(VertexHeight(x, z), VertexHeight(x + 1, z)), MathF.Max(VertexHeight(x, z + 1), VertexHeight(x + 1, z + 1)));

    public float VertexHeight(int x, int z) => _heights[z * (Width + 1) + x];

    /// <summary>Height a man stands at: the ground, or the bottom of the hole dug there.</summary>
    public float HeightAt(Vector2 p) => SurfaceAt(p) - _dug[CellOf(p)];

    /// <summary>Height of the ground as it was before anyone dug, interpolated between the corners of the cell.</summary>
    public float SurfaceAt(Vector2 p)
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
        var sides = _sides ??= BuildRegions(Bridges);
        return sides[cellA] == sides[cellB] || sides[cellA] == 0 || sides[cellB] == 0;
    }

    /// <summary>What a cell is to somebody who walks, as far as <see cref="CanStep(int, int, int, int)"/> tells cells apart.</summary>
    private enum Ground : byte
    {
        Closed,
        Open,
        Room,
        Post,
    }

    private static Ground GroundOf(Terrain terrain) =>
        !Values(terrain).Passable ? Ground.Closed
        : terrain == Terrain.Window ? Ground.Post
        : terrain == Terrain.Floor ? Ground.Room
        : Ground.Open;

    /// <summary>
    /// Numbers the parts of the map that belong together. It runs in the middle of a match whenever
    /// a wall falls or a building is begun, so it has to be quick on the largest map as well.
    /// </summary>
    private int[] BuildRegions(IEnumerable<Bridge>? without = null)
    {
        var ground = new Ground[_terrain.Length];
        for (var cell = 0; cell < ground.Length; cell++) ground[cell] = GroundOf(_terrain[cell]);
        foreach (var bridge in without ?? [])
            for (var z = Math.Max(0, bridge.Z); z < Math.Min(Depth, bridge.Z + bridge.Depth); z++)
                for (var x = Math.Max(0, bridge.X); x < Math.Min(Width, bridge.X + bridge.Width); x++)
                    ground[Index(x, z)] = Ground.Closed;

        var regions = new int[ground.Length];
        var open = new Stack<int>();
        var next = 0;
        for (var start = 0; start < regions.Length; start++)
        {
            if (regions[start] != 0 || ground[start] == Ground.Closed) continue;
            regions[start] = ++next;
            open.Push(start);
            while (open.TryPop(out var cell))
            {
                var x = cell % Width;
                if (x > 0) Visit(cell, cell - 1);
                if (x < Width - 1) Visit(cell, cell + 1);
                if (cell >= Width) Visit(cell, cell - Width);
                if (cell < regions.Length - Width) Visit(cell, cell + Width);
            }
        }
        return regions;

        void Visit(int from, int to)
        {
            if (regions[to] != 0 || ground[to] == Ground.Closed) return;
            // A window is reached and left through the room behind it.
            if ((ground[from] == Ground.Post && ground[to] != Ground.Room) || (ground[to] == Ground.Post && ground[from] != Ground.Room)) return;
            regions[to] = next;
            open.Push(to);
        }
    }
}
