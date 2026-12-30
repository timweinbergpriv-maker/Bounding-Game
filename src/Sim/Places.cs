using System.Numerics;

namespace Bounding.Sim;

/// <summary>Reserves places to stand, so that no two soldiers want the same one.</summary>
internal sealed class Places(GameMap map)
{
    private readonly Dictionary<int, int> _owners = [];

    public bool IsFreeFor(int cell, Soldier soldier, int storey = 0) =>
        !_owners.TryGetValue(cell + storey * Upstairs, out var owner) || owner == soldier.Id;

    /// <summary>The places of the upper floors are numbered on from those on the ground.</summary>
    private int Upstairs => map.Width * map.Depth;

    /// <summary>True when someone stands there or is on his way there.</summary>
    public bool IsTaken(int cell) => _owners.ContainsKey(cell);

    public void Release(Soldier soldier)
    {
        var cell = map.CellOf(soldier.Destination) + soldier.DestinationStorey * Upstairs;
        if (_owners.TryGetValue(cell, out var owner) && owner == soldier.Id) _owners.Remove(cell);
    }

    /// <summary>Gives up the old place and takes the nearest free and reachable one to the wish.</summary>
    /// <param name="staysAshore">He does not go over a bridge for it.</param>
    /// <param name="storey">1 for the upper floor of the house there. When that is full, the ground floor has to do.</param>
    public void Reserve(Soldier soldier, Vector2 wish, bool staysAshore = false, int storey = 0)
    {
        Release(soldier);
        var here = map.CellOf(soldier.WayOut);
        if (storey > 0 && TakeUpstairs(soldier, wish) is { } above)
        {
            (soldier.Destination, soldier.DestinationStorey) = (above, 1);
            return;
        }
        soldier.DestinationStorey = 0;
        soldier.Destination = Take(soldier, wish, cell => staysAshore ? map.AreOnOneSide(here, cell) : map.AreConnected(here, cell));
        // Right behind sandbags or a wall the wish stands: from the middle of the cell his rifle would not reach over.
        if (map.CellOf(soldier.Destination) == map.CellOf(wish) && map.IsSnug(wish)) soldier.Destination = wish;
    }

    /// <summary>
    /// Moves a place that has come to lie in a river or beyond it back towards the middle of the
    /// squad, so that nobody has to go round over the next bridge to stand beside the others.
    /// </summary>
    public Vector2 KeepAshore(Vector2 place, Vector2 middle)
    {
        if (map.Bridges.Count == 0) return place;
        middle = NearestLand(middle);
        var home = map.CellOf(middle);
        for (var steps = (int)Vector2.Distance(place, middle); steps > 0; steps--)
        {
            if (map.IsPassable(place) && map.AreOnOneSide(home, map.CellOf(place))) return place;
            place += Vector2.Normalize(middle - place);
        }
        return middle;
    }

    public void Clear() => _owners.Clear();

    /// <summary>First place of a soldier who is not on the map yet.</summary>
    public void Deploy(Soldier soldier, Vector2 wish)
    {
        (soldier.Storey, soldier.Climbed, soldier.DestinationStorey) = (0, null, 0);
        soldier.Position = soldier.Destination = Take(soldier, wish, _ => true);
    }

    /// <summary>The nearest free place to the wish on the upper floor of the house there, or null.</summary>
    private Vector2? TakeUpstairs(Soldier soldier, Vector2 wish)
    {
        if (map.HouseAt(wish) is not { Stairs: { } stairs } house) return null;
        if (!map.AreConnected(map.CellOf(soldier.WayOut), map.CellOf(stairs.Foot))) return null;
        var (best, least) = (-1, float.MaxValue);
        for (var z = house.Z; z < house.Z + house.Depth; z++)
        {
            for (var x = house.X; x < house.X + house.Width; x++)
            {
                var cell = map.Index(x, z);
                var distance = Vector2.DistanceSquared(map.Centre(cell), wish);
                if (distance >= least || !CanStandUpstairs(house, x, z) || _owners.ContainsKey(cell + Upstairs)) continue;
                (best, least) = (cell, distance);
            }
        }
        if (best < 0) return null;
        _owners[best + Upstairs] = soldier.Id;
        return map.Centre(best);
    }

    /// <summary>At a window or anywhere in a room, but not where the stairs come up.</summary>
    public static bool CanStandUpstairs(Building house, int x, int z) =>
        house.UpstairsAt(x, z) is Terrain.Floor or Terrain.Window && (x, z) != (house.Stairs!.HeadX, house.Stairs.HeadZ);

    /// <summary>Nobody stops on a wall or in a doorway.</summary>
    public bool CanStandAt(int x, int z) => map.IsPassable(x, z) && !map.IsBarrier(x, z) && map[x, z] is not (Terrain.Door or Terrain.Breach);

    private Vector2 NearestLand(Vector2 wish)
    {
        const int widest = 20;
        for (var radius = 0; radius <= widest; radius++)
        {
            for (var step = 0; step < 16; step++)
            {
                var place = wish + Formations.Direction(step * MathF.Tau / 16) * radius;
                if (map.IsPassable(place)) return place;
            }
        }
        return wish;
    }

    private Vector2 Take(Soldier soldier, Vector2 wish, Func<int, bool> isReachable)
    {
        int cx = (int)MathF.Floor(wish.X), cz = (int)MathF.Floor(wish.Y);
        // Whoever is sent to a place outside does not end up in the house next to it, and the other way round.
        var house = map.HouseAt(cx, cz);
        var limit = map.Width + map.Depth + Math.Abs(cx) + Math.Abs(cz);
        for (var radius = 0; radius <= limit; radius++)
        {
            // A full house: the rest stay in front of it.
            if (house is not null && radius > house.Width + house.Depth) house = null;
            var best = -1;
            var bestDistance = float.MaxValue;
            for (var z = cz - radius; z <= cz + radius; z++)
            {
                var step = Math.Abs(z - cz) == radius ? 1 : Math.Max(1, 2 * radius);
                for (var x = cx - radius; x <= cx + radius; x += step)
                {
                    if (!CanStandAt(x, z) || map.HouseAt(x, z) != house) continue;
                    var cell = map.Index(x, z);
                    if (_owners.ContainsKey(cell) || !isReachable(cell)) continue;
                    var distance = Vector2.DistanceSquared(map.Centre(cell), wish);
                    if (distance >= bestDistance) continue;
                    best = cell;
                    bestDistance = distance;
                }
            }
            if (best < 0) continue;
            _owners[best] = soldier.Id;
            return map.Centre(best);
        }
        throw new InvalidOperationException("No free place left on the map.");
    }
}
