using System.Numerics;

namespace Bounding.Sim;

/// <summary>Finds ways for soldiers and keeps them out of each other's way.</summary>
internal sealed partial class Navigation(GameMap map)
{
    /// <summary>
    /// Cells the searches of one tick may look at together; the one that crosses the line is the
    /// last. Spreads the load and lets a squad set off man by man.
    /// </summary>
    private const int EffortPerTick = 600;

    /// <summary>A way found for one man serves his comrades who start and end this close to him.</summary>
    private const float SharedWithin = 16;

    /// <summary>
    /// And no further from him than this share of the way's length. A march of the whole squad is
    /// shared; a few steps to the next wall are not, or a man would first walk where his comrade went.
    /// </summary>
    private const float SharedShare = 0.25f;
    private static readonly float[] Closer = [1, 0.5f, 0];
    private const float WidestSpread = 14;
    private const float Interval = 2.5f;
    private const float IntervalPush = 0.4f;
    private const float GlanceSeconds = 0.4f;

    [NotSaved] private readonly Pathfinder _pathfinder = new(map);
    /// <summary>Only made once there is a vehicle.</summary>
    [NotSaved] private Pathfinder? _vehicleWays;
    private readonly Queue<(Soldier Soldier, MoveAction Action)> _requests = new();
    [NotSaved] private readonly Dictionary<int, List<Soldier>> _nearby = [];
    private readonly Dictionary<int, (Vector2 Start, Vector2 Goal, List<Vector2> Path)> _trunks = [];
    [NotSaved] private bool _watchesMap;

    /// <summary>Squares of the map with a trench in them, so that nobody looks for a covered way where there is none.</summary>
    [NotSaved] private bool[]? _trenchSquares;
    private const int TrenchSquare = 8;

    private Pathfinder VehicleWays => _vehicleWays ??= new Pathfinder(map, clearance: 1);

    /// <summary>Gets ready for vehicles before the match begins, because measuring a large map for them would hold up a step.</summary>
    public void ExpectVehicles() => _ = VehicleWays;

    public void Request(Soldier soldier, MoveAction action) => _requests.Enqueue((soldier, action));

    /// <summary>Finds a way at once, for the few plans that cannot wait.</summary>
    public List<Vector2>? FindNow(int player, Vector2 from, Vector2 to, Func<int, int>? extraCost = null) =>
        _pathfinder.FindPath(from, to, extraCost, player);

    /// <summary>A way for a vehicle, to the place or as near to it as it gets. Null when it cannot move at all.</summary>
    public List<Vector2>? FindForVehicle(int player, Vector2 from, Vector2 to) => VehicleWays.FindPath(from, to, player: player);

    /// <summary>The nearest place where there is room for a vehicle.</summary>
    public Vector2 NearestDrivable(Vector2 wish)
    {
        const int widest = 30;
        for (var radius = 0; radius <= widest; radius++)
            for (var step = 0; step < 16; step++)
            {
                var place = wish + Formations.Direction(step * MathF.Tau / 16) * radius;
                if (VehicleWays.IsRoomy(place)) return place;
            }
        return wish;
    }

    /// <summary>Whether the middle of a vehicle may go from one place to the other.</summary>
    public bool CanDrive(Vector2 from, Vector2 to)
    {
        int x = (int)MathF.Floor(to.X), z = (int)MathF.Floor(to.Y);
        return Pathfinder.IsDrivable(map, x, z) || !Pathfinder.IsDrivable(map, (int)MathF.Floor(from.X), (int)MathF.Floor(from.Y));
    }

    /// <summary>Whether a vehicle gets from one place to the other in a straight line.</summary>
    public bool CanDriveStraight(Vector2 from, Vector2 to)
    {
        var steps = (int)MathF.Ceiling(Vector2.Distance(from, to) / 0.25f);
        for (var i = 1; i <= steps; i++)
        {
            var place = Vector2.Lerp(from, to, (float)i / steps);
            if (!Pathfinder.IsDrivable(map, (int)MathF.Floor(place.X), (int)MathF.Floor(place.Y))) return false;
        }
        return true;
    }

    /// <summary>
    /// Where a vehicle comes to with one step. It scrapes along what stands in its way instead of
    /// stopping at it, as men do, and stays where it is only in front of it.
    /// </summary>
    public Vector2 Roll(Vector2 from, Vector2 step)
    {
        if (CanDrive(from, from + step)) return from + step;
        var alongX = from + new Vector2(step.X, 0);
        var alongZ = from + new Vector2(0, step.Y);
        var (first, second) = MathF.Abs(step.X) >= MathF.Abs(step.Y) ? (alongX, alongZ) : (alongZ, alongX);
        return CanDrive(from, first) ? first : CanDrive(from, second) ? second : from;
    }

    /// <summary>Answers waiting requests and notes where everyone stands at the start of the tick.</summary>
    public void Update(List<Soldier> soldiers)
    {
        if (!_watchesMap)
        {
            _watchesMap = true;
            map.Changed += (x, z) =>
            {
                _trunks.Clear();
                if (_trenchSquares is { } squares && IsTrench(x, z)) squares[SquareOf(x, z)] = true;
            };
        }
        var limit = _pathfinder.Effort + EffortPerTick;
        while (_pathfinder.Effort < limit && _requests.TryDequeue(out var request))
        {
            if (request.Action.IsEnded) continue;
            var soldier = request.Soldier;
            var player = soldier.Squad.Player;
            if (NeedsStairs(soldier, soldier.DestinationStorey))
            {
                var over = WayOverStairs(soldier, soldier.Destination, soldier.DestinationStorey);
                request.Action.SetPath(over);
                if (over is not null) Note(request.Action, soldier, over);
                continue;
            }
            // With reason to keep his head down he takes a trench that leads his way.
            if (soldier.Squad.Tactics.WantsCoveredWays && Covered(soldier) is { } covered)
            {
                request.Action.SetPath(covered);
                Note(request.Action, soldier, covered);
                continue;
            }
            // Nothing in between: straight there, which is what a search would come to as well.
            if (_pathfinder.IsLineClear(soldier.Position, soldier.Destination, player))
            {
                List<Vector2> straight = [soldier.Destination];
                request.Action.SetPath(straight);
                Note(request.Action, soldier, straight);
                continue;
            }
            if (Shared(soldier) is { } shared)
            {
                shared = Spread(soldier, request.Action, shared);
                request.Action.SetPath(shared);
                Note(request.Action, soldier, shared);
                continue;
            }
            var path = _pathfinder.FindPath(soldier.Position, soldier.Destination, player: player);
            if (path is not null) _trunks[soldier.Squad.Id] = (soldier.Position, soldier.Destination, path);
            if (path is not null) path = Spread(soldier, request.Action, path);
            request.Action.SetPath(path);
            if (path is not null) Note(request.Action, soldier, path);
        }

        foreach (var list in _nearby.Values) list.Clear();
        foreach (var soldier in soldiers)
        {
            var cell = map.CellOf(soldier.Position);
            if (!_nearby.TryGetValue(cell, out var list)) _nearby[cell] = list = [];
            list.Add(soldier);
        }
    }

    private bool IsTrench(int x, int z) => map.DugAt(x, z) >= Balance.Default.Works.TrenchDepth - 0.01f;

    private bool IsTrench(Vector2 place) => IsTrench((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y));

    private int SquaresAcross => (map.Width + TrenchSquare - 1) / TrenchSquare;

    private int SquareOf(int x, int z) => z / TrenchSquare * SquaresAcross + x / TrenchSquare;

    /// <summary>True when a trench lies within a few steps of the straight line between the two places.</summary>
    private bool HasTrenchNear(Vector2 from, Vector2 to)
    {
        if (_trenchSquares is not { } squares)
        {
            _trenchSquares = squares = new bool[SquaresAcross * ((map.Depth + TrenchSquare - 1) / TrenchSquare)];
            for (var z = 0; z < map.Depth; z++)
                for (var x = 0; x < map.Width; x++)
                    if (IsTrench(x, z)) squares[SquareOf(x, z)] = true;
        }
        var steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(from, to) / TrenchSquare));
        for (var i = 0; i <= steps; i++)
        {
            var place = Vector2.Lerp(from, to, (float)i / steps);
            int sx = (int)MathF.Floor(place.X) / TrenchSquare, sz = (int)MathF.Floor(place.Y) / TrenchSquare;
            for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                    if (sx + dx >= 0 && sx + dx < SquaresAcross && sz + dz >= 0 && (sz + dz) * SquaresAcross + sx + dx < squares.Length
                        && squares[(sz + dz) * SquaresAcross + sx + dx]) return true;
        }
        return false;
    }

    /// <summary>
    /// A way that keeps to trenches, where one leads towards the place without much of a detour:
    /// open ground counts for more than it is long, a trench for what it is. Null when the way
    /// found touches no trench, and the man walks as he always does.
    /// </summary>
    private List<Vector2>? Covered(Soldier soldier)
    {
        Vector2 from = soldier.Position, to = soldier.Destination;
        if (Vector2.Distance(from, to) < 3 || !HasTrenchNear(from, to)) return null;
        var width = map.Width;
        var extra = Balance.Default.Works.OpenWayCost;
        if (_pathfinder.FindPath(from, to, cell => IsTrench(cell % width, cell / width) ? 0 : extra, soldier.Squad.Player) is not { } raw) return null;
        if (!raw.Exists(IsTrench)) return null;

        // The stretches in the open are walked straight. In the trench every cell stays a point of the way, or he would cut its corners across the open.
        List<Vector2> points = [from, .. raw];
        var path = new List<Vector2>();
        var anchor = 0;
        while (anchor < points.Count - 1)
        {
            var limit = anchor + 1;
            while (limit < points.Count - 1 && !IsTrench(points[limit])) limit++;
            var reach = anchor + 1;
            if (!IsTrench(points[anchor]) || limit > anchor + 1)
                for (var next = limit; next > anchor + 1; next--)
                    if (_pathfinder.IsLineClear(points[anchor], points[next], soldier.Squad.Player) && !CrossesTrench(points[anchor], points[next]))
                    {
                        reach = next;
                        break;
                    }
            path.Add(points[reach]);
            anchor = reach;
        }
        // Points in a row along a straight trench say nothing new.
        for (var i = path.Count - 2; i >= 1; i--)
        {
            Vector2 before = path[i] - path[i - 1], after = path[i + 1] - path[i];
            if (MathF.Abs(before.X * after.Y - before.Y * after.X) < 0.001f && Vector2.Dot(before, after) > 0 && IsTrench(path[i - 1]) && IsTrench(path[i + 1])) path.RemoveAt(i);
        }
        return path;
    }

    /// <summary>True when the straight line leaves a trench it starts in, apart from its ends.</summary>
    private bool CrossesTrench(Vector2 from, Vector2 to)
    {
        if (!IsTrench(from)) return false;
        var steps = (int)MathF.Ceiling(Vector2.Distance(from, to) / 0.5f);
        for (var i = 1; i < steps; i++)
            if (!IsTrench(Vector2.Lerp(from, to, (float)i / steps))) return true;
        return false;
    }

    /// <summary>Keeps the first way to an ordered place as that of the squad, ending in the middle of its places.</summary>
    private void Note(MoveAction action, Soldier soldier, List<Vector2> path)
    {
        var squad = soldier.Squad;
        if (action.Kind != ActionKind.FollowOrder || squad.Way is not null) return;
        List<Vector2> way = [soldier.Position, .. path];
        if (_pathfinder.IsLineClear(way[^2], squad.WayEnd, squad.Player)) way[^1] = squad.WayEnd;
        squad.NoteWay(way);
    }

    /// <summary>
    /// A searched way leads round the same corners for everyone, and a squad that follows it
    /// walks in a bunch from the first corner on. So each man goes round a corner at his own
    /// place beside it, where the squad is to stand at the end. Through a gap too narrow for that
    /// they go one after the other and draw apart again on the way to the next corner.
    /// </summary>
    private List<Vector2> Spread(Soldier soldier, MoveAction action, List<Vector2> path)
    {
        var squad = soldier.Squad;
        if (action.Kind != ActionKind.FollowOrder || !squad.HasDestination || path.Count < 2) return path;
        var beside = soldier.Destination - squad.OrderCentre;
        if (beside.Length() is < 0.5f or > WidestSpread) return path;

        // Whatever he does, from where he is he can always walk straight to the next corner of
        // the searched way, so that the way never leads into a wall.
        var spread = new List<Vector2>(path.Count + 2);
        var from = soldier.Position;
        for (var i = 0; i < path.Count - 1; i++)
        {
            Vector2 corner = path[i], next = path[i + 1], place = corner + beside;
            // Not where it would mean walking past the next corner and back to it.
            if (Vector2.Dot(place - from, next - place) > 0
                && _pathfinder.IsLineClear(corner, place, squad.Player) && _pathfinder.IsLineClear(from, place, squad.Player) && _pathfinder.IsLineClear(place, next, squad.Player))
            {
                spread.Add(place);
                from = place;
                continue;
            }
            spread.Add(corner);
            from = corner;
        }
        spread.Add(path[^1]);
        return spread;
    }

    /// <summary>
    /// The way of a comrade, moved over so that it starts and ends where this man does. A squad
    /// then walks side by side on one search, as long as nothing stands in the shifted way.
    /// </summary>
    private List<Vector2>? Shared(Soldier soldier)
    {
        if (!_trunks.TryGetValue(soldier.Squad.Id, out var trunk)) return null;
        Vector2 atStart = soldier.Position - trunk.Start, atGoal = soldier.Destination - trunk.Goal;
        var within = MathF.Min(SharedWithin, SharedShare * Vector2.Distance(trunk.Start, trunk.Goal));
        if (atStart.Length() > within || atGoal.Length() > within) return null;

        var path = new List<Vector2>(trunk.Path.Count);
        var last = soldier.Position;
        for (var i = 0; i < trunk.Path.Count; i++)
        {
            // Where something stands beside the comrade's way, he closes up to it for that stretch.
            var beside = Vector2.Lerp(atStart, atGoal, (i + 1f) / trunk.Path.Count);
            Vector2? point = null;
            foreach (var share in Closer)
            {
                var place = trunk.Path[i] + beside * share;
                if (!_pathfinder.IsLineClear(last, place, soldier.Squad.Player)) continue;
                point = place;
                break;
            }
            // The end is his own place and no other.
            if (i == trunk.Path.Count - 1 && point != soldier.Destination) return null;
            if (point is not { } next) return null;
            path.Add(next);
            last = next;
        }
        return path;
    }

    /// <summary>True when a man can walk straight from one place to the other.</summary>
    public bool IsLineClear(int player, Vector2 from, Vector2 to) => _pathfinder.IsLineClear(from, to, player);

    /// <summary>How far a man has to walk from one place to the other, or null when he cannot get there.</summary>
    public float? WayLength(int player, Vector2 from, Vector2 to)
    {
        if (_pathfinder.IsLineClear(from, to, player)) return Vector2.Distance(from, to);
        if (_pathfinder.FindPath(from, to, player: player) is not { } way) return null;
        var length = 0f;
        foreach (var point in way) (length, from) = (length + Vector2.Distance(from, point), point);
        return length;
    }

    public float SpeedAt(Vector2 position) => GameMap.Values(map.TerrainAt(position)).Speed;

    /// <summary>The same for one man: where he knows of a mine he sets his feet with care.</summary>
    public float SpeedFor(Soldier soldier) => SpeedAt(soldier.Position)
        * (map.IsMineKnown(map.CellOf(soldier.Position), MineKind.Men, soldier.Squad.Player) ? Balance.Default.Works.MineCareSpeed : 1);

    /// <summary>Gives way to others. Always weaker than the wish to move on, so nobody blocks a gap.</summary>
    public Vector2 Avoid(Soldier soldier, Vector2 ahead, float speed)
    {
        // On the stairs there is only one way to go.
        if (soldier.Climbed is not null) return Vector2.Zero;
        var space = Balance.Default.Movement.PersonalSpace;
        var push = Vector2.Zero;
        int cx = (int)soldier.Position.X, cz = (int)soldier.Position.Y;
        for (var z = cz - 1; z <= cz + 1; z++)
        {
            for (var x = cx - 1; x <= cx + 1; x++)
            {
                if (!map.Contains(x, z) || !_nearby.TryGetValue(map.Index(x, z), out var others)) continue;
                foreach (var other in others)
                {
                    if (other == soldier || other.Storey != soldier.Storey) continue;
                    var away = soldier.Position - other.Position;
                    var distance = away.Length();
                    if (distance >= space) continue;
                    // Someone straight ahead is passed on the right.
                    var direction = distance > 0.01f ? away / distance : new Vector2(-ahead.Y, ahead.X);
                    if (Vector2.Dot(direction, ahead) < -0.7f) direction += new Vector2(-ahead.Y, ahead.X);
                    push += direction * (1f - distance / space);
                }
            }
        }
        var strength = push.Length();
        var giving = strength < 0.001f ? Vector2.Zero : push / strength * MathF.Min(strength, 0.7f) * speed;
        giving += KeepInterval(soldier, ahead) * speed;
        // Nobody steps up out of a trench to make room either. They pass in it as best they can.
        if (IsTrench(soldier.Position) && !IsTrench(soldier.Position + (ahead * speed + giving) * GlanceSeconds)
            && IsTrench(soldier.Position + ahead * speed * GlanceSeconds)) return Vector2.Zero;
        // Nobody steps into wire or among mines only to make room for somebody else.
        return IsSnag(soldier, soldier.Position + (ahead * speed + giving) * GlanceSeconds) && !IsSnag(soldier, soldier.Position)
            && !IsSnag(soldier, soldier.Position + ahead * speed * GlanceSeconds) ? Vector2.Zero : giving;
    }

    private bool IsSnag(Soldier soldier, Vector2 place) =>
        map.TerrainAt(place) == Terrain.Wire || map.IsMineKnown(map.CellOf(place), MineKind.Men, soldier.Squad.Player);

    /// <summary>
    /// Men of a squad who walk the same way do not tread on each other's heels or rub shoulders:
    /// whoever has a comrade closer than a few steps drifts sideways, away from him, as long as
    /// there is room. Only sideways, so that nobody is held up or hurried by it.
    /// </summary>
    private Vector2 KeepInterval(Soldier soldier, Vector2 ahead)
    {
        var side = new Vector2(-ahead.Y, ahead.X);
        var drift = 0f;
        var members = soldier.Squad.Members;
        for (var i = 0; i < members.Count; i++)
        {
            var other = members[i];
            if (other == soldier || other.IsAway || other.Storey != soldier.Storey || other.Velocity.LengthSquared() < 0.25f || Vector2.Dot(other.Velocity, ahead) <= 0) continue;
            var away = soldier.Position - other.Position;
            var distance = away.Length();
            if (distance >= Interval) continue;
            var across = Vector2.Dot(away, side);
            // One right behind the other: the one with the lower number steps to the left.
            var sign = MathF.Abs(across) > 0.2f ? MathF.Sign(across) : soldier.Id < other.Id ? 1 : -1;
            drift += sign * (1 - distance / Interval);
        }
        if (MathF.Abs(drift) < 0.01f) return Vector2.Zero;
        drift = Math.Clamp(drift, -1, 1) * IntervalPush;
        return map.IsPassable(soldier.Position + side * MathF.Sign(drift) * 1.5f) ? side * drift : Vector2.Zero;
    }

    /// <summary>Moves the body as its action wants: with inertia, and never through walls.</summary>
    public void MoveBody(Soldier soldier)
    {
        var values = Balance.Default.Movement;
        var change = soldier.WantedVelocity - soldier.Velocity;
        var limit = values.Acceleration * Simulation.TickSeconds;
        soldier.Velocity += change.Length() > limit ? Vector2.Normalize(change) * limit : change;
        // Wire catches whoever runs into it. He does not get through on his momentum.
        if (map.TerrainAt(soldier.Position) == Terrain.Wire && soldier.Velocity.LengthSquared() > soldier.WantedVelocity.LengthSquared()) soldier.Velocity = soldier.WantedVelocity;
        if (!soldier.IsCarried && !MoveUpstairs(soldier)) soldier.Position = Slide(soldier.Position, soldier.Velocity * Simulation.TickSeconds);

        var turn = MathF.IEEERemainder(soldier.WantedFacing - soldier.Facing, MathF.Tau);
        // Whoever only keeps watch turns his head and body at leisure. A rifle comes round fast.
        var turnLimit = (soldier.Action is GuardAction ? values.WatchTurnRate : values.TurnRate) * Simulation.TickSeconds;
        soldier.Facing = MathF.IEEERemainder(soldier.Facing + Math.Clamp(turn, -turnLimit, turnLimit), MathF.Tau);

        var speed = soldier.Velocity.Length();
        soldier.Activity = speed < 0.2f ? Activity.Idle
            : map.IsBarrier(soldier.Position) ? Activity.Climbing
            : speed > 2.4f ? Activity.Running
            : Activity.Walking;
    }

    /// <summary>Stops at walls but keeps moving along them.</summary>
    public Vector2 Slide(Vector2 from, Vector2 step)
    {
        if (map.CanStep(from, from + step)) return from + step;
        var alongX = from + new Vector2(step.X, 0);
        if (map.CanStep(from, alongX)) return alongX;
        var alongZ = from + new Vector2(0, step.Y);
        return map.CanStep(from, alongZ) ? alongZ : from;
    }
}
