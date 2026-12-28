using System.Numerics;

namespace Bounding.Sim;

/// <summary>Compares what a map offers to the two sides.</summary>
internal static class Fairness
{
    private const int Step = 2;

    /// <summary>
    /// 0 for the same chances on both sides, 1 for none at all on one of them. Null when a point or
    /// an army cannot be reached at all.
    /// </summary>
    public static float? Difference(GameMap map)
    {
        Vector2 west = Armies.Start(map, 0), east = Armies.Start(map, 1);
        if (!CanFight(map)) return null;
        float[] fromWest = Measure(map, west), fromEast = Measure(map, east);
        float forWest = 0, forEast = 0;
        foreach (var point in map.CapturePoints)
        {
            var node = NodeOf(map, point);
            forWest += fromWest[node];
            forEast += fromEast[node];
        }
        if (forWest >= float.MaxValue || forEast >= float.MaxValue) return null;

        // Cover on the own half counts too, but less than the way.
        int coverWest = 1, coverEast = 1;
        for (var z = 0; z < map.Depth; z++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                if (map[x, z] is not (Terrain.Tree or Terrain.LowWall or Terrain.Hedge or Terrain.Building)) continue;
                if (x < map.Width / 2) coverWest++;
                else coverEast++;
            }
        }
        return MathF.Abs(forWest - forEast) / (forWest + forEast) + 0.1f * Math.Abs(coverWest - coverEast) / (coverWest + coverEast);
    }

    private static bool CanFight(GameMap map)
    {
        var points = map.CapturePoints.Append(FirstOpen(map, Armies.Start(map, 0))).Append(FirstOpen(map, Armies.Start(map, 1))).ToList();
        return points.TrueForAll(point => map.IsPassable(point) && map.AreConnected(map.CellOf(points[0]), map.CellOf(point)));
    }

    private static Vector2 FirstOpen(GameMap map, Vector2 wish)
    {
        for (var reach = 0; reach < 12; reach++)
            for (var dz = -reach; dz <= reach; dz++)
                for (var dx = -reach; dx <= reach; dx++)
                    if (map.IsPassable(wish + new Vector2(dx, dz))) return wish + new Vector2(dx, dz);
        return wish;
    }

    /// <summary>Walking time from the start to everywhere, on a grid that is good enough to compare.</summary>
    private static float[] Measure(GameMap map, Vector2 start)
    {
        int columns = map.Width / Step, rows = map.Depth / Step;
        var cost = new float[columns * rows];
        for (var node = 0; node < cost.Length; node++)
        {
            // The easiest of the cells: whoever walks picks his way between trunks and through gates.
            var least = float.MaxValue;
            for (var z = 0; z < Step; z++)
            {
                for (var x = 0; x < Step; x++)
                {
                    var values = GameMap.Values(map[node % columns * Step + x, node / columns * Step + z]);
                    if (values.Passable) least = MathF.Min(least, 1 / values.Speed);
                }
            }
            cost[node] = least;
        }

        var time = new float[cost.Length];
        Array.Fill(time, float.MaxValue);
        var open = new PriorityQueue<int, float>();
        var first = NodeOf(map, start);
        time[first] = 0;
        open.Enqueue(first, 0);
        while (open.TryDequeue(out var node, out var reached))
        {
            if (reached > time[node]) continue;
            int x = node % columns, z = node / columns;
            for (var nz = Math.Max(0, z - 1); nz <= Math.Min(rows - 1, z + 1); nz++)
            {
                for (var nx = Math.Max(0, x - 1); nx <= Math.Min(columns - 1, x + 1); nx++)
                {
                    var next = nz * columns + nx;
                    if (next == node || cost[next] == float.MaxValue) continue;
                    var there = reached + cost[next] * (nx != x && nz != z ? 1.414f : 1);
                    if (there >= time[next]) continue;
                    time[next] = there;
                    open.Enqueue(next, there);
                }
            }
        }
        return time;
    }

    private static int NodeOf(GameMap map, Vector2 p) => (int)p.Y / Step * (map.Width / Step) + (int)p.X / Step;
}
