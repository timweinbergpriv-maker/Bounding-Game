using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Finds ways round an enemy on a coarse grid. Good enough for the plan of a squad leader and
/// cheap enough to make in the middle of a fight; every man finds his own steps along it.
/// </summary>
internal sealed class Detours
{
    private const int Step = 4;
    private const float Sample = 0.5f;

    /// <summary>Ground in view of the enemy costs this many times more than hidden ground.</summary>
    private const float SeenCost = 5;

    private readonly World _world;
    private readonly int _columns;
    private readonly int _rows;
    private readonly float[] _cost;
    private readonly int[] _cameFrom;
    private readonly int[] _seenIn;
    private readonly PriorityQueue<int, float> _open = new();
    private int _search;

    public Detours(World world)
    {
        _world = world;
        _columns = (world.Map.Width + Step - 1) / Step;
        _rows = (world.Map.Depth + Step - 1) / Step;
        _cost = new float[_columns * _rows];
        _cameFrom = new int[_columns * _rows];
        _seenIn = new int[_columns * _rows];
    }

    /// <summary>
    /// The way from start to goal that the enemies at the given spots see least of, no longer
    /// than allowed. Also tells its length and how many metres of it lie in their view.
    /// </summary>
    public (List<Vector2> Route, float Length, float Seen)? Find(Vector2 start, Vector2 goal, List<Vector2> spots, float longest)
    {
        int from = NodeOf(start), to = NodeOf(goal);
        _search++;
        _open.Clear();
        Reach(from, 0, from, 0);
        while (_open.TryDequeue(out var node, out var priority))
        {
            if (node == to) return Describe(start, goal, from, to, spots);
            // An entry that has been overtaken by a cheaper one for the same node.
            if (priority > _cost[node] + Vector2.Distance(Centre(node), goal) + 0.01f) continue;
            Expand(node, start, goal, spots, longest);
        }
        return null;
    }

    private void Expand(int node, Vector2 start, Vector2 goal, List<Vector2> spots, float longest)
    {
        var here = Centre(node);
        int x = node % _columns, z = node / _columns;
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if ((dx == 0 && dz == 0) || x + dx < 0 || z + dz < 0 || x + dx >= _columns || z + dz >= _rows) continue;
                var next = node + dz * _columns + dx;
                var there = Centre(next);
                if (Vector2.Distance(start, there) + Vector2.Distance(there, goal) > longest) continue;
                if (Effort(here, there, spots) is not { } effort) continue;
                var cost = _cost[node] + effort;
                if (_seenIn[next] == _search && cost >= _cost[next]) continue;
                Reach(next, cost, node, Vector2.Distance(there, goal));
            }
        }
    }

    /// <summary>Seconds-like cost of a straight stretch, or null where something is in the way.</summary>
    private float? Effort(Vector2 a, Vector2 b, List<Vector2> spots)
    {
        var map = _world.Map;
        var length = Vector2.Distance(a, b);
        var effort = 0f;
        for (var walked = Sample / 2; walked < length; walked += Sample)
        {
            var point = Vector2.Lerp(a, b, walked / length);
            if (!map.IsPassable(point)) return null;
            effort += Sample / GameMap.Values(map.TerrainAt(point)).Speed;
        }
        var seen = MathF.Max(_world.Exposure.At(a, spots), _world.Exposure.At(b, spots));
        return effort * (1 + (SeenCost - 1) * seen);
    }

    private void Reach(int node, float cost, int cameFrom, float estimate)
    {
        _seenIn[node] = _search;
        _cost[node] = cost;
        _cameFrom[node] = cameFrom;
        _open.Enqueue(node, cost + estimate);
    }

    private (List<Vector2>, float, float) Describe(Vector2 start, Vector2 goal, int from, int to, List<Vector2> spots)
    {
        List<Vector2> route = [goal];
        for (var node = _cameFrom[to]; node != from; node = _cameFrom[node]) route.Add(Centre(node));
        route.Reverse();

        float length = 0, seen = 0;
        var last = start;
        foreach (var point in route)
        {
            var stretch = Vector2.Distance(last, point);
            length += stretch;
            seen += stretch * _world.Exposure.At(point, spots);
            last = point;
        }
        return (route, length, seen);
    }

    private int NodeOf(Vector2 p) =>
        Math.Clamp((int)p.Y / Step, 0, _rows - 1) * _columns + Math.Clamp((int)p.X / Step, 0, _columns - 1);

    /// <summary>The middle of a node, moved to a place a man can stand on where the middle is blocked.</summary>
    private Vector2 Centre(int node)
    {
        var map = _world.Map;
        var middle = new Vector2(
            MathF.Min((node % _columns + 0.5f) * Step, map.Width - 0.5f),
            MathF.Min((node / _columns + 0.5f) * Step, map.Depth - 0.5f));
        if (_world.Places.CanStandAt((int)middle.X, (int)middle.Y)) return middle;
        foreach (var offset in (ReadOnlySpan<Vector2>)[new(-1, 0), new(1, 0), new(0, -1), new(0, 1), new(-1, -1), new(1, 1), new(-1, 1), new(1, -1)])
        {
            var place = middle + offset;
            if (map.Contains((int)place.X, (int)place.Y) && _world.Places.CanStandAt((int)place.X, (int)place.Y)) return place;
        }
        return middle;
    }
}
