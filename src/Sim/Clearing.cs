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
/// two men follow it into opposite corners, the others behind them. Then the next room.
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

    private enum Phase : byte
    {
        Stack,
        Grenade,
        Enter,
    }

    private readonly Dictionary<(int X, int Z), int> _roomOf = [];
    private readonly HashSet<int> _cleared = [];
    private Building _house = null!;
    private List<Soldier> _team = [];
    private (int X, int Z) _door;
    private (int X, int Z) _into;
    private int _room;
    private Phase _phase;
    private int _phaseStart;
    private int _lastEnemy;
    private float _wayToDoor;

    public Building House => _house;

    /// <summary>Why it failed, in the words of the squad's report.</summary>
    public string Failure { get; private set; } = "";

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

        var middle = team.Aggregate(Vector2.Zero, (sum, m) => sum + m.Position) / team.Count;
        var door = house.Openings
            .Where(o => o is { Kind: OpeningKind.Door or OpeningKind.Breach, Storey: 0 } && house.Outward(o.X, o.Z) != (0, 0))
            .MinBy(o => Vector2.DistanceSquared(new Vector2(o.X + 0.5f, o.Z + 0.5f), middle));
        var (outX, outZ) = house.Outward(door.X, door.Z);
        Approach((door.X, door.Z), (-outX, -outZ));
        // Ordered from far away, the team first has to get there.
        _wayToDoor = team.Min(m => Vector2.Distance(m.Position, Centre(_door)));
    }

    public Advance? AdvanceOf(Soldier soldier) =>
        _team.Contains(soldier) ? new Advance(_phase == Phase.Enter ? "Dringt ein" : "Sammelt an der Tür", IsExact: true) : null;

    public ClearingState Continue()
    {
        var able = _team.Where(IsAble).ToList();
        // Two men down stop a team of four; a whole squad takes one more before it gives up.
        var losses = _team.Count - able.Count;
        if (losses >= Math.Min(LossesToGiveUp, _team.Count) && losses * 3 > _team.Count) return Fail("zu viele Ausfälle");
        // At the door is who stands beside it, and who has reached his place in the stack behind it.
        // A man who found no way and stopped far off is not.
        var atDoor = able.Where(m => Vector2.Distance(m.Position, Centre(_door)) < (m.OrderedPlace is null ? StackMetres : BesideDoorMetres))
            .OrderBy(m => Vector2.Distance(m.Position, Centre(_door))).ToList();

        switch (_phase)
        {
            case Phase.Stack:
                if (atDoor.Count < Math.Min(2, able.Count) && PhaseSeconds < LongestStackSeconds + _wayToDoor * SecondsForEachMetre) break;
                if (atDoor.Count == 0) return Fail("niemand kam bis an die Tür");
                if (!ThrowIn(atDoor)) Enter(atDoor, able);
                break;
            case Phase.Grenade:
                var isThrown = PhaseSeconds > 2 && !_team.Any(m => m.Duty?.Kind == ActionKind.ThrowGrenade)
                    && !world.Grenades.IsLiveNear(Centre(_door), Balance.Default.Grenades.Radius);
                if (isThrown || PhaseSeconds > LongestGrenadeSeconds) Enter(atDoor, able);
                break;
            case Phase.Enter:
                var inside = able.Where(m => RoomAt(m.Position) == _room).ToList();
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

    private int RoomAt(Vector2 place) => _roomOf.GetValueOrDefault(((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y)), -1);

    /// <summary>Sends the team to both sides of a door, out of the line of fire through it.</summary>
    private void Approach((int X, int Z) door, (int X, int Z) into)
    {
        (_door, _into) = (door, into);
        _room = _roomOf.GetValueOrDefault((door.X + into.X, door.Z + into.Z), -1);
        _phase = Phase.Stack;
        _phaseStart = world.Tick;

        var front = (X: door.X - into.X, Z: door.Z - into.Z);
        var side = (X: -into.Z, Z: into.X);
        var places = new List<(int X, int Z)>();
        for (var back = 0; back < 4; back++)
        {
            for (var step = back == 0 ? 1 : 0; step <= 2; step++)
            {
                foreach (var sign in step == 0 ? (ReadOnlySpan<int>)[1] : [1, -1])
                {
                    var cell = (X: front.X - into.X * back + side.X * step * sign, Z: front.Z - into.Z * back + side.Z * step * sign);
                    var isFree = world.Places.CanStandAt(cell.X, cell.Z) && world.Map.HouseAt(cell.X, cell.Z) == world.Map.HouseAt(front.X, front.Z);
                    if (isFree) places.Add(cell);
                }
            }
        }
        var facing = Formations.Facing(new Vector2(into.X, into.Z));
        var men = _team.Where(IsAble).OrderBy(m => Vector2.Distance(m.Position, Centre(door))).ToList();
        for (var i = 0; i < men.Count; i++) men[i].Receive(Centre(places.Count == 0 ? front : places[Math.Min(i, places.Count - 1)]), facing);
    }

    /// <summary>A grenade through the door, where the enemy is believed to be or into the middle of the room.</summary>
    private bool ThrowIn(List<Soldier> atDoor)
    {
        var room = _room < 0 ? [] : _house.Rooms[_room];
        var known = squad.Leader?.Knowledge.Contacts.Where(c => RoomAt(c.Position) == _room)
            .Select(c => c.Position).OrderBy(p => Vector2.Distance(p, Centre(_door))).ToList() ?? [];
        var targets = known.Concat(room.Select(Centre).OrderBy(p => MathF.Abs(Vector2.Distance(p, Centre(_door)) - 3)));
        foreach (var thrower in atDoor.Where(m => m.Grenades > 0 && m.Duty is null && m.Condition.Pressure < Pressure.Paralysed))
        {
            foreach (var target in targets.Take(6))
            {
                if (!world.Grenades.CanReach(thrower, target)) continue;
                thrower.Duty = new ThrowGrenadeDuty(world, target);
                thrower.Reconsider();
                _phase = Phase.Grenade;
                _phaseStart = world.Tick;
                return true;
            }
        }
        return false;
    }

    /// <summary>The first two take the corners beside the door, the next two those across the room.</summary>
    private void Enter(List<Soldier> atDoor, List<Soldier> able)
    {
        _phase = Phase.Enter;
        _phaseStart = _lastEnemy = world.Tick;
        if (_room < 0) return;
        var room = _house.Rooms[_room];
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
            men[i].Receive(corners[i], i < 2 ? Formations.Facing(side * (i == 0 ? -1 : 1) + into) : facing);
        if (men.Count > 0) world.Say(men[0], "Rein!");
    }

    /// <summary>Goes on through a door that leads from a taken room into one that is not.</summary>
    private ClearingState TakeNextRoom(Soldier speaker)
    {
        _cleared.Add(_room);
        foreach (var opening in _house.Openings.Where(o => o is { Kind: OpeningKind.Door or OpeningKind.Breach, Storey: 0 } && _house.Outward(o.X, o.Z) == (0, 0)))
        {
            foreach (var into in ((int X, int Z)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                var from = _roomOf.GetValueOrDefault((opening.X - into.X, opening.Z - into.Z), -1);
                var to = _roomOf.GetValueOrDefault((opening.X + into.X, opening.Z + into.Z), -1);
                if (to < 0 || !_cleared.Contains(from) || _cleared.Contains(to)) continue;
                world.Say(speaker, "Raum sauber!");
                Approach((opening.X, opening.Z), into);
                return ClearingState.Running;
            }
        }
        return ClearingState.Done;
    }
}
