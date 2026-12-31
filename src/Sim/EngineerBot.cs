using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The part of the computer player that finds work for its engineers while no building needs
/// them. They clear what the enemy has put in the way, and they strengthen the places its side
/// holds: a nest for the machine gun, a trench for the riflemen, wire and mines on the side of the
/// enemy, and against vehicles and drones what helps against those, once it has met any. It knows the snapshot only.
/// </summary>
internal sealed class EngineerBot(int player, GameMap map)
{
    /// <summary>So many of the own sites are strengthened, those nearest to the enemy.</summary>
    private const int Strongholds = 2;

    /// <summary>The base is strengthened this far from its middle, so that there is still room for buildings.</summary>
    private const float BaseRadius = 30;

    /// <summary>
    /// A dugout lies on the side of the place away from the enemy, close enough for whoever holds it to run
    /// there under shell fire. At the base it lies in front, where no buildings go.
    /// </summary>
    private const float DugoutBehind = 8;
    private const float DugoutAtBase = 14;

    /// <summary>What it must have left after a job, so that squads and buildings do not have to wait for long.</summary>
    private const float Reserve = 70;

    /// <summary>After a finished job the engineers leave the supply to others for so long.</summary>
    private const int TicksBetweenJobs = 60 * Simulation.TicksPerSecond;

    /// <summary>So long after the order at the latest the squad has to be at work. If it is not, fire or something else has stopped it.</summary>
    private const int TicksUntilAtWork = 4 * Simulation.TicksPerSecond;

    /// <summary>Work goes on by itself after a fight, also when the order for it came during one. They are given so long for that.</summary>
    private const int TicksToGoOn = 45 * Simulation.TicksPerSecond;

    /// <summary>Whoever broke off comes away first, before he gets another job. New orders under fire would lead nowhere.</summary>
    private const int TicksToComeAway = 20 * Simulation.TicksPerSecond;

    /// <summary>Where it became too dangerous they do nothing within this range for so long, and look for work elsewhere.</summary>
    private const float AvoidedMetres = 45;
    private const int TicksAvoided = 90 * Simulation.TicksPerSecond;

    /// <summary>With an enemy in view this close to the work or to themselves they do not set out, and leave work they have begun. One who is only suspected counts from nearer.</summary>
    private const float Danger = 60;
    private const float Doubt = 35;

    /// <summary>At a fallen bridge the enemy often lies not far beyond the river. Waiting until he is gone would mean to wait for ever.</summary>
    private const float CloseToBridge = 0.5f;

    /// <summary>Obstacles of the enemy this close to a way it needs or to the next place it wants are cleared.</summary>
    private const float InTheWay = 8;

    /// <summary>A machine gun this close to an empty nest moves into it.</summary>
    private const float NestCalls = 40;

    /// <summary>A rifle squad this close to an empty trench takes it. The trench lies this far ahead of the middle of the place.</summary>
    private const float TrenchCalls = 25;
    private const float TrenchAhead = 10;

    /// <summary>A shorter stretch is no place for a squad.</summary>
    private const int LeastTrench = 8;

    /// <summary>This much of a line has to stand for the job to count as done.</summary>
    private const float Enough = 0.7f;

    /// <summary>A position in front of an outpost is finished with so many cells of roof this close to it. An order this far from the middle names the side it goes on.</summary>
    private const int RoofsOfPosition = 6;
    private const float PositionReach = 15;
    private const float NamesTheSide = 10;

    private static readonly WorkValues Rules = Balance.Default.Works;

    /// <summary>One piece of work: a line to build, or a place to clear.</summary>
    private readonly record struct Job(bool Clears, WorkKind Kind, Vector2 From, Vector2 To, [field: IfMissing(false)] bool IsPosition = false, [field: IfMissing(false)] bool IsBridge = false, [field: IfMissing(false)] bool Demolishes = false)
    {
        public Vector2 Middle => (From + To) / 2;
    }

    /// <summary>Which machine gun has been sent to which nest, and which riflemen to which trench.</summary>
    private readonly Dictionary<int, Vector2> _gunners = [];

    /// <summary>Places where a job was broken off, and when.</summary>
    private readonly List<(Vector2 Place, int Tick)> _avoided = [];
    /// <summary>Outposts in front of which there is no room for a position.</summary>
    [IfMissing] private readonly HashSet<Vector2> _noRoom = [];
    private Job? _job;
    private int _orderedAt;

    /// <summary>When they were last seen at work or on their way to it.</summary>
    [IfMissing] private int _atWork;
    private int _next;
    [NotSaved] private SupplyRoads? _roads;

    /// <summary>The engineers that nobody else needs right now get something to do. Machine guns are given their nests.</summary>
    /// <param name="builds">False for an opponent that only clears.</param>
    /// <param name="buildsPositions">True if it digs a position in front of every outpost.</param>
    /// <param name="isLodged">Tells of a squad that it holds a house. Riflemen are not called out of it into a trench.</param>
    /// <param name="commands">What the side does otherwise. Orders to machine guns in it are bent towards a nest close by.</param>
    public void Think(Snapshot snapshot, OperationState state, bool builds, bool hasMetVehicles, bool hasMetDrones, List<Command> commands, bool buildsPositions = false, Func<int, bool>? isLodged = null)
    {
        var men = snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Severe).ToLookup(man => man.SquadId);
        var squads = snapshot.Squads.Where(squad => squad.Player == player && men[squad.Id].Any()).ToList();
        Man(snapshot, squads, men, commands, isLodged);

        var own = state.Structures.Where(structure => structure.Player == player).ToList();
        var engineers = squads.Where(squad => squad.Type == SquadType.Engineer).ToList();
        if (engineers.Count == 0 || own.Find(structure => structure.Kind == StructureKind.Base) is not { Width: > 0 } centre) return;
        var home = Middle(centre);
        var crew = engineers[0];
        var here = Centre(men[crew.Id]);
        // Digging can take minutes under fire. A bridge it needs does not wait for that.
        var mend = _job is null ? snapshot.Tick >= _next ? Mending(snapshot, state, home, men[crew.Id].ToList()) : null
            : _job is { IsBridge: false, Clears: false } ? Mending(snapshot, state, home, men[crew.Id].ToList()) : null;
        if (mend is not null) _job = null;
        // Buildings come first, and the order for them has been given already. An outpost may lie beyond the river, so the bridge comes before it.
        var isForBridge = mend is not null || _job is { IsBridge: true };
        if (isForBridge && !own.Exists(structure => structure.Built < 1 && structure.Kind != StructureKind.Outpost))
            commands.RemoveAll(command => command is MoveCommand && command.SquadIds is [var id] && id == crew.Id);
        if (own.Exists(structure => structure.Built < 1 && (structure.Kind != StructureKind.Outpost || !isForBridge)) || commands.Exists(command => command.SquadIds.Contains(crew.Id)))
        {
            _job = null;
            return;
        }

        _avoided.RemoveAll(avoided => snapshot.Tick - avoided.Tick > TicksAvoided);
        if (_job is { } job)
        {
            if (crew.Drill == Drill.Build || job.IsBridge && snapshot.Bridges.Any(work => !work.IsIdle && work.Deed == (job.Demolishes ? Deed.Demolish : Deed.Mend))) _atWork = snapshot.Tick;
            var hasBegun = _atWork >= _orderedAt;
            var isStopped = snapshot.Tick - Math.Max(_atWork, _orderedAt) >= (hasBegun || crew.Trouble == Reporter.WorkWaits ? TicksToGoOn : TicksUntilAtWork);
            if (IsDone(snapshot, job))
            {
                _job = null;
                _next = snapshot.Tick + (job.Clears || job.IsBridge || Cost(job.Kind) == 0 ? 0 : TicksBetweenJobs);
            }
            // On the long way to a bridge much can change there, so they only look at it once they are near.
            else if ((IsDangerous(snapshot, job.Middle, job.IsBridge ? CloseToBridge : 1) && !(job.Demolishes && Vector2.Distance(here, job.Middle) > Danger)) || IsDangerous(snapshot, here, job.IsBridge ? CloseToBridge : 1) || isStopped)
            {
                // They come back to it once it is quiet there.
                _avoided.Add((job.Middle, snapshot.Tick));
                if (job.IsPosition && !hasBegun && !IsDangerous(snapshot, job.Middle) && !IsDangerous(snapshot, here)) _noRoom.Add(job.From);
                (_job, _next) = (null, Math.Max(_next, snapshot.Tick + TicksToComeAway));
                commands.Add(new MoveCommand([crew.Id], new Order(home)));
                return;
            }
            else return;
        }
        if (IsDangerous(snapshot, here)) return;

        var enemyHome = state.Structures.Where(structure => structure.Player != player && structure.Kind == StructureKind.Base)
            .Select(Middle).DefaultIfEmpty(new Vector2(map.Width, map.Depth) - home).First();
        var next = mend ?? (snapshot.Tick >= _next ? Clearing(snapshot, state, home, here) : null);
        if (next is null && buildsPositions && snapshot.Tick >= _next) next = Demolishing(snapshot, state, home, enemyHome, here);
        // Walls and squads come before wire: only a side that has all its buildings spends anything on that.
        if (next is null && builds && snapshot.Tick >= _next && own.Exists(structure => structure is { Kind: StructureKind.AidStation, Built: >= 1 }))
            next = (buildsPositions ? Position(snapshot, state, enemyHome) : null) ?? Building(snapshot, state, home, enemyHome, hasMetVehicles, hasMetDrones);
        if (next is { } found)
        {
            _job = found;
            Order(snapshot, crew.Id, found, commands);
        }
        // They are worth too much to wait in front.
        else if (snapshot.Tick >= _next && Vector2.Distance(here, home) > Balance.Default.Operation.BuildRadius && crew.Plan is null or { Way.Length: 0 })
            commands.Add(new MoveCommand([crew.Id], new Order(home)));
    }

    private void Order(Snapshot snapshot, int crew, Job job, List<Command> commands)
    {
        _orderedAt = snapshot.Tick;
        commands.Add(job.IsBridge ? new ActCommand([crew], job.Demolishes ? Deed.Demolish : Deed.Mend, job.From) : job.IsPosition ? new ActCommand([crew], Deed.Entrench, job.To) : job.Clears ? new ActCommand([crew], Deed.Clear, job.From) : new FortifyCommand([crew], job.Kind, job.From, job.To));
    }

    private bool IsDone(Snapshot snapshot, Job job) => job.IsBridge ? Fallen(snapshot).Any(bridge => bridge.Centre == job.From) == job.Demolishes : job.Clears
        ? !snapshot.Works.Any(work => IsHostile(work) && Vector2.Distance(Place(work), job.From) <= Rules.ClearRadius)
        : job.IsPosition ? Roofs(snapshot, player, job.From) >= RoofsOfPosition : IsBuilt(snapshot, job);

    /// <summary>How many cells of roof stand at an outpost: the last thing that is built of the position in front of it.</summary>
    internal static int Roofs(Snapshot snapshot, int player, Vector2 outpost) => snapshot.Works.Count(work => work.Player == player && work is { Kind: WorkKind.Dugout, Progress: >= 1 }
        && Vector2.Distance(Place(work), outpost) < PositionReach);

    /// <summary>A trench and a covered way in front of a finished outpost that has none yet.</summary>
    private Job? Position(Snapshot snapshot, OperationState state, Vector2 enemyHome)
    {
        foreach (var outpost in state.Structures.Where(structure => structure.Player == player && structure is { Kind: StructureKind.Outpost, Built: >= 1 }).Select(Middle).OrderBy(place => Vector2.Distance(place, enemyHome)))
        {
            if (_noRoom.Contains(outpost) || IsAvoided(outpost) || IsDangerous(snapshot, outpost) || Roofs(snapshot, player, outpost) >= RoofsOfPosition) continue;
            if (state.Supply < Rules.Engineering[WorkKind.Dugout].Cost * (Rules.Engineering[WorkKind.Dugout].Line + 1) + Reserve) return null;
            return new(false, WorkKind.Dugout, outpost, outpost + Vector2.Normalize(enemyHome - outpost) * NamesTheSide, IsPosition: true);
        }
        return null;
    }

    /// <summary>True while they build a position. The next outpost waits for that, or they would leave it half done.</summary>
    public bool IsAtPosition => _job is { IsPosition: true };

    /// <summary>True for a squad that has a nest or a trench to itself.</summary>
    public bool HasPost(int squad) => _gunners.ContainsKey(squad);

    private bool IsHostile(WorkState work) => work.Player != player && work.Kind.IsObstacle() && work.Progress >= 1;

    /// <summary>Whether most of the line stands already. What was there before counts, so nothing is built twice.</summary>
    private bool IsBuilt(Snapshot snapshot, Job job)
    {
        var stands = snapshot.Works.Count(work => work.Player == player && work.Kind == job.Kind && work.Progress >= 1
            && Vector2.Distance(Place(work), job.Middle) <= Vector2.Distance(job.From, job.To) / 2 + 2);
        return stands >= Pieces(job.Kind, Vector2.Distance(job.From, job.To)) * Enough;
    }

    private static int Pieces(WorkKind kind, float length) => (int)MathF.Round(length / (kind == WorkKind.Trench ? 1 : Rules.Engineering[kind].Spacing)) + 1;

    /// <summary>A trench costs nothing but time.</summary>
    private static float Cost(WorkKind kind) => kind == WorkKind.Trench ? 0 : Rules.Engineering[kind].Cost;

    private bool IsDangerous(Snapshot snapshot, Vector2 place, float share = 1) =>
        snapshot.Soldiers.Any(man => man.Player != player && man.Wound < Wound.Critical && Vector2.Distance(man.Position, place) < Danger * share)
        || snapshot.Vehicles.Any(vehicle => vehicle.Player != player && !vehicle.IsWreck && Vector2.Distance(vehicle.Position, place) < Danger * share)
        || snapshot.Suspicions.Any(suspicion => Vector2.Distance(suspicion.Position, place) < Doubt * share);

    private bool IsAvoided(Vector2 place) => _avoided.Exists(avoided => Vector2.Distance(avoided.Place, place) < AvoidedMetres);

    /// <summary>The bridges that are down as far as the side knows.</summary>
    private IEnumerable<Bridge> Fallen(Snapshot snapshot) => map.Bridges.Where(bridge => snapshot.Wrecks.Contains(new WreckState(bridge.X, bridge.Z, WreckKind.Bridge, 1)));

    /// <summary>The nearest fallen bridge on the bank where they are, if without it no road leads to a place the side holds or wants.</summary>
    private Job? Mending(Snapshot snapshot, OperationState state, Vector2 home, List<SoldierState> crew)
    {
        var fallen = Fallen(snapshot).ToList();
        if (fallen.Count == 0 || state.Supply < Balance.Default.Bridges.MendCost) return null;
        _roads ??= SupplyRoads.Of(map);
        var closed = new bool[_roads.Points.Count];
        for (var point = 0; point < closed.Length; point++) closed[point] = fallen.Exists(bridge => bridge.IsOnSpan(_roads.Points[point]));
        var start = _roads.NearestTo(home);
        var (usual, left) = (_roads.WaysFrom(start), _roads.WaysFrom(start, closed));
        if (!state.Sites.Any(site => _roads.NearestTo(site.Position) is >= 0 and var point && usual[point] >= 0 && left[point] < 0)) return null;
        foreach (var bridge in fallen.OrderBy(bridge => bridge.DistanceTo(crew[0].Position)))
        {
            if (IsAvoided(bridge.Centre) || IsDangerous(snapshot, bridge.Centre, CloseToBridge)) continue;
            if (!crew.Exists(man => map.AreConnected(map.CellOf(man.Position), map.CellOf(bridge.End(false))) || map.AreConnected(map.CellOf(man.Position), map.CellOf(bridge.End(true))))) continue;
            return new(Clears: false, default, bridge.Centre, bridge.Centre, IsBridge: true);
        }
        return null;
    }

    /// <summary>
    /// A side that holds fewer places than the enemy blows up the bridge on his way to its foremost one. He then has to come round
    /// by another one, and his lorries as well. Never a bridge its own lorries use, and never the last one, or neither side could end the match.
    /// </summary>
    private Job? Demolishing(Snapshot snapshot, OperationState state, Vector2 home, Vector2 enemyHome, Vector2 here)
    {
        if (map.Bridges.Count == 0 || state.Supply < Balance.Default.Bridges.ChargeCost
            || !state.Sites.Any(site => site.Owner == player) || state.Sites.Count(site => site.Owner == player) > state.Sites.Count(site => site.Owner == 1 - player)) return null;
        _roads ??= SupplyRoads.Of(map);
        var fallen = Fallen(snapshot).ToList();
        var closed = new bool[_roads.Points.Count];
        for (var point = 0; point < closed.Length; point++) closed[point] = fallen.Exists(bridge => bridge.IsOnSpan(_roads.Points[point]));
        var front = state.Sites.Where(site => site.Owner == player).Select(site => site.Position).DefaultIfEmpty(home).MinBy(place => Vector2.Distance(place, enemyHome));
        var (start, end) = (_roads.NearestTo(front), _roads.NearestTo(enemyHome));
        if (start < 0 || end < 0) return null;
        var ways = _roads.WaysFrom(end, closed);
        var way = new HashSet<int>();
        for (var point = start; ways[point] >= 0 && way.Add(point); point = ways[point]) { }
        // The one on the direct way first. While there is fighting at it, the others: each that is gone is one place less to watch.
        foreach (var bridge in map.Bridges.Where(bridge => !fallen.Contains(bridge))
            .OrderBy(bridge => way.Any(point => bridge.IsOnSpan(_roads.Points[point])) ? 0 : 1).ThenBy(bridge => Vector2.Distance(bridge.Centre, front)))
        {
            if (IsAvoided(bridge.Centre) || IsDangerous(snapshot, bridge.Centre)) continue;
            if (state.Roads.Length == _roads.Points.Count && Enumerable.Range(0, state.Roads.Length).Any(point => state.Roads[point] > 0 && bridge.IsOnSpan(_roads.Points[point]))) continue;
            if (!map.AreConnected(map.CellOf(here), map.CellOf(bridge.End(false))) && !map.AreConnected(map.CellOf(here), map.CellOf(bridge.End(true)))) continue;
            if (map.HasWayAround(bridge)) return new(Clears: false, default, bridge.Centre, bridge.Centre, IsBridge: true, Demolishes: true);
        }
        return null;
    }

    /// <summary>The nearest obstacle of the enemy on a road the side uses, at one of its places or at the next one it wants.</summary>
    private Job? Clearing(Snapshot snapshot, OperationState state, Vector2 home, Vector2 here)
    {
        var hostile = snapshot.Works.Where(IsHostile).Select(Place).ToList();
        if (hostile.Count == 0) return null;
        _roads ??= SupplyRoads.Of(map);
        var roads = state.Roads.Length == _roads.Points.Count ? _roads.Points.Where((_, point) => state.Roads[point] > 0).ToList() : [];
        var next = state.Sites.Where(site => site.Owner != player).OrderBy(site => Vector2.Distance(site.Position, home)).Take(1);
        var places = state.Sites.Where(site => site.Owner == player).Concat(next).ToList();
        foreach (var place in hostile.OrderBy(place => Vector2.DistanceSquared(place, here)))
        {
            if (IsAvoided(place) || IsDangerous(snapshot, place)) continue;
            if (places.Exists(site => Vector2.Distance(site.Position, place) < site.Radius + 3 * InTheWay)
                || Vector2.Distance(place, home) < Balance.Default.Operation.BuildRadius
                || roads.Exists(point => Vector2.Distance(point, place) < InTheWay))
                return new(Clears: true, WorkKind.Wire, place, place);
        }
        return null;
    }

    /// <summary>What the foremost places still lack, the most useful first.</summary>
    private Job? Building(Snapshot snapshot, OperationState state, Vector2 home, Vector2 enemyHome, bool hasMetVehicles, bool hasMetDrones)
    {
        var nests = Nests(snapshot);
        var guns = snapshot.Squads.Count(squad => squad.Player == player && squad.Type == SquadType.MachineGun);
        // The base comes last: there it is quiet, and that is where the enemy has to come to in the end.
        var strongholds = state.Sites.Where(site => site.Owner == player && site.IsLinked && (site.Taker < 0 || site.Taker == player))
            .OrderBy(site => Vector2.Distance(site.Position, enemyHome)).Take(Strongholds)
            .Append(new SiteState(home, BaseRadius, SiteKind.Farm, player, -1, 0, IsLinked: true));
        var foremost = true;
        var isSaving = false;
        foreach (var site in strongholds)
        {
            var isBase = site.Position == home;
            var hasDugout = foremost || isBase;
            foremost = false;
            if (IsDangerous(snapshot, site.Position) || IsAvoided(site.Position)) continue;
            var ahead = Vector2.Normalize(enemyHome - site.Position);
            foreach (var job in Plans(site, ahead, home, nests, nests.Count < guns, hasDugout ? isBase ? DugoutAtBase : -DugoutBehind : null, hasMetVehicles, hasMetDrones))
            {
                if (IsBuilt(snapshot, job) || IsAvoided(job.Middle) || IsDangerous(snapshot, job.Middle)) continue;
                // Saving up for the first thing it lacks is better than doing whatever is cheap. A trench costs nothing, so they dig one while they wait.
                var cost = Pieces(job.Kind, Vector2.Distance(job.From, job.To)) * Cost(job.Kind);
                if (cost == 0 || (!isSaving && state.Supply >= cost + Reserve)) return job;
                isSaving = true;
            }
        }
        return null;
    }

    private IEnumerable<Job> Plans(SiteState site, Vector2 ahead, Vector2 home, List<(Vector2 Middle, float Facing)> nests, bool hasGun, float? dugout, bool hasMetVehicles, bool hasMetDrones)
    {
        var nest = Nest(site, ahead, nests);
        // A nest without a gun is of no use to anybody.
        if (hasGun && nest is { } pit) yield return pit;
        if (hasMetVehicles && OnRoad(site, ahead, home) is { } trap) yield return trap;
        // The wire lies well within the range of the gun, but too far away to throw a grenade across.
        var wire = Line(WorkKind.Wire, nest?.Middle ?? site.Position + ahead * site.Radius / 2, ahead, 32, 0);
        if (wire is { } fence) yield return fence;
        if (dugout is { } metres && Line(WorkKind.Dugout, site.Position, ahead, metres, 0) is { } roof) yield return roof;
        // The riflemen stand at the place itself, from where they are quickly in the dugout.
        if (Line(WorkKind.Trench, site.Position, ahead, TrenchAhead, 0) is { } trench) yield return trench;
        if (hasMetDrones && nest is { } covered && nests.Exists(there => there.Middle == covered.Middle)) yield return new(false, WorkKind.DroneNet, covered.Middle - Side(covered) * 5, covered.Middle + Side(covered) * 5);
        // Vehicles do not get past the mines on the road beside it either.
        if (hasMetVehicles && OnRoad(site, ahead, home) is { } closed)
            foreach (var side in (float[])[-1, 1])
            {
                var (half, middleOfTraps) = ((closed.To - closed.From) / 2, closed.Middle + (closed.To - closed.From) * side);
                if (IsOpen(WorkKind.TankTrap, middleOfTraps - half, middleOfTraps + half)) yield return new(false, WorkKind.TankTrap, middleOfTraps - half, middleOfTraps + half);
            }
        // Whoever goes around the wire walks into the mines beside it.
        if (wire is { } middle)
            foreach (var side in (float[])[-1, 1])
                if (Line(WorkKind.Mine, middle.Middle, ahead, 0, side * Rules.Engineering[WorkKind.Mine].Line) is { } mines) yield return mines;

        static Vector2 Side(Job job) => Vector2.Normalize(job.To - job.From);
    }

    /// <summary>A pit at the edge of the place from which the gun sees far towards the enemy.</summary>
    private Job? Nest(SiteState site, Vector2 ahead, List<(Vector2 Middle, float Facing)> nests)
    {
        // One nest for each place: the one that is there stays the one, even if the view from another is better by now.
        foreach (var (middle, facing) in nests)
        {
            var along = Vector2.Abs(Formations.Right(facing));
            if (Vector2.Distance(middle, site.Position) <= site.Radius + 8) return new(false, WorkKind.GunNest, Cell(middle - along), Cell(middle + along));
        }
        var across = MathF.Abs(ahead.X) > MathF.Abs(ahead.Y) ? Vector2.UnitY : Vector2.UnitX;
        Job? best = null;
        var farthest = 25f;
        for (var turn = 0; turn < 7; turn++)
        {
            var angle = (turn + 1) / 2 * (turn % 2 == 0 ? 0.3f : -0.3f);
            var outward = Turned(ahead, angle);
            for (var metres = site.Radius * 0.4f; metres <= site.Radius + 6; metres += 4)
            {
                var place = Cell(site.Position + outward * metres);
                if (!CanStand(WorkKind.GunNest, place) || !CanStand(WorkKind.GunNest, place + across) || !CanStand(WorkKind.GunNest, place - across)) continue;
                var view = View(place, ahead);
                if (view <= farthest + 5) continue;
                farthest = view;
                best = new(false, WorkKind.GunNest, place - across, place + across);
            }
        }
        return best;
    }

    /// <summary>How far one can see from a place before something stands in the way, up to a hundred metres.</summary>
    private float View(Vector2 place, Vector2 ahead)
    {
        for (var metres = 2f; metres < 100; metres++)
        {
            var point = place + ahead * metres;
            if (!map.Contains((int)point.X, (int)point.Y) || map.TerrainAt(point) is Terrain.Building or Terrain.Tree or Terrain.Hedge or Terrain.Window or Terrain.Door) return metres;
        }
        return 100;
    }

    /// <summary>A line across the way of the enemy, moved a little where the ground does not allow it.</summary>
    private Job? Line(WorkKind kind, Vector2 from, Vector2 ahead, float metres, float aside)
    {
        var side = new Vector2(-ahead.Y, ahead.X);
        var half = side * (kind == WorkKind.Trench ? Rules.PositionFront : Rules.Engineering[kind].Line) / 2;
        foreach (var shift in (float[])[0, 9, -9, 18, -18])
        {
            for (var step = 0; step < 5; step++)
            {
                var middle = from + ahead * (metres + (step + 1) / 2 * (step % 2 == 0 ? -3 : 3)) + side * (aside + shift);
                if (IsOpen(kind, middle - half, middle + half)) return new(false, kind, middle - half, middle + half);
            }
            // Beside a wire the mines have their fixed place.
            if (aside != 0) return null;
        }
        return null;
    }

    /// <summary>
    /// Mines across the road on which vehicles come from the enemy, close enough to the place to
    /// be covered from there. Never where the own lorries have no other way.
    /// </summary>
    private Job? OnRoad(SiteState site, Vector2 ahead, Vector2 home)
    {
        _roads ??= SupplyRoads.Of(map);
        var start = _roads.NearestTo(home);
        if (start < 0) return null;
        var usual = _roads.WaysFrom(start);
        for (var point = 0; point < _roads.Points.Count; point++)
        {
            var place = _roads.Points[point];
            var way = place - site.Position;
            var metres = way.Length();
            if (metres < site.Radius || metres > site.Radius + 40 || Vector2.Dot(way / metres, ahead) < 0.6f) continue;
            var next = _roads.Stretches.Where(stretch => stretch.From == point || stretch.To == point)
                .Select(stretch => _roads.Points[stretch.From == point ? stretch.To : stretch.From]).FirstOrDefault(place);
            if (next == place) continue;
            var course = Vector2.Normalize(next - place);
            var half = new Vector2(-course.Y, course.X) * Rules.Engineering[WorkKind.TankMine].Line / 2;
            if (!IsOpen(WorkKind.TankMine, place - half, place + half)) continue;
            var closed = new bool[_roads.Points.Count];
            _roads.Near(place, half.Length(), near => closed[near] = true);
            var left = _roads.WaysFrom(start, closed);
            var ownPlace = _roads.NearestTo(site.Position);
            // The lorries come from the borders and from the sites. What they reach today they must still reach.
            if (closed[start] || left[ownPlace] < 0 || !_roads.Borders.Any(border => usual[border] >= 0 && left[border] >= 0)) continue;
            return new(false, WorkKind.TankMine, place - half, place + half);
        }
        return null;
    }

    /// <summary>Whether most of a line can be built.</summary>
    private bool IsOpen(WorkKind kind, Vector2 from, Vector2 to)
    {
        var pieces = Pieces(kind, Vector2.Distance(from, to));
        var open = 0;
        for (var i = 0; i < pieces; i++)
            if (CanStand(kind, Vector2.Lerp(from, to, pieces == 1 ? 0 : i / (pieces - 1f)))) open++;
        return open >= pieces * 0.85f;
    }

    /// <summary>
    /// Ground for this kind of work, or the work itself where it stands already: a plan must stay the same once it is carried out.
    /// Wire leaves the roads free, where the own lorries would only flatten it.
    /// </summary>
    private bool CanStand(WorkKind kind, Vector2 place)
    {
        int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
        if (!map.Contains(x, z) || map.HouseAt(x, z) is not null) return false;
        return map[x, z] is Terrain.Grass or Terrain.Field || (map[x, z] == Terrain.Road && kind == WorkKind.TankMine)
            || (map[x, z] == Terrain.Wire && kind == WorkKind.Wire) || (map[x, z] == Terrain.TankTrap && kind == WorkKind.TankTrap);
    }

    /// <summary>
    /// A machine gun near a finished nest goes into it, and a rifle squad into a trench, and stays as long as its side
    /// wants it thereabouts. An order that leads elsewhere sets it free again.
    /// </summary>
    private void Man(Snapshot snapshot, List<SquadState> squads, ILookup<int, SoldierState> men, List<Command> commands, Func<int, bool>? isLodged)
    {
        var nests = Nests(snapshot);
        var trenches = Trenches(snapshot);
        var diggers = squads.Where(squad => squad.Type == SquadType.Engineer).Select(squad => squad.Id).ToHashSet();
        foreach (var id in _gunners.Keys.ToList())
            if (!squads.Exists(squad => squad.Id == id) || !nests.Concat(trenches).Any(post => post.Middle == _gunners[id])) _gunners.Remove(id);

        foreach (var squad in squads.Where(squad => squad.Type == SquadType.MachineGun || (squad.Type == SquadType.Rifle && isLodged?.Invoke(squad.Id) != true)))
        {
            var (posts, calls, room) = squad.Type == SquadType.MachineGun ? (nests, NestCalls, 2) : (trenches, TrenchCalls, 7);
            if (posts.Count == 0) continue;
            var index = commands.FindIndex(command => command is MoveCommand && command.SquadIds is [var id] && id == squad.Id);
            var goal = index >= 0 ? ((MoveCommand)commands[index]).Order.Target : Centre(men[squad.Id]);
            if (_gunners.TryGetValue(squad.Id, out var taken))
            {
                if (index < 0) continue;
                if (Vector2.Distance(taken, goal) > calls)
                {
                    _gunners.Remove(squad.Id);
                    continue;
                }
            }
            var free = posts.Where(post => Vector2.Distance(post.Middle, goal) <= calls && !_gunners.Any(pair => pair.Key != squad.Id && pair.Value == post.Middle)
                    // The engineers have to be out of it first.
                    && !snapshot.Soldiers.Any(man => man.Player == player && (squad.Type == SquadType.Rifle ? diggers.Contains(man.SquadId) : man.SquadId != squad.Id) && man.Wound < Wound.Critical && Vector2.Distance(man.Position, post.Middle) < room))
                .OrderBy(post => Vector2.DistanceSquared(post.Middle, goal)).Take(1).ToList();
            // Without an order it only gets up for it when nobody is shooting at it.
            if (free.Count == 0 || (index < 0 && (squad.Drill != Drill.March || IsDangerous(snapshot, goal)))) continue;
            if (index >= 0) commands.RemoveAt(index);
            _gunners[squad.Id] = free[0].Middle;
            commands.Add(new MoveCommand([squad.Id], new Order(free[0].Middle, free[0].Facing)));
        }
    }

    /// <summary>The own finished trenches that are long enough for a squad, with the way out that points most to the middle of the map.</summary>
    private List<(Vector2 Middle, float Facing)> Trenches(Snapshot snapshot)
    {
        var left = snapshot.Works.Where(work => work is { Kind: WorkKind.Trench, Progress: >= 1 } && work.Player == player).Select(Place).ToList();
        var trenches = new List<(Vector2, float)>();
        while (left.Count > 0)
        {
            var trench = new List<Vector2> { left[0] };
            left.RemoveAt(0);
            for (var i = 0; i < trench.Count; i++)
            {
                var next = left.Where(cell => Vector2.Distance(cell, trench[i]) < 1.5f).ToList();
                trench.AddRange(next);
                left.RemoveAll(next.Contains);
            }
            if (trench.Count < LeastTrench) continue;
            var mean = trench.Aggregate(Vector2.Zero, (sum, cell) => sum + cell) / trench.Count;
            var end = trench.MaxBy(cell => Vector2.DistanceSquared(cell, mean));
            var ahead = new Vector2(mean.Y - end.Y, end.X - mean.X);
            if (Vector2.Dot(ahead, new Vector2(map.Width, map.Depth) / 2 - mean) < 0) ahead = -ahead;
            trenches.Add((trench.MinBy(cell => Vector2.DistanceSquared(cell, mean)), Formations.Facing(ahead)));
        }
        return trenches;
    }

    /// <summary>The own finished nests, with the way out that points most to the middle of the map.</summary>
    private List<(Vector2 Middle, float Facing)> Nests(Snapshot snapshot)
    {
        var cells = snapshot.Works.Where(work => work is { Kind: WorkKind.GunNest, Progress: >= 1 } && work.Player == player).Select(Place).ToHashSet();
        var nests = new List<(Vector2, float)>();
        foreach (var cell in cells)
        {
            foreach (var along in (Vector2[])[Vector2.UnitX, Vector2.UnitY])
            {
                if (!cells.Contains(cell - along) || !cells.Contains(cell + along)) continue;
                var ahead = new Vector2(along.Y, along.X);
                if (Vector2.Dot(ahead, new Vector2(map.Width, map.Depth) / 2 - cell) < 0) ahead = -ahead;
                nests.Add((cell, Formations.Facing(ahead)));
            }
        }
        return nests;
    }

    private static Vector2 Turned(Vector2 way, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new(way.X * cos - way.Y * sin, way.X * sin + way.Y * cos);
    }

    private static Vector2 Cell(Vector2 place) => new(MathF.Floor(place.X) + 0.5f, MathF.Floor(place.Y) + 0.5f);

    private static Vector2 Place(WorkState work) => new(work.X + 0.5f, work.Z + 0.5f);

    private static Vector2 Middle(StructureState structure) => new(structure.X + structure.Width / 2f, structure.Z + structure.Depth / 2f);

    private static Vector2 Centre(IEnumerable<SoldierState> men)
    {
        var (sum, count) = (Vector2.Zero, 0);
        foreach (var man in men) (sum, count) = (sum + man.Position, count + 1);
        return sum / count;
    }
}
