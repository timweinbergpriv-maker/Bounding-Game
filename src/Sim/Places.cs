using System.Numerics;

namespace Bounding.Sim;

/// <summary>Reserves places to stand, so that no two soldiers want the same one.</summary>
internal sealed class Places(GameMap map)
{
    private readonly Dictionary<int, int> _owners = [];

    public bool IsFreeFor(int cell, Soldier soldier) =>
        !_owners.TryGetValue(cell, out var owner) || owner == soldier.Id;

    public void Release(Soldier soldier)
    {
        var cell = map.CellOf(soldier.Destination);
        if (_owners.TryGetValue(cell, out var owner) && owner == soldier.Id) _owners.Remove(cell);
    }

    /// <summary>Gives up the old place and takes the nearest free and reachable one to the wish.</summary>
    public void Reserve(Soldier soldier, Vector2 wish)
    {
        Release(soldier);
        var here = map.CellOf(soldier.Position);
        soldier.Destination = Take(soldier, wish, cell => map.AreConnected(here, cell));
    }

    /// <summary>First place of a soldier who is not on the map yet.</summary>
    public void Deploy(Soldier soldier, Vector2 wish) =>
        soldier.Position = soldier.Destination = Take(soldier, wish, _ => true);

    /// <summary>Nobody stops on a wall or in a doorway.</summary>
    public bool CanStandAt(int x, int z) => map.IsPassable(x, z) && !map.IsBarrier(x, z) && map[x, z] is not (Terrain.Door or Terrain.Breach);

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
