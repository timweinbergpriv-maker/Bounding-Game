using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Why a squad does not do what its player asked. An order that cannot be carried out is
/// explained for a while; a place nobody can get to is explained as long as the order stands.
/// </summary>
internal sealed class Reasons(World world, Squad squad)
{
    private const float RefusalSeconds = 12;

    /// <summary>A squad this near to where it was sent has got there, although not to the very spot.</summary>
    private const int NearEnoughMetres = 15;

    private string? _refusal;
    private int _refusedUntil;

    /// <summary>Why the last order was not taken, as long as that is news.</summary>
    public string? Refusal => world.Tick < _refusedUntil ? _refusal : null;

    /// <summary>True when there is no way to where the squad was sent, for example over a river without a bridge.</summary>
    public bool IsCutOff { get; private set; }

    public void Refuse(string reason) => (_refusal, _refusedUntil) = (reason, world.Tick + World.Ticks(RefusalSeconds));

    /// <summary>A new order: whatever was said about the last one is over.</summary>
    public void Forget() => (_refusal, IsCutOff) = (null, false);

    public void NoteGoal(Vector2 goal)
    {
        var (map, places) = (world.Map, world.Places);
        // A crew in its vehicle has its own ways, and Vehicles tells when there is none.
        if (squad.Vehicle is not null || squad.Leader is not { } leader)
        {
            IsCutOff = false;
            return;
        }
        var here = map.CellOf(leader.Position);
        int x = (int)goal.X, z = (int)goal.Y;
        for (var radius = 0; radius <= NearEnoughMetres; radius++)
        {
            for (var dz = -radius; dz <= radius; dz++)
            {
                var step = Math.Abs(dz) == radius ? 1 : Math.Max(1, 2 * radius);
                for (var dx = -radius; dx <= radius; dx += step)
                {
                    if (!map.Contains(x + dx, z + dz) || !places.CanStandAt(x + dx, z + dz) || !map.AreConnected(here, map.Index(x + dx, z + dz))) continue;
                    IsCutOff = false;
                    return;
                }
            }
        }
        IsCutOff = true;
    }

    /// <summary>Why a squad of this kind can never do that, or not from where it sits; null when it can.</summary>
    public string? WhyUnable(Deed deed)
    {
        if (squad.Vehicle is { } vehicle) return deed switch
        {
            Deed.Suppress or Deed.Storm or Deed.BreakAway => null,
            Deed.Bombard => vehicle.Values.Cannon is null ? "Hat keine schwere Waffe" : null,
            Deed.Dismount => vehicle.Riders is null ? "Niemand fährt mit" : null,
            _ => NotByVehicle,
        };
        if (squad.Ride is not null) return deed is Deed.Dismount or Deed.Board ? null : NotAboard;
        return deed switch
        {
            Deed.Dismount => "Sitzt in keinem Fahrzeug",
            Deed.Clear or Deed.Entrench when squad.Type != SquadType.Engineer => OnlyEngineers,
            Deed.Scout or Deed.DroneStrike when world.Drones.TeamOf(squad) is null => "Hat keine Drohnen",
            Deed.Bombard when !squad.Members.Any(man => man.Gear?.Type is GearType.Mortar or GearType.Launcher) => "Hat keine schwere Waffe",
            _ => null,
        };
    }

    public string? WhyUnable(WorkKind work) => squad.Vehicle is not null ? NotByVehicle : squad.Ride is not null ? NotAboard
        : work.CanBeBuiltBy(squad.Type) ? null : OnlyEngineers;

    /// <summary>Why nobody of them can fire at the place.</summary>
    public string WhyNoFire(Vector2 target)
    {
        var armed = squad.Fit.Where(man => man.Weapon.Rounds + man.Weapon.SpareMagazines > 0).ToList();
        return armed.Count == 0 ? "Keine Munition"
            : !armed.Any(man => IsInWeaponRange(man, target)) ? "Zu weit weg zum Schießen"
            : NoLine;
    }

    private const string NotByVehicle = "Geht nicht mit einem Fahrzeug";
    private const string NotAboard = "Geht nicht im Fahrzeug, erst absitzen";
    private const string OnlyEngineers = "Das können nur Pioniere";
    public const string NoLine = "Kein freies Schussfeld dorthin";
    public const string OwnMen = "Eigene Leute zu nah am Ziel";

    public static bool IsInWeaponRange(Soldier man, Vector2 target) => Vector2.Distance(man.Position, target) <= man.Weapon.Values.Range;

    public static string TooFarOrNear(float distance, float shortest, float range) =>
        distance < shortest ? "Zu nah dran, mehr Abstand nötig" : distance > range ? "Zu weit weg, näher heran" : NoLine;
}
