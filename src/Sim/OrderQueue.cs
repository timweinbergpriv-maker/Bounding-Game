using System.Numerics;

namespace Bounding.Sim;

/// <summary>What the player sees of an order that waits. Place is where it is for, or null when it has none.</summary>
/// <param name="Detail">The number of the approach, the deed, the work or the building, whichever the kind has.</param>
public readonly record struct QueuedStep(StepKind Kind, byte Detail, Vector2? Place);

public enum StepKind : byte
{
    Move,
    Attack,
    Act,
    Fortify,
    Build,
}

/// <summary>An order that waits for one squad.</summary>
/// <param name="Command">What the player ordered, for all the squads he told together.</param>
/// <param name="Place">Where this squad is to go for it, so that several do not end up at one place.</param>
/// <param name="Share">Which of all the men who build along a line are those of this squad.</param>
/// <param name="Building">The building to work at.</param>
/// <param name="Plan">The work that is marked out for it already, and its own pieces of that.</param>
internal sealed record QueuedOrder(Command Command, Vector2? Place, float Facing, (int First, int End, int All) Share = default, Structure? Building = null,
    [field: IfMissing] WorkPlan? Plan = null, [field: IfMissing] List<int>? Own = null)
{
    public QueuedStep Step => QueuedSteps.Of(Command, Place);
}

/// <summary>The orders a squad takes up one after the other. <see cref="Simulation"/> gives it the next one.</summary>
internal sealed class OrderQueue(World world, Squad squad)
{
    public const int MostOrders = 16;

    /// <summary>Two orders to go this close to each other mean one, as when the player clicks twice to have the squad run.</summary>
    private const float SameMetres = 2;

    /// <summary>Those who are still on their way when the squad has long been there do not hold it up any longer.</summary>
    private const float LongestWaitSeconds = 20;

    /// <summary>A leader needs a moment to get his men going. Only then it shows whether there is anything to do.</summary>
    private const float SettlingSeconds = 1.5f;

    private readonly List<QueuedOrder> _waiting = [];
    private int _begunAt = -100000;
    private int _arrivedAt = -1;

    public bool IsEmpty => _waiting.Count == 0;

    /// <summary>For the player to see.</summary>
    public QueuedStep[]? Steps => IsEmpty ? null : [.. _waiting.Select(order => order.Step)];

    /// <summary>Where the squad will be after all it has been told so far.</summary>
    public Vector2 End => _waiting.FindLast(order => order.Step.MovesSquad)?.Place
        ?? (squad.HasDestination && !HasArrived ? squad.OrderCentre : squad.Centre);

    /// <summary>True when the last thing it is told is to get into a vehicle, or when it sits in one with nothing else to do.</summary>
    public bool EndsAboard => IsEmpty ? squad.Ride is not null : _waiting[^1].Command is ActCommand { Deed: Deed.Board };

    /// <summary>True when it is still to get into that vehicle, which then waits for it.</summary>
    private bool BoardsLater(Vehicle vehicle) => _waiting.Exists(order => order.Command is ActCommand { Deed: Deed.Board, Target: var place } && vehicle.DistanceTo(place) <= Vehicles.BoardReach);

    /// <summary>True for a vehicle that only stands there because a squad is still to get in before it goes on.</summary>
    public bool WaitsForRiders => !IsEmpty && squad.Vehicle is { Way: null, Riding: Riding.None or Riding.Aboard, FirePlace: null } vehicle && HasRidersToCome(vehicle);

    private bool HasRidersToCome(Vehicle vehicle) => world.Squads.Exists(other => other.Player == squad.Player && other.Queue.BoardsLater(vehicle));

    /// <summary>True when it is still to work on that.</summary>
    public bool LeadsTo(WorkPlan plan) => _waiting.Exists(order => order.Plan == plan);

    public void Clear() => _waiting.Clear();

    /// <summary>Puts an order at the end.</summary>
    public void Add(QueuedOrder order)
    {
        if (_waiting.Count > 0 && IsSame(_waiting[^1], order)) _waiting[^1] = order;
        else if (_waiting.Count >= MostOrders) squad.Reasons.Refuse("Mehr Befehle auf einmal gehen nicht");
        else _waiting.Add(order);
    }

    /// <summary>True when the order only says once more where the squad is going right now, perhaps in another way.</summary>
    public bool RepeatsPresent(QueuedOrder order) => IsEmpty && !HasArrived && order.Command is MoveCommand && squad.HasDestination && squad.Tactics.Prey is null
        && order.Place is { } place && Vector2.Distance(place, squad.OrderCentre) <= SameMetres;

    /// <summary>The next order, when the squad is done with the one before. It is then no longer in the queue.</summary>
    public QueuedOrder? TakeNext()
    {
        if (IsEmpty) return null;
        if (squad.Leader is null)
        {
            Clear();
            return null;
        }
        if (world.Tick - _begunAt < World.Ticks(SettlingSeconds) || !IsDone()) return null;
        var next = _waiting[0];
        _waiting.RemoveAt(0);
        (_begunAt, _arrivedAt) = (world.Tick, -1);
        return next;
    }

    /// <summary>Deeds that are done beside what the squad is at. They leave the orders that wait alone.</summary>
    public static bool GoesAlong(Deed deed, Squad squad) => deed is Deed.Suppress or Deed.Smoke or Deed.Recover or Deed.Grenade or Deed.Scout or Deed.DroneStrike or Deed.Bombard
        || deed == Deed.Dismount && squad.Vehicle is not null;

    private static bool IsSame(QueuedOrder one, QueuedOrder other) => one.Command.GetType() == other.Command.GetType() && one.Command is MoveCommand or AttackCommand
        && one.Command.GetType() == other.Command.GetType() && one.Place is { } here && other.Place is { } there && Vector2.Distance(here, there) <= SameMetres;

    private bool HasArrived => squad.Vehicle is { } vehicle ? vehicle.Way is null : squad.Tactics.HasArrived;

    private bool IsDone()
    {
        if (world.Crossings.IsAtWork(squad) && !squad.Reasons.IsCutOff) return false;
        if (world.Operation is { } operation && (operation.IsAtWork(squad) && !squad.Reasons.IsCutOff || operation.IsTaking(squad))) return false;
        if (squad.Vehicle is { } vehicle) return IsDone(vehicle);
        // Aboard there is nothing more to do but to get out again.
        if (squad.Ride is { } ride) return ride.Riding == Riding.Aboard;
        // Nobody gets there: then the rest is all there is to do.
        if (squad.Reasons.IsCutOff && squad.HasDestination && squad.Tactics.IsDoneWithOrder(isPassing: true)) return true;
        if (world.Drones.TeamOf(squad)?.IsFlyingForPlayer == true) return false;
        if (!squad.Tactics.IsDoneWithOrder(isPassing: true)) return false;
        if (_arrivedAt < 0) _arrivedAt = world.Tick;
        return _waiting[0].Command is MoveCommand or AttackCommand && !IsAtHouse || squad.Tactics.IsDoneWithOrder(isPassing: false)
            || world.Tick - _arrivedAt >= World.Ticks(LongestWaitSeconds);
    }

    /// <summary>A house is only taken once the men are in it.</summary>
    private bool IsAtHouse => squad.HasDestination && world.Map.HouseAt(squad.OrderCentre) is not null;

    private bool IsDone(Vehicle vehicle)
    {
        if (vehicle.Way is not null || vehicle.Riding is Riding.GettingIn or Riding.GettingOut || vehicle.FirePlace is not null) return false;
        if (HasRidersToCome(vehicle)) return false;
        // Told to attack, it stays until nobody is left to fire at around there.
        return squad.Tactics.Prey is not { } enemy || !vehicle.Commander.Knowledge.Contacts.Any(contact =>
            contact.IsVisible && Vector2.Distance(contact.Position, enemy) <= Pursuit.SameEnemyMetres);
    }
}

/// <summary>What the simulation and the display both have to know about orders that wait.</summary>
public static class QueuedSteps
{
    public static QueuedStep Of(Command command, Vector2? place) => command switch
    {
        MoveCommand move => new(StepKind.Move, (byte)(move.Order.Approach ?? Approach.Careful), place),
        AttackCommand attack => new(StepKind.Attack, (byte)attack.Way, place),
        ActCommand act => new(StepKind.Act, (byte)act.Deed, act.Deed is Deed.BreakAway or Deed.Dismount ? null : place),
        FortifyCommand build => new(StepKind.Fortify, (byte)build.Kind, place),
        BuildCommand build => new(StepKind.Build, (byte)build.Kind, place),
        _ => throw new ArgumentException("This order cannot wait."),
    };

    extension(QueuedStep step)
    {
        /// <summary>True when the squad goes to the place, false when it only fires, throws or flies there.</summary>
        public bool MovesSquad => step.Place is not null && (step.Kind != StepKind.Act || (Deed)step.Detail is Deed.Storm or Deed.Recover or Deed.Board or Deed.Clear or Deed.Entrench or Deed.Demolish or Deed.Mend);
    }

    /// <summary>Where each of several squads goes that are told together, and which way it looks there.</summary>
    /// <param name="squads">With the places where they will be when their turn comes.</param>
    /// <param name="fallback">Which way to look when they are there already.</param>
    public static IEnumerable<(int Id, Vector2? Place, float Facing)> Places(Command command, List<SquadPlace> squads, float fallback)
    {
        if ((command as MoveCommand)?.Order is { } order || (order = (command as AttackCommand)?.Order!) is not null)
        {
            var facing = order.Facing ?? Formations.TravelFacing(squads, order.Target, fallback);
            return Formations.Spread(order.Formation, squads, order.Target, facing).Select(squad => (squad.Id, (Vector2?)squad.Centre, facing));
        }
        Vector2? place = command switch
        {
            ActCommand act => act.Target,
            FortifyCommand build => WorkLayout.Middle(build.Path),
            BuildCommand build => build.Position,
            _ => null,
        };
        return squads.Select(squad => (squad.Id, place, fallback));
    }
}
