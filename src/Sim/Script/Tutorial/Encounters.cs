namespace Bounding.Sim;

/// <summary>A kind of troops in a match, either among the player's own or seen with the enemy.</summary>
public readonly record struct Encounter(SquadType Type, bool IsEnemy);

/// <summary>Which kinds of troops the player has before him, and which lesson tells about them.</summary>
public static class Encounters
{
    /// <summary>The lesson in full about a kind of troops, or null for riflemen, whom every lesson is about.</summary>
    public static Scenario? LessonFor(SquadType type) => IdFor(type) is { } id ? Tutorial.Details.First(lesson => lesson.Id == id) : null;

    private static string? IdFor(SquadType type) => type switch
    {
        SquadType.Rifle => null,
        SquadType.MachineGun => "tutorial_contact",
        SquadType.Engineer => "tutorial_obstacles",
        SquadType.Medic => "tutorial_wounded",
        SquadType.AntiTank or SquadType.Mortar or SquadType.Marksman => "tutorial_heavy",
        SquadType.Carrier or SquadType.Tank or SquadType.FightingVehicle => "tutorial_armour",
        SquadType.Drone or SquadType.Jammer or SquadType.AntiAir => "tutorial_drones",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No lesson is named for this kind of troops."),
    };

    /// <summary>
    /// Everything in view, what threatens the player first. Of the enemy these are only vehicles and drones:
    /// which squad a man on foot belongs to cannot be seen.
    /// </summary>
    public static IEnumerable<Encounter> In(Snapshot now, int player)
    {
        foreach (var vehicle in now.Vehicles)
            if (vehicle.Player != player && !vehicle.IsWreck) yield return new(CrewOf(vehicle.Type), true);
        if (now.Air.Drones.Any(drone => drone.Player != player)) yield return new(SquadType.Drone, true);
        foreach (var squad in now.Squads)
            if (squad.Player == player) yield return new(squad.Type, false);
    }

    private static SquadType CrewOf(VehicleType vehicle) => vehicle switch
    {
        VehicleType.Carrier => SquadType.Carrier,
        VehicleType.Tank => SquadType.Tank,
        VehicleType.FightingVehicle => SquadType.FightingVehicle,
        VehicleType.AntiAir => SquadType.AntiAir,
        _ => throw new ArgumentOutOfRangeException(nameof(vehicle), vehicle, "No crew is named for this vehicle."),
    };
}
