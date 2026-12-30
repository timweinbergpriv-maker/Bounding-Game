using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Where to fire a rocket at an armoured vehicle from: a place the rocket gets there from, with something
/// solid in front, at a side of the vehicle a rocket does harm to, out of view of its friends, and not far to go.
/// </summary>
internal static class Ambush
{
    /// <summary>A place needs this much cover towards the vehicle: he is alone out there, and it shoots back.</summary>
    private const float LeastCover = 0.3f;

    /// <summary>A place is worth it only where one rocket does this much of the harm that wrecks the vehicle.</summary>
    private const float LeastHarm = 0.4f;

    /// <summary>True for a man who could fire a rocket now.</summary>
    public static bool HasRocket(Soldier man) =>
        man.Gear is { Type: GearType.Launcher, Left: > 0 } && man.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken, Pressure: < Pressure.Pinned };

    /// <summary>The best of the given places, or null when none of them will do.</summary>
    /// <param name="vehicle">The vehicle itself, where its kind and the way it stands are known.</param>
    /// <param name="from">Where the squad is now. The way from there counts against a place.</param>
    /// <param name="farthest">The way that counts as far.</param>
    /// <param name="others">Enemies on foot the leader knows of. Their view counts against a place.</param>
    public static Vector2? Find(World world, Soldier gunner, Vector2 target, Vehicle? vehicle, IEnumerable<Vector2> places, Vector2 from, float farthest, List<Vector2> others)
    {
        var map = world.Map;
        var here = map.CellOf(gunner.Position);
        Vector2? best = null;
        var most = float.MinValue;
        foreach (var place in places)
        {
            if (!map.Contains((int)place.X, (int)place.Y) || !world.Places.CanStandAt((int)place.X, (int)place.Y) || map.IsRoom((int)place.X, (int)place.Y)) continue;
            var cell = map.CellOf(place);
            var cover = world.Cover.Protection(cell, target - place, Stance.Kneeling) / 100f;
            var harm = vehicle is null ? 1 : MathF.Min(1, world.Vehicles.Harm(vehicle, place, Explosive.Rocket));
            if (cover < LeastCover || harm < LeastHarm) continue;
            // The line and the view of the others cost the most to find out, so only a place that could still be the best is asked for them.
            var points = cover + harm - 0.6f * Vector2.Distance(place, from) / farthest;
            if (points <= most || !map.AreConnected(here, cell) || !world.Rockets.ReachesFrom(place, target)) continue;
            if (others.Count > 0) points -= 1.5f * world.Exposure.At(place, others);
            if (points > most) (best, most) = (place, points);
        }
        return best;
    }

    /// <summary>
    /// Every place around a point, the middle of each cell. Cover is a matter of one metre: behind a corner
    /// or a trunk there is one good cell, which a coarser search walks past.
    /// </summary>
    public static IEnumerable<Vector2> Around(Vector2 point, float radius)
    {
        var (middle, reach) = (new Vector2(MathF.Floor(point.X) + 0.5f, MathF.Floor(point.Y) + 0.5f), (int)radius);
        for (var z = -reach; z <= reach; z++)
            for (var x = -reach; x <= reach; x++)
                if (x * x + z * z <= radius * radius) yield return middle + new Vector2(x, z);
    }
}
