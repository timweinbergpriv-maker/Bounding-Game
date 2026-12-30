using System.Numerics;

namespace Bounding.Sim;

internal enum ClearingState : byte
{
    Running,
    Done,
    Failed,
}

/// <summary>
/// Takes a house room by room: the team gathers beside the door, a grenade goes in, the first
/// two men follow it into opposite corners, the others behind them. Then the next room, and when
/// the ground floor is taken, up the stairs in the same way.
/// </summary>
internal sealed class Clearing(World world, Squad squad)
{
    private const float LongestStackSeconds = 25;

    /// <summary>A team that starts far from the door gets this long for each metre of the way, on top.</summary>
    private const float SecondsForEachMetre = 1;
    private const float LongestGrenadeSeconds = 8;
    private const float LongestEntrySeconds = 40;
    private const float QuietSeconds = 2;
    private const int LossesToGiveUp = 2;
    private const float BesideDoorMetres = 2.5f;

    /// <summary>The stack reaches this far back from the door.</summary>
    private const float StackMetres = 7;

    /// <summary>The cells looked at for it: this many back from the door and to each side of it.</summary>
    private const int StackDepth = 5;
    private const int StackWidth = 4;

    /// <summary>With one of their own still in the way of the grenade or on his way to the door, the thrower waits this long.</summary>
    private const float LongestWaitSeconds = 6;

    /// <summary>At one door a grenade is called this often at most.</summary>
    private const int MostCalls = 2;

    /// <summary>A man this far beyond the reach of the grenade stays where he is when it is called.</summary>
    private const float FarMetres = 3;

    /// <summary>Slower than this a man counts as standing still, in metres a second.</summary>
    private const float StillSpeed = 0.3f;

    private enum Phase : byte
    {
        Stack,
        Grenade,
        Enter,
    }

    private readonly Dictionary<(int X, int Z), int> _roomOf = [];
    private readonly HashSet<int> _cleared = [];

    /// <summary>The rooms upstairs are numbered on from those on the ground floor.</summary>
    private readonly Dictionary<(int X, int Z), int> _upperRoomOf = [];
    private readonly List<(int X, int Z)[]> _upperRooms = [];

    /// <summary>The floor of the room that comes next, and the one from which the team goes in: they differ at the stairs.</summary>
    private int _toStorey;
    private int _fromStorey;
    private Building _house = null!;
    private List<Soldier> _team = [];
    private (int X, int Z) _door;
    private (int X, int Z) _into;
    private int _room;
    private Phase _phase;
    private int _phaseStart;
    private int _lastEnemy;
    private int _waitsSince;
    private Soldier? _thrower;
    private int _grenadesLeft;
    private int _calls;
    private float _wayToDoor;

    public Building House => _house;

    /// <summary>Why it failed, in the words of the squad's report.</summary>
    public string Failure { get; private set; } = "";

    /// <summary>True when the team held one floor of the house already and only takes the other.</summary>
    public bool IsFromInside { get; private set; }

    private float PhaseSeconds => (world.Tick - _phaseStart) * Simulation.TickSeconds;

    /// <summary>Starts at the outer door nearest to the team.</summary>
    public void Begin(Building house, List<Soldier> team)
    {
        _house = house;
        _team = team;
        _cleared.Clear();
        _roomOf.Clear();
        for (var i = 0; i < house.Rooms.Length; i++)
            foreach (var cell in house.Rooms[i]) _roomOf[cell] = i;
        _upperRoomOf.Clear();
        _upperRooms.Clear();
        if (house.Stairs is not null) _upperRooms.AddRange(house.UpperRooms());
        for (var i = 0; i < _upperRooms.Count; i++)
            foreach (var cell in _upperRooms[i]) _upperRoomOf[cell] = house.Rooms.Length + i;
        IsFromInside = false;

        var middle = team.Aggregate(Vector2.Zero, (sum, m) => sum + m.Position) / team.Count;
        var door = house.Openings
            .Where(o => o is { Kind: OpeningKind.Door or OpeningKind.Breach, Storey: 0 } && house.Outward(o.X, o.Z) is var (x, z) && (x, z) != (0, 0)
                && house.Stairs?.Covers(o.X - x, o.Z - z) != true)
            .MinBy(o => Vector2.DistanceSquared(new Vector2(o.X + 0.5f, o.Z + 0.5f), middle));
        var (outX, outZ) = house.Outward(door.X, door.Z);
        Approach((door.X, door.Z), (-outX, -outZ), 0);
        // Ordered from far away, the team first has to get there.
        _wayToDoor = team.Min(m => Vector2.Distance(m.Position, Centre(_door)));
    }

    /// <summary>Starts at the stairs, with a team that holds one floor while the enemy is on the other.</summary>
    public void BeginInside(Building house, List<Soldier> team, int storey)
    {
        Begin(house, team);
        IsFromInside = true;
        for (var i = 0; i < house.Rooms.Length + _upperRooms.Count; i++)
            if ((i < house.Rooms.Length ? 0 : 1) != storey) _cleared.Add(i);
        ApproachStairs(storey);
    }

    /// <summary>
    /// True for a man of the team who has come up to the door, until the team goes in: he stays behind
    /// his piece of wall, and looks for no better cover in the room that is still to be taken.
    /// </summary>
    public bool HoldsStill(Soldier soldier) => _phase != Phase.Enter && _team.Contains(soldier)
        && (_phase == Phase.Grenade || Vector2.Distance(soldier.Position, Centre(_door)) < StackMetres);

    public Advance? AdvanceOf(Soldier soldier) =>
        _team.Contains(soldier) ? new Advance(_phase == Phase.Enter ? "Dringt ein" : _toStorey != _fromStorey ? "Sammelt an der Treppe" : "Sammelt an der Tür", IsExact: true) : null;

    public ClearingState Continue()
    {
        var able = _team.Where(IsAble).ToList();
        // Two men down stop a team of four; a whole squad takes one more before it gives up.
        var losses = _team.Count - able.Count;
        if (losses >= Math.Min(LossesToGiveUp, _team.Count) && losses * 3 > _team.Count) return Fail("zu viele Ausfälle");
        // At the door is who stands beside it, and who has reached his place in the stack behind it.
        // A man who found no way and stopped far off is not.
        var atDoor = able.Where(m => m.Storey == _fromStorey && Vector2.Distance(m.Position, Centre(_door)) < (m.OrderedPlace is null ? StackMetres : BesideDoorMetres))
            .OrderBy(m => Vector2.Distance(m.Position, Centre(_door))).ToList();

        switch (_phase)
        {
            case Phase.Stack:
                if (atDoor.Count < Math.Min(2, able.Count) && PhaseSeconds < LongestStackSeconds + _wayToDoor * SecondsForEachMetre) break;
                if (atDoor.Count == 0) return Fail(_toStorey != _fromStorey ? "niemand kam bis an die Treppe" : "niemand kam bis an die Tür");
                var goesIn = ThrowIn(atDoor);
                if (goesIn is null)
                {
                    if (_waitsSince == 0) _waitsSince = world.Tick;
                    if (world.Tick - _waitsSince < World.Ticks(LongestWaitSeconds)) break;
                }
                if (goesIn != true) Enter(atDoor, able);
                break;
            case Phase.Grenade:
                // Nobody goes in while it lies there with its fuse burning.
                if (world.Grenades.IsLiveNear(Centre(_door), Balance.Default.Grenades.Radius)) break;
                var isThrown = PhaseSeconds > 2 && !_team.Any(m => m.Duty?.Kind == ActionKind.ThrowGrenade);
                if (!isThrown && PhaseSeconds <= LongestGrenadeSeconds) break;
                // Whoever has not got round to throwing by now keeps his grenade.
                foreach (var man in _team.Where(m => m.Duty is { Kind: ActionKind.ThrowGrenade, Action: null })) man.Duty = null;
                if (_team.Any(m => m.Duty?.Kind == ActionKind.ThrowGrenade)) break;
                // He held it back because one of his own had got in its way: once more, when the man is out of it.
                if (_thrower is { } thrower && thrower.Grenades == _grenadesLeft && _calls < MostCalls)
                {
                    _phase = Phase.Stack;
                    _waitsSince = 0;
                    break;
                }
                Enter(atDoor, able);
                break;
            case Phase.Enter:
                var inside = able.Where(m => m.Climbed is null && RoomAt(m.Position, m.Storey) == _room).ToList();
                var seesEnemy = able.Any(m => m.Knowledge.Contacts.Any(c => c.IsVisible && world.Map.HouseAt(c.Position) == _house));
                if (seesEnemy || inside.Count == 0) _lastEnemy = world.Tick;
                if (inside.Count > 0 && world.Tick - _lastEnemy > World.Ticks(QuietSeconds)) return TakeNextRoom(inside[0]);
                if (PhaseSeconds > LongestEntrySeconds) return Fail("kommen nicht hinein");
                break;
        }
        return ClearingState.Running;
    }

    private ClearingState Fail(string reason)
    {
        Failure = reason;
        return ClearingState.Failed;
    }

    private static bool IsAble(Soldier man) => man.Condition is { IsConscious: true, Wound: < Wound.Severe };

    private static Vector2 Centre((int X, int Z) cell) => new(cell.X + 0.5f, cell.Z + 0.5f);

    private int RoomAt(Vector2 place, int storey) => RoomAt(((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y)), storey);

    private int RoomAt((int X, int Z) cell, int storey) => (storey > 0 ? _upperRoomOf : _roomOf).GetValueOrDefault(cell, -1);

    private (int X, int Z)[] CellsOf(int room) => room < 0 ? [] : room < _house.Rooms.Length ? _house.Rooms[room] : _upperRooms[room - _house.Rooms.Length];

    /// <summary>Gathers the team where the stairs begin, for the room at their other end.</summary>
    private void ApproachStairs(int storey)
    {
        var stairs = _house.Stairs!;
        var (near, far) = storey > 0 ? ((stairs.FootX, stairs.FootZ), (stairs.HeadX, stairs.HeadZ)) : ((stairs.HeadX, stairs.HeadZ), (stairs.FootX, stairs.FootZ));
        // The way on from the end of the flight. Round a corner it is the one into the room.
        var (stepX, stepZ) = storey > 0 ? (stairs.StepX, stairs.StepZ) : (-stairs.StepX, -stairs.StepZ);
        (_door, _into) = (near, (stepX, stepZ));
        _room = RoomAt(far, storey);
        (_fromStorey, _toStorey) = (1 - storey, storey);
        _phase = Phase.Stack;
        _phaseStart = world.Tick;
        _waitsSince = 0;
        (_thrower, _calls) = (null, 0);
        _wayToDoor = 0;

        var room = CellsOf(RoomAt(near, _fromStorey)).Where(cell => cell != near && (_fromStorey == 0 ? world.Places.CanStandAt(cell.X, cell.Z) : Places.CanStandUpstairs(_house, cell.X, cell.Z)))
            .OrderBy(cell => Vector2.DistanceSquared(Centre(cell), Centre(near))).ToList();
        var facing = Formations.Facing(new Vector2(stepX, stepZ));
        var men = _team.Where(IsAble).OrderBy(m => m.Storey == _fromStorey ? 0 : 1).ThenBy(m => Vector2.Distance(m.Position, Centre(near))).ToList();
        for (var i = 0; i < men.Count; i++) men[i].Receive(Centre(room.Count == 0 ? near : room[Math.Min(i, room.Count - 1)]), facing, _fromStorey);
    }

    /// <summary>Sends the team to both sides of a door, out of the line of fire through it.</summary>
    private void Approach((int X, int Z) door, (int X, int Z) into, int storey)
    {
        (_door, _into) = (door, into);
        (_fromStorey, _toStorey) = (storey, storey);
        _room = RoomAt((door.X + into.X, door.Z + into.Z), storey);
        _phase = Phase.Stack;
        _phaseStart = world.Tick;
        _waitsSince = 0;
        (_thrower, _calls) = (null, 0);

        var front = (X: door.X - into.X, Z: door.Z - into.Z);
        var side = (X: -into.Z, Z: into.X);
        var fromRoom = RoomAt(front, storey);
        var isInside = storey > 0 || world.Map.HouseAt(front.X, front.Z) is not null;
        var room = CellsOf(_room).Select(Centre).ToList();
        var places = new List<(int X, int Z)>();
        var inView = new List<(int X, int Z)>();
        for (var back = 0; back <= StackDepth; back++)
        {
            for (var step = back == 0 ? 1 : 0; step <= StackWidth; step++)
            {
                foreach (var sign in step == 0 ? (ReadOnlySpan<int>)[1] : [1, -1])
                {
                    var cell = (X: front.X - into.X * back + side.X * step * sign, Z: front.Z - into.Z * back + side.Z * step * sign);
                    if (Vector2.Distance(Centre(cell), Centre(door)) > StackMetres - 1) continue;
                    var isFree = storey > 0 ? _house.Contains(cell.X, cell.Z) && Places.CanStandUpstairs(_house, cell.X, cell.Z) : world.Places.CanStandAt(cell.X, cell.Z) && world.Map.HouseAt(cell.X, cell.Z) == world.Map.HouseAt(front.X, front.Z);
                    if (!isFree || (isInside && RoomAt(cell, storey) != fromRoom)) continue;
                    // Beside the door means out of the way of what comes through it: of the enemy's bullets and of their own grenade.
                    (room.Any(place => world.Grenades.GetsAt(place, storey, cell, storey)) ? inView : places).Add(cell);
                }
            }
        }
        places = [.. places.OrderBy(cell => Vector2.DistanceSquared(Centre(cell), Centre(door)))];
        // In a room too small for that the rest stand as far to the side as there is room.
        places.AddRange(inView.OrderByDescending(cell => MathF.Abs(Vector2.Dot(Centre(cell) - Centre(door), new Vector2(side.X, side.Z)))));
        var facing = Formations.Facing(new Vector2(into.X, into.Z));
        var men = _team.Where(IsAble).OrderBy(m => Vector2.Distance(m.Position, Centre(door))).ToList();
        for (var i = 0; i < men.Count; i++) men[i].Receive(Centre(places.Count == 0 ? front : places[Math.Min(i, places.Count - 1)]), facing, storey);
    }

    /// <summary>
    /// A grenade through the door, where the enemy is believed to be or into the middle of the room.
    /// Never into a room in which their own men are, and not while it would get at one of them
    /// through the door: then the answer is null, and the thrower waits a moment.
    /// </summary>
    private bool? ThrowIn(List<Soldier> atDoor)
    {
        var room = CellsOf(_room);
        if (_room >= 0 && world.Soldiers.Any(m => m.Squad.Player == squad.Player && m.Condition.IsAlive && m.Vehicle is null && RoomAt(m.Position, m.Storey) == _room
            && m.Storey == _toStorey && world.Map.HouseAt(m.Position) == _house)) return false;
        var known = squad.Leader?.Knowledge.Contacts.Where(c => RoomAt(c.Position, c.Storey) == _room)
            .Select(c => c.Position).OrderBy(p => Vector2.Distance(p, Centre(_door))).ToList() ?? [];
        var targets = known.Concat(room.Select(Centre).OrderBy(p => MathF.Abs(Vector2.Distance(p, Centre(_door)) - 3))).Take(6).ToList();
        var isInTheWay = false;
        (Soldier Man, Vector2 Target)? found = null;
        foreach (var thrower in atDoor.Where(m => m.Grenades > 0 && m.Duty is null && m.Condition.Pressure < Pressure.Paralysed))
        {
            foreach (var target in targets)
            {
                if (!world.Grenades.CanReach(thrower, target, _toStorey)) continue;
                if (world.Grenades.EndangersOwnMen(thrower, target, _toStorey))
                {
                    isInTheWay = true;
                    continue;
                }
                found = (thrower, target);
                break;
            }
            if (found is not null) break;
        }
        if (found is not var (man, place)) return isInTheWay ? null : false;

        // "Handgranate!": it flies when everybody near the door has reached his piece of wall and stands still.
        // Whoever is still far off stays there.
        var reach = Balance.Default.Grenades.Radius + FarMetres;
        var isSettled = true;
        foreach (var other in _team.Where(m => IsAble(m) && m.Climbed is null))
        {
            if (Vector2.Distance(other.Position, place) > reach)
            {
                if (other.OrderedPlace is not null) other.Receive(other.Position, other.OrderedFacing, other.Storey);
            }
            else if (other.OrderedPlace is not null || other.Velocity.Length() > StillSpeed) isSettled = false;
        }
        if (!isSettled && (_waitsSince == 0 || world.Tick - _waitsSince < World.Ticks(LongestWaitSeconds))) return null;

        man.Duty = new ThrowGrenadeDuty(world, place, _toStorey);
        man.Reconsider();
        (_thrower, _grenadesLeft) = (man, man.Grenades);
        _calls++;
        _phase = Phase.Grenade;
        _phaseStart = world.Tick;
        return true;
    }

    /// <summary>The first two take the corners beside the door, the next two those across the room.</summary>
    private void Enter(List<Soldier> atDoor, List<Soldier> able)
    {
        _phase = Phase.Enter;
        _phaseStart = _lastEnemy = world.Tick;
        if (_room < 0) return;
        var room = CellsOf(_room);
        Vector2 into = new(_into.X, _into.Z), side = new(-_into.Z, _into.X), door = Centre(_door);
        float Depth(Vector2 p) => Vector2.Dot(p - door, into);
        float Across(Vector2 p) => Vector2.Dot(p - door, side);
        var cells = room.Select(Centre).ToList();
        var corners = new[]
        {
            cells.MinBy(p => Depth(p) * 10 - Across(p)),
            cells.MinBy(p => Depth(p) * 10 + Across(p)),
            cells.MaxBy(p => Depth(p) * 10 + Across(p)),
            cells.MaxBy(p => Depth(p) * 10 - Across(p)),
        }.Distinct().ToList();

        var men = atDoor.Concat(able.Except(atDoor)).ToList();
        var facing = Formations.Facing(into);
        for (var i = 0; i < men.Count && i < corners.Count; i++)
            men[i].Receive(corners[i], i < 2 ? Formations.Facing(side * (i == 0 ? -1 : 1) + into) : facing, _toStorey);
        if (men.Count > 0) world.Say(men[0], "Rein!");
    }

    /// <summary>Goes on through a door that leads from a taken room into one that is not.</summary>
    private ClearingState TakeNextRoom(Soldier speaker)
    {
        _cleared.Add(_room);
        // First the rest of this floor, then the other one.
        foreach (var storey in (ReadOnlySpan<int>)[_toStorey, 1 - _toStorey])
        {
            foreach (var opening in _house.Openings.Where(o => o is { Kind: OpeningKind.Door or OpeningKind.Breach, Storey: 0 } && _house.Outward(o.X, o.Z) == (0, 0)))
            {
                foreach (var into in ((int X, int Z)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
                {
                    var from = RoomAt((opening.X - into.X, opening.Z - into.Z), storey);
                    var to = RoomAt((opening.X + into.X, opening.Z + into.Z), storey);
                    if (to < 0 || !_cleared.Contains(from) || _cleared.Contains(to)) continue;
                    world.Say(speaker, "Raum sauber!");
                    Approach((opening.X, opening.Z), into, storey);
                    return ClearingState.Running;
                }
            }
            if (storey != _toStorey || _house.Stairs is not { } stairs) continue;
            var other = RoomAt(storey > 0 ? (stairs.FootX, stairs.FootZ) : (stairs.HeadX, stairs.HeadZ), 1 - storey);
            if (other < 0 || _cleared.Contains(other)) continue;
            world.Say(speaker, "Raum sauber!");
            ApproachStairs(1 - storey);
            return ClearingState.Running;
        }
        return ClearingState.Done;
    }
}
