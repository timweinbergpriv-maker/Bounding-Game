using System.Numerics;

namespace Bounding.Sim;

/// <summary>What soldiers can build. From the wire on it is work for engineers and uses up supply.</summary>
public enum WorkKind : byte
{
    /// <summary>A hole for one man, deep enough to lie in below the ground.</summary>
    Foxhole,

    /// <summary>A stretch of trench to stand and walk in.</summary>
    Trench,

    Sandbags,

    /// <summary>Barbed wire: holds up men on foot. Vehicles flatten it.</summary>
    Wire,

    /// <summary>Steel hedgehogs that no vehicle gets past.</summary>
    TankTrap,

    /// <summary>Mines against men on foot. The enemy does not see them.</summary>
    Mine,

    /// <summary>Mines that only a vehicle sets off.</summary>
    TankMine,

    /// <summary>A pit for a machine gun, with a parapet around it and a roof of logs and earth.</summary>
    GunNest,

    /// <summary>A net on poles that strike drones get caught in and that hides from above what is under it.</summary>
    DroneNet,

    /// <summary>
    /// A stretch of trench under a roof of logs and earth. Whoever sits in it is safe from drones
    /// and from everything that bursts outside, but he sees nothing and fights nobody from there.
    /// </summary>
    Dugout,
}

public static class WorkKinds
{
    /// <summary>The share of the work on a dugout that goes into the digging. The rest is the roof.</summary>
    public const float DugShare = 0.5f;

    /// <summary>True for what keeps the enemy away instead of covering the own men.</summary>
    public static bool IsObstacle(this WorkKind kind) => kind is >= WorkKind.Wire and <= WorkKind.TankMine;

    public static bool IsMine(this WorkKind kind) => kind is WorkKind.Mine or WorkKind.TankMine;

    /// <summary>Every squad has spades. Everything that takes more than a spade is the business of engineers and uses up supply.</summary>
    public static bool NeedsEngineers(this WorkKind kind) => kind >= WorkKind.Wire;

    /// <summary>Dug into the ground and not put up on it.</summary>
    public static bool IsDug(this WorkKind kind) => kind is WorkKind.Foxhole or WorkKind.Trench or WorkKind.GunNest or WorkKind.Dugout;

    /// <summary>With a roof over it.</summary>
    public static bool IsRoofed(this WorkKind kind) => kind is WorkKind.GunNest or WorkKind.Dugout;

    public static bool CanBeBuiltBy(this WorkKind kind, SquadType type) => !kind.NeedsEngineers() || type == SquadType.Engineer;
}

/// <summary>A piece of work as a player knows it, and whose it is. Progress runs from 0 to 1.</summary>
public readonly record struct WorkState(int X, int Z, WorkKind Kind, float Progress, int Player = 0);

/// <summary>
/// Holes, trenches, sandbags and obstacles: who is building what, how far it is and which side
/// knows of it. Finished work changes the map, so that everything else reckons with it. Mines
/// change nothing that can be seen: whoever does not know of one walks or drives onto it.
/// </summary>
internal sealed class Works(World world)
{
    private const float SightRange = 120;

    /// <summary>How close to a roofed cell a shell has to come down to break its roof.</summary>
    private const float RoofHitRadius = 1.5f;

    private static readonly WorkValues Rules = Balance.Default.Works;

    private readonly SortedDictionary<int, Site> _sites = [];

    /// <summary>How far from a planned piece a click still means it. A net is wider than its pole.</summary>
    private const float PlanReach = 1.5f;
    private const float NetPlanReach = 3;

    private readonly List<WorkPlan> _plans = [];
    private int _nextPlan;

    /// <summary>How many nets and nests are finished, so that most matches need not look for any.</summary>
    private int _nets;
    private int _nests;
    private int _dugouts;

    /// <summary>The cells under a roof, asked for with every look and every shot. Made anew after a roof comes or goes.</summary>
    [NotSaved] private HashSet<int>? _roofed;

    private sealed class Site(WorkKind kind, int player)
    {
        public WorkKind Kind { get; set; } = kind;
        public int Player { get; } = player;
        public float Seconds { get; set; }
        public bool IsDone { get; set; }

        /// <summary>For how long somebody has worked on taking it away again.</summary>
        public float Cleared { get; set; }

        /// <summary>The ground it stands on, which comes back when it is gone.</summary>
        public Terrain Ground { get; set; }

        /// <summary>One of the sides has paid for it.</summary>
        public bool IsPaid { get; set; }
        public HashSet<int> KnownTo { get; } = [player];
    }

    /// <summary>True where this kind of work is possible and not there yet.</summary>
    public bool IsOpen(int cell, WorkKind kind)
    {
        int x = cell % world.Map.Width, z = cell / world.Map.Width;
        return WorkLayout.IsOpen(world.Map, x, z, kind, _sites.TryGetValue(cell, out var site) && site.IsDone ? site.Kind : null, world.Map.DugAt(x, z));
    }

    /// <summary>False when the side has too little supply to begin with this piece.</summary>
    public bool CanAfford(int player, int cell, WorkKind kind) => !kind.NeedsEngineers() || world.Operation is not { } operation
        || (_sites.TryGetValue(cell, out var site) && site.IsPaid && site.Kind == kind) || operation.Sides[player].Supply >= Rules.Engineering[kind].Cost;

    /// <summary>The obstacles around a place that the player knows of, the nearest first.</summary>
    public List<int> ObstaclesNear(Vector2 place, float within, int player) => [.. _sites
        .Where(pair => pair.Value is { IsDone: true } site && site.Kind.IsObstacle() && site.KnownTo.Contains(player)
            && Vector2.Distance(world.Map.Centre(pair.Key), place) <= within)
        .Select(pair => pair.Key).OrderBy(cell => Vector2.DistanceSquared(world.Map.Centre(cell), place))];

    /// <summary>How many obstacles of a player stand around a place.</summary>
    public int CountObstacles(int player, Vector2 place, float within) => _sites
        .Count(pair => pair.Value.IsDone && pair.Value.Player == player && pair.Value.Kind.IsObstacle() && Vector2.Distance(world.Map.Centre(pair.Key), place) <= within);

    /// <summary>Whether a finished nest is in this cell.</summary>
    public bool IsNest(int cell) => _nests > 0 && _sites.TryGetValue(cell, out var site) && site is { IsDone: true, Kind: WorkKind.GunNest };

    /// <summary>The cells of the nest at a place, the nearest first. Empty where there is none.</summary>
    public List<Vector2> NestAt(Vector2 place) => _nests == 0 ? [] : [.. _sites
        .Where(pair => pair.Value is { IsDone: true, Kind: WorkKind.GunNest } && Vector2.Distance(world.Map.Centre(pair.Key), place) <= Rules.NestReach)
        .Select(pair => world.Map.Centre(pair.Key)).OrderBy(cell => Vector2.DistanceSquared(cell, place))];

    /// <summary>Whether this cell lies under the roof of a finished dugout.</summary>
    public bool IsDugout(int cell) => _dugouts > 0
        && (_roofed ??= [.. _sites.Where(pair => pair.Value is { IsDone: true, Kind: WorkKind.Dugout }).Select(pair => pair.Key)]).Contains(cell);

    public bool IsDugout(Vector2 place) => _dugouts > 0 && IsDugout(world.Map.CellOf(place));

    /// <summary>True when one of the two sits in a dugout and the other is not right at its entrance: they do not see each other.</summary>
    public bool Hides(Vector2 one, Vector2 other) =>
        _dugouts > 0 && Vector2.Distance(one, other) > Rules.DugoutReach && (IsDugout(one) || IsDugout(other));

    /// <summary>
    /// True when the roof of a dugout keeps what bursts at a place from a man. It does so for all
    /// that goes off outside the trench, unless a heavy shell comes down right on top of him.
    /// What goes off down in the trench finds its way in.
    /// </summary>
    public bool Shelters(Vector2 man, Vector2 burst, ChargeValues charge)
    {
        if (!IsDugout(man)) return false;
        if (world.Map.DugAt((int)MathF.Floor(burst.X), (int)MathF.Floor(burst.Y)) > 0 && !IsDugout(burst)) return false;
        return charge.Power < Rules.PowerThatBreaksDugouts || Vector2.Distance(world.Map.Centre(world.Map.CellOf(man)), burst) > RoofHitRadius;
    }

    /// <summary>The free places under the roofs of the player around a place, the nearest first.</summary>
    public List<Vector2> DugoutsNear(Vector2 place, float within, int player) => _dugouts == 0 ? [] : [.. _sites
        .Where(pair => pair.Value is { IsDone: true, Kind: WorkKind.Dugout } site && site.KnownTo.Contains(player)
            && Vector2.Distance(world.Map.Centre(pair.Key), place) <= within)
        .Select(pair => world.Map.Centre(pair.Key)).OrderBy(cell => Vector2.DistanceSquared(cell, place))];

    /// <summary>A free place in the open trench right beside one of the roofs, the nearest to the man, or null.</summary>
    public Vector2? WatchPost(List<Vector2> roofs, Soldier man)
    {
        var map = world.Map;
        Vector2? best = null;
        foreach (var roof in roofs)
            foreach (var step in new[] { new Vector2(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
            {
                var place = roof + step;
                int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
                if (!map.Contains(x, z) || map.DugAt(x, z) < Rules.FoxholeDepth - 0.01f || !world.Places.CanStandAt(x, z)) continue;
                var cell = map.Index(x, z);
                if (IsDugout(cell) || IsNest(cell) || !world.Places.IsFreeFor(cell, man)) continue;
                if (best is null || Vector2.DistanceSquared(place, man.Position) < Vector2.DistanceSquared(best.Value, man.Position)) best = place;
            }
        return best;
    }

    /// <summary>
    /// Places in the trench or the holes at a spot, for as many men as asked for and no more than
    /// there is room for: the nearest first, two steps apart where the trench is long enough.
    /// Sent to a dugout, they go under its roof. Empty where nothing is dug.
    /// </summary>
    public List<Vector2> PostsAt(Vector2 centre, int men, Squad squad)
    {
        const float reach = 2.5f;
        var map = world.Map;
        int cx = (int)MathF.Floor(centre.X), cz = (int)MathF.Floor(centre.Y);
        if (men == 0 || !map.Contains(cx, cz)) return [];
        var wantsRoof = IsDugout(centre);
        var promised = PromisedToOthers(squad);
        bool IsPost(int x, int z)
        {
            if (!map.Contains(x, z) || map.DugAt(x, z) < Rules.FoxholeDepth - 0.01f || !world.Places.CanStandAt(x, z)) return false;
            var cell = map.Index(x, z);
            if (IsNest(cell) || IsDugout(cell) != wantsRoof) return false;
            // A place another squad of the side holds, is on its way to or has just been sent to is left to it.
            if (promised.Contains(cell)) return false;
            return !world.Places.IsTaken(cell) || squad.Members.Any(member => world.Places.IsFreeFor(cell, member) && map.CellOf(member.Destination) == cell);
        }
        var span = (int)MathF.Ceiling(MathF.Max(6, men * 1.5f));
        var found = new List<Vector2>();
        for (var z = cz - span; z <= cz + span; z++)
            for (var x = cx - span; x <= cx + span; x++)
                if (IsPost(x, z)) found.Add(new Vector2(x + 0.5f, z + 0.5f));
        if (found.Count == 0 || found.Min(post => Vector2.Distance(post, centre)) > reach) return [];
        found = [.. found.OrderBy(post => Vector2.DistanceSquared(post, centre)).ThenBy(post => post.Y).ThenBy(post => post.X)];
        // First two steps apart, then into the gaps, so that a short trench still takes everybody it has room for.
        var posts = new List<Vector2>();
        foreach (var gap in wantsRoof ? new[] { 0.9f } : [1.9f, 0.9f])
            foreach (var post in found)
                if (posts.Count < men && posts.TrueForAll(taken => Vector2.Distance(taken, post) >= gap)) posts.Add(post);
        return posts;
    }

    /// <summary>
    /// Which way a man looks who stands at the place and has sandbags or a low wall right before
    /// him: straight over the nearest of them. Null when there are none within two steps.
    /// </summary>
    public float? FacingOver(Vector2 place)
    {
        var map = world.Map;
        int cx = (int)MathF.Floor(place.X), cz = (int)MathF.Floor(place.Y);
        if (!map.Contains(cx, cz) || map[cx, cz] is Terrain.Sandbags or Terrain.LowWall) return null;
        (float Distance, Vector2 Way)? nearest = null;
        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            for (var step = 1; step <= 2; step++)
            {
                int x = cx + dx * step, z = cz + dz * step;
                if (!map.Contains(x, z)) break;
                if (map[x, z] is not (Terrain.Sandbags or Terrain.LowWall)) continue;
                var distance = Vector2.Distance(place, new Vector2(x + 0.5f, z + 0.5f));
                if (nearest is null || distance < nearest.Value.Distance) nearest = (distance, new Vector2(dx, dz));
                break;
            }
        }
        return nearest is { } found ? Formations.Facing(found.Way) : null;
    }

    /// <summary>
    /// The places men of other squads of the player have been sent to. A man takes his place only
    /// when he next makes up his mind, so two squads placed in the same moment would otherwise be
    /// given the same ones, and the later man ends up beside the trench.
    /// </summary>
    private HashSet<int> PromisedToOthers(Squad squad)
    {
        var cells = new HashSet<int>();
        foreach (var other in world.Squads)
        {
            if (other == squad || other.Player != squad.Player) continue;
            foreach (var man in other.Members)
                if (man is { OrderedPlace: { } place, OrderedStorey: 0, Condition.IsConscious: true }) cells.Add(world.Map.CellOf(place));
        }
        return cells;
    }

    /// <summary>
    /// Places right behind sandbags or a low wall around the centre, for men who are to look that
    /// way: one to a cell, the nearest first. Empty when nothing of the kind is within a few steps.
    /// </summary>
    public List<Vector2> BreastworkAt(Vector2 centre, int men, float facing, Squad squad)
    {
        const float reach = 2.5f;
        var map = world.Map;
        int cx = (int)MathF.Floor(centre.X), cz = (int)MathF.Floor(centre.Y);
        if (men == 0 || !map.Contains(cx, cz)) return [];
        var towards = Formations.Direction(facing);
        var promised = PromisedToOthers(squad);
        var span = (int)MathF.Ceiling(MathF.Max(6, men * 1.5f));
        var found = new List<Vector2>();
        for (var z = cz - span; z <= cz + span; z++)
        {
            for (var x = cx - span; x <= cx + span; x++)
            {
                if (!map.Contains(x, z) || map.HouseAt(x, z) is not null || map.DugAt(x, z) > 0 || !world.Places.CanStandAt(x, z)) continue;
                var middle = new Vector2(x + 0.5f, z + 0.5f);
                var place = world.Snug(middle, towards);
                if (place == middle) continue;
                var cell = map.Index(x, z);
                if (promised.Contains(cell)) continue;
                if (!world.Places.IsTaken(cell) || squad.Members.Any(member => world.Places.IsFreeFor(cell, member) && map.CellOf(member.Destination) == cell)) found.Add(place);
            }
        }
        if (found.Count == 0 || found.Min(post => Vector2.Distance(post, centre)) > reach) return [];
        // Only what belongs to the stretch the squad was sent to: a wall on the far side of the yard is another place.
        found = [.. found.OrderBy(post => Vector2.DistanceSquared(post, centre)).ThenBy(post => post.Y).ThenBy(post => post.X)];
        var posts = new List<Vector2>();
        foreach (var gap in new[] { 1.9f, 0.9f })
            foreach (var post in found)
                if (posts.Count < men && posts.TrueForAll(taken => Vector2.Distance(taken, post) >= gap)
                    && (posts.Count == 0 || posts.Exists(taken => Vector2.Distance(taken, post) <= 2.9f))) posts.Add(post);
        return posts;
    }

    /// <summary>The pole of a net over this place, or null under the open sky.</summary>
    public int? NetOver(Vector2 place)
    {
        if (_nets == 0) return null;
        foreach (var (cell, site) in _sites)
            if (site is { IsDone: true, Kind: WorkKind.DroneNet } && Vector2.Distance(world.Map.Centre(cell), place) <= Rules.NetRadius) return cell;
        return null;
    }

    /// <summary>How many finished pieces of this kind stand around a place.</summary>
    public int Count(WorkKind kind, Vector2 place, float radius) =>
        _sites.Count(pair => pair.Value.IsDone && pair.Value.Kind == kind && Vector2.Distance(world.Map.Centre(pair.Key), place) <= radius);

    public bool IsObstacle(int cell) => _sites.TryGetValue(cell, out var site) && site.IsDone && site.Kind.IsObstacle();

    /// <summary>Where the tank traps stand and where mines lie that the player knows of: no lorry drives there.</summary>
    public IEnumerable<Vector2> ClosedToLorries(int player) => _sites
        .Where(pair => pair.Value.IsDone && (pair.Value.Kind == WorkKind.TankTrap || (pair.Value.Kind == WorkKind.TankMine && pair.Value.KnownTo.Contains(player))))
        .Select(pair => world.Map.Centre(pair.Key));

    /// <summary>Marks out a work. Whatever the player had planned there before gives way to it.</summary>
    public WorkPlan Plan(int player, WorkKind kind, List<int> cells, List<int> roofs, List<int>? front, Vector2 middle, float facing)
    {
        HashSet<int> taken = [.. cells, .. roofs];
        foreach (var plan in _plans.Where(plan => plan.Player == player)) plan.Yield(taken);
        var made = new WorkPlan(++_nextPlan, player, kind, cells, roofs, front, middle, facing);
        _plans.Add(made);
        return made;
    }

    /// <summary>The unfinished work of the player at a place, or null.</summary>
    public WorkPlan? PlanAt(int player, Vector2 place) => _plans.Where(plan => plan.Player == player)
        .Select(plan => (Plan: plan, Left: Left(plan).Select(piece => Vector2.Distance(world.Map.Centre(piece.Cell), place) - (piece.Kind == WorkKind.DroneNet ? NetPlanReach : PlanReach))
            .DefaultIfEmpty(float.MaxValue).Min()))
        .Where(found => found.Left <= 0).OrderBy(found => found.Left).ThenBy(found => found.Plan.Id).Select(found => found.Plan).FirstOrDefault();

    /// <summary>A work of others that has all these pieces already, so that a second order for the same line only brings more men.</summary>
    public WorkPlan? PlanOfOthers(Squad squad, WorkKind kind, List<int> cells) => _plans.Find(plan => plan.Player == squad.Player && plan.Kind == kind
        && cells.TrueForAll(plan.Cells.Contains) && BuildersOf(plan).Any(other => other != squad));

    public IEnumerable<Squad> BuildersOf(WorkPlan plan) => world.Squads.Where(squad => squad.Tactics.IsAtWorkOn(plan));

    /// <summary>What is still to do.</summary>
    private IEnumerable<(int Cell, WorkKind Kind)> Left(WorkPlan plan) => plan.Cells.Where(cell => IsOpen(cell, plan.Kind)).Select(cell => (cell, plan.Kind))
        .Concat(plan.Roofs.Where(cell => IsOpen(cell, WorkKind.Dugout)).Select(cell => (cell, WorkKind.Dugout)));

    /// <summary>Whether nothing of it is left to do. A position goes on to its roofs when the trench is dug.</summary>
    public bool IsFinished(WorkPlan plan)
    {
        do
        {
            if (plan.Cells.Exists(cell => IsOpen(cell, plan.Kind))) return false;
        }
        while (plan.Advance());
        return true;
    }

    /// <summary>All done: the squads spread out along what they have built, side by side.</summary>
    public void Complete(WorkPlan plan)
    {
        _plans.Remove(plan);
        var sideways = Formations.Right(plan.Facing);
        var builders = BuildersOf(plan).OrderBy(squad => Vector2.Dot(squad.Centre, sideways)).ThenBy(squad => squad.Id).ToList();
        for (var i = 0; i < builders.Count; i++) builders[i].Tactics.Settle(plan, i, builders.Count);
    }

    /// <summary>False as soon as it is finished or given up.</summary>
    public bool IsPlanned(WorkPlan plan) => _plans.Contains(plan);

    /// <summary>The player no longer wants it. What stands so far stays.</summary>
    public void GiveUp(WorkPlan plan) => _plans.Remove(plan);

    /// <summary>What the player has planned and what is not finished yet.</summary>
    public PlannedWork[] PlannedBy(int player, bool all = false) => _plans.Count == 0 ? [] : [.. _plans.Where(plan => all || plan.Player == player)
        .SelectMany(plan => IsIdle(plan) is var isIdle ? Left(plan).Select(piece => new PlannedWork(piece.Cell % world.Map.Width, piece.Cell / world.Map.Width, piece.Kind, plan.Id, isIdle)) : [])];

    /// <summary>Left lying: nobody who could still work is at it, not even one whom a fight keeps from it, and nobody comes to it later.</summary>
    private bool IsIdle(WorkPlan plan) => !world.Squads.Exists(squad => (squad.Tactics.IsAtWorkOn(plan) || squad.Queue.LeadsTo(plan)) && squad.Leader is not null);

    /// <summary>Whether men of the player are building something else in this cell, so that a hole dug there would only undo their work.</summary>
    public bool IsMeantForOther(int player, int cell, WorkKind kind) => _plans.Exists(plan => plan.Player == player
        && (plan.Cells.Contains(cell) ? plan.Kind != kind : kind != WorkKind.Dugout && plan.Roofs.Contains(cell)) && BuildersOf(plan).Any());

    /// <summary>One tick of work by one man. True when the piece is finished.</summary>
    public bool Work(Soldier soldier, int cell, WorkKind kind)
    {
        if (!IsOpen(cell, kind) || IsMeantForOther(soldier.Squad.Player, cell, kind)) return true;
        if (!_sites.TryGetValue(cell, out var site) || site.IsDone || site.Kind != kind)
        {
            // A hole that is there already is that much of the trench.
            // Over a trench only the roof is left to do, which is half the work of a dugout.
            var start = site is { IsDone: true, Kind: WorkKind.Foxhole } && kind == WorkKind.Trench ? Rules.TrenchSeconds * Rules.FoxholeDepth / Rules.TrenchDepth
                : site is { IsDone: true, Kind: WorkKind.Trench } && kind == WorkKind.Dugout ? WorkLayout.Seconds(kind) * WorkKinds.DugShare : 0;
            _sites[cell] = site = new Site(kind, soldier.Squad.Player) { Seconds = start };
        }
        if (kind.NeedsEngineers() && !site.IsPaid)
        {
            if (world.Operation is { } operation) operation.Sides[soldier.Squad.Player].Supply -= Rules.Engineering[kind].Cost;
            site.IsPaid = true;
        }
        site.Seconds += Simulation.TickSeconds * (soldier.Squad.Type == SquadType.Engineer ? Rules.EngineerSpeed : 1);
        if (site.Seconds < WorkLayout.Seconds(kind)) return false;
        Finish(cell, site);
        return true;
    }

    /// <summary>Puts up an obstacle at once, for scenes that are set up instead of played.</summary>
    public void Raise(int player, WorkKind kind, Vector2 place)
    {
        var cell = world.Map.CellOf(place);
        if (IsOpen(cell, kind)) Finish(cell, _sites[cell] = new Site(kind, player) { IsPaid = true });
    }

    /// <summary>Takes everything away again, holes and all. Only while a match is being set up.</summary>
    public void Clear()
    {
        foreach (var cell in _sites.Keys.ToList())
        {
            Remove(cell);
            world.Map.FillIn(cell % world.Map.Width, cell / world.Map.Width);
        }
    }

    private void Finish(int cell, Site site)
    {
        var kind = site.Kind;
        site.IsDone = true;
        int x = cell % world.Map.Width, z = cell / world.Map.Width;
        site.Ground = world.Map[x, z];
        if (kind.IsMine()) Mark(cell, site, site.Player);
        else if (Standing(kind) is { } terrain) world.Map.Set(x, z, terrain);
        else if (kind == WorkKind.DroneNet) _nets++;
        else
        {
            if (kind == WorkKind.GunNest) _nests++;
            if (kind == WorkKind.Dugout) (_dugouts, _roofed) = (_dugouts + 1, null);
            world.Map.Dig(x, z, WorkLayout.Depth(kind));
        }
    }

    private static Terrain? Standing(WorkKind kind) => kind switch
    {
        WorkKind.Sandbags => Terrain.Sandbags,
        WorkKind.Wire => Terrain.Wire,
        WorkKind.TankTrap => Terrain.TankTrap,
        _ => null,
    };

    /// <summary>One tick of taking an obstacle away. True when it is gone.</summary>
    public bool Clear(Soldier soldier, int cell)
    {
        if (!IsObstacle(cell)) return true;
        var site = _sites[cell];
        site.Cleared += Simulation.TickSeconds * (soldier.Squad.Type == SquadType.Engineer ? Rules.EngineerSpeed : 1);
        if (site.Cleared < Rules.Engineering[site.Kind].ClearSeconds) return false;
        Remove(cell);
        return true;
    }

    /// <summary>The player learns of a mine.</summary>
    private void Mark(int cell, Site site, int player)
    {
        site.KnownTo.Add(player);
        world.Map.Mark(cell % world.Map.Width, cell / world.Map.Width, site.Kind == WorkKind.Mine ? MineKind.Men : MineKind.Vehicles, player, isThere: true);
    }

    /// <summary>Once a second: whoever has a piece of work in view from now on knows it is there.</summary>
    public void Update()
    {
        // What has been built or built over by others is no plan any more.
        if (_plans.Count > 0 && world.Tick % Simulation.TicksPerSecond == 0) _plans.RemoveAll(plan => !BuildersOf(plan).Any() && IsFinished(plan));
        if (_sites.Count == 0) return;
        SetOff();
        if (world.Tick % Simulation.TicksPerSecond != 0) return;
        Search();
        foreach (var (cell, site) in _sites)
        {
            if (site.Kind.IsMine()) continue;
            var place = world.Map.Centre(cell);
            var top = new Vector3(place.X, world.Map.SurfaceAt(place) + 0.3f, place.Y);
            foreach (var soldier in world.Soldiers)
            {
                if (!soldier.Condition.IsConscious || site.KnownTo.Contains(soldier.Squad.Player)) continue;
                if (Vector2.Distance(soldier.Position, place) > SightRange) continue;
                if (world.Visibility(soldier.Eyes, top) > 0.3f) site.KnownTo.Add(soldier.Squad.Player);
            }
        }
    }

    /// <summary>Mines go off under whoever does not know of them, and wire goes down under tracks and wheels.</summary>
    private void SetOff()
    {
        List<(int Cell, int Player)>? stepped = null;
        foreach (var soldier in world.Soldiers)
        {
            if (soldier.Vehicle is not null || !soldier.Condition.IsAlive || soldier.Velocity.LengthSquared() < 0.01f) continue;
            var cell = world.Map.CellOf(soldier.Position);
            if (!_sites.TryGetValue(cell, out var site) || site is not { IsDone: true, Kind: WorkKind.Mine } || site.KnownTo.Contains(soldier.Squad.Player)) continue;
            (stepped ??= []).Add((cell, soldier.Squad.Player));
        }
        foreach (var vehicle in world.Vehicles.All)
        {
            if (vehicle.IsWreck || MathF.Abs(vehicle.Speed) < 0.1f) continue;
            foreach (var cell in Under(vehicle))
            {
                if (!_sites.TryGetValue(cell, out var site) || !site.IsDone) continue;
                // A crew steers between the mines of its own side.
                if (site.Kind.IsMine() && site.Player != vehicle.Squad.Player) (stepped ??= []).Add((cell, vehicle.Squad.Player));
                else if (site.Kind == WorkKind.Wire) (stepped ??= []).Add((cell, -1));
            }
        }
        foreach (var lorry in world.Operation?.Trucks ?? [])
        {
            if (lorry.IsWreck) continue;
            var cell = world.Map.CellOf(lorry.Position);
            for (var dz = -1; dz <= 1; dz++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    var near = cell + dz * world.Map.Width + dx;
                    if (!_sites.TryGetValue(near, out var site) || !site.IsDone) continue;
                    if (site.Kind == WorkKind.TankMine && site.Player != lorry.Player) (stepped ??= []).Add((near, lorry.Player));
                    else if (site.Kind == WorkKind.Wire) (stepped ??= []).Add((near, -1));
                }
            }
        }
        if (stepped is null) return;
        foreach (var (cell, player) in stepped)
        {
            if (!_sites.TryGetValue(cell, out var site)) continue;
            if (player < 0) Remove(cell);
            else GoOff(cell, site, player);
        }
    }

    /// <summary>Cells under the hull.</summary>
    private List<int> Under(Vehicle vehicle)
    {
        var cells = new List<int>();
        var half = new Vector2(vehicle.Values.Length, vehicle.Values.Width) / 2;
        var reach = half.Length();
        for (var z = (int)(vehicle.Position.Y - reach); z <= vehicle.Position.Y + reach; z++)
        {
            for (var x = (int)(vehicle.Position.X - reach); x <= vehicle.Position.X + reach; x++)
            {
                if (!world.Map.Contains(x, z)) continue;
                var local = Vector2.Abs(vehicle.Local(new Vector2(x + 0.5f, z + 0.5f)));
                if (local.X <= half.X && local.Y <= half.Y) cells.Add(world.Map.Index(x, z));
            }
        }
        return cells;
    }

    private void GoOff(int cell, Site site, int player)
    {
        var place = world.Map.Centre(cell);
        Remove(cell);
        // Now everybody on that side knows what they have walked into, and finds the others around.
        Reveal(player, _sites.Where(pair => pair.Value.Kind.IsMine() && pair.Value.IsDone
            && Vector2.Distance(world.Map.Centre(pair.Key), place) <= Rules.MineFoundAfterBlast).Select(pair => pair.Key));
        world.Grenades.Burst(place, site.Kind == WorkKind.Mine ? Explosive.Mine : Explosive.TankMine, site.Player);
        if (world.Squads.Where(squad => squad.Player == player && squad.Leader is not null).MinBy(squad => Vector2.Distance(squad.Centre, place)) is { } squad
            && Vector2.Distance(squad.Centre, place) < SightRange)
            world.ReportOnce(squad, "Sind auf Minen gestoßen.");
    }

    /// <summary>Engineers on the move keep their eyes on the ground and find mines before they step on them.</summary>
    private void Search()
    {
        foreach (var squad in world.Squads)
        {
            if (squad.Type != SquadType.Engineer) continue;
            var found = _sites.Where(pair => pair.Value is { IsDone: true } site && site.Kind.IsMine() && !site.KnownTo.Contains(squad.Player)
                && squad.Members.Any(man => man.Condition.IsConscious && man.Vehicle is null
                    && Vector2.Distance(man.Position, world.Map.Centre(pair.Key)) <= Rules.MineFoundByEngineers)).Select(pair => pair.Key).ToList();
            if (found.Count == 0) continue;
            Reveal(squad.Player, found);
            world.ReportOnce(squad, "Minen entdeckt.");
        }
    }

    /// <summary>The side learns of these mines, and whoever is on his way looks for one around them.</summary>
    private void Reveal(int player, IEnumerable<int> cells)
    {
        var isNews = false;
        foreach (var cell in cells.ToList())
        {
            if (_sites[cell].KnownTo.Contains(player)) continue;
            Mark(cell, _sites[cell], player);
            isNews = true;
        }
        if (!isNews) return;
        foreach (var soldier in world.Soldiers)
            if (soldier.Squad.Player == player && soldier.Vehicle is null && soldier.Action is MoveAction move) move.Reroute(soldier);
        foreach (var vehicle in world.Vehicles.All)
            if (vehicle.Squad.Player == player && vehicle.Way is [.., var goal]) world.Vehicles.Drive(vehicle, goal, vehicle.FinalFacing);
    }

    /// <summary>An explosion strong enough blows up the mines close to it.</summary>
    public void Blow(Vector2 place, ChargeValues charge)
    {
        if (charge.Power < Rules.PowerThatBlowsMines) return;
        if (_nets + _nests + _dugouts > 0 && charge.Power >= Rules.PowerThatBreaksRoofs)
        {
            foreach (var (cell, site) in _sites.Where(pair => pair.Value is { IsDone: true, Kind: WorkKind.GunNest or WorkKind.DroneNet or WorkKind.Dugout }
                && Vector2.Distance(world.Map.Centre(pair.Key), place) <= (pair.Value.Kind == WorkKind.DroneNet ? charge.Radius : RoofHitRadius)).ToList())
            {
                if (site.Kind == WorkKind.DroneNet) Remove(cell);
                else if (site.Kind == WorkKind.GunNest)
                {
                    // The roof is gone, the hole is still there.
                    site.Kind = WorkKind.Foxhole;
                    _nests--;
                }
                else if (charge.Power >= Rules.PowerThatBreaksDugouts)
                {
                    // More earth lies on a dugout, but a heavy shell goes through. The trench under it stays.
                    site.Kind = WorkKind.Trench;
                    (_dugouts, _roofed) = (_dugouts - 1, null);
                }
            }
        }
        foreach (var cell in _sites.Where(pair => pair.Value.Kind.IsMine() && Vector2.Distance(world.Map.Centre(pair.Key), place) <= charge.Radius / 2)
            .Select(pair => pair.Key).ToList()) Remove(cell);
    }

    /// <summary>The piece is gone, blown to bits or taken away. A hole in the ground stays.</summary>
    public void Remove(int cell)
    {
        if (!_sites.Remove(cell, out var site) || !site.IsDone) return;
        if (site.Kind == WorkKind.DroneNet) _nets--;
        if (site.Kind == WorkKind.GunNest) _nests--;
        if (site.Kind == WorkKind.Dugout) (_dugouts, _roofed) = (_dugouts - 1, null);
        int x = cell % world.Map.Width, z = cell / world.Map.Width;
        if (Standing(site.Kind) is not null) world.Map.Set(x, z, site.Ground);
        foreach (var player in site.Kind.IsMine() ? site.KnownTo : [])
            world.Map.Mark(x, z, site.Kind == WorkKind.Mine ? MineKind.Men : MineKind.Vehicles, player, isThere: false);
    }

    public WorkState[] KnownTo(int player, bool all = false) => [.. _sites.Where(pair => all || pair.Value.KnownTo.Contains(player))
        .Select(pair => new WorkState(pair.Key % world.Map.Width, pair.Key / world.Map.Width, pair.Value.Kind,
            pair.Value.IsDone ? 1 : pair.Value.Seconds / WorkLayout.Seconds(pair.Value.Kind), pair.Value.Player))];
}

/// <summary>Works at one cell until the piece is finished or, when he clears, gone.</summary>
internal sealed class DigAction(World world, int cell, WorkKind kind, bool clears = false) : SoldierAction(ActionKind.Dig, clears ? "Räumt ein Hindernis" : kind switch
{
    WorkKind.Sandbags => "Stapelt Sandsäcke",
    WorkKind.Wire => "Zieht Stacheldraht",
    WorkKind.TankTrap => "Stellt Panzersperren auf",
    WorkKind.Mine or WorkKind.TankMine => "Legt Minen",
    WorkKind.GunNest => "Baut eine MG-Stellung",
    WorkKind.DroneNet => "Spannt ein Netz",
    WorkKind.Dugout => "Baut einen Unterstand",
    _ => "Gräbt sich ein",
})
{
    [IfMissing(false)] private readonly bool _clears = clears;

    internal int Cell => cell;

    public override Gesture Gesture => Gesture.Digging;

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        // Under fire he scrapes on lying down, which takes twice as long.
        var isLow = soldier.Condition.Pressure > Pressure.Calm;
        soldier.Stance = isLow ? Stance.Prone : Stance.Kneeling;
        soldier.RaisedTo = null;
        if (isLow && (world.Tick + soldier.Id) % 2 == 0) return ActionStatus.Running;
        if (!_clears && !world.Works.CanAfford(soldier.Squad.Player, cell, kind))
        {
            soldier.Squad.Tactics.RunShort();
            return ActionStatus.Failed;
        }
        if (!(_clears ? world.Works.Clear(soldier, cell) : world.Works.Work(soldier, cell, kind))) return ActionStatus.Running;
        soldier.Squad.Tactics.FinishWork(soldier);
        return ActionStatus.Done;
    }
}
