using System.Numerics;

namespace Bounding.Sim;

public enum VehicleType : byte
{
    /// <summary>An armoured carrier on eight wheels with a machine gun on its roof.</summary>
    Carrier,

    /// <summary>On tracks, with thick armour in front and a large gun in the turret.</summary>
    Tank,

    /// <summary>On tracks, with an automatic gun in its turret and seats for a squad.</summary>
    FightingVehicle,

    /// <summary>On eight wheels, with a radar and a fast gun that brings down drones.</summary>
    AntiAir,
}

/// <summary>
/// A vehicle as everybody sees it. Facing is that of the hull, the turret turns freely and its
/// facing counts from the same zero. Speed is below zero while it backs up. Damage runs from 0 to 1.
/// </summary>
public readonly record struct VehicleState(
    int Id, int SquadId, int Player, VehicleType Type, Vector2 Position, float Facing, float TurretFacing,
    float Speed, float Damage, bool IsWreck, int Aboard = 0, bool IsOpen = false);

/// <summary>
/// An armoured vehicle. Its crew is a squad like any other and sits inside: it gets its orders,
/// knows its enemies and talks over the radio as every squad does, but the vehicle moves and fights for it.
/// </summary>
public sealed class Vehicle
{
    internal Vehicle(int id, VehicleType type, Squad squad, Vector2 position, float facing)
    {
        (Id, Type, Squad, Position, Facing, TurretFacing) = (id, type, squad, position, facing, facing);
    }

    public int Id { get; }
    public VehicleType Type { get; }
    public Squad Squad { get; }
    public VehicleValues Values => Balance.Default.Vehicles[Type];

    /// <summary>The man everything goes through: he looks out and fires, and whoever sees the vehicle knows it by his number.</summary>
    public Soldier Commander => Squad.Members[0];

    public Vector2 Position { get; internal set; }
    public float Facing { get; internal set; }
    public float TurretFacing { get; internal set; }
    public float Speed { get; internal set; }

    /// <summary>0 for a sound vehicle, 1 for a wreck.</summary>
    public float Damage { get; internal set; }

    public bool IsWreck { get; internal set; }
    public Vector2 Velocity => Formations.Direction(Facing) * Speed;

    /// <summary>The way it takes, or null while it stands.</summary>
    internal List<Vector2>? Way { get; set; }

    internal float FinalFacing { get; set; }
    internal bool IsBackingUp { get; set; }

    /// <summary>It drives backwards because the street is too narrow to turn round in.</summary>
    internal bool IsBackingOut { get; set; }

    /// <summary>Where it was when somebody last looked whether it gets on, how it stood, and for how long it has wanted to since.</summary>
    internal Vector2 LastPlace { get; set; }
    internal float LastFacing { get; set; }
    internal float StuckSeconds { get; set; }

    /// <summary>How often it has tried to get free around one place, and that place.</summary>
    internal int Tries { get; set; }
    internal Vector2 TriedAt { get; set; }

    /// <summary>For so long it has driven to and fro around one place, and that place.</summary>
    internal float TreadSeconds { get; set; }
    internal Vector2 TreadAt { get; set; }

    /// <summary>For so long it still drives the other way, to have room for turning.</summary>
    internal float MakesRoomSeconds { get; set; }

    /// <summary>1 when it does so driving forwards, -1 backwards.</summary>
    internal int MakesRoomWay { get; set; }

    /// <summary>The place it was sent to, also when there is no way right up to it.</summary>
    internal Vector2? Goal { get; set; }

    /// <summary>
    /// Where it stands of its own accord, or null while it is on its way there. Pushed away or asked to make room it
    /// drives back to it afterwards.
    /// </summary>
    internal Vector2? Post { get; set; }
    internal bool IsReturning { get; set; }

    /// <summary>For so long it has been driving against one that stands.</summary>
    internal float PushSeconds { get; set; }

    /// <summary>A place the player wants to be fired at, until the tick.</summary>
    internal Vector2? FirePlace { get; set; }
    internal int FirePlaceUntil { get; set; }

    internal Contact? Target { get; set; }

    /// <summary>So many shells are still to go to the place it was told to fire at.</summary>
    internal int ShellsOrdered { get; set; }

    /// <summary>Where the last hit struck, and how long that matters.</summary>
    internal Vector2 HurtFrom { get; set; }
    internal int HurtUntil { get; set; }

    /// <summary>The squad that rides along, gets in or gets out.</summary>
    internal Squad? Riders { get; set; }

    internal Riding Riding { get; set; }

    /// <summary>What the squad is to do once everybody is out.</summary>
    internal (Order Order, Vector2 Centre, float Facing)? AfterRide { get; set; }

    /// <summary>
    /// How far those it waits for still have to come, all together, and the tick until which they have to get on
    /// with it. Whoever is not inside by then stays behind.
    /// </summary>
    [field: IfMissing(float.MaxValue)] internal float MissingMetres { get; set; } = float.MaxValue;
    internal int WaitsUntil { get; set; }

    /// <summary>The tick in which it was told to drive while men still got in, or -1.</summary>
    [field: IfMissing(-1)] internal int HurriedAt { get; set; } = -1;

    /// <summary>The tick from which the next man can pass the ramp.</summary>
    internal int NextMan { get; set; }

    /// <summary>The ramp stays down until the tick.</summary>
    internal int OpenUntil { get; set; }

    /// <summary>The ground right behind the ramp.</summary>
    internal Vector2 Ramp => Position - Formations.Direction(Facing) * (Values.Length / 2 + 1.5f);

    /// <summary>The tick from which it can get the next magazine.</summary>
    internal int RefillFrom { get; set; }
    internal int RoundsInBurst { get; set; }
    internal int NextRound { get; set; }

    /// <summary>The place in the frame of the hull: metres to the front and to the right.</summary>
    internal Vector2 Local(Vector2 place)
    {
        var (ahead, offset) = (Formations.Direction(Facing), place - Position);
        return new Vector2(Vector2.Dot(offset, ahead), Vector2.Dot(offset, new Vector2(-ahead.Y, ahead.X)));
    }

    /// <summary>Metres from the place to the hull, 0 inside.</summary>
    internal float DistanceTo(Vector2 place)
    {
        var local = Vector2.Abs(Local(place)) - new Vector2(Values.Length, Values.Width) / 2;
        return Vector2.Max(local, Vector2.Zero).Length();
    }
}

/// <summary>What the passengers of a vehicle are doing.</summary>
internal enum Riding : byte
{
    None,
    GettingIn,
    Aboard,
    GettingOut,
}

/// <summary>Everything that drives and is armoured: how it moves, what it fires at and what a hit does to it.</summary>
internal sealed partial class Vehicles(World world)
{
    /// <summary>How far the middle of a man stays away from the side of a vehicle.</summary>
    private const float ManClearance = 0.4f;
    private const int ThinkInterval = 5;
    private const float WaypointMetres = 2.5f;
    private const float ArrivalMetres = 0.8f;
    private const float BackUpMetres = 60;
    private const float FreshSeconds = 20;
    private const float MostUncertain = 12;
    private const float AlignedDegrees = 3;
    private const float FirePlaceSeconds = 12;

    /// <summary>There is no direction to a place this near.</summary>
    private const float NoDirectionMetres = 1;
    private const float BombardSeconds = 60;

    /// <summary>So many men this close together are worth a shell.</summary>
    private const int WorthAShell = 3;
    private const float GroupMetres = 5;

    /// <summary>A hit that does less than this bounces off.</summary>
    private const float LeastThrough = 0.15f;
    private const float LeastThroughOfSmall = 0.03f;
    private const float LookAheadMetres = 7;
    private const float RethinkSeconds = 1.5f;
    private const int MostTries = 8;

    /// <summary>Turning round on the spot takes less than this.</summary>
    private const float TreadsFor = 20;
    private const float MakesRoomFor = 1.6f;

    /// <summary>A vehicle that wants to drive and has got no further than this, nor turned by so much, is stuck.</summary>
    private const float ProgressMetres = 0.5f;
    private const float ProgressTurn = 0.2f;

    /// <summary>So far away from where it was stuck it is free again.</summary>
    private const float FreeMetres = 9;

    /// <summary>Further from where it was sent than this, for example across a river, it has not arrived.</summary>
    private const float NotThereMetres = 15;
    private const float WithdrawMetres = 50;

    /// <summary>So near to the ramp a man can climb in.</summary>
    private const float RampMetres = 3;
    /// <summary>A squad told to get in at a place means the vehicle this near to it.</summary>
    internal const float BoardReach = 6;
    private const float SecondsPerMan = 0.75f;

    /// <summary>For so long it waits for men who come no nearer, and for less when it is to drive.</summary>
    private const float WaitsSeconds = 20;
    private const float WaitsWhenHurriedSeconds = 6;

    /// <summary>Told to drive once more after so long, it leaves at once.</summary>
    private const float ImpatientSeconds = 2;

    /// <summary>The ramp stays down for so long after the last man.</summary>
    private const float OpenSeconds = 2.5f;
    private const float SpreadMetres = 5;

    /// <summary>After so long against one that stands it backs off to drive round it.</summary>
    private const float PushesFor = 0.6f;

    /// <summary>One that was pushed further than this drives back, once nobody drives so near to it or to its place.</summary>
    private const float OffPostMetres = 2.5f;
    private const float BusyMetres = 16;

    /// <summary>A lorry this near has one of its side that stands on the road go off it.</summary>
    private const float LorryComesMetres = 45;
    private const float RoadAroundMetres = 26;

    /// <summary>From the middle of the road to the side of a vehicle beside it a lorry needs this much.</summary>
    private const float RoadsideMetres = 2.6f;

    /// <summary>A tank fires at an enemy from no further away than this when it can choose, and does not go nearer of its own accord.</summary>
    private const float FarthestFire = 180;
    private const float NearestFire = 25;
    private const float ApartMetres = 10;

    /// <summary>So much of the way ahead is kept free by those who are asked to.</summary>
    private const float AsksForMetres = 20;

    /// <summary>So fast it drives past somebody who lies in its way, while others pull him aside from so far ahead of it.</summary>
    private const float PastMen = 1.2f;
    private const float PullsAhead = 3;
    private const float LyingClearance = 0.8f;
    private const float PulledMetres = 0.06f;

    /// <summary>Hit this badly, a crew no longer fights it out.</summary>
    private const float BadlyDamaged = 0.5f;
    private const float OneBlowSeconds = 2;

    private readonly List<Vehicle> _all = [];

    public IReadOnlyList<Vehicle> All => _all;

    /// <summary>Puts the men of a new squad into their vehicle.</summary>
    public void Man(Squad squad, VehicleType type, Vector2 place, float facing)
    {
        var vehicle = new Vehicle(_all.Count, type, squad, place, facing);
        vehicle.Position = world.Navigation.NearestDrivable(place, spot => world.Hulls.Fits(vehicle, spot, facing));
        _all.Add(vehicle);
        squad.Vehicle = vehicle;
        foreach (var man in squad.Members)
        {
            world.Places.Release(man);
            man.Vehicle = vehicle;
        }
        vehicle.Commander.Weapon = new Weapon(vehicle.Values.Weapon) { SpareMagazines = vehicle.Values.SpareMagazines };
        if (vehicle.Values.Cannon is { } cannon) vehicle.Commander.Gear = new Gear(cannon.Gear);
        Carry(vehicle);
    }

    public void Clear() => _all.Clear();

    /// <summary>Sends it to a place. It backs up when that is close behind it.</summary>
    public void Drive(Vehicle vehicle, Vector2 goal, float facing)
    {
        if (vehicle.IsWreck) return;
        // Sent together with others, one at the end of the row may have got its place beyond the edge.
        goal = Pursuit.OnMap(world.Map, goal);
        (vehicle.Post, vehicle.IsReturning, vehicle.PushSeconds) = (null, false, 0);
        vehicle.Way = FindWay(vehicle, goal);
        vehicle.FinalFacing = facing;
        (vehicle.StuckSeconds, vehicle.Tries, vehicle.MakesRoomSeconds, vehicle.TreadSeconds) = (0, 0, 0, 0);
        vehicle.LastPlace = vehicle.TriedAt = vehicle.TreadAt = vehicle.Position;
        vehicle.Goal = goal;
        if (vehicle.Way is not [_, ..])
        {
            // Sent to where it stands already, it has nothing to do.
            if (Vector2.Distance(vehicle.Position, goal) > NotThereMetres) GiveUp(vehicle);
            return;
        }
        vehicle.IsBackingUp = vehicle.Local(vehicle.Way[^1]).X < 0 && Vector2.Distance(vehicle.Position, vehicle.Way[^1]) < BackUpMetres
            && MathF.Abs(Turn(vehicle.Facing, facing)) < MathF.PI / 2;
        vehicle.Commander.OrderedPlace = vehicle.Way[^1];
        vehicle.Squad.NoteWay([vehicle.Position, .. vehicle.Way]);
    }

    private List<Vector2>? FindWay(Vehicle vehicle, Vector2 goal)
    {
        if (world.Navigation.FindForVehicle(vehicle.Squad.Player, vehicle.Position, goal) is not { } way) return null;
        List<Vector2> points = [vehicle.Position, .. way];
        // Seen from the other end, the way out of a narrow stretch is the way into one.
        for (var turn = 0; turn < 2; turn++)
        {
            LineUp(vehicle, points);
            points.Reverse();
        }
        return points[1..];
    }

    /// <summary>
    /// Before a bridge or a narrow street a vehicle has to turn while it is still in the open: once
    /// its front is between the walls it is too late. So it gets a point in line with the stretch, a
    /// little in front of it, where there is room for that.
    /// </summary>
    private void LineUp(Vehicle vehicle, List<Vector2> points)
    {
        const float before = 4.5f;
        const int strides = 4;
        var (navigation, player) = (world.Navigation, vehicle.Squad.Player);
        for (var i = 1; i < points.Count - 1; i++)
        {
            if (!navigation.IsWideOpen(player, points[i - 1], points[i]) || navigation.IsWideOpen(player, points[i], points[i + 1])) continue;
            var along = Vector2.Normalize(points[Math.Min(points.Count - 1, i + strides)] - points[i]);
            if (Vector2.Dot(Vector2.Normalize(points[i] - points[i - 1]), along) > 0.98f) continue;
            var place = points[i] - along * before;
            if (!navigation.CanDriveStraight(points[i - 1], place) || !world.Hulls.CanPass(vehicle, place, points[i])) continue;
            points.Insert(i, place);
            i++;
        }
    }

    private void GiveUp(Vehicle vehicle)
    {
        Halt(vehicle);
        vehicle.Squad.Tactics.Explain("Findet keinen Weg zum Ziel");
        world.Report(vehicle.Squad, "Kommen nicht weiter.");
    }

    public void Halt(Vehicle vehicle)
    {
        vehicle.Way = null;
        (vehicle.Post, vehicle.IsReturning) = (null, false);
        vehicle.Commander.OrderedPlace = null;
    }

    /// <summary>What the player tells a crew to do at once.</summary>
    public void Act(Vehicle vehicle, Deed deed, Vector2 target)
    {
        switch (deed)
        {
            case Deed.Suppress:
                if (WhyNoFire(vehicle, target, isShell: false) is { } silent)
                {
                    Refuse(vehicle, silent);
                    break;
                }
                (vehicle.FirePlace, vehicle.FirePlaceUntil, vehicle.ShellsOrdered) = (target, world.Tick + World.Ticks(FirePlaceSeconds), 0);
                world.Acknowledge(vehicle.Squad, "Verstanden.");
                break;
            case Deed.Bombard when vehicle.Values.Cannon is { } cannon:
                if (WhyNoFire(vehicle, target, isShell: true) is { } reason)
                {
                    Refuse(vehicle, reason);
                    break;
                }
                (vehicle.FirePlace, vehicle.FirePlaceUntil, vehicle.ShellsOrdered) = (target, world.Tick + World.Ticks(BombardSeconds), cannon.ShellsOrdered);
                world.Acknowledge(vehicle.Squad, "Verstanden.");
                break;
            case Deed.Storm:
                Hurry(vehicle);
                vehicle.Squad.Head(target, Formations.Facing(target - vehicle.Position + new Vector2(0.01f, 0)));
                Drive(vehicle, target, vehicle.Squad.OrderFacing);
                world.Acknowledge(vehicle.Squad, "Verstanden. Rücken vor.");
                break;
            case Deed.BreakAway:
                Withdraw(vehicle);
                break;
            case Deed.Dismount:
                LetOut(vehicle);
                break;
        }
    }

    private void Refuse(Vehicle vehicle, string reason)
    {
        vehicle.Squad.Reasons.Refuse(reason);
        world.Report(vehicle.Squad, "Kein Schussfeld. Brauchen neue Stellung.");
    }

    /// <summary>Why the gun cannot fire at the place from here, or null. On the move that may change, so only its range counts.</summary>
    private string? WhyNoFire(Vehicle vehicle, Vector2 target, bool isShell)
    {
        var (commander, isMoving) = (vehicle.Commander, vehicle.Way is not null);
        var distance = Vector2.Distance(vehicle.Position, target);
        if (distance < NoDirectionMetres) return Reasons.TooFarOrNear(distance, NoDirectionMetres, float.MaxValue);
        if (!isShell)
        {
            return isMoving ? null : distance > commander.Weapon.Values.Range ? "Zu weit weg zum Schießen"
                : CanHit(commander, target, 1) ? null : Reasons.NoLine;
        }
        var values = vehicle.Values.Cannon!;
        if (commander.Gear is not { Left: > 0 }) return "Keine Granaten mehr";
        if (isMoving) return null;
        if (distance < values.ShortestRange || distance > values.Range) return Reasons.TooFarOrNear(distance, values.ShortestRange, values.Range);
        if (world.Soldiers.Any(man => man.Squad.Player == vehicle.Squad.Player && man.Condition.IsAlive && man.Vehicle != vehicle
            && Vector2.Distance(man.Position, target) < values.OwnMenClearance)) return Reasons.OwnMen;
        return world.Combat.IsLineFree(commander, target) && world.Rockets.AimFrom(commander, target, 1) is not null ? null : Reasons.NoLine;
    }

    public void Update()
    {
        foreach (var vehicle in _all)
        {
            if (vehicle.IsWreck) continue;
            Transfer(vehicle);
            Move(vehicle);
            if ((world.Tick + vehicle.Id) % ThinkInterval == 0) vehicle.Target = Choose(vehicle);
            Aim(vehicle);
            Carry(vehicle);
        }
        foreach (var vehicle in _all) MakeRoom(vehicle.Position, vehicle.Facing, new Vector2(vehicle.Values.Length, vehicle.Values.Width) / 2, vehicle.Speed);
        foreach (var lorry in world.Operation?.Trucks ?? [])
            if (!lorry.IsWreck) MakeRoom(lorry.Position, lorry.Facing, Lorries.Half, lorry.IsHeld || lorry.Unloading > 0 || lorry.WaitSeconds > 0 ? 0 : 1);
    }

    /// <summary>Has a squad get into the own vehicle at the place, if there is room for all of it.</summary>
    public void Board(Squad squad, Vector2 place)
    {
        if (squad.Vehicle is not null) return;
        var vehicle = _all.Where(vehicle => !vehicle.IsWreck && vehicle.Squad.Player == squad.Player && vehicle.DistanceTo(place) <= BoardReach)
            .MinBy(vehicle => vehicle.DistanceTo(place));
        if (squad.Ride is not null && vehicle != squad.Ride) squad.Reasons.Refuse("Sitzt schon in einem Fahrzeug");
        if (vehicle is null && squad.Ride is null) squad.Reasons.Refuse("Dort steht kein eigenes Fahrzeug");
        if (vehicle is null || squad.Ride == vehicle) return;
        if (squad.Ride is null && !world.Map.AreConnected(world.Map.CellOf(squad.Leader!.WayOut), world.Map.CellOf(vehicle.Position)))
        {
            squad.Reasons.Refuse("Findet keinen Weg dorthin");
            return;
        }
        if (vehicle.Riders is not null || squad.Fit.Count(CanGetIn) > vehicle.Values.Seats)
        {
            squad.Reasons.Refuse("Kein Platz mehr im Fahrzeug");
            world.Report(vehicle.Squad, "Kein Platz mehr.");
            return;
        }
        if (squad.Ride is not null) return;
        if (!squad.Fit.Any(CanGetIn))
        {
            squad.Reasons.Refuse("Schwerverletzte können nicht einsteigen");
            return;
        }
        Halt(vehicle);
        squad.Tactics.Reset();
        (squad.Ride, vehicle.Riders, vehicle.Riding) = (vehicle, squad, Riding.GettingIn);
        (vehicle.MissingMetres, vehicle.HurriedAt) = (float.MaxValue, -1);
        foreach (var man in squad.Fit) man.Duty = null;
        world.Acknowledge(squad, "Verstanden. Sitzen auf.");
    }

    /// <summary>Lets the passengers out behind the vehicle.</summary>
    public void LetOut(Vehicle vehicle)
    {
        if (vehicle.Riders is not { } riders || vehicle.Riding == Riding.GettingOut) return;
        vehicle.Riding = Riding.GettingOut;
        world.Report(riders, "Sitzen ab.");
    }

    /// <summary>The same for a squad that has somewhere to go once it is out.</summary>
    public void LetOut(Squad squad, Order order, Vector2 centre, float facing)
    {
        var vehicle = squad.Ride!;
        vehicle.AfterRide = (order, centre, facing);
        LetOut(vehicle);
    }

    /// <summary>True when the squad was still outside and now stays there. Whoever already sits inside stays there as well.</summary>
    public bool StopBoarding(Squad squad)
    {
        var vehicle = squad.Ride!;
        if (vehicle.Riding != Riding.GettingIn) return false;
        LetOut(vehicle);
        return true;
    }

    /// <summary>Whoever cannot walk does not get in, and nobody waits for him.</summary>
    private static bool CanGetIn(Soldier man) => man.Condition.Wound < Wound.Severe && !man.IsCarried;

    /// <summary>
    /// The player sends it off while men still get in. The first time it takes along whoever is on his way without
    /// delay; told so again it leaves at once with those who are inside.
    /// </summary>
    public void Hurry(Vehicle vehicle)
    {
        if (vehicle.Riding != Riding.GettingIn) return;
        if (vehicle.HurriedAt < 0)
        {
            vehicle.HurriedAt = world.Tick;
            vehicle.WaitsUntil = Math.Min(vehicle.WaitsUntil, world.Tick + World.Ticks(WaitsWhenHurriedSeconds));
        }
        else if (world.Tick - vehicle.HurriedAt >= World.Ticks(ImpatientSeconds)) LeaveBehind(vehicle);
    }

    /// <summary>
    /// Drives off without those who did not get in, and tells the player so. They follow their squad on foot,
    /// which until then does without them.
    /// </summary>
    private void LeaveBehind(Vehicle vehicle)
    {
        var riders = vehicle.Riders!;
        DriveOff(vehicle);
        if (vehicle.Riders is null) riders.Reasons.Refuse("Nicht eingestiegen, das Fahrzeug wartet nicht länger");
    }

    /// <summary>The way back to where the squad was before the ride is no longer its business.</summary>
    private static void StayHere(Squad riders)
    {
        if (riders.HasDestination) riders.Head(riders.Gathering, riders.OrderFacing);
    }

    /// <summary>True as long as those who get in still come nearer, or have only just stopped doing so.</summary>
    private bool AreComing(Vehicle vehicle, List<Soldier> missing)
    {
        const float step = 1;
        var metres = missing.Sum(man => 1 + Vector2.Distance(man.Position, vehicle.Ramp));
        if (metres < vehicle.MissingMetres - step)
        {
            vehicle.MissingMetres = metres;
            vehicle.WaitsUntil = world.Tick + World.Ticks(vehicle.HurriedAt >= 0 ? WaitsWhenHurriedSeconds : WaitsSeconds);
        }
        return world.Tick < vehicle.WaitsUntil;
    }

    /// <summary>Brings the passengers in or out over the ramp, one after the other.</summary>
    private void Transfer(Vehicle vehicle)
    {
        if (vehicle.Riders is not { } riders) return;
        if (vehicle is { Riding: Riding.Aboard, Way: not null, Post: null }) MarkLeft(vehicle, riders);
        if (vehicle.Speed != 0) return;
        if (vehicle.Riding == Riding.Aboard)
        {
            if (vehicle.Way is not null) return;
            // One who was left behind has caught up with it.
            var outside = riders.Fit.Where(man => man.Vehicle is null && CanGetIn(man)).ToList();
            foreach (var man in outside)
                if (man.OrderedPlace is null || Vector2.Distance(man.OrderedPlace.Value, vehicle.Ramp) > RampMetres) man.Receive(vehicle.Ramp, vehicle.Facing);
            if (!outside.Exists(man => man.Condition.Pressure < Pressure.Pinned && Vector2.Distance(man.Position, vehicle.Ramp) < 2 * RampMetres)) return;
            (vehicle.Riding, vehicle.MissingMetres, vehicle.HurriedAt) = (Riding.GettingIn, float.MaxValue, -1);
        }
        if (vehicle.Riding == Riding.GettingIn)
        {
            var missing = riders.Fit.Where(man => man.Vehicle is null && CanGetIn(man)).ToList();
            if (missing.Count == 0)
            {
                // The last man is still on his way to his seat.
                if (world.Tick < vehicle.OpenUntil) return;
                DriveOff(vehicle);
                if (vehicle.Riders is not null && !riders.Members.Any(man => man.IsLeftBehind && man.Vehicle is null)) world.Report(riders, "Sind an Bord.");
                return;
            }
            if (!AreComing(vehicle, missing))
            {
                LeaveBehind(vehicle);
                return;
            }
            foreach (var man in missing)
            {
                if (man.OrderedPlace is null || Vector2.Distance(man.OrderedPlace.Value, vehicle.Ramp) > RampMetres) man.Receive(vehicle.Ramp, vehicle.Facing);
            }
            var nearest = missing.Where(man => Vector2.Distance(man.Position, vehicle.Ramp) < RampMetres).MinBy(man => Vector2.Distance(man.Position, vehicle.Ramp));
            if (nearest is null) return;
            Open(vehicle);
            if (world.Tick < vehicle.NextMan) return;
            nearest.OrderedPlace = null;
            nearest.Reconsider();
            nearest.Receive(nearest.Position, vehicle.Facing);
            nearest.OrderedPlace = null;
            world.Places.Release(nearest);
            nearest.Vehicle = vehicle;
            vehicle.NextMan = world.Tick + World.Ticks(SecondsPerMan);
            return;
        }

        Open(vehicle);
        if (world.Tick < vehicle.NextMan) return;
        vehicle.NextMan = world.Tick + World.Ticks(SecondsPerMan);
        if (riders.Members.FirstOrDefault(man => man.Vehicle == vehicle) is { } next)
        {
            next.Vehicle = null;
            next.RaisedTo = null;
            world.Places.Deploy(next, vehicle.Ramp);
            next.Reconsider();
            // Away from the ramp, to the left and to the right by turns.
            var turn = (next.Id % 2 == 0 ? 1 : -1) * (0.5f + next.Id % 3 * 0.4f);
            if (next.Condition.IsConscious) next.Receive(vehicle.Ramp - Formations.Direction(vehicle.Facing + turn) * SpreadMetres, vehicle.Facing);
            return;
        }
        (riders.Ride, vehicle.Riders, vehicle.Riding) = (null, null, Riding.None);
        if (vehicle.AfterRide is var (order, centre, facing))
        {
            // Engineers who got out to put up a building are still to do that.
            var (isBuilding, site) = (riders.IsBuilding, riders.Site);
            riders.Follow(order, centre, facing);
            if (isBuilding) riders.TakeSite(site);
        }
        else
        {
            riders.Tactics.Reset();
            StayHere(riders);
            // Who was just about to get in goes the last steps to the others.
            foreach (var man in riders.Fit)
                if (man.IsLeftBehind) man.Receive(world.Map.Outside(riders.Gathering), vehicle.Facing);
        }
        vehicle.AfterRide = null;
    }

    private void Open(Vehicle vehicle) => vehicle.OpenUntil = world.Tick + World.Ticks(OpenSeconds);

    /// <summary>Whoever is not inside by now stays behind.</summary>
    private void DriveOff(Vehicle vehicle)
    {
        if (vehicle.Riders is not { } riders) return;
        if (riders.Members.Any(man => man.Vehicle == vehicle))
        {
            vehicle.Riding = Riding.Aboard;
            return;
        }
        (riders.Ride, vehicle.Riders, vehicle.Riding) = (null, null, Riding.None);
        riders.Tactics.Reset();
        StayHere(riders);
    }

    /// <summary>It is on its way and some are not in it: from now on they follow on foot, and the player hears of it.</summary>
    private void MarkLeft(Vehicle vehicle, Squad riders)
    {
        var left = riders.Fit.Where(man => man.Vehicle is null && !man.IsLeftBehind).ToList();
        if (left.Count == 0) return;
        foreach (var man in left) (man.IsLeftBehind, man.IsAway) = (true, CanGetIn(man));
        riders.PassLead();
        world.Events.Add(new NewsEvent(riders.Player, News.LeftBehind, left[0].Position));
    }

    /// <summary>What an explosion does to the vehicles around it. The side it strikes counts.</summary>
    public void Strike(Vector2 place, Explosive explosive)
    {
        foreach (var vehicle in _all)
        {
            if (vehicle.IsWreck || !vehicle.Values.Hits.TryGetValue(explosive, out var hit) || vehicle.DistanceTo(place) > hit.Within) continue;
            var share = Harm(vehicle, place, explosive);
            if (share <= 0) continue;
            world.Events.Add(new ArmourEvent(new Vector3(place.X, world.Map.HeightAt(vehicle.Position) + vehicle.Values.Height / 2, place.Y), share >= (explosive == Explosive.AutocannonShell ? LeastThroughOfSmall : LeastThrough)));
            Suffer(vehicle, share * (0.7f + 0.6f * vehicle.Commander.Random.Next()), place);
        }
    }

    /// <summary>The bridge under them is gone. Nobody gets out.</summary>
    public void Sink(Bridge bridge)
    {
        foreach (var vehicle in _all.Where(vehicle => !vehicle.IsWreck && bridge.IsOnSpan(vehicle.Position)).ToList())
        {
            foreach (var man in vehicle.Squad.Members.Concat(vehicle.Riders?.Members ?? []).Where(man => man.Vehicle == vehicle && man.Condition.IsAlive).ToList())
                world.Combat.Strike(man, Wound.Dead);
            vehicle.Damage = 1;
            BurnOut(vehicle);
        }
    }

    /// <summary>The share of the vehicle an explosion of this kind takes that strikes it from the place: front, side and rear differ.</summary>
    internal float Harm(Vehicle vehicle, Vector2 place, Explosive explosive)
    {
        if (!vehicle.Values.Hits.TryGetValue(explosive, out var hit)) return 0;
        var local = vehicle.Local(place) / new Vector2(vehicle.Values.Length, vehicle.Values.Width);
        return MathF.Abs(local.X) < MathF.Abs(local.Y) ? hit.Side : local.X > 0 ? hit.Front : hit.Rear;
    }

    /// <summary>True when a vehicle or a wreck would stop a bullet on its way.</summary>
    internal bool IsInTheWay(Vector3 from, Vector3 to, Vehicle? except)
    {
        var reach = 1f;
        return FirstInLine(from, to, ref reach, except) is not null;
    }

    /// <summary>
    /// The first vehicle in the way from one point to another, and the share of the way to it.
    /// With a speed it is looked for where it will be when something that fast gets there.
    /// </summary>
    public Vehicle? FirstInLine(Vector3 from, Vector3 to, ref float reach, Vehicle? except = null, float speed = float.PositiveInfinity)
    {
        Vehicle? first = null;
        foreach (var vehicle in _all)
        {
            if (vehicle == except) continue;
            var drift = vehicle.Velocity * (Vector2.Distance(new(from.X, from.Z), vehicle.Position) / speed);
            Vector2 a = vehicle.Local(new Vector2(from.X, from.Z) - drift), b = vehicle.Local(new Vector2(to.X, to.Z) - drift);
            var half = new Vector2(vehicle.Values.Length, vehicle.Values.Width) / 2;
            var (enter, leave) = (0f, reach);
            if (!Clip(a.X, b.X - a.X, half.X, ref enter, ref leave) || !Clip(a.Y, b.Y - a.Y, half.Y, ref enter, ref leave)) continue;
            var ground = world.Map.HeightAt(vehicle.Position);
            float atEntry = float.Lerp(from.Y, to.Y, enter) - ground, atExit = float.Lerp(from.Y, to.Y, leave) - ground;
            // Whoever finds himself inside the hull, such as right after it was hit, still shoots out of it.
            if (enter <= 0) continue;
            if (MathF.Min(atEntry, atExit) > vehicle.Values.Height || MathF.Max(atEntry, atExit) < 0) continue;
            (first, reach) = (vehicle, enter);
        }
        return first;
    }

    /// <summary>True when no vehicle of the own side stands in the way of a rocket or a shell.</summary>
    public bool IsLineFree(Soldier gunner, Vector3 from, Vector3 to)
    {
        var reach = 1f;
        return FirstInLine(from, to, ref reach, gunner.Vehicle) is not { IsWreck: false } vehicle || vehicle.Squad.Player != gunner.Squad.Player;
    }

    public VehicleState[] Report(int player, HashSet<int> seen, bool seesAll = false) => [.. _all
        .Where(vehicle => vehicle.Squad.Player == player || (vehicle.IsWreck ? seesAll || world.IsNearAnyOf(player, vehicle.Position) : seen.Contains(vehicle.Commander.Id)))
        .Select(vehicle => new VehicleState(vehicle.Id, vehicle.Squad.Id, vehicle.Squad.Player, vehicle.Type, vehicle.Position,
            vehicle.Facing, vehicle.TurretFacing, vehicle.Speed, vehicle.Damage, vehicle.IsWreck,
            // Who sits in an enemy vehicle cannot be seen from outside.
            vehicle.Squad.Player == player && vehicle.Riders is { } riders ? riders.Members.Count(man => man.Vehicle == vehicle && man.Condition.IsAlive) : 0,
            world.Tick < vehicle.OpenUntil))];

    /// <summary>Keeps the part of the line that lies between -half and +half on one axis.</summary>
    private static bool Clip(float start, float way, float half, ref float enter, ref float leave)
    {
        if (MathF.Abs(way) < 0.0001f) return MathF.Abs(start) <= half;
        float a = (-half - start) / way, b = (half - start) / way;
        enter = MathF.Max(enter, MathF.Min(a, b));
        leave = MathF.Min(leave, MathF.Max(a, b));
        return enter < leave;
    }

    private static float Turn(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);

    private void Move(Vehicle vehicle)
    {
        var values = vehicle.Values;
        var wanted = 0f;
        var heading = vehicle.Facing;
        var mustWait = false;
        if (vehicle.Riding is Riding.GettingIn or Riding.GettingOut)
        {
            // Whoever gets in or out needs it to stand. It drives on when all are done.
        }
        else if (vehicle.Way is { } way)
        {
            while (way.Count > 0 && IsPast(vehicle, way)) way.RemoveAt(0);
            if (way.Count == 0 || vehicle.Tries > MostTries)
            {
                var hasArrived = vehicle.Goal is not { } goal || Vector2.Distance(vehicle.Position, goal) <= NotThereMetres;
                if (hasArrived)
                {
                    if (vehicle.Post is null) world.Report(vehicle.Squad, "Stellung erreicht.");
                    // Having made room for another one it still means to go back. As near to its place as it gets, it stays there.
                    var post = vehicle.IsReturning ? null : vehicle.Post;
                    Halt(vehicle);
                    vehicle.Post = post;
                }
                else GiveUp(vehicle);
                // Nobody stays in a vehicle that is about to go up.
                if (vehicle.Damage >= BadlyDamaged) LetOut(vehicle);
            }
            else
            {
                var ahead = SteerClear(vehicle, Vector2.Normalize(way[0] - vehicle.Position), out mustWait);
                var isBackwards = vehicle.IsBackingUp || BacksOut(vehicle, ahead);
                heading = Formations.Facing(isBackwards ? -ahead : ahead);
                var off = MathF.Abs(Turn(vehicle.Facing, heading));
                var left = Vector2.Distance(vehicle.Position, way[0]);
                for (var i = 1; i < way.Count; i++) left += Vector2.Distance(way[i - 1], way[i]);
                var ground = MathF.Sqrt(GameMap.Values(world.Map.TerrainAt(vehicle.Position)).Speed)
                    * (world.Map.TerrainAt(vehicle.Position) == Terrain.Road ? 1 : values.OffRoad);
                wanted = (isBackwards ? values.ReverseSpeed : values.Speed) * ground * Pace(vehicle)
                    * (vehicle.Damage >= BadlyDamaged ? 0.5f : 1) * MathF.Max(0.12f, MathF.Cos(MathF.Min(off * 1.5f, MathF.PI / 2)));
                wanted = mustWait ? 0 : MathF.Min(wanted, MathF.Sqrt(2 * values.Acceleration * left));
                if (IsManAhead(vehicle, isBackwards)) wanted = MathF.Min(wanted, PastMen);
                if (isBackwards) wanted = -wanted;
                if (vehicle.MakesRoomSeconds > 0)
                {
                    vehicle.MakesRoomSeconds -= Simulation.TickSeconds;
                    wanted = values.ReverseSpeed * 0.4f * vehicle.MakesRoomWay;
                }
            }
        }
        else if (vehicle.Speed == 0)
        {
            // A tank shows its thick front to whatever can hurt it.
            heading = vehicle.Values.Cannon is not null && Threat(vehicle) is { } threat ? Formations.Facing(threat - vehicle.Position)
                : vehicle.Commander.OrderedPlace is null && vehicle.Squad.HasDestination ? vehicle.FinalFacing : vehicle.Facing;
        }

        var change = values.Acceleration * Simulation.TickSeconds;
        vehicle.Speed += Math.Clamp(wanted - vehicle.Speed, -2 * change, change);
        var limit = float.DegreesToRadians(values.TurnDegrees) * Simulation.TickSeconds;
        var turn = Math.Clamp(Turn(vehicle.Facing, heading), -limit, limit);
        var (before, facing) = (vehicle.Position, vehicle.Facing);
        var step = vehicle.Velocity * Simulation.TickSeconds;
        var speed = vehicle.Speed;
        var touched = world.Hulls.Move(vehicle, step, turn);
        turn = Turn(facing, vehicle.Facing);
        // The turret keeps pointing where it did relative to the hull until the gunner turns it.
        vehicle.TurretFacing += turn;
        // Held up by a wall it loses its speed, and scraping along one some of it.
        var next = vehicle.Position;
        var gained = Vector2.Dot(next - before, Formations.Direction(facing)) / Simulation.TickSeconds * MathF.Sign(speed);
        if (gained < MathF.Abs(speed) * 0.2f) vehicle.Speed *= 0.5f;
        else if (gained < MathF.Abs(speed) * 0.8f) vehicle.Speed *= 0.8f;
        if (vehicle.Way is null && MathF.Abs(vehicle.Speed) < 0.05f) vehicle.Speed = 0;
        if (vehicle.Way is not null) BackOff(vehicle, touched);
        else if (vehicle.Speed == 0) KeepPost(vehicle);
        if (vehicle.Way is not null) FreeItself(vehicle, isHeldUp: mustWait || vehicle.Riding is Riding.GettingIn or Riding.GettingOut);
    }

    /// <summary>
    /// Nobody pushes one that stands along before him: he backs off a little to get round it, and one of his own side
    /// makes room for him.
    /// </summary>
    private void BackOff(Vehicle vehicle, Vehicle? touched)
    {
        if (touched is not { IsWreck: false, Way: null } || vehicle.MakesRoomSeconds > 0)
        {
            vehicle.PushSeconds = MathF.Max(0, vehicle.PushSeconds - Simulation.TickSeconds / 2);
            return;
        }
        vehicle.PushSeconds += Simulation.TickSeconds;
        if (vehicle.PushSeconds < PushesFor) return;
        vehicle.PushSeconds = 0;
        vehicle.MakesRoomWay = Vector2.Dot(touched.Position - vehicle.Position, Formations.Direction(vehicle.Facing)) > 0 ? -1 : 1;
        vehicle.MakesRoomSeconds = MakesRoomFor;
        List<(Vector2, float)> road = [];
        var (from, left) = (vehicle.Position, AsksForMetres);
        foreach (var point in vehicle.Way!)
        {
            var length = Vector2.Distance(from, point);
            for (var along = 0f; along < MathF.Min(length, left); along++) road.Add((Vector2.Lerp(from, point, along / length), 0));
            if ((left -= length) <= 0) break;
            from = point;
        }
        ClearRoad(touched, vehicle.Squad.Player, road);
    }

    /// <summary>Remembers where it stands, and drives back there when it had to leave it for another one.</summary>
    private void KeepPost(Vehicle vehicle)
    {
        if (vehicle.Post is not { } post)
        {
            vehicle.Post = vehicle.Position;
            return;
        }
        if ((world.Tick + vehicle.Id) % Simulation.TicksPerSecond != 0) return;
        if (LeaveRoad(vehicle)) return;
        if (Vector2.Distance(vehicle.Position, post) < OffPostMetres
            || vehicle.Riding is Riding.GettingIn or Riding.GettingOut) return;
        foreach (var other in _all)
            if (other != vehicle && (other is { IsWreck: false, Way: not null } && (IsNear(other.Position, vehicle.Position) || IsNear(other.Position, post))
                || Vector2.Distance(other.Position, post) < vehicle.Values.Length)) return;
        foreach (var lorry in world.Operation?.Trucks ?? [])
            if (!lorry.IsWreck && (IsNear(lorry.Position, vehicle.Position) || IsNear(lorry.Position, post))) return;
        Drive(vehicle, post, vehicle.FinalFacing);
        (vehicle.Post, vehicle.IsReturning) = (post, vehicle.Way is not null);

        static bool IsNear(Vector2 one, Vector2 other) => Vector2.Distance(one, other) < BusyMetres;
    }

    /// <summary>One that stands on a supply road goes to the side of it before a lorry gets there, unless it has an enemy in view.</summary>
    private bool LeaveRoad(Vehicle vehicle)
    {
        if (vehicle.Target is { IsVisible: true } || world.Operation is not { } operation) return false;
        if (!operation.Trucks.Exists(lorry => !lorry.IsWreck && lorry.Player == vehicle.Squad.Player && Vector2.Distance(lorry.Position, vehicle.Position) < LorryComesMetres)) return false;
        var road = operation.RoadAround(vehicle.Position, RoadAroundMetres);
        var isInTheWay = road.Exists(point => vehicle.DistanceTo(point.Place) < RoadsideMetres);
        return isInTheWay && ClearRoad(vehicle, vehicle.Squad.Player, road, isForGood: true);
    }

    /// <summary>
    /// Stuck at a corner or beside another one, it looks for another way, and drives a little to
    /// where it has room for turning. After a few tries around one place it is over.
    /// </summary>
    private void FreeItself(Vehicle vehicle, bool isHeldUp)
    {
        if (vehicle.Tries > 0 && Vector2.Distance(vehicle.Position, vehicle.TriedAt) > FreeMetres) vehicle.Tries = 0;
        if (isHeldUp || Vector2.Distance(vehicle.Position, vehicle.TreadAt) > vehicle.Values.Length) (vehicle.TreadAt, vehicle.TreadSeconds) = (vehicle.Position, 0);
        else vehicle.TreadSeconds += Simulation.TickSeconds;
        // One that turns to and fro without getting anywhere moves all the time and is stuck just the same.
        if (vehicle.TreadSeconds >= TreadsFor) (vehicle.TreadSeconds, vehicle.StuckSeconds) = (0, RethinkSeconds);
        else if (isHeldUp || Vector2.Distance(vehicle.Position, vehicle.LastPlace) > ProgressMetres || MathF.Abs(Turn(vehicle.Facing, vehicle.LastFacing)) > ProgressTurn)
        {
            (vehicle.LastPlace, vehicle.LastFacing, vehicle.StuckSeconds) = (vehicle.Position, vehicle.Facing, 0);
            return;
        }
        vehicle.StuckSeconds += Simulation.TickSeconds;
        if (vehicle.StuckSeconds < RethinkSeconds) return;
        vehicle.StuckSeconds = 0;
        // Less than its own length from the end of its way it is as near as it gets.
        if (Vector2.Distance(vehicle.Position, vehicle.Way![^1]) < vehicle.Values.Length)
        {
            vehicle.Way = [];
            return;
        }
        if (vehicle.Tries++ == 0) vehicle.TriedAt = vehicle.Position;
        vehicle.MakesRoomSeconds = MakesRoomFor * (1 + vehicle.Tries % 3 * 0.5f);
        float ahead = world.Hulls.RoomTowards(vehicle, 1), behind = world.Hulls.RoomTowards(vehicle, -1);
        vehicle.MakesRoomWay = ahead > behind ? 1 : -1;
        if (FindWay(vehicle, vehicle.Goal ?? vehicle.Way[^1]) is [_, ..] around) vehicle.Way = around;
    }

    /// <summary>In a street too narrow to turn round in it drives backwards until it comes to a place where it can.</summary>
    private bool BacksOut(Vehicle vehicle, Vector2 ahead)
    {
        const float behind = 1.9f;
        if (MathF.Abs(Turn(vehicle.Facing, Formations.Facing(ahead))) < behind) return vehicle.IsBackingOut = false;
        return vehicle.IsBackingOut = !world.Hulls.HasRoomToTurn(vehicle);
    }

    /// <summary>
    /// Whether the next point of the way is done with. It cuts corners a little, but only where
    /// it then has the point after it straight ahead, with room for all of its hull.
    /// </summary>
    private bool IsPast(Vehicle vehicle, List<Vector2> way)
    {
        var distance = Vector2.Distance(vehicle.Position, way[0]);
        if (distance < ArrivalMetres) return true;
        if (way.Count < 2 || distance > WaypointMetres || !world.Navigation.CanDriveStraight(vehicle.Position, way[1])) return false;
        // Level with it already, it would only turn round for it.
        return Vector2.Dot(way[0] - vehicle.Position, way[1] - way[0]) <= 0 || world.Hulls.CanPass(vehicle, vehicle.Position, way[1]);
    }

    /// <summary>Where the last hit came from, or the enemy vehicle it knows of.</summary>
    private Vector2? Threat(Vehicle vehicle) => vehicle.Commander.Knowledge.Contacts.Where(contact => contact.IsArmoured && world.Tick - contact.Tick <= World.Ticks(FreshSeconds))
        .OrderBy(contact => Vector2.DistanceSquared(contact.Position, vehicle.Position)).Select(contact => (Vector2?)contact.Position).FirstOrDefault()
        ?? (world.Tick < vehicle.HurtUntil ? vehicle.HurtFrom : null);

    private static float Pace(Vehicle vehicle) => (vehicle.Squad.Order?.Approach ?? vehicle.Squad.Conduct.Approach) switch
    {
        Approach.Fast => 1,
        Approach.Stealthy => 0.35f,
        _ => 0.7f,
    };

    /// <summary>Passes wrecks and standing vehicles on the freer side, and lets a moving one with a lower number go first.</summary>
    private Vector2 SteerClear(Vehicle vehicle, Vector2 ahead, out bool mustWait)
    {
        mustWait = false;
        var side = new Vector2(-ahead.Y, ahead.X);
        foreach (var other in _all)
        {
            if (other == vehicle) continue;
            var offset = other.Position - vehicle.Position;
            var along = Vector2.Dot(offset, ahead);
            var across = Vector2.Dot(offset, side);
            // One that stands across the way takes up far more of it than one that points along it.
            var (length, width) = (MathF.Abs(Vector2.Dot(Formations.Direction(other.Facing), side)), MathF.Abs(Vector2.Dot(Formations.Direction(other.Facing), ahead)));
            var room = (vehicle.Values.Width + other.Values.Length * length + other.Values.Width * width) / 2 + 1;
            var reach = LookAheadMetres + (vehicle.Values.Length + other.Values.Length) / 2 + MathF.Abs(vehicle.Speed);
            if (along <= 0 || along > reach || MathF.Abs(across) > room) continue;
            if (!other.IsWreck && MathF.Abs(other.Speed) > 0.5f && other.Id < vehicle.Id)
            {
                mustWait = true;
                continue;
            }
            ahead = Vector2.Normalize(ahead + side * (across > 0 ? -1 : 1) * (room - MathF.Abs(across)) / room);
        }
        foreach (var lorry in world.Operation?.Trucks ?? []) Pass(lorry.Position, 2 * Lorries.Half.Y, 1);
        foreach (var man in world.Soldiers)
            if (IsLyingThere(man)) Pass(man.Position, 1, 0.4f);
        return ahead;

        void Pass(Vector2 place, float width, float gap)
        {
            var offset = place - vehicle.Position;
            float along = Vector2.Dot(offset, ahead), across = Vector2.Dot(offset, side);
            var room = (vehicle.Values.Width + width) / 2 + gap;
            if (along <= 0 || along > LookAheadMetres + vehicle.Values.Length / 2 || MathF.Abs(across) > room) return;
            ahead = Vector2.Normalize(ahead + side * (across > 0 ? -1 : 1) * (room - MathF.Abs(across)) / room);
        }
    }

    /// <summary>Unconscious or too badly hurt to move, and nobody carries him: whoever drives has to look out for him.</summary>
    public static bool IsLyingThere(Soldier man) => man.Vehicle is null && !man.IsCarried && man.Storey == 0
        && man.Condition is { IsAlive: true, IsConscious: false, IsCaptive: false, IsEvacuated: false };

    /// <summary>True when somebody who cannot get up lies right in front of it, or behind it when it backs up.</summary>
    private bool IsManAhead(Vehicle vehicle, bool isBackwards)
    {
        foreach (var man in world.Soldiers)
        {
            if (!IsLyingThere(man) || Vector2.DistanceSquared(man.Position, vehicle.Position) > 144) continue;
            var local = vehicle.Local(man.Position);
            if (isBackwards) local.X = -local.X;
            if (local.X > 0 && local.X < vehicle.Values.Length / 2 + PullsAhead + 1 && MathF.Abs(local.Y) < vehicle.Values.Width / 2 + LyingClearance) return true;
        }
        return false;
    }

    /// <summary>Has a vehicle that stands on the road drive a little to the side, so that one of its own side gets past.</summary>
    /// <param name="isForGood">It stays where it goes. Back on the road it would be in the way of the next one.</param>
    public bool ClearRoad(Vehicle vehicle, int player, List<(Vector2 Place, float Facing)> road, bool isForGood = false)
    {
        const float clearance = 4;
        if (vehicle.IsWreck || vehicle.Way is not null || vehicle.Squad.Player != player || vehicle.Riding is Riding.GettingIn or Riding.GettingOut) return false;
        foreach (var metres in (float[])[6, 9, 12, 16])
        {
            foreach (var turn in (float[])[0, MathF.PI, 0.6f, -0.6f, MathF.PI - 0.6f, 0.6f - MathF.PI, 1.2f, -1.2f, MathF.PI - 1.2f, 1.2f - MathF.PI])
            {
                var place = vehicle.Position + Formations.Direction(vehicle.Facing + turn) * metres;
                if (road.Exists(point => Vector2.Distance(point.Place, place) < clearance + Lorries.Half.Y) || !world.Hulls.Fits(vehicle, place, vehicle.Facing)
                    || !world.Navigation.CanDriveStraight(vehicle.Position, place)) continue;
                var post = isForGood ? place : vehicle.Post ?? vehicle.Position;
                Drive(vehicle, place, vehicle.Facing);
                vehicle.Post = post;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Where it goes to fire at the enemy: nowhere when it can do so from here, and otherwise to a place not much
    /// further away from him than it is now, with as little driving as possible.
    /// </summary>
    /// <param name="taken">Places others were given already.</param>
    public Vector2 FirePlaceFor(Vehicle vehicle, Vector2 enemy, List<Vector2> taken)
    {
        var from = vehicle.Position;
        var now = Vector2.Distance(from, enemy);
        var known = vehicle.Commander.Knowledge.Contacts.Where(contact => Vector2.Distance(contact.Position, enemy) <= Pursuit.SameEnemyMetres)
            .MinBy(contact => Vector2.Distance(contact.Position, enemy));
        var height = known is { IsVisible: true } ? known.Lift + known.Height - 0.12f : 1 + (known?.Lift ?? 0);
        if (now <= FarthestFire && CanHit(vehicle.Commander, enemy, height)) return from;
        var back = Formations.Facing(from - enemy + new Vector2(0.01f, 0));
        List<(Vector2 Place, float Points)> places = [];
        foreach (var share in (ReadOnlySpan<float>)[1, 0.85f, 0.7f, 0.55f, 0.4f, 0.25f])
        {
            var distance = MathF.Max(NearestFire, MathF.Min(now, FarthestFire) * share);
            foreach (var degrees in (ReadOnlySpan<int>)[0, -10, 10, -20, 20, -35, 35, -50, 50])
            {
                var facing = back + float.DegreesToRadians(degrees);
                var place = enemy + Formations.Direction(facing) * distance;
                if (Pursuit.OnMap(world.Map, place) != place || taken.Exists(other => Vector2.Distance(other, place) < ApartMetres)
                    || !world.Hulls.Fits(vehicle, place, facing + MathF.PI)) continue;
                var eyes = new Vector3(place.X, world.Map.HeightAt(place) + vehicle.Values.Height, place.Y);
                if (Trace.Reach(world.Map, eyes, new Vector3(enemy.X, world.Map.HeightAt(enemy) + height, enemy.Y), () => true) <= 0.97f) continue;
                places.Add((place, world.Exposure.At(place, enemy) - Vector2.Distance(place, from) / 50));
            }
        }
        foreach (var (place, _) in places.OrderByDescending(place => place.Points).Take(6))
            if (world.Navigation.FindForVehicle(vehicle.Squad.Player, from, place) is [.., var end] && Vector2.Distance(end, place) < OffPostMetres) return place;
        // Without such a place it goes towards the enemy and opens fire as soon as it sees him.
        return enemy;
    }

    /// <summary>The enemy the guns are worth firing at. Only a cannon does something to armour.</summary>
    private Contact? Choose(Vehicle vehicle)
    {
        var commander = vehicle.Commander;
        var rule = vehicle.Squad.Order?.FireRule ?? vehicle.Squad.Conduct.FireRule;
        if (rule == FireRule.Hold || (rule == FireRule.ReturnFire && !vehicle.Squad.IsUnderFire(10))) return null;
        return commander.Knowledge.Contacts
            .Where(contact => (!contact.IsArmoured || CanHarm(vehicle, contact)) && Vector2.Distance(contact.Position, vehicle.Position) < commander.Weapon.Values.Range)
            .Where(contact => contact.IsVisible || (rule != FireRule.OnSight && contact.Uncertainty <= MostUncertain
                && world.Tick - contact.Tick <= World.Ticks(FreshSeconds) && !IsNearOwnMen(vehicle, contact.Position)))
            .OrderByDescending(contact => contact.Danger * (contact.IsVisible ? 3 : 1) / (20 + Vector2.Distance(contact.Position, vehicle.Position) + 3 * contact.Uncertainty))
            .Take(3).FirstOrDefault(contact => CanHit(commander, contact.Position, contact.Lift + (contact.IsVisible ? contact.Height - 0.12f : 1)));
    }

    /// <summary>Whether its gun does anything to that vehicle from here: small shells bounce off the front of a tank.</summary>
    private bool CanHarm(Vehicle vehicle, Contact contact) => vehicle.Commander.Gear is { Left: > 0 } && vehicle.Values.Cannon is { } cannon
        && (world.Soldiers[contact.EnemyId].Vehicle is not { } other || Harm(other, vehicle.Position, cannon.Shell) > 0);

    private bool CanHit(Soldier gunner, Vector2 place, float height) => world.Combat.IsLineFree(gunner, place)
        && Trace.Reach(world.Map, gunner.Eyes, new Vector3(place.X, world.Map.HeightAt(place) + height, place.Y), () => true) > 0.97f;

    private bool IsNearOwnMen(Vehicle vehicle, Vector2 place) => world.Soldiers.Any(man =>
        man.Squad.Player == vehicle.Squad.Player && man.Condition.IsAlive && man.Vehicle != vehicle && Vector2.Distance(man.Position, place) < 10);

    private void Aim(Vehicle vehicle)
    {
        var commander = vehicle.Commander;
        if (AimAtDrone(vehicle)) return;
        // Driving over the place it was told to fire at, it has no direction to fire in.
        if (vehicle.FirePlace is { } spot && (world.Tick >= vehicle.FirePlaceUntil || Vector2.Distance(spot, vehicle.Position) < NoDirectionMetres)) vehicle.FirePlace = null;
        // What stands right in front of him counts more than a place he was told to fire at.
        var isSeen = vehicle.Target is { IsVisible: true };
        var place = isSeen || vehicle.FirePlace is null ? vehicle.Target?.Position : vehicle.FirePlace;
        var height = isSeen ? vehicle.Target!.Lift + vehicle.Target.Height * 0.6f : 1 + (vehicle.FirePlace is null ? vehicle.Target?.Lift ?? 0 : 0);

        var wanted = place is { } at ? Formations.Facing(at - vehicle.Position)
            : Mind.MostUrgent(commander.Knowledge.Contacts, vehicle.Position) is { } known ? Formations.Facing(known.Position - vehicle.Position)
            : vehicle.Facing;
        var isAligned = TurnTurret(vehicle, wanted);
        if (place is not { } target || !isAligned) return;
        var isOrdered = !isSeen && vehicle.FirePlace is not null && vehicle.ShellsOrdered > 0;
        if (isOrdered || (vehicle.FirePlace != target && vehicle.Target is { } enemy && IsWorthAShell(commander, enemy)))
        {
            if (FireCannon(vehicle, target, height) && isOrdered && --vehicle.ShellsOrdered == 0) vehicle.FirePlace = null;
            // It waits for the next shell when bullets are of no use, and does not fire both guns at once.
            if (isOrdered || vehicle.Target!.IsArmoured || commander.Gear is { InBurst: > 0, Left: > 0 }) return;
        }

        if (world.Tick < vehicle.NextRound) return;
        var weapon = commander.Weapon;
        if (weapon.Rounds == 0)
        {
            weapon.Reload();
            vehicle.NextRound = world.Tick + World.Ticks(weapon.Values.ReloadSeconds);
            return;
        }
        if (vehicle.RoundsInBurst == 0 && !CanHit(commander, target, height)) return;
        var isMoving = MathF.Abs(vehicle.Speed) > 1;
        world.Combat.Fire(commander, new Vector3(target.X, world.Map.HeightAt(target) + height, target.Y), isMoving ? vehicle.Values.MovingDispersion : 1);
        vehicle.RoundsInBurst++;
        vehicle.NextRound = world.Tick + World.Ticks(weapon.Values.SecondsPerRound);
        if (vehicle.RoundsInBurst < weapon.Values.RoundsPerBurst) return;
        vehicle.RoundsInBurst = 0;
        vehicle.NextRound = world.Tick + World.Ticks(weapon.Values.SecondsBetweenBursts);
    }

    /// <summary>Turns the turret on. True when it points where it should.</summary>
    private static bool TurnTurret(Vehicle vehicle, float wanted)
    {
        var limit = float.DegreesToRadians(vehicle.Values.TurretDegrees) * Simulation.TickSeconds;
        vehicle.TurretFacing = MathF.IEEERemainder(vehicle.TurretFacing + Math.Clamp(Turn(vehicle.TurretFacing, wanted), -limit, limit), MathF.Tau);
        return MathF.Abs(Turn(vehicle.TurretFacing, wanted)) <= float.DegreesToRadians(AlignedDegrees);
    }

    /// <summary>
    /// Armour, men in a house, a machine gun, whoever has a launcher and small groups are. For a single man the machine gun
    /// will do, unless the shells are small and many.
    /// </summary>
    private bool IsWorthAShell(Soldier commander, Contact enemy) => commander.Vehicle!.Values.Cannon is { } cannon && !IsSavedForDrones(commander.Vehicle) && enemy.Uncertainty <= cannon.MostUncertain
        && (enemy.IsArmoured || cannon.IsAutomatic || enemy.Kind == ContactKind.MachineGun || world.Map.HouseAt(enemy.Position) is not null
            || commander.Knowledge.Contacts.Count(other => Vector2.Distance(other.Position, enemy.Position) <= GroupMetres) >= WorthAShell);

    /// <summary>Sends a shell on its way, if one is loaded, gets there and hurts none of the own men.</summary>
    private bool FireCannon(Vehicle vehicle, Vector2 target, float height)
    {
        var (commander, values) = (vehicle.Commander, vehicle.Values.Cannon!);
        if (commander.Gear is not { Left: > 0 } gear || world.Tick < gear.ReadyFrom) return false;
        var distance = Vector2.Distance(vehicle.Position, target);
        if (distance < values.ShortestRange || distance > values.Range || !world.Combat.IsLineFree(commander, target)) return false;
        if (world.Soldiers.Any(man => man.Squad.Player == vehicle.Squad.Player && man.Condition.IsAlive && man.Vehicle != vehicle
            && Vector2.Distance(man.Position, target) < values.OwnMenClearance)) return false;
        if (world.Rockets.AimFrom(commander, target, height) is not { } aim) return false;
        // Nothing stops a shell among men in the open, so its fuse is set to their distance.
        var isInOpen = world.Map.HouseAt(target) is null && !_all.Exists(other => other != vehicle && other.DistanceTo(target) < 1);
        world.Rockets.Fire(commander, aim, MathF.Abs(vehicle.Speed) > 1 ? vehicle.Values.MovingDispersion : 1, isInOpen);
        return true;
    }

    /// <summary>Takes the men inside along. They look out of the hatches and see where the turret looks.</summary>
    private void Carry(Vehicle vehicle)
    {
        foreach (var man in vehicle.Squad.Members.Concat(vehicle.Riders?.Members ?? []))
        {
            if (man.Vehicle != vehicle) continue;
            man.Position = man.Destination = vehicle.Position;
            man.Velocity = Vector2.Zero;
            man.Facing = man.WantedFacing = vehicle.TurretFacing;
            man.Stance = Stance.Prone;
            man.RaisedTo = vehicle.Values.Height;
            man.Activity = MathF.Abs(vehicle.Speed) > 0.5f ? Activity.Walking : Activity.Idle;
        }
    }

    /// <summary>Nobody stands where a vehicle is: whoever is in its way steps aside.</summary>
    private void MakeRoom(Vector2 middle, float facing, Vector2 hull, float speed)
    {
        var (ahead, right, half) = (Formations.Direction(facing), Formations.Right(facing), hull + new Vector2(ManClearance));
        var far = hull.X + PullsAhead + LyingClearance;
        foreach (var man in world.Soldiers)
        {
            if (man.Vehicle is not null || Vector2.DistanceSquared(man.Position, middle) > far * far + half.Y * half.Y) continue;
            var local = new Vector2(Vector2.Dot(man.Position - middle, ahead), Vector2.Dot(man.Position - middle, right));
            if (man.Condition is { IsConscious: false, IsCaptive: false })
            {
                // Nobody drives over him: somebody pulls him aside in time.
                if (!IsLyingThere(man) || man.Rescuer is not null && MathF.Abs(speed) < 0.1f) continue;
                var front = speed > 0.1f ? PullsAhead : 0;
                var back = speed < -0.1f ? PullsAhead : 0;
                if (local.X > hull.X + LyingClearance + front || local.X < -hull.X - LyingClearance - back || MathF.Abs(local.Y) > hull.Y + LyingClearance) continue;
                var pull = right * (local.Y < 0 ? -1 : 1) * PulledMetres;
                if (!world.Bodies.Pull(man, pull)) world.Bodies.Pull(man, -pull);
                continue;
            }
            if (!man.Condition.IsAlive) continue;
            var room = half - Vector2.Abs(local);
            if (room.X <= 0 || room.Y <= 0) continue;
            var push = room.Y <= room.X ? right * (local.Y < 0 ? -1 : 1) * room.Y : ahead * (local.X < 0 ? -1 : 1) * room.X;
            var step = push.Length() > 0.3f ? push / push.Length() * 0.3f : push;
            if (world.Map.CanStep(man.Position, man.Position + step)) man.Position += step;
        }
    }

    /// <summary>
    /// Where a man heads for on his way to a place when a vehicle stands between: its corner, or the
    /// place itself. Null when the vehicle stands on the place and he is as near as he gets.
    /// </summary>
    internal Vector2? Around(Vector2 from, Vector2 to)
    {
        var lorries = world.Operation?.Trucks;
        for (var index = 0; index < _all.Count + (lorries?.Count ?? 0); index++)
        {
            Vector2 middle, size;
            float facing;
            if (index < _all.Count)
            {
                var vehicle = _all[index];
                (middle, facing, size) = (vehicle.Position, vehicle.Facing, new Vector2(vehicle.Values.Length, vehicle.Values.Width) / 2);
            }
            else
            {
                // A lorry on its way is past before he is round it.
                var lorry = lorries![index - _all.Count];
                if (lorry.IsWreck || !lorry.IsHeld && lorry.Unloading <= 0 && lorry.WaitSeconds <= 0 && !world.Operation!.IsOver) continue;
                (middle, facing, size) = (lorry.Position, lorry.Facing, Lorries.Half);
            }
            var half = size + new Vector2(ManClearance);
            if (Vector2.Distance(from, middle) > half.Length() + 4) continue;
            var (ahead, side) = (Formations.Direction(facing), Formations.Right(facing));
            Vector2 man = Local(from), place = Local(to);
            // A little less than MakeRoom pushes away, or whoever leans on the vehicle would count as inside.
            var solid = half - new Vector2(0.05f);
            if (!Crosses(man, place, solid)) continue;
            if (IsWithin(place, solid))
            {
                if (IsWithin(man, half + new Vector2(0.2f))) return null;
                continue;
            }
            var corner = half + new Vector2(0.3f);
            Vector2[] corners = [corner, new(-corner.X, corner.Y), -corner, new(corner.X, -corner.Y)];
            Vector2? best = null;
            var least = float.MaxValue;
            for (var i = 0; i < 4; i++)
            {
                if (Vector2.Distance(man, corners[i]) < 0.25f || Crosses(man, corners[i], solid)) continue;
                var rest = Vector2.Distance(corners[i], place);
                if (Crosses(corners[i], place, solid))
                {
                    Vector2 before = corners[(i + 3) % 4], after = corners[(i + 1) % 4];
                    rest = MathF.Min(
                        Vector2.Distance(corners[i], before) + Vector2.Distance(before, place),
                        Vector2.Distance(corners[i], after) + Vector2.Distance(after, place));
                }
                var way = Vector2.Distance(man, corners[i]) + rest;
                if (way < least) (best, least) = (corners[i], way);
            }
            if (best is not { } next) continue;
            return middle + ahead * next.X + side * next.Y;

            Vector2 Local(Vector2 point) => new(Vector2.Dot(point - middle, ahead), Vector2.Dot(point - middle, side));
        }
        return to;
    }

    /// <summary>
    /// Another way for a man whom a standing vehicle keeps from going on, such as one right in front of the door he
    /// wants to go through. Null when none stands there. When there is no other way, an own one drives a little to the side.
    /// </summary>
    internal List<Vector2>? WayPast(Soldier man, Vector2 goal)
    {
        const float touching = 2;
        // The way it finds leads over the ground only. Whoever goes upstairs keeps his own, so there the vehicle has to go.
        var detour = man.DestinationStorey == 0 ? 400 : 0;
        var standing = _all.Where(vehicle => vehicle.Speed == 0 && vehicle.DistanceTo(man.Position) < touching).ToList();
        if (standing.Count == 0 || world.Navigation.FindNow(man.Squad.Player, man.Position, goal, cell => standing.Exists(vehicle => IsUnder(vehicle, world.Map.Centre(cell))) ? detour : 0)
            is not { Count: > 0 } way) return null;
        var from = man.Position;
        foreach (var point in way)
        {
            for (var metres = 0f; metres < Vector2.Distance(from, point); metres += 0.5f)
            {
                var place = from + Vector2.Normalize(point - from) * metres;
                if (Vector2.Distance(place, man.Position) < 1 || standing.Find(vehicle => IsUnder(vehicle, place)) is not { } blocker) continue;
                ClearRoad(blocker, man.Squad.Player, [(place, 0)], isForGood: true);
                return way;
            }
            from = point;
        }
        return way;

        static bool IsUnder(Vehicle vehicle, Vector2 place) =>
            IsWithin(vehicle.Local(place), new Vector2(vehicle.Values.Length, vehicle.Values.Width) / 2 + new Vector2(ManClearance));
    }

    private static bool IsWithin(Vector2 place, Vector2 half) => MathF.Abs(place.X) < half.X && MathF.Abs(place.Y) < half.Y;

    /// <summary>Whether the straight line touches the rectangle around the origin.</summary>
    private static bool Crosses(Vector2 from, Vector2 to, Vector2 half)
    {
        var way = to - from;
        float enter = 0, leave = 1;
        for (var axis = 0; axis < 2; axis++)
        {
            if (MathF.Abs(way[axis]) < 0.0001f)
            {
                if (MathF.Abs(from[axis]) >= half[axis]) return false;
                continue;
            }
            float a = (-half[axis] - from[axis]) / way[axis], b = (half[axis] - from[axis]) / way[axis];
            enter = MathF.Max(enter, MathF.Min(a, b));
            leave = MathF.Min(leave, MathF.Max(a, b));
        }
        return enter < leave;
    }

    private void Suffer(Vehicle vehicle, float amount, Vector2 from)
    {
        // The shells of a burst are one blow: it does not choose a new way after each of them.
        var isOneBlow = vehicle.Damage >= BadlyDamaged && world.Tick < vehicle.HurtUntil - World.Ticks(FreshSeconds - OneBlowSeconds);
        vehicle.Damage = MathF.Min(1, vehicle.Damage + amount);
        vehicle.Squad.NoteIncoming();
        (vehicle.HurtFrom, vehicle.HurtUntil) = (from, world.Tick + World.Ticks(FreshSeconds));
        if (vehicle.Damage >= 1)
        {
            BurnOut(vehicle);
            return;
        }
        if (vehicle.Damage < BadlyDamaged || isOneBlow || vehicle.Squad.Order?.Freedom == Freedom.Tight) return;
        Withdraw(vehicle, from);
    }

    /// <summary>Backs off from the enemy, or without one towards where it came from.</summary>
    private void Withdraw(Vehicle vehicle, Vector2? from = null)
    {
        var enemy = from ?? Mind.MostUrgent(vehicle.Commander.Knowledge.Contacts, vehicle.Position)?.Position;
        var away = enemy is { } there ? vehicle.Position - there : vehicle.Squad.Start - vehicle.Position;
        if (away.Length() < 0.1f) away = -Formations.Direction(vehicle.Facing);
        var goal = Vector2.Clamp(vehicle.Position + Vector2.Normalize(away) * WithdrawMetres, new Vector2(4), new Vector2(world.Map.Width - 4, world.Map.Depth - 4));
        vehicle.Squad.Head(goal, Formations.Facing(-away));
        Drive(vehicle, goal, vehicle.Squad.OrderFacing);
        world.Report(vehicle.Squad, "Weichen aus.");
        if (vehicle.Riding == Riding.GettingIn) DriveOff(vehicle);
    }

    /// <summary>It is done for. Whoever gets out goes on as a man on foot.</summary>
    private void BurnOut(Vehicle vehicle)
    {
        (vehicle.IsWreck, vehicle.Speed, vehicle.Way, vehicle.Target) = (true, 0, null, null);
        var squad = vehicle.Squad;
        squad.Vehicle = null;
        var riders = vehicle.Riders;
        if (riders is not null) (riders.Ride, vehicle.Riders, vehicle.Riding, vehicle.AfterRide) = (null, null, Riding.None, null);
        foreach (var man in squad.Members.Concat(riders?.Members ?? []))
        {
            if (man.Vehicle != vehicle) continue;
            man.OrderedPlace = null;
            // The gun on the roof burns with the rest.
            if (man == vehicle.Commander) man.Gear = null;
            if (man == vehicle.Commander && man.Weapon.Type != WeaponType.Rifle) man.Weapon = new Weapon(WeaponType.Rifle);
            if (man.Random.Next() >= vehicle.Values.EscapeChance)
            {
                world.Combat.Strike(man, Wound.Dead);
                continue;
            }
            man.Vehicle = null;
            man.RaisedTo = null;
            var side = Formations.Direction(vehicle.Facing + MathF.PI + (man.Id % 3 - 1)) * (vehicle.Values.Length / 2 + 1.5f);
            world.Places.Deploy(man, vehicle.Position + side);
            man.Condition.Suppress(60, fromFlank: false);
            man.Reconsider();
        }
        squad.Tactics.Reset();
        riders?.Tactics.Reset();
    }
}
