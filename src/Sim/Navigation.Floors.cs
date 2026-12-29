using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Ways that lead over stairs. They are lists of points like any other way: from the foot of the
/// stairs to their head or back is one step of it, and in between the stairs guide the man.
/// </summary>
internal sealed partial class Navigation
{
    /// <summary>So close he has to come to the end of the stairs before he can set foot on them.</summary>
    private const float StairsReach = 0.2f;

    /// <summary>In metres.</summary>
    private const float StairsEnd = 0.01f;

    /// <summary>Upstairs a man passes a corner with this much room beside him.</summary>
    private const float ElbowRoom = 0.3f;

    private static readonly (int X, int Z)[] Neighbours = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>True when the walking differs from that on open ground: he is upstairs or on the stairs, or has to get there.</summary>
    public static bool NeedsStairs(Soldier soldier, int storey) => soldier.Storey > 0 || soldier.Climbed is not null || storey > 0;

    /// <summary>A way to a place on any floor, over the stairs where it takes them. Null when there is none.</summary>
    public List<Vector2>? FindWay(Soldier soldier, Vector2 to, int storey = 0) =>
        NeedsStairs(soldier, storey) ? WayOverStairs(soldier, to, storey) : FindNow(soldier.Squad.Player, soldier.Position, to);

    /// <summary>The part of it before he is out of the house, or on its ground floor.</summary>
    public List<Vector2>? WayDown(Soldier soldier) => WayOverStairs(soldier, soldier.WayOut, 0);

    /// <summary>From where the stairs come up to a place on that floor.</summary>
    public List<Vector2>? WayFromHead(Vector2 to) => map.HouseAt(to) is { Stairs: { } stairs } house ? AcrossRooms(house, stairs.Head, to) : null;

    /// <summary>How far a man has to walk to a place, or null when he cannot get there.</summary>
    public float? WayLength(Soldier soldier, Vector2 to, int storey = 0)
    {
        if (!NeedsStairs(soldier, storey)) return WayLength(soldier.Squad.Player, soldier.Position, to);
        if (WayOverStairs(soldier, to, storey) is not { } way) return null;
        var (length, from) = (0f, soldier.Position);
        foreach (var point in way) (length, from) = (length + Vector2.Distance(from, point), point);
        return length;
    }

    private List<Vector2>? WayOverStairs(Soldier soldier, Vector2 to, int storey)
    {
        var (own, other) = (map.HouseAt(soldier.Position), map.HouseAt(to));
        var (at, floor) = (soldier.Position, soldier.Storey);
        var way = new List<Vector2>();
        var staysIn = own is not null && own == other;
        if (soldier.Climbed is not null && own?.Stairs is { } under)
        {
            floor = staysIn ? storey : 0;
            at = floor > 0 ? under.Head : under.Foot;
            way.Add(at);
        }
        if (floor > 0 && !(storey > 0 && staysIn))
        {
            if (own?.Stairs is not { } down || AcrossRooms(own, at, down.Head) is not { } leg) return null;
            way.AddRange(leg);
            way.Add(at = down.Foot);
            floor = 0;
        }
        if (floor == 0 && storey > 0)
        {
            if (other?.Stairs is not { } up || _pathfinder.FindPath(at, up.Foot, player: soldier.Squad.Player) is not { } leg) return null;
            way.AddRange(leg);
            way.Add(at = up.Head);
            floor = 1;
        }
        if ((floor > 0 ? AcrossRooms(other!, at, to) : _pathfinder.FindPath(at, to, player: soldier.Squad.Player)) is not { } last) return null;
        way.AddRange(last);
        return way;
    }

    /// <summary>A way on the upper floor of a house: cell by cell, and then straightened. Null when it does not lead there.</summary>
    private List<Vector2>? AcrossRooms(Building house, Vector2 from, Vector2 to)
    {
        if (IsStraight(house, from, to)) return [to];
        int start = map.CellOf(from), goal = map.CellOf(to);
        var cameFrom = new Dictionary<int, int> { [start] = start };
        var open = new Queue<int>([start]);
        while (open.TryDequeue(out var cell) && cell != goal)
        {
            foreach (var (x, z) in Neighbours)
            {
                var next = map.Index(cell % map.Width + x, cell / map.Width + z);
                if (!cameFrom.ContainsKey(next) && map.HouseAt(map.Centre(next)) == house && house.CanStepUpstairs(map.Centre(cell), map.Centre(next)))
                {
                    cameFrom[next] = cell;
                    open.Enqueue(next);
                }
            }
        }
        if (!cameFrom.ContainsKey(goal)) return null;
        var cells = new List<Vector2> { to };
        for (var cell = cameFrom[goal]; cell != start; cell = cameFrom[cell]) cells.Add(map.Centre(cell));
        cells.Reverse();

        var way = new List<Vector2>();
        for (var i = 0; i < cells.Count; i++)
        {
            while (i + 1 < cells.Count && IsStraight(house, from, cells[i + 1])) i++;
            way.Add(from = cells[i]);
        }
        return way;
    }

    /// <summary>True when he can walk straight across the upper floor without brushing against a wall.</summary>
    private static bool IsStraight(Building house, Vector2 from, Vector2 to)
    {
        var way = to - from;
        var steps = (int)MathF.Ceiling(way.Length() / 0.1f);
        if (steps == 0) return true;
        var beside = Vector2.Normalize(new Vector2(-way.Y, way.X)) * ElbowRoom;
        foreach (var offset in (ReadOnlySpan<Vector2>)[Vector2.Zero, beside, -beside])
        {
            var last = from + offset;
            // At the very start and end, such as at a window, there is no room for elbows and none needed.
            for (var i = 1; i <= steps; i++)
            {
                var place = Vector2.Lerp(from, to, (float)i / steps) + offset;
                var isNearEnd = offset != Vector2.Zero && MathF.Min(i, steps - i) * 0.1f < 0.5f;
                if (!isNearEnd && !house.CanStepUpstairs(last, place)) return false;
                last = place;
            }
        }
        return true;
    }

    /// <summary>
    /// On a way that leads over stairs: sets foot on them once he has got there and gives the
    /// direction to go on in. Null while he walks on a floor.
    /// </summary>
    /// <param name="soldier">The man.</param>
    /// <param name="next">The point of his way he is heading for.</param>
    public Vector2? OnStairs(Soldier soldier, Vector2 next)
    {
        if (map.HouseAt(soldier.Position)?.Stairs is not { } stairs) return null;
        if (soldier.Climbed is null)
        {
            var isUp = soldier.Storey == 0 && next == stairs.Head;
            var isDown = soldier.Storey > 0 && next == stairs.Foot;
            if (!isUp && !isDown || Vector2.Distance(soldier.Position, isUp ? stairs.Foot : stairs.Head) > StairsReach) return null;
            soldier.Climbed = isUp ? 0 : stairs.Length;
        }
        var way = soldier.Climbed.Value;
        var goesUp = next == stairs.Head || (next != stairs.Foot && soldier.Storey > 0);
        // Right at the corner between the way on and the flight the direction is that of what lies ahead.
        return goesUp ? stairs.UpwardsAt(way + 0.01f) : -stairs.UpwardsAt(way - 0.01f);
    }

    /// <summary>True when the point is the end of stairs he is to take next, so that he has to come right up to it.</summary>
    public bool IsStairs(Vector2 point, Vector2 next) =>
        map.HouseAt(point)?.Stairs is { } stairs && ((point == stairs.Foot && next == stairs.Head) || (point == stairs.Head && next == stairs.Foot));

    /// <summary>Moves a man on the stairs or upstairs. False for everyone else.</summary>
    private bool MoveUpstairs(Soldier soldier)
    {
        if (soldier.Storey == 0 && soldier.Climbed is null) return false;
        if (map.HouseAt(soldier.Position) is not { Stairs: { } stairs })
        {
            soldier.ComeDown();
            return false;
        }
        var step = soldier.Velocity * Simulation.TickSeconds;
        if (soldier.Climbed is not { } way)
        {
            soldier.Position = SlideUpstairs(soldier.Position, step);
            return true;
        }
        var wish = Vector2.Dot(soldier.WantedVelocity, stairs.UpwardsAt(way));
        var turn = MathF.Abs(wish) < 0.01f ? 0 : MathF.Sign(wish);
        way += step.Length() * turn;
        // A hair before the end he has arrived. Otherwise he would stand at its very point and still be on the stairs for good.
        if (turn < 0 && way < StairsEnd) way = 0;
        else if (turn > 0 && way > stairs.Length - StairsEnd) way = stairs.Length;
        soldier.Position = stairs.PointAt(way);
        soldier.Storey = stairs.HeightAt(way) > Building.StoreyHeight / 2 ? 1 : 0;
        soldier.Climbed = way <= 0 || way >= stairs.Length ? null : way;
        return true;
    }

    /// <summary>The same as <see cref="Slide"/> on the floor he is on.</summary>
    public Vector2 Slide(Soldier soldier, Vector2 step) => soldier.Storey > 0 ? SlideUpstairs(soldier.Position, step) : Slide(soldier.Position, step);

    private Vector2 SlideUpstairs(Vector2 from, Vector2 step)
    {
        if (map.HouseAt(from) is not { } house) return from;
        if (house.CanStepUpstairs(from, from + step)) return from + step;
        var alongX = from + new Vector2(step.X, 0);
        if (house.CanStepUpstairs(from, alongX)) return alongX;
        var alongZ = from + new Vector2(0, step.Y);
        return house.CanStepUpstairs(from, alongZ) ? alongZ : from;
    }
}
