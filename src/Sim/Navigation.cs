using System.Numerics;

namespace Bounding.Sim;

/// <summary>Finds ways for soldiers and keeps them out of each other's way.</summary>
internal sealed class Navigation(GameMap map)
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

    [NotSaved] private readonly Pathfinder _pathfinder = new(map);
    /// <summary>Only made once there is a vehicle.</summary>
    [NotSaved] private Pathfinder? _vehicleWays;
    private readonly Queue<(Soldier Soldier, MoveAction Action)> _requests = new();
    [NotSaved] private readonly Dictionary<int, List<Soldier>> _nearby = [];
    private readonly Dictionary<int, (Vector2 Start, Vector2 Goal, List<Vector2> Path)> _trunks = [];
    [NotSaved] private bool _watchesMap;

    private Pathfinder VehicleWays => _vehicleWays ??= new Pathfinder(map, clearance: 1);

    public void Request(Soldier soldier, MoveAction action) => _requests.Enqueue((soldier, action));

    /// <summary>Finds a way at once, for the few plans that cannot wait.</summary>
    public List<Vector2>? FindNow(Vector2 from, Vector2 to, Func<int, int>? extraCost = null) =>
        _pathfinder.FindPath(from, to, extraCost);

    /// <summary>A way for a vehicle, to the place or as near to it as it gets. Null when it cannot move at all.</summary>
    public List<Vector2>? FindForVehicle(Vector2 from, Vector2 to) => VehicleWays.FindPath(from, to);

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

    /// <summary>Answers waiting requests and notes where everyone stands at the start of the tick.</summary>
    public void Update(List<Soldier> soldiers)
    {
        if (!_watchesMap)
        {
            _watchesMap = true;
            map.Changed += (_, _) => _trunks.Clear();
        }
        var limit = _pathfinder.Effort + EffortPerTick;
        while (_pathfinder.Effort < limit && _requests.TryDequeue(out var request))
        {
            if (request.Action.IsEnded) continue;
            var soldier = request.Soldier;
            // Nothing in between: straight there, which is what a search would come to as well.
            if (_pathfinder.IsLineClear(soldier.Position, soldier.Destination))
            {
                List<Vector2> straight = [soldier.Destination];
                request.Action.SetPath(straight);
                Note(request.Action, soldier, straight);
                continue;
            }
            if (Shared(soldier) is { } shared)
            {
                request.Action.SetPath(shared);
                Note(request.Action, soldier, shared);
                continue;
            }
            var path = _pathfinder.FindPath(soldier.Position, soldier.Destination);
            if (path is not null) _trunks[soldier.Squad.Id] = (soldier.Position, soldier.Destination, path);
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

    /// <summary>Keeps the first way to an ordered place as that of the squad, ending in the middle of its places.</summary>
    private void Note(MoveAction action, Soldier soldier, List<Vector2> path)
    {
        var squad = soldier.Squad;
        if (action.Kind != ActionKind.FollowOrder || squad.Way is not null) return;
        List<Vector2> way = [soldier.Position, .. path];
        if (_pathfinder.IsLineClear(way[^2], squad.WayEnd)) way[^1] = squad.WayEnd;
        squad.NoteWay(way);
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
            var point = trunk.Path[i] + Vector2.Lerp(atStart, atGoal, (i + 1f) / trunk.Path.Count);
            if (!_pathfinder.IsLineClear(last, point)) return null;
            path.Add(point);
            last = point;
        }
        return path;
    }

    /// <summary>True when a man can walk straight from one place to the other.</summary>
    public bool IsLineClear(Vector2 from, Vector2 to) => _pathfinder.IsLineClear(from, to);

    /// <summary>How far a man has to walk from one place to the other, or null when he cannot get there.</summary>
    public float? WayLength(Vector2 from, Vector2 to)
    {
        if (_pathfinder.IsLineClear(from, to)) return Vector2.Distance(from, to);
        if (_pathfinder.FindPath(from, to) is not { } way) return null;
        var length = 0f;
        foreach (var point in way) (length, from) = (length + Vector2.Distance(from, point), point);
        return length;
    }

    public float SpeedAt(Vector2 position) => GameMap.Values(map.TerrainAt(position)).Speed;

    /// <summary>Gives way to others. Always weaker than the wish to move on, so nobody blocks a gap.</summary>
    public Vector2 Avoid(Soldier soldier, Vector2 ahead, float speed)
    {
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
                    if (other == soldier) continue;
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
        return strength < 0.001f ? Vector2.Zero : push / strength * MathF.Min(strength, 0.7f) * speed;
    }

    /// <summary>Moves the body as its action wants: with inertia, and never through walls.</summary>
    public void MoveBody(Soldier soldier)
    {
        var values = Balance.Default.Movement;
        var change = soldier.WantedVelocity - soldier.Velocity;
        var limit = values.Acceleration * Simulation.TickSeconds;
        soldier.Velocity += change.Length() > limit ? Vector2.Normalize(change) * limit : change;
        soldier.Position = Slide(soldier.Position, soldier.Velocity * Simulation.TickSeconds);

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
    private Vector2 Slide(Vector2 from, Vector2 step)
    {
        if (map.CanStep(from, from + step)) return from + step;
        var alongX = from + new Vector2(step.X, 0);
        if (map.CanStep(from, alongX)) return alongX;
        var alongZ = from + new Vector2(0, step.Y);
        return map.CanStep(from, alongZ) ? alongZ : from;
    }
}
