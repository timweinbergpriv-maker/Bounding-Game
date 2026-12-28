using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The roads of a map as a chain of points a few metres apart, for supply to travel along. Every
/// computer reads the same points off the same map, so a match only has to pass on their state.
/// </summary>
public sealed class SupplyRoads
{
    private const int BucketSize = 16;

    private readonly List<Vector2> _points = [];
    private readonly List<(int From, int To)> _stretches = [];
    private readonly List<int> _borders = [];
    private readonly List<List<int>> _next = [];
    private readonly Dictionary<(int, int), List<int>> _buckets = [];

    private SupplyRoads(GameMap map)
    {
        var network = RoadNetwork.Of(map);
        foreach (var node in network.Nodes)
        {
            if (node.IsAtBorder) _borders.Add(_points.Count);
            Add(node.Position);
        }
        foreach (var link in network.Links)
        {
            var last = link.From;
            for (var i = 1; i < link.Course.Count - 1; i++)
            {
                var point = _points.Count;
                Add(link.Course[i]);
                Join(last, point);
                last = point;
            }
            Join(last, link.To);
        }
    }

    public IReadOnlyList<Vector2> Points => _points;

    /// <summary>The pieces of road between two neighbouring points, by their numbers.</summary>
    public IReadOnlyList<(int From, int To)> Stretches => _stretches;

    /// <summary>The points where a road leaves the map.</summary>
    public IReadOnlyList<int> Borders => _borders;

    public static SupplyRoads Of(GameMap map) => new(map);

    /// <summary>The point closest to the place, or -1 on a map without roads.</summary>
    public int NearestTo(Vector2 place) => NearestOf(Enumerable.Range(0, _points.Count), place);

    /// <summary>The closest of the given points, or -1 when there are none.</summary>
    public int NearestOf(IEnumerable<int> points, Vector2 place)
    {
        var best = -1;
        var nearest = float.MaxValue;
        foreach (var point in points)
        {
            var distance = Vector2.DistanceSquared(_points[point], place);
            if (distance >= nearest) continue;
            (best, nearest) = (point, distance);
        }
        return best;
    }

    /// <summary>Calls back with every point within the range of the place.</summary>
    public void Near(Vector2 place, float range, Action<int> found)
    {
        int reach = (int)MathF.Ceiling(range / BucketSize), bx = (int)MathF.Floor(place.X / BucketSize), bz = (int)MathF.Floor(place.Y / BucketSize);
        for (var z = bz - reach; z <= bz + reach; z++)
        {
            for (var x = bx - reach; x <= bx + reach; x++)
            {
                if (!_buckets.TryGetValue((x, z), out var bucket)) continue;
                foreach (var point in bucket)
                    if (Vector2.DistanceSquared(_points[point], place) <= range * range) found(point);
            }
        }
    }

    /// <summary>
    /// For every point the one before it on the shortest way from the start, the start itself for
    /// the start, and -1 where no way leads that avoids the closed points.
    /// </summary>
    public int[] WaysFrom(int start, bool[]? closed = null)
    {
        var before = new int[_points.Count];
        Array.Fill(before, -1);
        if (start < 0 || closed?[start] == true) return before;
        before[start] = start;
        var open = new Queue<int>([start]);
        while (open.TryDequeue(out var here))
        {
            foreach (var next in _next[here])
            {
                if (before[next] >= 0 || closed?[next] == true) continue;
                before[next] = here;
                open.Enqueue(next);
            }
        }
        return before;
    }

    /// <summary>For every point the metres along the roads from the start, or infinity where none leads.</summary>
    public float[] LengthsFrom(int start)
    {
        var lengths = new float[_points.Count];
        Array.Fill(lengths, float.PositiveInfinity);
        if (start < 0) return lengths;
        lengths[start] = 0;
        var open = new Queue<int>([start]);
        while (open.TryDequeue(out var here))
        {
            foreach (var next in _next[here])
            {
                var length = lengths[here] + Vector2.Distance(_points[here], _points[next]);
                if (length >= lengths[next]) continue;
                lengths[next] = length;
                open.Enqueue(next);
            }
        }
        return lengths;
    }

    private void Add(Vector2 point)
    {
        var bucket = ((int)MathF.Floor(point.X / BucketSize), (int)MathF.Floor(point.Y / BucketSize));
        if (!_buckets.TryGetValue(bucket, out var list)) _buckets[bucket] = list = [];
        list.Add(_points.Count);
        _points.Add(point);
        _next.Add([]);
    }

    private void Join(int from, int to)
    {
        _stretches.Add((from, to));
        _next[from].Add(to);
        _next[to].Add(from);
    }
}
