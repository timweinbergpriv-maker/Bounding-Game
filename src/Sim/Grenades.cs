using System.Numerics;

namespace Bounding.Sim;

/// <summary>Hand grenades in the air and on the ground, and what they do when they go off.</summary>
internal sealed class Grenades(World world)
{
    /// <summary>The hand that throws is this far above the ground, and the grenade comes to rest this far above it.</summary>
    private const float HandHeight = 1.4f;
    private const float RestHeight = 0.15f;

    /// <summary>How high a man on his feet is, for the question whether a wall hides him.</summary>
    private const float StandingHeight = 1.7f;

    /// <summary>The same question is asked a little to each side of him.</summary>
    private static readonly Vector2[] Shoulders = [new(0.2f, 0), new(-0.2f, 0), new(0, 0.2f), new(0, -0.2f)];

    /// <summary>A man can reach this far round a door frame or a corner to throw.</summary>
    private const float ArmLength = 0.7f;

    private const float AlarmRange = 8;
    private const float SuppressionRange = 15;

    private static readonly GrenadeValues Rules = Balance.Default.Grenades;
    private static readonly Vector2[] Reaches = [Vector2.Zero, new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private readonly List<Grenade> _live = [];

    /// <summary>Over the stairs a grenade goes from one floor to the other this far above the upper one, and rolls no further than this.</summary>
    private const float OverStairs = 0.6f;
    private const float RollsUpTo = 5;

    /// <summary>A window counts for a place on the upper floor when it is this near to it. Up to this distance from the window the throw is at its surest.</summary>
    private const float NearWindow = 3;
    private const float WindowNear = 6;

    /// <summary>
    /// Who throws at an upper window of his own accord stands at least this far from where it comes
    /// down when it misses. With comrades nearer than the safe distance he leaves it: sent off more
    /// freely, every second miss wounded one of them.
    /// </summary>
    private const float FallBackClearance = 6;

    private sealed record Grenade(Soldier Thrower, Vector2 Place, int LandTick, int BurstTick, [field: IfMissing(0)] int Storey = 0)
    {
        public HashSet<int> Alarmed { get; } = [];
        public bool HasLanded { get; set; }
    }

    /// <summary>True when the man can get a grenade to the place from where he is.</summary>
    /// <param name="thrower">The man.</param>
    /// <param name="target">The place.</param>
    /// <param name="storey">1 for the upper floor of the house there. From outside it gets there only through a window, lobbed from close by.</param>
    public bool CanReach(Soldier thrower, Vector2 target, int storey = 0) => Hand(thrower, target, storey) is not null;

    /// <summary>Throws. The grenade lands near the place, or in front of whatever is in its way.</summary>
    public void Throw(Soldier thrower, Vector2 target, int storey = 0)
    {
        if (Hand(thrower, target, storey) is not { } hand) return;
        if (Lob(thrower, target, storey) is { } lob)
        {
            // Up through a window it does not go in every time. What hits the wall comes down in front of the house.
            var isIn = thrower.Random.Next() <= lob.Chance;
            var falls = isIn ? lob.Inside : FootOfWall(lob, thrower);
            var seconds = MathF.Max(0.8f, Vector2.Distance(thrower.Position, falls) / Rules.Speed + (isIn ? 0 : 0.6f));
            _live.Add(new Grenade(thrower, falls, world.Tick + World.Ticks(seconds), world.Tick + World.Ticks(Rules.FuseSeconds), isIn ? 1 : 0));
            world.Events.Add(new GrenadeEvent(thrower.Id, hand, At(falls, isIn ? 1 : 0), seconds));
            return;
        }
        var distance = Vector2.Distance(thrower.Position, target);
        var error = 0.2f + Rules.Scatter * distance;
        // Thrown flat through an opening it goes where it is aimed, only too short or too far.
        var isFlat = world.Map.HouseAt(target) is not null || world.Map.HouseAt(thrower.Position) is not null;
        var aim = isFlat
            ? target + Vector2.Normalize(target - new Vector2(hand.X, hand.Z) + new Vector2(0.001f, 0)) * error * (2 * thrower.Random.Next() - 1)
            : target + Formations.Direction(thrower.Random.Next() * MathF.Tau) * error * thrower.Random.Next();
        var start = ChangesFloor(thrower, target, storey) ? Stairwell(target) : hand;
        (var place, storey) = Landing(thrower, start, aim, storey);
        var flight = World.Ticks(MathF.Max(0.5f, Vector2.Distance(thrower.Position, place) / Rules.Speed));
        var grenade = new Grenade(thrower, place, world.Tick + flight, world.Tick + World.Ticks(Rules.FuseSeconds), storey);
        _live.Add(grenade);
        world.Events.Add(new GrenadeEvent(thrower.Id, hand, At(place, storey), flight * Simulation.TickSeconds));
    }

    public void Update()
    {
        for (var i = _live.Count - 1; i >= 0; i--)
        {
            var grenade = _live[i];
            if (!grenade.HasLanded && world.Tick >= grenade.LandTick) Land(grenade);
            if (world.Tick < grenade.BurstTick) continue;
            _live.RemoveAt(i);
            Burst(grenade.Place, Explosive.HandGrenade, grenade.Thrower.Squad.Player, grenade.Storey);
        }
    }

    /// <summary>The grenade this man has seen land next to him, and the seconds until it goes off.</summary>
    public (Vector2 Place, float Seconds)? ThreatTo(Soldier soldier)
    {
        foreach (var grenade in _live)
            if (grenade.Alarmed.Contains(soldier.Id))
                return (grenade.Place, (grenade.BurstTick - world.Tick) * Simulation.TickSeconds);
        return null;
    }

    /// <summary>True while a grenade is on its way to or lying near the place.</summary>
    public bool IsLiveNear(Vector2 place, float within) =>
        _live.Any(grenade => Vector2.Distance(grenade.Place, place) < within);

    /// <summary>
    /// True when what goes off at the place gets at a man who stands in the cell: splinters fly
    /// straight, and a wall between stops them. A line that only just grazes a corner on its way
    /// to the middle of the cell does not count: a man there has most of himself behind the wall.
    /// </summary>
    public bool GetsAt(Vector2 place, int storey, (int X, int Z) cell, int cellStorey)
    {
        var at = new Vector2(cell.X + 0.5f, cell.Z + 0.5f);
        if (Vector2.Distance(at, place) > Rules.Radius || !IsInTheOpenTo(place, storey, Standing(at, cellStorey))) return false;
        var open = 0;
        foreach (var aside in Shoulders)
            if (IsInTheOpenTo(place, storey, Standing(at + aside, cellStorey))) open++;
        return open >= Shoulders.Length / 2;
    }

    private (Vector3 Middle, Vector3 Top) Standing(Vector2 at, int storey)
    {
        var ground = world.Map.HeightAt(at) + storey * Building.StoreyHeight;
        return (new Vector3(at.X, ground + StandingHeight / 2, at.Y), new Vector3(at.X, ground + StandingHeight, at.Y));
    }

    /// <summary>True when what goes off at the place gets at the man where he is now.</summary>
    public bool GetsAt(Vector2 place, int storey, Soldier man) => Vector2.Distance(man.Position, place) <= Rules.Radius
        && IsInTheOpenTo(place, storey, (man.Above(man.TopHeight / 2), man.Top));

    /// <summary>True when a grenade at the place would get at one of the thrower's own side, him included.</summary>
    public bool EndangersOwnMen(Soldier thrower, Vector2 place, int storey)
    {
        // A throw up through a window can come back down. Nobody may stand where it would, and he himself not right in front of it.
        var foot = Lob(thrower, place, storey)?.Below;
        foreach (var other in world.Soldiers)
        {
            if (other.Squad.Player != thrower.Squad.Player || !other.Condition.IsAlive || other.Vehicle is not null) continue;
            if (GetsAt(place, storey, other)) return true;
            if (foot is { } below && other.Storey == 0 && Vector2.Distance(other.Position, below) < (other == thrower ? FallBackClearance : Rules.SafeDistance)) return true;
        }
        return false;
    }

    /// <summary>
    /// The throw from the open up through a window of the upper floor, or null when this is none
    /// or there is no window for it: where it lands inside, where it comes down when it misses,
    /// and how likely it goes in. The nearer he stands the surer.
    /// </summary>
    private (Vector2 Inside, Vector2 Below, Vector2 Outward, float Chance, Vector3 Before)? Lob(Soldier thrower, Vector2 target, int storey)
    {
        if (storey == 0 || thrower.Storey > 0 || world.Map.HouseAt(thrower.Position) is not null) return null;
        if (world.Map.HouseAt(target) is not { Stairs: not null } house) return null;
        (Vector2 Inside, Vector2 Below, Vector2 Outward, float Chance, Vector3 Before)? best = null;
        var nearest = NearWindow;
        foreach (var opening in house.Openings)
        {
            if (opening is not { Storey: 1, Kind: OpeningKind.Window } || house.UpstairsAt(opening.X, opening.Z) != Terrain.Window) continue;
            var middle = new Vector2(opening.X + 0.5f, opening.Z + 0.5f);
            var (outX, outZ) = house.Outward(opening.X, opening.Z);
            var outward = new Vector2(outX, outZ);
            var distance = Vector2.Distance(thrower.Position, middle);
            var off = Vector2.Distance(middle, target);
            if (off > nearest || distance > Rules.WindowRange || Vector2.Dot(thrower.Position - middle, outward) < 1) continue;
            var (bottom, top) = house.GapOf(opening);
            var before = middle + outward * 0.7f;
            var inside = IsOpen(middle - outward, 1) ? middle - outward : middle;
            // A whole roof is easier to hit than a window: over the parapet it goes from any distance he can throw that high.
            var share = house.HasTerrace ? 0 : Math.Clamp((distance - WindowNear) / MathF.Max(Rules.WindowRange - WindowNear, 0.1f), 0, 1);
            (best, nearest) = ((inside, middle + outward * 2, outward, float.Lerp(Rules.WindowChanceNear, Rules.WindowChanceFar, share),
                new Vector3(before.X, house.Floor + (house.HasTerrace ? bottom + 0.4f : (bottom + top) / 2), before.Y)), off);
        }
        return best;
    }

    /// <summary>Where a grenade comes down that hit the wall beside the window: a step or three in front of the house.</summary>
    private Vector2 FootOfWall((Vector2 Inside, Vector2 Below, Vector2 Outward, float Chance, Vector3 Before) lob, Soldier thrower)
    {
        var along = new Vector2(-lob.Outward.Y, lob.Outward.X);
        var wish = lob.Below + lob.Outward * (thrower.Random.Next() - 0.5f) * 2 + along * (thrower.Random.Next() - 0.5f) * 3;
        foreach (var place in new[] { wish, lob.Below, lob.Below - lob.Outward })
            if (world.Map.HouseAt(place) is null && world.Places.CanStandAt((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y))) return place;
        return lob.Below - lob.Outward;
    }

    private bool IsInTheOpenTo(Vector2 place, int storey, (Vector3 Middle, Vector3 Top) man)
    {
        var centre = At(place, storey) + Vector3.UnitY * 0.2f;
        return Trace.Reach(world.Map, centre, man.Middle, () => false) > 0.98f || Trace.Reach(world.Map, centre, man.Top, () => false) > 0.98f;
    }

    /// <summary>True when it has to go up or down the stairs of the house both are in.</summary>
    private bool ChangesFloor(Soldier thrower, Vector2 target, int storey) => storey != thrower.Storey
        && world.Map.HouseAt(target) is { Stairs: not null } house && house == world.Map.HouseAt(thrower.Position);

    /// <summary>The point above the stairs through which it goes.</summary>
    private Vector3 Stairwell(Vector2 place)
    {
        var house = world.Map.HouseAt(place)!;
        var middle = house.Stairs!.PointAt(house.Stairs.Length / 2);
        return new Vector3(middle.X, house.Floor + Building.StoreyHeight + OverStairs, middle.Y);
    }

    /// <summary>
    /// Where the hand is when he throws, or null when the place is out of reach. Into a house and
    /// out of one a grenade flies flat through a door or window; in the open it goes over
    /// everything that is lower than a house.
    /// </summary>
    private Vector3? Hand(Soldier thrower, Vector2 target, int storey)
    {
        if (Vector2.Distance(thrower.Position, target) > Rules.ThrowRange || !IsOpen(target, storey)) return null;
        var overStairs = ChangesFloor(thrower, target, storey);
        if (storey > 0 && !overStairs && (thrower.Storey == 0 || world.Map.HouseAt(target) != world.Map.HouseAt(thrower.Position)))
        {
            // From outside only up through a window, and with nothing between him and it.
            if (Lob(thrower, target, storey) is not { } lob) return null;
            var arm = new Vector3(thrower.Position.X, world.Map.HeightAt(thrower.Position) + thrower.Lift + HandHeight, thrower.Position.Y);
            return Trace.Reach(world.Map, arm, lob.Before, () => false) > 0.99f ? arm : null;
        }
        if (overStairs && (Vector2.Distance(world.Map.HouseAt(target)!.Stairs is { } stairs ? stairs.PointAt(stairs.Length / 2) : target, target) > RollsUpTo
            || Trace.Reach(world.Map, Stairwell(target), At(target, storey), () => false) <= 0.99f)) return null;
        var isFlat = world.Map.HouseAt(target) is not null || world.Map.HouseAt(thrower.Position) is not null;
        foreach (var reach in Reaches)
        {
            var from = thrower.Position + reach * ArmLength;
            if (reach != Vector2.Zero && (thrower.Climbed is not null || world.Navigation.Slide(thrower, reach * ArmLength) != from)) continue;
            var hand = new Vector3(from.X, world.Map.HeightAt(from) + thrower.Lift + HandHeight, from.Y);
            if (!isFlat || Trace.Reach(world.Map, hand, overStairs ? Stairwell(target) : At(target, storey), () => false) > 0.99f) return hand;
        }
        return null;
    }

    private bool IsOpen(Vector2 place, int storey) => storey == 0 ? world.Map.IsPassable(place)
        : world.Map.HouseAt(place)?.UpstairsAt((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y)) is Terrain.Floor or Terrain.Door or Terrain.Window;

    /// <summary>The place the grenade comes to rest when thrown at the aim, and on which floor.</summary>
    private (Vector2 Place, int Storey) Landing(Soldier thrower, Vector3 hand, Vector2 aim, int storey)
    {
        var from = new Vector2(hand.X, hand.Z);
        var isFlat = world.Map.HouseAt(aim) is not null || world.Map.HouseAt(from) is not null;
        var share = isFlat ? Trace.Reach(world.Map, hand, At(aim, storey), () => false) : 1;
        var length = Vector2.Distance(from, aim);
        // It drops in front of the wall it hits, and never stays on top of one.
        for (var along = length * share - (share < 1 ? 0.4f : 0); along > 0; along -= 0.4f)
        {
            var place = Vector2.Lerp(from, aim, along / MathF.Max(length, 0.01f));
            // Thrown out of an upper window it falls down outside, or stays with him when it hits the frame.
            var floor = storey > 0 || (thrower.Storey > 0 && world.Map.HouseAt(place) is { } house && house == world.Map.HouseAt(thrower.Position)
                && !ChangesFloor(thrower, aim, storey)) ? 1 : 0;
            if ((floor > 0 ? IsOpen(place, floor) : world.Places.CanStandAt((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y)))
                && (isFlat || world.Map.HouseAt(place) is null)) return (place, floor);
        }
        return ChangesFloor(thrower, aim, storey) ? (aim, storey) : (from, thrower.Storey);
    }

    private Vector3 At(Vector2 place, int storey = 0) => new(place.X, world.Map.HeightAt(place) + storey * Building.StoreyHeight + RestHeight, place.Y);

    /// <summary>Everyone who sees it come down next to him knows what is about to happen.</summary>
    private void Land(Grenade grenade)
    {
        grenade.HasLanded = true;
        var centre = At(grenade.Place, grenade.Storey) + Vector3.UnitY * 0.3f;
        foreach (var soldier in world.Soldiers)
        {
            if (!soldier.Condition.IsConscious || Vector2.Distance(soldier.Position, grenade.Place) > AlarmRange) continue;
            var isOwn = soldier.Squad.Player == grenade.Thrower.Squad.Player;
            if (!isOwn && soldier.Random.Next() > Rules.NoticeChance) continue;
            if (Trace.Visibility(world.Map, soldier.Eyes, centre) < 0.3f) continue;
            grenade.Alarmed.Add(soldier.Id);
            soldier.Reconsider();
        }
    }

    /// <summary>Goes off at the place: hits and stuns the men around it and damages what stands there.</summary>
    /// <param name="storey">The floor of a house on which it lies.</param>
    public void Burst(Vector2 place, Explosive explosive, int player, int storey = 0)
    {
        var charge = Balance.Default.Destruction.Charges[explosive];
        var reach = charge.Reach;
        var (radius, suppressionRange) = (Rules.Radius * reach, SuppressionRange * reach);
        var centre = At(place, storey) + Vector3.UnitY * 0.2f;
        world.Events.Add(new BlastEvent(centre, explosive));
        var house = world.Map.HouseAt(place);
        var isIndoors = house is not null;
        // What comes down through the roof does its work on both floors.
        var isThroughRoof = house is { Storeys: > 1 } && explosive is Explosive.Shell or Explosive.MortarBomb or Explosive.DroneCharge;
        var ground = centre;
        foreach (var soldier in world.Soldiers)
        {
            centre = isThroughRoof && soldier.Storey > 0 && world.Map.HouseAt(soldier.Position) == house ? ground + Vector3.UnitY * Building.StoreyHeight : ground;
            if (!soldier.Condition.IsAlive || soldier.Vehicle is not null) continue;
            var distance = Vector2.Distance(soldier.Position, place);
            if (distance > suppressionRange) continue;
            // Under the roof of a dugout a man hears it and feels the ground shake, no more.
            if (world.Works.Shelters(soldier.Position, place, charge))
            {
                if (soldier.Condition.IsConscious) soldier.Condition.Suppress(Rules.Suppression * (1 - distance / suppressionRange) * 0.25f, fromFlank: false);
                continue;
            }
            // Splinters fly straight: a wall, the edge of a trench or the floor above stops them.
            var isExposed = Trace.Reach(world.Map, centre, soldier.Above(soldier.TopHeight / 2), () => false) > 0.98f
                || Trace.Reach(world.Map, centre, soldier.Top, () => false) > 0.98f;
            if (soldier.Condition.IsConscious)
            {
                // In the same room it leaves nobody able to do anything for some seconds.
                var isStunned = isIndoors && isExposed && distance < radius;
                soldier.Condition.Suppress(isStunned ? 100 : Rules.Suppression * (1 - distance / suppressionRange) * (isExposed ? 1 : 0.5f), fromFlank: false);
                if (soldier.Squad.Player != player) soldier.Squad.NoteIncoming();
            }
            if (!isExposed || distance > radius) continue;

            // Between walls nothing gets lost: the blast and the splinters stay in the room.
            var half = Rules.HalfRadius * reach * (isIndoors ? Rules.IndoorsFactor : 1);
            var chance = Rules.ChanceAtCentre * MathF.Exp(-(distance * distance) / (half * half) * 0.693f);
            // Flat on the ground most of it goes over him, unless it lies right beside him.
            if (soldier.Stance == Stance.Prone && distance > 2 * reach && !isIndoors) chance *= Rules.ProneShare;
            // Under a roof only what gets in at the slit reaches him, unless it goes off right in there.
            if (distance > 1 && world.Works.IsNest(world.Map.CellOf(soldier.Position))) chance *= 1 - Balance.Default.Works.NestStopsSplinter;
            // The nearer, the farther he flies. Over a man who lies flat most of the blast goes away.
            var metres = charge.Throw * (1 - 0.7f * distance / radius) * (soldier.Stance == Stance.Prone ? 0.5f : 1);
            var wasUp = soldier.Condition.IsConscious;
            if (soldier.Random.Next() <= chance)
            {
                var roll = soldier.Random.Next();
                var part = distance < 2.5f * reach || roll < 0.5f ? BodyPart.Torso : roll < 0.9f ? BodyPart.Limbs : BodyPart.Head;
                soldier.Condition.Hit(part, soldier.Random);
                world.Combat.Shock(soldier);
            }
            if (wasUp) world.Bodies.Blow(soldier, centre, metres, isNear: distance < radius * Rules.KnocksDownWithin);
        }
        // What comes from the guns, the mortars and the drones sends whoever has a dugout close by under its roof.
        if (explosive is Explosive.Shell or Explosive.MortarBomb or Explosive.DroneCharge or Explosive.TankShell or Explosive.AutocannonShell)
            foreach (var squad in world.Squads) squad.Tactics.TakeShelter(place);
        world.Destruction.Strike(ground, explosive, isUpstairs: storey > 0);
        world.Operation?.HitLorries(place, explosive);
        world.Vehicles.Strike(place, explosive);
    }
}

/// <summary>Throws a hand grenade at a place.</summary>
/// <param name="isCareful">He looks once more before it leaves his hand: not when one of his own has got in its way since.</param>
internal sealed class ThrowGrenadeAction(World world, Vector2 target, int storey = 0, bool isCareful = false) : SoldierAction(ActionKind.ThrowGrenade, "Wirft eine Handgranate")
{
    [IfMissing(false)] private readonly bool _isCareful = isCareful;

    private const float ThrowSeconds = 1.2f;

    private int _ticksLeft = World.Ticks(ThrowSeconds);
    [IfMissing(0)] private readonly int _storey = storey;

    public override Gesture Gesture => Gesture.ThrowingGrenade;

    internal override bool IsInterruptible => false;

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedFacing = Formations.Facing(target - soldier.Position);
        if (--_ticksLeft > 0) return ActionStatus.Running;
        if (soldier.Grenades == 0 || !world.Grenades.CanReach(soldier, target, _storey)) return ActionStatus.Failed;
        if (_isCareful && world.Grenades.EndangersOwnMen(soldier, target, _storey)) return ActionStatus.Failed;
        // Up for the throw, and down again at once.
        if (soldier.Stance == Stance.Prone) soldier.Stance = Stance.Kneeling;
        soldier.Grenades--;
        soldier.Squad.LastGrenadeTick = world.Tick;
        world.Say(soldier, "Handgranate!");
        world.Grenades.Throw(soldier, target, _storey);
        return ActionStatus.Done;
    }
}

/// <summary>Gets away from a grenade as far as the fuse allows and throws himself down.</summary>
internal sealed class DodgeAction(World world, Vector2 grenade) : SoldierAction(ActionKind.Dodge, "Springt vor einer Handgranate weg")
{
    private const float DiveSeconds = 0.6f;

    internal override bool IsInterruptible => false;

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        if (world.Grenades.ThreatTo(soldier) is not { } threat)
        {
            soldier.Stance = Stance.Prone;
            return ActionStatus.Done;
        }
        var away = soldier.Position - grenade;
        var canRun = soldier.Condition is { Wound: < Wound.Severe, Pressure: < Pressure.Pinned };
        if (!canRun || threat.Seconds < DiveSeconds || away.Length() > Balance.Default.Grenades.Radius)
        {
            soldier.Stance = Stance.Prone;
            return ActionStatus.Running;
        }
        var ahead = away.Length() < 0.1f ? Formations.Direction(soldier.Facing + MathF.PI) : Vector2.Normalize(away);
        soldier.Stance = Stance.Standing;
        soldier.WantedVelocity = ahead * Balance.Default.Movement.Speeds[Approach.Fast] * world.Navigation.SpeedUnder(soldier);
        soldier.WantedFacing = Formations.Facing(ahead);
        return ActionStatus.Running;
    }
}

/// <summary>Ordered by the player or by the leader at a door.</summary>
internal sealed class ThrowGrenadeDuty(World world, Vector2 target, int storey = 0, bool isDirect = false) : Duty(ActionKind.ThrowGrenade, isDirect)
{
    [IfMissing(0)] private readonly int _storey = storey;

    protected override SoldierAction Create() => new ThrowGrenadeAction(world, target, _storey, isCareful: !IsDirect);
}
