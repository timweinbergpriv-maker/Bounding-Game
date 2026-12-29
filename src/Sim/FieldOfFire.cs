using System.Numerics;

namespace Bounding.Sim;

/// <summary>What stands between a squad and a place it could fire at.</summary>
public enum FireLine
{
    Free,

    /// <summary>Bullets get there, but leaves or grass hide the place.</summary>
    Hidden,
    Blocked,
    TooNear,
    TooFar,
}

/// <summary>What a squad fires with. A steep one goes over everything on the way.</summary>
public readonly record struct Arm(WeaponType? Weapon, GearType Gear, float Shortest, float Range)
{
    public bool IsSteep => Gear == GearType.Mortar;
}

/// <summary>
/// How far a squad can fire and what it has in view, worked out from what its player sees and by
/// the rules the soldiers go by. It is only for showing: nothing in the match depends on it.
/// </summary>
public static class FieldOfFire
{
    /// <summary>A place is meant to be hit at this height, as when a squad is told to keep it under fire.</summary>
    private const float TargetHeight = 1;

    private const float OutlineStep = 5;
    private const float ClearShare = 0.97f;

    /// <summary>The weapons of the men who can still fire, each kind once, the one with the longest range first.</summary>
    public static List<Arm> ArmsOf(IEnumerable<SoldierState> men)
    {
        var rules = Balance.Default;
        var arms = new List<Arm>();
        foreach (var man in men.Where(man => man.Wound < Wound.Critical))
        {
            Add(new Arm(man.Weapon, GearType.None, 0, rules.Weapons[man.Weapon].Range));
            if (man.Gear == GearType.Mortar) Add(new Arm(null, man.Gear, rules.Mortar.ShortestRange, rules.Mortar.Range));
            if (man.Gear == GearType.Launcher) Add(new Arm(null, man.Gear, rules.Launcher.ShortestRange, rules.Launcher.Range));
            if (man.Gear == GearType.Cannon && rules.Vehicles.Values.Select(vehicle => vehicle.Cannon).FirstOrDefault(cannon => cannon is not null) is { } gun)
                Add(new Arm(null, man.Gear, gun.ShortestRange, gun.Range));
        }
        return [.. arms.OrderByDescending(arm => arm.Range)];

        void Add(Arm arm)
        {
            if (!arms.Contains(arm)) arms.Add(arm);
        }
    }

    /// <summary>Whether that weapon gets to the place from any of these places. Eyes are the heights a man there can fire from.</summary>
    public static FireLine Check(GameMap map, Arm arm, IReadOnlyList<Vector2> from, IReadOnlyList<float> eyes, Vector2 target)
    {
        var best = FireLine.TooFar;
        foreach (var place in from)
        {
            var distance = Vector2.Distance(place, target);
            var line = distance > arm.Range ? FireLine.TooFar : distance < arm.Shortest ? FireLine.TooNear
                : arm.IsSteep ? FireLine.Free : Line(map, place, eyes, target);
            if (line < best) best = line;
            if (best == FireLine.Free) break;
        }
        return best;
    }

    /// <summary>
    /// How far one sees and fires from the place, all around: the ends of so many rays, each up to
    /// the first thing that is in the way. What lies in view again behind it is left out.
    /// </summary>
    public static Vector2[] Outline(GameMap map, Vector2 from, IReadOnlyList<float> eyes, float range, int rays)
    {
        var ends = new Vector2[rays];
        for (var i = 0; i < rays; i++)
        {
            var ahead = Formations.Direction(i * MathF.Tau / rays);
            var (reached, hidden) = (0f, 0);
            for (var distance = OutlineStep; distance <= range; distance += OutlineStep)
            {
                var place = from + ahead * distance;
                if (place.X < 0 || place.Y < 0 || place.X >= map.Width || place.Y >= map.Depth) break;
                // A single trunk or a small dip hides next to nothing.
                if (Line(map, from, eyes, place) == FireLine.Free) (reached, hidden) = (distance, 0);
                else if (++hidden > 1) break;
            }
            ends[i] = from + ahead * reached;
        }
        return ends;
    }

    private static FireLine Line(GameMap map, Vector2 from, IReadOnlyList<float> eyes, Vector2 target)
    {
        var line = FireLine.Blocked;
        var aim = new Vector3(target.X, map.HeightAt(target) + TargetHeight, target.Y);
        var ground = map.HeightAt(from);
        foreach (var height in eyes)
        {
            var eye = new Vector3(from.X, ground + height, from.Y);
            if (Trace.Reach(map, eye, aim, () => true) <= ClearShare) continue;
            if (Trace.Visibility(map, eye, aim) >= Perception.FaintestSight) return FireLine.Free;
            line = FireLine.Hidden;
        }
        return line;
    }
}
