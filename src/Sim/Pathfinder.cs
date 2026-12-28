using System.Numerics;

namespace Bounding.Sim;

/// <summary>A* on the map grid, followed by straightening the route where the way is clear.</summary>
public sealed class Pathfinder
{
    private static readonly int CheapestStep =
        Balance.Default.Terrain.Values.Where(terrain => terrain.Passable).Min(terrain => terrain.PathCost);

    private const float BodyRadius = 0.35f;

    private readonly GameMap _map;
    private readonly int[] _cost;
    private readonly int[] _distance;
    private readonly int[] _cameFrom;
    private readonly int[] _seenIn;
    private readonly bool[] _closed;
    private readonly PriorityQueue<int, int> _open = new();
    private int _search;

    public Pathfinder(GameMap map)
    {
        _map = map;
        var cells = map.Width * map.Depth;
        _cost = new int[cells];
        _distance = new int[cells];
        _cameFrom = new int[cells];
        _seenIn = new int[cells];
        _closed = new bool[cells];
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                _cost[map.Index(x, z)] = StepCost(x, z);
        map.Changed += UpdateAround;
    }

    /// <summary>
    /// Waypoints from start (exclusive) to goal (inclusive), or null when unreachable.
    /// <paramref name="extraCost"/> makes cells more expensive, for example because an enemy
    /// covers them. Plain grass costs 10. The route is then not straightened across cells.
    /// </summary>
    public List<Vector2>? FindPath(Vector2 start, Vector2 goal, Func<int, int>? extraCost = null)
    {
        int from = _map.CellOf(start), to = _map.CellOf(goal);
        if (from == to) return [goal];
        if (!_map.AreConnected(from, to)) return null;

        _search++;
        _open.Clear();
        Reach(from, 0, from);
        while (_open.TryDequeue(out var cell, out _))
        {
            if (_closed[cell]) continue;
            if (cell == to) return Route(start, goal, from, to, straighten: extraCost is null);
            _closed[cell] = true;
            Expand(cell, to, extraCost);
        }
        return null;
    }

    private void UpdateAround(int x, int z)
    {
        for (var cz = z - 1; cz <= z + 1; cz++)
            for (var cx = x - 1; cx <= x + 1; cx++)
                if (_map.Contains(cx, cz)) _cost[_map.Index(cx, cz)] = StepCost(cx, cz);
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
            for (var dx = -1; dx <= 1; dx++)
            {
                if ((dx == 0 && dz == 0) || !_map.IsPassable(x + dx, z + dz)) continue;
                var diagonal = dx != 0 && dz != 0;
                if (diagonal && (!_map.IsPassable(x + dx, z) || !_map.IsPassable(x, z + dz))) continue;

                var next = _map.Index(x + dx, z + dz);
                var distance = _distance[cell] + (_cost[next] + (extraCost?.Invoke(next) ?? 0)) * (diagonal ? 14 : 10);
                if (_seenIn[next] == _search && distance >= _distance[next]) continue;
                Reach(next, distance, cell, Estimate(next, goal));
            }
        }
    }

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
        return CheapestStep * (10 * Math.Max(dx, dz) + 4 * Math.Min(dx, dz));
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
            var reach = anchor + 1;
            while (reach + 1 < raw.Count && IsLineClear(raw[anchor], raw[reach + 1])) reach++;
            path.Add(raw[reach]);
            anchor = reach;
        }
        return path;
    }

    /// <summary>True when a body fits along the straight line without climbing over anything.</summary>
    private bool IsLineClear(Vector2 a, Vector2 b)
    {
        var length = Vector2.Distance(a, b);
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

    private bool IsClear(Vector2 p) => _map.IsPassable(p) && _map.TerrainAt(p) != Terrain.LowWall;
}
