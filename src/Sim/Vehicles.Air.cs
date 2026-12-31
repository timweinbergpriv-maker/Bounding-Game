using System.Numerics;

namespace Bounding.Sim;

/// <summary>What a vehicle with a radar does against drones.</summary>
internal sealed partial class Vehicles
{
    /// <summary>
    /// Follows a drone with the turret and fires at it. False when there is none, or none that matters more than what is on the ground:
    /// one that only watches has to wait as long as an enemy is in view. The radar needs no light, so night and fog make no difference.
    /// </summary>
    private bool AimAtDrone(Vehicle vehicle)
    {
        if (vehicle.Values.AirDefence is not { } rules || world.Drones.Flying.Count == 0) return false;
        var commander = vehicle.Commander;
        if (commander.Gear is not { Left: > 0 } gear) return false;
        var rule = vehicle.Squad.Order?.FireRule ?? vehicle.Squad.Conduct.FireRule;
        // As everybody does, the crew defends itself against one that attacks whatever it was told.
        var minds = rule is FireRule.Free or FireRule.OnSight && vehicle.Target is not { IsVisible: true };
        if (world.Drones.TargetFor(vehicle, rules.FireRange, minds) is not { } drone) return false;
        if (!TurnTurret(vehicle, Formations.Facing(drone.Place - vehicle.Position)) || world.Tick < gear.ReadyFrom) return true;
        world.Rockets.FireAt(commander, drone, MathF.Abs(vehicle.Speed) > 1 ? vehicle.Values.MovingDispersion : 1);
        return true;
    }

    /// <summary>The last shells are for drones. Enemies on the ground get them only on order.</summary>
    private static bool IsSavedForDrones(Vehicle vehicle) => vehicle.Values.AirDefence is { } rules && vehicle.Commander.Gear is { } gear && gear.Left <= rules.Reserve;
}
