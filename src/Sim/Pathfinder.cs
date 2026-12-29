using System.Numerics;

namespace Bounding.Sim;

/// <summary>A* on the map grid, followed by straightening the route where the way is clear.</summary>
public sealed class Pathfinder
{
    /// <summary>
    /// What a step is taken to cost when the rest of the way is estimated: open grass. A road is a
    /// little cheaper, so a way may miss a short cut along one by a tenth. In return the search
    /// heads for the goal instead of spreading over half the map.
    /// </summary>
    private static readonly int UsualStep = Balance.Default.Terrain[Terrain.Grass].PathCost;

    private const float BodyRadius = 0.35f;
    private const int Blocked = -1;

    /// <summary>What a step costs a vehicle where it hardly fits through. It takes a long way round instead, but never gets stuck for good.</summary>
    private const int Tight = 400;

    /// <summary>What a step into a cell costs where one knows of a mine: worth a good way round.</summary>
    private const int MineOnFoot = 150;
    private const int MineForVehicle = 400;

    /// <summary>From this cost on a cell is one to go round, and not only slow ground.</summary>
    private const int Snagging = 150;

    private readonly GameMap _map;
    private readonly int _clearance;
    private readonly int[] _cost;
    private readonly bool[] _clear;
    [IfMissing(From = nameof(NoMines))] private readonly byte[] _mines;
    private readonly bool[] _isPost;
    private readonly bool[] _isRoom;
    private readonly int[] _distance;
    private readonly int[] _cameFrom;
    private readonly int[] _seenIn;
    private readonly bool[] _closed;
    private readonly PriorityQueue<int, int> _open = new();
    private int _search;
    private int _mineBit;

    /// <summary>Cells looked at since the start: the measure of how much work the searches were.</summary>
    public int Effort { get; private set; }

    /// <param name="map">The ground.</param>
    /// <param name="clearance">Cells to each side that a vehicle needs besides the one its middle is on. 0 stands for a man on foot.</param>
    public Pathfinder(GameMap map, int clearance = 0)
    {
        _map = map;
        _clearance = clearance;
        var cells = map.Width * map.Depth;
        _cost = new int[cells];
        _clear = new bool[cells];
        _mines = new byte[cells];
        _isPost = new bool[cells];
        _isRoom = new bool[cells];
        _distance = new int[cells];
        _cameFrom = new int[cells];
        _seenIn = new int[cells];
        _closed = new bool[cells];
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                Measure(x, z);
        map.Changed += UpdateAround;
    }

    /// <summary>
    /// Waypoints from start (exclusive) to goal (inclusive), or null when unreachable.
    /// <paramref name="extraCost"/> makes cells more expensive, for example because an enemy
    /// covers them. Plain grass costs 10. The route is then not straightened across cells.
    /// With a <paramref name="player"/> it keeps away from the mines his men know of.
    /// </summary>
    public List<Vector2>? FindPath(Vector2 start, Vector2 goal, Func<int, int>? extraCost = null, int player = -1)
    {
        _mineBit = BitOf(player);
        int from = _map.CellOf(start), to = _map.CellOf(goal);
        if (from == to) return [goal];
        if (_clearance == 0 && !_map.AreConnected(from, to)) return null;

        _search++;
        _open.Clear();
        Reach(from, 0, from);
        // A vehicle that cannot get to the place goes as near to it as it can.
        var (nearest, least) = (from, Estimate(from, to));
        while (_open.TryDequeue(out var cell, out _))
        {
            if (_closed[cell]) continue;
            if (cell == to) return Route(start, goal, from, to, straighten: extraCost is null);
            _closed[cell] = true;
            Effort++;
            if (_clearance > 0 && Estimate(cell, to) < least) (nearest, least) = (cell, Estimate(cell, to));
            Expand(cell, to, extraCost);
        }
        return nearest == from ? null : Route(start, _map.Centre(nearest), from, nearest, straighten: true);
    }

    private int BitOf(int player) => player < 0 ? 0 : GameMap.MineBit(_clearance > 0 ? MineKind.Vehicles : MineKind.Men, player);

    private void UpdateAround(int x, int z)
    {
        // A tank trap keeps vehicles away from the cells around it as well.
        var reach = 1 + _clearance;
        for (var cz = z - reach; cz <= z + reach; cz++)
            for (var cx = x - reach; cx <= x + reach; cx++)
                if (_map.Contains(cx, cz)) Measure(cx, cz);
    }

    private void Measure(int x, int z)
    {
        if (_clearance > 0)
        {
            MeasureForVehicle(x, z);
            return;
        }
        _mines[_map.Index(x, z)] = _map.MinesAt(x, z);
        _cost[_map.Index(x, z)] = _map.IsPassable(x, z) ? StepCost(x, z) : Blocked;
        // Nobody walks through a window: the way to one ends there.
        _clear[_map.Index(x, z)] = _map.IsPassable(x, z) && !_map.IsBarrier(x, z) && !_map.IsPost(x, z);
        _isPost[_map.Index(x, z)] = _map.IsPost(x, z);
        _isRoom[_map.Index(x, z)] = _map.IsRoom(x, z);
    }

    /// <summary>True where the middle of a vehicle can be at all.</summary>
    public static bool IsDrivable(GameMap map, int x, int z) => map.IsPassable(x, z) && map.HouseAt(x, z) is null && !map.IsTrapped(x, z);

    private void MeasureForVehicle(int x, int z)
    {
        var cell = _map.Index(x, z);
        var isRoomy = true;
        var isOpen = true;
        byte mines = 0;
        for (var dz = -_clearance; dz <= _clearance; dz++)
        {
            for (var dx = -_clearance; dx <= _clearance; dx++)
            {
                mines |= _map.MinesAt(x + dx, z + dz);
                if (!_map.Contains(x + dx, z + dz) || !IsDrivable(_map, x + dx, z + dz)) isRoomy = false;
                else if (_map.IsBarrier(x + dx, z + dz)) isOpen = false;
            }
        }
        _cost[cell] = !IsDrivable(_map, x, z) ? Blocked : GameMap.Values(_map[x, z]).PathCost + (isRoomy ? 0 : Tight);
        _clear[cell] = isRoomy && isOpen;
        _mines[cell] = mines;
    }

    private int StepCost(int x, int z)
    {
        var cost = GameMap.Values(_map[x, z]).PathCost;
        // Leave a little room to walls and trunks when there is space.
        for (var dz = -1; dz <= 1; dz++)
            for (var dx = -1; dx <= 1; dx++)
                if (_map.Contains(x + dx, z + dz) && !_map.IsPassable(x + dx, z + dz))
                    return cost + 5;
        return cost;
    }

    private void Expand(int cell, int goal, Func<int, int>? extraCost)
    {
        int x = cell % _map.Width, z = cell / _map.Width;
        for (var dz = -1; dz <= 1; dz++)
        {
            if (z + dz < 0 || z + dz >= _map.Depth) continue;
            for (var dx = -1; dx <= 1; dx++)
            {
                if ((dx == 0 && dz == 0) || x + dx < 0 || x + dx >= _map.Width) continue;
                var next = cell + dz * _map.Width + dx;
                if (_cost[next] == Blocked) continue;
                var diagonal = dx != 0 && dz != 0;
                if (diagonal && (_cost[cell + dx] == Blocked || _cost[cell + dz * _map.Width] == Blocked)) continue;
                if ((_isPost[cell] && (diagonal || !_isRoom[next])) || (_isPost[next] && (diagonal || !_isRoom[cell]))) continue;

                var cost = _cost[next] + (extraCost?.Invoke(next) ?? 0) + MineCost(next);
                // A row of wire at an angle has no gaps where its pieces meet at the corners.
                if (diagonal) cost += Math.Max(SnagCost(cell + dx), SnagCost(cell + dz * _map.Width));
                var distance = _distance[cell] + cost * (diagonal ? 14 : 10);
                if (_seenIn[next] == _search && distance >= _distance[next]) continue;
                Reach(next, distance, cell, Estimate(next, goal));
            }
        }
    }

    private int SnagCost(int cell) => _clearance > 0 ? 0 : (_cost[cell] >= Snagging ? _cost[cell] : 0) + MineCost(cell);

    private byte[] NoMines() => new byte[_cost.Length];

    private int MineCost(int cell) => (_mines[cell] & _mineBit) == 0 ? 0 : _clearance > 0 ? MineForVehicle : MineOnFoot;

    private void Reach(int cell, int distance, int cameFrom, int estimate = 0)
    {
        _seenIn[cell] = _search;
        _closed[cell] = false;
        _distance[cell] = distance;
        _cameFrom[cell] = cameFrom;
        _open.Enqueue(cell, distance + estimate);
    }

    private int Estimate(int cell, int goal)
    {
        var dx = Math.Abs(cell % _map.Width - goal % _map.Width);
        var dz = Math.Abs(cell / _map.Width - goal / _map.Width);
        return UsualStep * (10 * Math.Max(dx, dz) + 4 * Math.Min(dx, dz));
    }

    private List<Vector2> Route(Vector2 start, Vector2 goal, int from, int to, bool straighten)
    {
        var raw = new List<Vector2> { goal };
        for (var cell = _cameFrom[to]; cell != from; cell = _cameFrom[cell]) raw.Add(_map.Centre(cell));
        raw.Add(start);
        raw.Reverse();
        if (!straighten) return raw[1..];

        var path = new List<Vector2>();
        var anchor = 0;
        while (anchor < raw.Count - 1)
        {
            // The farthest point in a straight line. Looked for by halving, which can stop a
            // little short behind a narrow gap but spares most of the measuring on long ways.
            int reach = anchor + 1, blocked = raw.Count;
            if (IsLineClear(raw[anchor], raw[^1])) reach = raw.Count - 1;
            while (blocked - reach > 1)
            {
                var middle = (reach + blocked) / 2;
                if (IsLineClear(raw[anchor], raw[middle])) reach = middle;
                else blocked = middle;
            }
            path.Add(raw[reach]);
            anchor = reach;
        }
        return path;
    }

    /// <summary>True when a body fits along the straight line without climbing over anything.</summary>
    internal bool IsLineClear(Vector2 a, Vector2 b, int player)
    {
        _mineBit = BitOf(player);
        return IsLineClear(a, b);
    }

    private bool IsLineClear(Vector2 a, Vector2 b)
    {
        var length = Vector2.Distance(a, b);
        if (length < 0.001f) return IsClear(a);
        var direction = (b - a) / length;
        var side = new Vector2(-direction.Y, direction.X) * BodyRadius;
        var steps = (int)MathF.Ceiling(length / 0.25f);
        for (var i = 0; i <= steps; i++)
        {
            var p = a + direction * (length * i / steps);
            if (!IsClear(p + side) || !IsClear(p - side)) return false;
        }
        return true;
    }

    /// <summary>True where the body fits without touching or climbing over anything.</summary>
    internal bool IsRoomy(Vector2 p)
    {
        _mineBit = 0;
        return IsClear(p);
    }

    private bool IsClear(Vector2 p)
    {
        int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Y);
        return x >= 0 && z >= 0 && x < _map.Width && z < _map.Depth && _clear[z * _map.Width + x] && (_mines[z * _map.Width + x] & _mineBit) == 0;
    }
}
