using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The stairs of a house with two storeys: a straight flight over three cells along a wall. Nobody
/// stands on these cells. On the ground floor the flight is in the way, on the upper floor there is
/// the hole it comes up through.
/// </summary>
/// <param name="X">The lowest cell of the flight.</param>
/// <param name="Z">The lowest cell of the flight.</param>
/// <param name="StepX">The way up, by one cell.</param>
/// <param name="StepZ">The way up, by one cell.</param>
/// <param name="FootX">The cell of the ground floor from which one steps onto it.</param>
/// <param name="FootZ">The cell of the ground floor from which one steps onto it.</param>
/// <param name="HeadX">The cell of the upper floor at its end.</param>
/// <param name="HeadZ">The cell of the upper floor at its end.</param>
public sealed record Stairs(int X, int Z, int StepX, int StepZ, int FootX, int FootZ, int HeadX, int HeadZ)
{
    public const int Cells = 3;

    /// <summary>From the middle of the cell in front of the flight towards it, and from the first and last step to the edge.</summary>
    private const float Mouth = 0.3f;
    private const float Edge = 0.4f;

    /// <summary>Where a man on the ground floor steps onto the way up. No other way has a point right there.</summary>
    public Vector2 Foot => Beside(FootX, FootZ, X, Z);

    /// <summary>Where he steps onto the upper floor.</summary>
    public Vector2 Head => Beside(HeadX, HeadZ, X + StepX * (Cells - 1), Z + StepZ * (Cells - 1));

    /// <summary>The ends of the flight itself.</summary>
    public Vector2 Bottom => new Vector2(X + 0.5f, Z + 0.5f) - Up * Edge;
    public Vector2 Top => new Vector2(X + 0.5f, Z + 0.5f) + Up * (Cells - 1 + Edge);
    private Vector2 Up => new(StepX, StepZ);

    /// <summary>Metres from the foot to the head, as seen from above.</summary>
    public float Length => Vector2.Distance(Foot, Bottom) + Vector2.Distance(Bottom, Top) + Vector2.Distance(Top, Head);

    public bool Covers(int x, int z)
    {
        for (var i = 0; i < Cells; i++)
            if (x == X + StepX * i && z == Z + StepZ * i) return true;
        return false;
    }

    /// <summary>Where a man is who has come this many metres from the foot.</summary>
    public Vector2 PointAt(float way)
    {
        var (first, flight) = (Vector2.Distance(Foot, Bottom), Vector2.Distance(Bottom, Top));
        if (way <= first) return Vector2.Lerp(Foot, Bottom, Math.Clamp(way / first, 0, 1));
        if (way <= first + flight) return Vector2.Lerp(Bottom, Top, (way - first) / flight);
        return Vector2.Lerp(Top, Head, Math.Clamp((way - first - flight) / Vector2.Distance(Top, Head), 0, 1));
    }

    /// <summary>How high above the ground floor he then is.</summary>
    public float HeightAt(float way)
    {
        var (first, flight) = (Vector2.Distance(Foot, Bottom), Vector2.Distance(Bottom, Top));
        return Math.Clamp((way - first) / flight, 0, 1) * Building.StoreyHeight;
    }

    /// <summary>The direction in which it goes up there.</summary>
    public Vector2 UpwardsAt(float way)
    {
        var (first, flight) = (Vector2.Distance(Foot, Bottom), Vector2.Distance(Bottom, Top));
        return Vector2.Normalize(way < first ? Bottom - Foot : way < first + flight ? Up : Head - Top);
    }

    /// <summary>The same stairs in a house that is turned by 180 degrees with its map.</summary>
    public Stairs Turned(int mapWidth, int mapDepth) => new(mapWidth - 1 - X, mapDepth - 1 - Z, -StepX, -StepZ,
        mapWidth - 1 - FootX, mapDepth - 1 - FootZ, mapWidth - 1 - HeadX, mapDepth - 1 - HeadZ);

    private static Vector2 Beside(int x, int z, int towardsX, int towardsZ) =>
        new(x + 0.5f + (towardsX - x) * Mouth, z + 0.5f + (towardsZ - z) * Mouth);

    /// <summary>
    /// The best place for the stairs of a house: along a wall, where they cut nothing off and cost
    /// the fewest windows. Null when there is no room for any.
    /// </summary>
    public static Stairs? PlaceIn(Building house)
    {
        (int X, int Z)[] steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        var inner = house.Openings.Where(o => o is { Storey: 0, Kind: OpeningKind.Door } && house.InnerWalls.Contains((o.X, o.Z))).Select(o => (o.X, o.Z)).ToHashSet();
        var outer = house.Openings.Where(o => o is { Storey: 0, Kind: OpeningKind.Door } && !inner.Contains((o.X, o.Z)))
            .Select(o => house.Outward(o.X, o.Z) is var (outX, outZ) ? (o.X - outX, o.Z - outZ) : default).ToList();
        var windows = house.Openings.Where(o => o.Kind == OpeningKind.Window)
            .Select(o => house.Outward(o.X, o.Z) is var (outX, outZ) ? (o.X - outX, o.Z - outZ) : default).ToList();
        var rooms = new HashSet<(int X, int Z)>();
        for (var z = house.Z; z < house.Z + house.Depth; z++)
            for (var x = house.X; x < house.X + house.Width; x++)
                if (!house.IsWall(x, z) || inner.Contains((x, z))) rooms.Add((x, z));

        Stairs? best = null;
        var least = int.MaxValue;
        foreach (var (x, z) in rooms.OrderBy(cell => cell.Z).ThenBy(cell => cell.X))
        {
            foreach (var up in steps)
            {
                var flight = Enumerable.Range(0, Cells).Select(i => (X: x + up.X * i, Z: z + up.Z * i)).ToList();
                if (!flight.All(cell => rooms.Contains(cell) && !inner.Contains(cell))) continue;
                (int X, int Z)[] sides = [(-up.Z, up.X), (up.Z, -up.X)];
                if (!sides.Any(side => flight.All(cell => house.IsWall(cell.X + side.X, cell.Z + side.Z) && !inner.Contains((cell.X + side.X, cell.Z + side.Z))))) continue;
                var free = rooms.Except(flight).ToHashSet();
                if (!IsWhole(free) || outer.Exists(flight.Contains)) continue;

                var (low, high) = (flight[0], flight[^1]);
                var lost = windows.Count(flight.Contains) * 4;
                foreach (var foot in Ends(low, (-up.X, -up.Z)))
                {
                    foreach (var head in Ends(high, up))
                    {
                        if (foot == head) continue;
                        // Straight on is better than round a corner, and nobody wants them right behind the front door.
                        var cost = lost + (foot.X == low.X - up.X && foot.Z == low.Z - up.Z ? 0 : 1) + (head.X == high.X + up.X && head.Z == high.Z + up.Z ? 0 : 1)
                            + (outer.Contains(foot) ? 2 : 0) + (windows.Contains(head) ? 1 : 0);
                        if (cost >= least) continue;
                        (least, best) = (cost, new Stairs(x, z, up.X, up.Z, foot.X, foot.Z, head.X, head.Z));
                    }
                }

                IEnumerable<(int X, int Z)> Ends((int X, int Z) end, (int X, int Z) on) =>
                    new[] { on, sides[0], sides[1] }.Select(step => (end.X + step.X, end.Z + step.Z)).Where(cell => free.Contains(cell) && !inner.Contains(cell));
            }
        }
        return best;

        bool IsWhole(HashSet<(int X, int Z)> cells)
        {
            var open = new Stack<(int X, int Z)>([cells.First()]);
            var seen = new HashSet<(int X, int Z)>(open);
            while (open.TryPop(out var cell))
                foreach (var step in steps)
                    if ((cell.X + step.X, cell.Z + step.Z) is var next && cells.Contains(next) && seen.Add(next)) open.Push(next);
            return seen.Count == cells.Count;
        }
    }
}
