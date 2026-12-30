using System.Numerics;

namespace Bounding.Sim;

/// <summary>Walks to the reserved destination of the soldier and then looks the given way.</summary>
internal sealed class MoveAction(
    World world, ActionKind kind, Approach approach, float finalFacing, string reason,
    float limit = float.MaxValue, IReadOnlyList<Vector2>? route = null) : SoldierAction(kind, reason)
{
    private const float ArrivalDistance = 0.12f;
    private const float WaypointDistance = 0.45f;
    private const float DeadEndMetres = 2;
    private const float BesideMetres = 5;

    /// <summary>Whoever has come no further than this in so many seconds is held up.</summary>
    private const float WatchedSeconds = 3;
    private const float LeastProgress = 0.4f;

    private static readonly MovementValues Values = Balance.Default.Movement;

    private readonly MovingFire _fire = new(world);
    private List<Vector2>? _path;
    private int _step;
    private int _stuckTicks;
    private Vector2 _lastPosition;
    private int _watchedTicks;
    private Vector2 _watchedFrom;
    private float _walked;
    private Vector2 _ahead;
    private bool _isRunning;
    private bool _hasRejoined;

    public override string Reason => _fire.IsFiring ? "Schießt im Vorgehen" : base.Reason;

    internal override bool IsInterruptible => Kind == ActionKind.FollowOrder;

    /// <summary>A bound is a short run to the next cover while others fire.</summary>
    private bool IsBound => limit < float.MaxValue;

    public bool IsEnded { get; private set; }

    /// <summary>Metres left to walk, or null while the way is not known yet.</summary>
    public float? RemainingDistance { get; private set; }

    internal override void Start(Soldier soldier)
    {
        _lastPosition = soldier.Position;
        if (route is null)
        {
            world.Navigation.Request(soldier, this);
            return;
        }
        SetPath(TakeRoute(soldier));
    }

    internal override void End(Soldier soldier)
    {
        base.End(soldier);
        _fire.Stop(soldier);
        IsEnded = true;
        if (Kind == ActionKind.FollowOrder) soldier.Squad.Tactics.FinishBound(soldier);
    }

    /// <summary>
    /// Where a man walks beside the common way: where he stands from the middle of his squad,
    /// drawn together so that the squad stays a narrow band.
    /// </summary>
    private static Vector2 Beside(Soldier soldier)
    {
        var squad = soldier.Squad;
        var widest = 0f;
        foreach (var man in squad.Fit) widest = MathF.Max(widest, Vector2.Distance(man.Position, squad.Centre));
        return (soldier.Position - squad.Centre) * MathF.Min(1, BesideMetres / MathF.Max(widest, 0.01f));
    }

    /// <summary>From upstairs he first comes down, and to a place upstairs he goes up at the end.</summary>
    private List<Vector2>? TakeRoute(Soldier soldier)
    {
        var goal = soldier.DestinationStorey > 0 ? world.Map.HouseAt(soldier.Destination)?.Stairs : null;
        if (!Navigation.NeedsStairs(soldier, soldier.DestinationStorey)) return JoinRoute(soldier, soldier.Position, soldier.Destination);
        // Within one house there is no common way to take.
        if (world.Map.HouseAt(soldier.Position) is { } house && house == world.Map.HouseAt(soldier.Destination)) return world.Navigation.FindWay(soldier, soldier.Destination, soldier.DestinationStorey);
        if (world.Navigation.WayDown(soldier) is not { } down) return null;
        List<Vector2> way = [.. down, .. JoinRoute(soldier, soldier.WayOut, goal?.Foot ?? soldier.Destination)];
        if (goal is null) return way;
        if (world.Navigation.WayFromHead(soldier.Destination) is not { } up) return null;
        return [.. way, goal.Head, .. up];
    }

    /// <summary>Joins the common way at its nearest stretch and leaves it at the end for the own place.</summary>
    private List<Vector2> JoinRoute(Soldier soldier, Vector2 position, Vector2 destination)
    {
        var next = 0;
        var least = Vector2.Distance(route![0], position);
        for (var i = 1; i < route.Count; i++)
        {
            var along = route[i] - route[i - 1];
            var share = Math.Clamp(Vector2.Dot(position - route[i - 1], along) / MathF.Max(along.LengthSquared(), 0.01f), 0, 1);
            var distance = Vector2.Distance(position, route[i - 1] + along * share);
            if (distance >= least) continue;
            (least, next) = (distance, i);
        }
        // Each walks beside the common way where he stands in the squad, as far as there is room,
        // instead of treading on the heels of the man in front.
        var beside = Beside(soldier);
        List<Vector2> rest = [.. route.Skip(next).Select(point => world.Navigation.IsLineClear(soldier.Squad.Player, point, point + beside) ? point + beside : point), destination];
        // Nobody walks back to a point of the way he is past already, only to turn round there.
        while (rest.Count >= 2 && Vector2.Dot(rest[0] - position, rest[1] - rest[0]) < 0)
        {
            var round = Vector2.Distance(position, rest[0]) + Vector2.Distance(rest[0], rest[1]);
            if (world.Navigation.FindNow(soldier.Squad.Player, position, rest[1]) is not { } direct || Length(position, direct) >= round) break;
            rest.RemoveRange(0, 2);
            rest.InsertRange(0, direct);
            if (direct.Count > 1) return rest;
        }
        // Nor past his own place to the end of the way and back.
        while (rest.Count >= 3 && Vector2.Dot(rest[^2] - rest[^3], rest[^1] - rest[^2]) < 0)
        {
            var round = Vector2.Distance(rest[^3], rest[^2]) + Vector2.Distance(rest[^2], rest[^1]);
            if (world.Navigation.FindNow(soldier.Squad.Player, rest[^3], rest[^1]) is not { } direct || Length(rest[^3], direct) >= round) break;
            rest.RemoveRange(rest.Count - 2, 2);
            rest.AddRange(direct);
            if (direct.Count > 1) break;
        }
        // The common way is drawn in long strides. Where a wall or a hedge stands between two of
        // its points, or between him and the way, he walks round it instead of running into it.
        var navigation = world.Navigation;
        var walkable = new List<Vector2>(rest.Count);
        var from = position;
        // The way to the next point is asked for more than once below, and may be long.
        (Vector2 From, Vector2 To, List<Vector2>? Way) last = default;
        for (var i = 0; i < rest.Count; i++)
        {
            var point = rest[i];
            if (navigation.IsLineClear(soldier.Squad.Player, from, point))
            {
                walkable.Add(point);
                from = point;
                continue;
            }
            if (i < rest.Count - 1)
            {
                // A point in a corner, which he would have to walk into and out of again, is left out.
                last = (from, point, navigation.FindNow(soldier.Squad.Player, from, point));
                var into = last.Way is { } way ? Length(from, way) : (float?)null;
                var outOf = navigation.WayLength(soldier.Squad.Player, point, rest[i + 1]);
                if (into is null || outOf is null || navigation.WayLength(soldier.Squad.Player, from, rest[i + 1]) < into + outOf - DeadEndMetres) continue;
            }
            walkable.AddRange((last.From == from && last.To == point ? last.Way : navigation.FindNow(soldier.Squad.Player, from, point)) ?? [point]);
            from = point;
        }
        return walkable;

        static float Length(Vector2 from, List<Vector2> way)
        {
            var length = 0f;
            foreach (var point in way) (length, from) = (length + Vector2.Distance(from, point), point);
            return length;
        }
    }

    /// <summary>An enemy in sight whom he could shoot at on his way.</summary>
    internal void Engage(Soldier soldier, Contact contact)
    {
        if (Kind == ActionKind.FollowOrder && _path is { Count: > 0 }) _fire.Engage(soldier, contact, _ahead, _isRunning, IsBound);
    }

    /// <summary>Answer to the request. No path means that the destination cannot be reached.</summary>
    internal void SetPath(List<Vector2>? path)
    {
        _path = path ?? [];
        _step = 0;
        _stuckTicks = 0;
    }

    /// <summary>Measured for the whole squad before anyone takes a step.</summary>
    internal void Measure(Soldier soldier)
    {
        if (_path is null || _step >= _path.Count) return;
        var distance = Vector2.Distance(soldier.Position, _path[_step]);
        for (var i = _step + 1; i < _path.Count; i++) distance += Vector2.Distance(_path[i - 1], _path[i]);
        RemainingDistance = distance;
    }

    /// <summary>True for a point he has to hit: the last one, and the end of a flight of stairs.</summary>
    private bool IsExact() => _step == _path!.Count - 1 || world.Navigation.IsStairs(_path[_step], _path[_step + 1]);

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        if (_path is null) return ActionStatus.Running;
        if (_path.Count == 0) return ActionStatus.Failed;

        var next = world.Vehicles.Around(soldier.Position, _path[_step]);
        if (soldier.Climbed is null && (next is null || Vector2.Distance(soldier.Position, _path[_step]) < (IsExact() ? ArrivalDistance : WaypointDistance))) _step++;
        if (_step == _path.Count)
        {
            // With an enemy known he looks there at once, not first where the order pointed.
            soldier.WantedFacing = Mind.MostUrgent(soldier.Knowledge.Contacts, soldier.Position) is { } contact
                ? Formations.Facing(contact.Position - soldier.Position)
                : finalFacing;
            if (Kind == ActionKind.FollowOrder) soldier.OrderedPlace = null;
            return ActionStatus.Done;
        }

        _walked += Vector2.Distance(_lastPosition, soldier.Position);
        if (_walked > limit) return ActionStatus.Done;
        var offset = (world.Vehicles.Around(soldier.Position, _path[_step]) ?? _path[_step]) - soldier.Position;
        var distance = offset.Length();
        if (distance < 0.001f) return ActionStatus.Running;
        // Held down on the way to his place, he crawls on unless the next stretch leads into the fire: there he stays down.
        // In a storm there is no staying down: whoever is on his way to the house crawls on to it.
        if (Kind == ActionKind.FollowOrder && soldier.Condition.Pressure >= Pressure.Pinned && soldier.Climbed is null
            && soldier.Squad.Tactics.CrawlOf(soldier) is not null && !soldier.CrawlsTo(_path[_step]))
        {
            soldier.WaitToCrawl();
            return ActionStatus.Done;
        }

        var speed = TakeStanceAndPace(soldier);
        var ahead = world.Navigation.OnStairs(soldier, _path[_step]) ?? offset / distance;
        _ahead = ahead;
        // He may shoot on the way: standing still for it, or slower while he does.
        var shooting = _fire.Step(soldier);
        if (shooting == 0)
        {
            _lastPosition = soldier.Position;
            _stuckTicks = _watchedTicks = 0;
            return ActionStatus.Running;
        }
        WatchProgress(soldier);
        if (shooting is { } most) speed = MathF.Min(speed, most);
        if (IsExact() && soldier.Climbed is null) speed = MathF.Min(speed, 0.3f + Vector2.Distance(soldier.Position, _path[_step]) * 3f);
        soldier.WantedVelocity = ahead * speed + world.Navigation.Avoid(soldier, ahead, speed);
        if (shooting is null) soldier.WantedFacing = Formations.Facing(soldier.Velocity.Length() > 0.3f ? soldier.Velocity : ahead);
        return ActionStatus.Running;
    }

    /// <summary>He has learnt of something in his way and looks for another one from where he is.</summary>
    internal void Reroute(Soldier soldier)
    {
        if (_path is not { Count: > 0 }) return;
        if (route is not null) SetPath(TakeRoute(soldier));
        else world.Navigation.Request(soldier, this);
    }

    private void WatchProgress(Soldier soldier)
    {
        // Getting through wire is slow, but it is not being stuck.
        var slowness = world.Navigation.SpeedUnder(soldier);
        _stuckTicks = Vector2.Distance(_lastPosition, soldier.Position) < 0.01f * slowness ? _stuckTicks + 1 : 0;
        _lastPosition = soldier.Position;
        // Pushed to and fro between a wall and a vehicle he moves all the time and still does not get on.
        if (_watchedTicks++ == 0) _watchedFrom = soldier.Position;
        var isTreading = false;
        if (_watchedTicks > World.Ticks(WatchedSeconds))
        {
            isTreading = Vector2.Distance(_watchedFrom, soldier.Position) < LeastProgress * slowness;
            _watchedTicks = 0;
        }
        if (_stuckTicks != Simulation.TicksPerSecond && !isTreading) return;
        _stuckTicks = 0;
        if (soldier is { Storey: 0, Climbed: null } && world.Vehicles.WayPast(soldier, soldier.Destination) is { } past && soldier.DestinationStorey == 0)
        {
            SetPath(past);
            return;
        }
        // Held up on the common way he first takes it up again from where he stands.
        if (route is not null && !_hasRejoined)
        {
            _hasRejoined = true;
            SetPath(TakeRoute(soldier));
            return;
        }
        world.Navigation.Request(soldier, this);
    }

    private const float HastyCrawlSpeed = 0.8f;

    /// <summary>True for a man who crawls for his life, out of a house a tank fires at: he is faster than one who crawls on under fire.</summary>
    public bool IsHasty { get; init; }

    private bool _isStooped;

    private bool GoesStooped(Soldier soldier) =>
        !IsHasty && Kind is ActionKind.FollowOrder or ActionKind.TakeCover && soldier.Squad.IsInCombat
        && soldier.Squad.Tactics.Drill is not (Drill.Assault or Drill.Clear or Drill.BreakAway) && soldier.IsBelowSills;

    private float TakeStanceAndPace(Soldier soldier)
    {
        var condition = soldier.Condition;
        var ground = world.Navigation.SpeedFor(soldier) * soldier.Pace;
        if (_isStooped) (soldier.RaisedTo, _isStooped) = (null, false);
        if (condition.Pressure >= Pressure.Pinned || condition.Wound == Wound.Severe)
        {
            soldier.Stance = Stance.Prone;
            // Falling back with the squad he crawls for his life as well.
            var isHasty = IsHasty || (Kind == ActionKind.FollowOrder && soldier.Squad.Tactics.Drill == Drill.BreakAway);
            return (isHasty ? MathF.Max(Values.CrawlSpeed, HastyCrawlSpeed) : Values.CrawlSpeed) * ground;
        }

        // In a house the sills are all the cover there is on his way from window to window, and on a roof the parapet:
        // in a fight he goes bent double below them. Not when he has to be quick: storming, clearing, getting out.
        if (GoesStooped(soldier))
        {
            _isStooped = true;
            soldier.Crouch();
            return Values.StoopedSpeed * ground;
        }

        // In contact nobody strolls: short, fast bounds instead. Creeping is over as well once the squad
        // fights its way forward: a bound under fire is run, or it never gets there.
        var isBound = Kind == ActionKind.FollowOrder && soldier.Squad.Tactics.Drill is Drill.Bounding or Drill.Assault;
        var pace = soldier.Squad.IsInCombat && (approach == Approach.Careful || (approach == Approach.Stealthy && isBound)) ? Approach.Fast : approach;
        _isRunning = pace == Approach.Fast;
        soldier.Stance = pace == Approach.Stealthy ? Stance.Kneeling : Stance.Standing;
        var speed = pace == Approach.Fast && condition.IsTired ? Values.TiredSpeed : Values.Speeds[pace];
        if (condition is { Wound: Wound.Light, IsTended: false }) speed *= Balance.Default.Wounds.LightSpeed;
        if (Kind != ActionKind.FollowOrder || soldier.Squad.IsInCombat) return speed * ground;

        // The point man slows down and stragglers hurry, so the squad stays together.
        // Going carefully, the second fireteam keeps back so that not everyone walks into the same fire.
        var average = soldier.Squad.AverageRemaining;
        var hasFireteams = soldier.Squad.Members[^1].Fireteam > 0;
        var gap = hasFireteams && approach == Approach.Careful && average > 30 ? Balance.Default.Tactics.FollowingTeamGap : 0;
        var lead = average - (RemainingDistance ?? average) - (soldier.Fireteam > 0 ? -gap / 2 : gap / 2);
        return speed * ground * Math.Clamp(1f - lead * 0.04f, 0.6f, 1.25f);
    }
}
