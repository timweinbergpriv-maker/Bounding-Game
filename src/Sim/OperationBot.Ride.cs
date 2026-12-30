using System.Numerics;

namespace Bounding.Sim;

/// <summary>How squads of the computer player get to a distant goal: a carrier nobody needs fetches them, takes them along and lets them out shortly before it.</summary>
public sealed partial class OperationBot
{
    /// <summary>A shorter way is quicker on foot than getting in and out.</summary>
    private const float LeastRide = 130;

    /// <summary>A carrier drives this many times as fast as men walk, so it may come from so much farther.</summary>
    private const float FasterThanMen = 3;

    /// <summary>A squad this close walks over to the carrier and gets in.</summary>
    private const float CarrierNear = 35;

    /// <summary>The squad gets out this far before its goal, or sooner when an enemy is known this close to the carrier.</summary>
    private const float GetOutBefore = 45;
    private const float DangerToCarrier = 110;

    private const float LongestFetchSeconds = 90;
    private const float LongestBoardingSeconds = 60;
    private const float LongestRideSeconds = 120;

    private enum LiftStage : byte { Fetching, Boarding, UnderWay }

    /// <summary>A squad that a carrier takes along. Since is the tick at which the stage began, Damage that of the carrier when it was given the job.</summary>
    private sealed record Lift(int Carrier, int Riders, Vector2 Goal, LiftStage Stage, int Since, float Damage);

    [IfMissing(From = nameof(NoLifts))] private readonly List<Lift> _lifts = [];
    private List<Lift> NoLifts() => [];

    private bool IsLifting(int squadId) => _lifts.Exists(lift => lift.Carrier == squadId);

    /// <summary>True when the squad is getting in or rides: then only the goal of the ride changes, or it would get out for every new order.</summary>
    private bool Rides(Unit squad, Order order)
    {
        var index = _lifts.FindIndex(lift => lift.Riders == squad.Id && lift.Stage != LiftStage.Fetching);
        if (index < 0) return false;
        _lifts[index] = _lifts[index] with { Goal = order.Target };
        return true;
    }

    private void Drive(Snapshot snapshot, List<Unit> units, List<Command> commands)
    {
        if (!Skill.Rides) return;
        for (var i = _lifts.Count - 1; i >= 0; i--)
        {
            if (GoOn(snapshot, _lifts[i], units, commands) is { } next) _lifts[i] = next;
            else _lifts.RemoveAt(i);
        }
        foreach (var carrier in snapshot.Vehicles)
        {
            if (carrier.Player != player || Balance.Default.Vehicles[carrier.Type].Seats == 0 || carrier is not { IsWreck: false, Aboard: 0 } || carrier.Damage >= NeedsRepair
                || IsLifting(carrier.SquadId) || IsThreatened(snapshot, carrier.Position)) continue;
            var seats = Balance.Default.Vehicles[carrier.Type].Seats;
            var squad = units.Where(unit => unit.Type != SquadType.Engineer && unit.Type.Part() != SquadPart.Armour && unit.Fit <= seats && !IsAttacking(unit) && !_lifts.Exists(lift => lift.Riders == unit.Id)
                    && Gain(unit) > 0 && !IsThreatened(snapshot, unit.Centre))
                .OrderByDescending(Gain).Cast<Unit?>().FirstOrDefault();
            if (squad is { } found) _lifts.Add(new(carrier.SquadId, found.Id, _goals[found.Id], LiftStage.Fetching, snapshot.Tick, carrier.Damage));

            float Gain(Unit unit) => _goals.TryGetValue(unit.Id, out var goal)
                ? Vector2.Distance(unit.Centre, goal) - LeastRide - Vector2.Distance(carrier.Position, unit.Centre) / FasterThanMen : 0;
        }
    }

    /// <summary>The next step of a ride, or null when it is over.</summary>
    private Lift? GoOn(Snapshot snapshot, Lift lift, List<Unit> units, List<Command> commands)
    {
        var riders = units.Find(unit => unit.Id == lift.Riders);
        var carrier = snapshot.Vehicles.FirstOrDefault(vehicle => vehicle.SquadId == lift.Carrier && vehicle.Player == player);
        if (riders.Men is null || carrier.Player != player || carrier.IsWreck)
        {
            // Whoever is left gets his order once more.
            _goals.Remove(lift.Riders);
            return null;
        }
        var seconds = (snapshot.Tick - lift.Since) / (float)Simulation.TicksPerSecond;
        var isInDanger = carrier.Damage > lift.Damage + 0.05f || IsThreatened(snapshot, carrier.Position);
        switch (lift.Stage)
        {
            case LiftStage.Fetching:
                var goal = _goals.GetValueOrDefault(lift.Riders, riders.Centre);
                if (isInDanger || seconds > LongestFetchSeconds || Vector2.Distance(riders.Centre, goal) < LeastRide) break;
                if (Vector2.Distance(riders.Centre, carrier.Position) > CarrierNear)
                {
                    DriveTo(riders.Centre);
                    return lift;
                }
                commands.Add(new ActCommand([lift.Riders], Deed.Board, carrier.Position));
                _goals.Remove(lift.Carrier);
                return lift with { Goal = goal, Stage = LiftStage.Boarding, Since = snapshot.Tick };
            case LiftStage.Boarding when !isInDanger && seconds <= LongestBoardingSeconds:
                if (!riders.Men.TrueForAll(man => man.IsAboard)) return lift;
                DriveTo(lift.Goal);
                return lift with { Stage = LiftStage.UnderWay, Since = snapshot.Tick };
            case LiftStage.UnderWay when !isInDanger && seconds <= LongestRideSeconds && Vector2.Distance(carrier.Position, lift.Goal) > GetOutBefore:
                DriveTo(lift.Goal);
                return lift;
            default:
                // A squad inside gets out first when it is told to go somewhere.
                commands.Add(new StopCommand([lift.Carrier]));
                commands.Add(new MoveCommand([lift.Riders], new Order(lift.Goal)));
                (_goals[lift.Riders], _orderedAt[lift.Riders]) = (lift.Goal, snapshot.Tick);
                break;
        }
        _goals.Remove(lift.Carrier);
        return null;

        void DriveTo(Vector2 place) => Send(snapshot, units.Find(unit => unit.Id == lift.Carrier), new Order(place, Approach: Approach.Fast), commands);
    }

    private bool IsThreatened(Snapshot snapshot, Vector2 place) =>
        snapshot.Soldiers.Any(man => man.Player != player && man.Wound < Wound.Critical && Vector2.Distance(man.Position, place) < DangerToCarrier)
        || snapshot.Vehicles.Any(vehicle => vehicle.Player != player && !vehicle.IsWreck && Vector2.Distance(vehicle.Position, place) < DangerToCarrier);
}
