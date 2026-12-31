using System.Numerics;

namespace Bounding.Sim;

/// <summary>A place on the map that can be taken. Whoever holds it gets more supply, as long as a road leads to his base.</summary>
internal sealed class Locality(Vector2 position, SiteKind kind, int point)
{
    public Vector2 Position { get; } = position;
    public SiteKind Kind { get; } = kind;

    /// <summary>The point of the supply roads next to it, or -1 on a map without roads.</summary>
    public int Point { get; } = point;

    /// <summary>The player who holds it, or -1.</summary>
    public int Owner { get; set; } = -1;

    /// <summary>The player who is taking it, and how far he is, from 0 to 1.</summary>
    public int Taker { get; set; } = -1;

    public float Progress { get; set; }

    /// <summary>True when a road from the owner's base to here is free.</summary>
    public bool IsLinked { get; set; }

    /// <summary>For each player the owner his men saw here last.</summary>
    public int[] KnownOwner { get; } = [-1, -1];

    /// <summary>For each player whether his men are close enough to see what goes on.</summary>
    public bool[] IsWatched { get; } = [false, false];

    /// <summary>For how many seconds supply has come together here since the last lorry left.</summary>
    public float Loading { get; set; }

    public float Radius => Balance.Default.Operation.SiteRadius[Kind];
}

/// <summary>A building of a base. It stands on the map as soon as it is ordered and grows while engineers work on it.</summary>
internal sealed class Structure(int id, int player, StructureKind kind, int x, int z, int width, int depth)
{
    public int Id { get; } = id;
    public int Player { get; } = player;
    public StructureKind Kind { get; } = kind;
    public int X { get; } = x;
    public int Z { get; } = z;
    public int Width { get; } = width;
    public int Depth { get; } = depth;

    /// <summary>From 0 to 1.</summary>
    public float Built { get; set; }

    /// <summary>How high it stands on the map right now.</summary>
    public float Raised { get; set; }

    /// <summary>The squads that were asked for, the first of them on its way.</summary>
    public Queue<SquadType> Orders { get; } = new();

    /// <summary>How far the first of them is, from 0 to 1.</summary>
    public float Trained { get; set; }

    /// <summary>For each player whether he knows that it is there.</summary>
    public bool[] IsKnownTo { get; } = [false, false];

    /// <summary>What the ground was before it was built on, row by row.</summary>
    public Terrain[] Ground { get; set; } = [];

    /// <summary>Whether it has stood complete at some time, so that work on it now is mending.</summary>
    public bool HasStood { get; set; }

    /// <summary>When its owner was last told of a hit.</summary>
    public int ToldOfHit { get; set; } = int.MinValue / 2;

    /// <summary>An outpost: the point of the supply roads where its lorries stop, or -1.</summary>
    [field: IfMissing(-1)] public int Point { get; set; } = -1;

    /// <summary>An outpost: the supply that is stored in it.</summary>
    public float Stock { get; set; }

    /// <summary>An outpost: true when a road from the base of its side to it is free.</summary>
    public bool IsLinked { get; set; }

    /// <summary>An outpost: for every point of the supply roads the next one on the free way to it, or -1.</summary>
    [field: IfMissing] public int[] WaysHere { get; set; } = [];

    /// <summary>An outpost: for how many seconds an enemy has stood at it with nobody to defend it.</summary>
    public float HeldSeconds { get; set; }

    /// <summary>The base and outposts: how many men the squads that wait at it are short of.</summary>
    public int Wanted { get; set; }

    public Vector2 Centre => new(X + Width / 2f, Z + Depth / 2f);
    public bool IsDone => Built >= 1;

    /// <summary>A damaged base still sends for engineers, or nobody could ever mend it.</summary>
    public bool Serves => IsDone || Kind == StructureKind.Base;

    public float DistanceTo(Vector2 place) => Vector2.Distance(place,
        Vector2.Clamp(place, new Vector2(X, Z), new Vector2(X + Width, Z + Depth)));

    /// <summary>A place outside the walls on the side of the given point.</summary>
    public Vector2 Outside(Vector2 towards, float metres) => Outside(Centre, Width, Depth, towards, metres);

    public static Vector2 Outside(Vector2 centre, int width, int depth, Vector2 towards, float metres)
    {
        var direction = towards - centre;
        if (direction.LengthSquared() < 0.01f) direction = Vector2.UnitX;
        direction = Vector2.Normalize(direction);
        var toWall = MathF.Min(
            MathF.Abs(direction.X) < 0.001f ? float.MaxValue : width / 2f / MathF.Abs(direction.X),
            MathF.Abs(direction.Y) < 0.001f ? float.MaxValue : depth / 2f / MathF.Abs(direction.Y));
        return centre + direction * (toWall + metres);
    }
}

/// <summary>A lorry that carries supply along the roads to the base of its side.</summary>
internal sealed class Truck(int id, int player, int point, Vector2 position, float load)
{
    public int Id { get; } = id;
    public int Player { get; } = player;

    /// <summary>What it carries. Nothing once it has unloaded and drives back off the map.</summary>
    public float Load { get; set; } = load;

    public bool IsEmpty => Load <= 0;

    /// <summary>For how many seconds it still stands at the base or an outpost to be unloaded.</summary>
    public float Unloading { get; set; }

    /// <summary>The outpost its load is for, by the number of the building, or -1 when it is for the base.</summary>
    [field: IfMissing(-1)] public int Outpost { get; set; } = -1;

    /// <summary>It has just unloaded at the base and can take a load for an outpost along.</summary>
    public bool IsAtBase { get; set; }

    /// <summary>How many men for squads that have lost some it can still bring. Only lorries from the edge of the map bring any.</summary>
    public int Seats { get; set; }

    /// <summary>The point of the supply roads it passed last, and the one it is driving to, or -1 while it stands at a point.</summary>
    public int Point { get; set; } = point;

    public int Next { get; set; } = -1;
    public Vector2 Position { get; set; } = position;
    public float Facing { get; set; }

    /// <summary>How far it is from the middle of the road, where it makes way for something.</summary>
    public Vector2 Offset { get; set; }

    /// <summary>For how long something has blocked its way. Below zero while it squeezes through.</summary>
    public float WaitSeconds { get; set; }

    /// <summary>True while an enemy is close enough to stop it.</summary>
    public bool IsHeld { get; set; }

    /// <summary>For how many seconds an enemy has stood at it with nobody to defend it.</summary>
    public float HeldSeconds { get; set; }

    /// <summary>Blown up. It lies beside the road for the rest of the match.</summary>
    public bool IsWreck { get; private set; }

    /// <summary>The explosion throws it off the road, so that others get past.</summary>
    public void Wreck(float metres)
    {
        Position += Formations.Direction(Facing + MathF.PI / 2) * metres;
        Facing += 0.5f;
        (Load, IsHeld, IsWreck, Outpost, Seats) = (0, false, true, -1, 0);
    }
}

/// <summary>One of the two players of an operation.</summary>
internal sealed class Side(int player)
{
    public int Player { get; } = player;
    public float Supply { get; set; }

    /// <summary>How much of the usual supply he gets, chosen before the match.</summary>
    [field: IfMissing(1f)]
    public float Share { get; set; } = 1;

    /// <summary>What comes in per minute right now.</summary>
    public float Inflow { get; set; }

    public int Men { get; set; }
    public int MenLimit { get; set; }

    /// <summary>How much longer his command stands behind the operation. At 0 it is called off.</summary>
    public float Support { get; set; } = Balance.Default.Operation.Support;

    /// <summary>The attackers of a defence have none.</summary>
    public Structure Base { get; set; } = null!;

    public bool HasBase => Base is not null;

    /// <summary>The points of the supply roads where his road leaves the map and where his base lies, or -1.</summary>
    public int Entry { get; set; } = -1;

    public int BasePoint { get; set; } = -1;

    /// <summary>True when the road from the edge of the map to the base is free.</summary>
    public bool IsBaseLinked { get; set; } = true;

    /// <summary>For every point of the supply roads the tick until which an enemy keeps it closed.</summary>
    public int[] ClosedUntil { get; set; } = [];

    /// <summary>As in <see cref="OperationState.Roads"/>.</summary>
    public byte[] Roads { get; set; } = [];

    /// <summary>For every point of the supply roads the next one on the free way to the base, or -1 where none leads there.</summary>
    public int[] ToBase { get; set; } = [];

    /// <summary>For every point of the supply roads the next one on the way off the map, where the lorries came from.</summary>
    public int[] ToEntry { get; set; } = [];

    /// <summary>For how many seconds supply has come together at the edge of the map since the last lorry left.</summary>
    public float Loading { get; set; }

    /// <summary>Lorries that the enemy has taken or destroyed.</summary>
    public int LorriesLost { get; set; }

    /// <summary>For how many seconds the enemy has stood in the base with no defender left.</summary>
    public float FallSeconds { get; set; }

    /// <summary>The base has fallen, and the operation goes on without it. Nothing arrives until own men have won it back.</summary>
    public bool IsCutOff { get; set; }
}

/// <summary>
/// The rules of an operation on top of the fighting: bases and their buildings, new squads,
/// sites, supply along the roads, and who has won.
/// </summary>
internal sealed class Operation
{
    /// <summary>A point of the road this close to a tank trap or a known mine is closed.</summary>
    private const float LorryClearance = 4;
    private const int RoadInterval = Simulation.TicksPerSecond / 2;
    private const float Step = Simulation.TickSeconds;
    /// <summary>Between the squads that are there from the start.</summary>
    private const float RallySpace = 12;
    private const float RallyDistance = 6;

    /// <summary>How far beside its way a lorry comes to lie that was blown up.</summary>
    private const float WreckMetres = 3.5f;

    /// <summary>How far from its road a base may stand to be out of sight of the other one, tried in this order.</summary>
    private static readonly float[] HideSteps = [0, 14, 26];
    private const int HideTurns = 8;
    private const float HideSlack = 6;

    /// <summary>From how far away a base should not be seen: beyond its own surroundings, as far as rifles matter.</summary>
    private const float HideFrom = 50;
    private const float HideUpTo = 260;
    private const float HideSpacing = 8;
    private const float EachOtherCounts = 1000;

    private static readonly float StandingEyes = Balance.Default.Postures.StanceEyeHeights[Stance.Standing];

    /// <summary>A move order that ends this close to an unfinished building means: go on building it.</summary>
    private const float ResumeRange = 4;

    private static readonly OperationValues Rules = Balance.Default.Operation;

    private readonly World _world;
    [NotSaved] private SupplyRoads? _roads;
    private bool _roadsAreDue = true;

    private Operation(World world, uint seed)
    {
        _world = world;
        Medical = new Medical(world, Structures);
        Artillery = new Artillery(world, this, seed);
    }

    public Medical Medical { get; }

    /// <summary>The guns off the map that both sides can call.</summary>
    [field: IfMissing(From = nameof(NewArtillery))]
    public Artillery Artillery { get; }

    private Artillery NewArtillery() => new(_world, this, 1);

    public Side[] Sides { get; } = [new(0), new(1)];
    public List<Locality> Sites { get; } = [];
    public List<Structure> Structures { get; } = [];

    /// <summary>How many buildings there have been, so that each has a number of its own.</summary>
    private int _raised;

    public List<Truck> Trucks { get; } = [];

    private int _trucksSent;

    /// <summary>The squads that are building something in this tick.</summary>
    public HashSet<int> Working { get; } = [];

    /// <summary>As in <see cref="Begin"/>.</summary>
    private bool IsLesson { get; init; }

    /// <summary>How large the forces are. A defence has its own numbers, so there it stays small.</summary>
    private ForceSize Size { get; init; }

    /// <summary>What decides the operation.</summary>
    [field: IfMissing(From = nameof(UsualVictory))]
    private VictoryRules Victory { get; set; } = new();

    private VictoryRules UsualVictory() => Defence is null ? new() : OfDefence;

    /// <summary>A defence is lost with its base, and its waves decide the rest.</summary>
    private static VictoryRules OfDefence => new(VictoryGoal.Base, (int)Balance.Default.Defence.BaseFallSeconds);

    private ForceValues Force => Rules.Forces[Size];

    /// <summary>What both sides usually get of the supply, and the least and the most a player can give the other side, in percent.</summary>
    public const int UsualSupply = 100;
    private const int LeastSupply = 25;
    private const int MostSupply = 400;

    /// <summary>How much of the usual supply the second side gets, in percent.</summary>
    public int EnemySupply => (int)MathF.Round(Sides[1].Share * 100);

    /// <summary>A larger force loses more men in the same time, so more of them come to fill the gaps.</summary>
    private int MenPerLorry => (int)MathF.Round(Rules.Replacements.PerLorry * Force.Supply);

    /// <summary>The waves that one side holds out against, or null when both sides fight for the sites.</summary>
    public Defence? Defence { get; private set; }

    /// <summary>The player who has won, or -1 while the operation goes on.</summary>
    public int Winner { get; private set; } = -1;

    public bool IsOver => Winner >= 0;

    public Ending Ending { get; private set; }

    /// <summary>Null while the operation goes on.</summary>
    public OperationResult? Result { get; private set; }

    private SupplyRoads Roads => _roads ??= SupplyRoads.Of(_world.Map);

    /// <summary>Sets up both sides: a base on the own road near the edge of the map, riflemen and engineers.</summary>
    /// <param name="isLesson">Then the other side has nothing but its base, and nobody wins: the script says when it is over.</param>
    /// <param name="force">How large the armies become.</param>
    /// <param name="victory">What decides it. Without it the usual rules hold.</param>
    /// <param name="enemySupply">How much of the usual supply the second side gets, in percent.</param>
    public static Operation Begin(Simulation simulation, bool isLesson = false, ForceSize force = ForceSize.Small, VictoryRules? victory = null, int enemySupply = UsualSupply)
    {
        var operation = new Operation(simulation.World, simulation.Seed) { IsLesson = isLesson, Size = force, Victory = (victory ?? new()).Fitted() };
        operation.Sides[1].Share = Math.Clamp(enemySupply, LeastSupply, MostSupply) / 100f;
        simulation.World.Operation = operation;
        operation.Found(simulation);
        return operation;
    }

    /// <summary>Sets up a defence: one side has a position with a base in it, the other comes in waves.</summary>
    public static Operation Begin(Simulation simulation, DefenceOptions options, uint seed)
    {
        var operation = new Operation(simulation.World, simulation.Seed) { Victory = OfDefence };
        simulation.World.Operation = operation;
        operation.Entrench(simulation, options, seed);
        return operation;
    }

    public void Update(Simulation simulation)
    {
        if (Winner >= 0) return;
        if (Defence?.Update(simulation, Sides[Defence.Defender].FallSeconds > 0) is { } news) Pass(news);
        foreach (var site in Sites) Contest(site);
        if (_roadsAreDue || _world.Tick % RoadInterval == 0) Supply();
        Build();
        TakeNextSites();
        Train(simulation);
        foreach (var side in Sides) Provide(side);
        Haul(simulation);
        Medical.Update();
        Artillery.Update();
        Refill();
        Service();
        if (_world.Tick % Simulation.TicksPerSecond == 0)
        {
            Guard();
            Muster();
        }
        if (!IsLesson) Judge();
    }

    public bool Execute(Simulation simulation, int player, Command command) => command switch
    {
        BuildCommand build => Order(player, build) is not null,
        RecruitCommand recruit => Order(player, recruit),
        FireSupportCommand { IsValid: true } call => Artillery.Call(player, call),
        CeaseFireCommand => Artillery.CeaseFire(player),
        CallWaveCommand => Defence?.Call(player) == true,
        PlayOnCommand => PlayOn(),
        _ => false,
    };

    /// <summary>Whether the building may stand there, leaving aside what it costs.</summary>
    public bool CanBuild(int player, StructureKind kind, Vector2 centre, bool isTurned)
    {
        if (kind == StructureKind.Base || !Rules.Structures.ContainsKey(kind) || !Sides[player].HasBase) return false;
        var (x, z, width, depth) = BuildRules.Footprint(kind, centre, isTurned);
        var middle = new Vector2(x + width / 2f, z + depth / 2f);
        var own = Structures.Where(structure => structure.Player == player).Select(structure => (structure.Kind, structure.Centre, structure.IsDone)).ToList();
        return BuildRules.CheckReach(kind, middle, Roads, own) == BuildProblem.None && IsFree(x, z, width, depth);
    }

    public OperationState Report(int player)
    {
        var side = Sides[player];
        var sites = new SiteState[Sites.Count];
        for (var i = 0; i < sites.Length; i++)
        {
            var site = Sites[i];
            var sees = site.IsWatched[player] || site.Owner == player;
            sites[i] = new SiteState(site.Position, site.Radius, site.Kind, site.KnownOwner[player],
                sees ? site.Taker : -1, sees ? site.Progress : 0, site.Owner == player && site.IsLinked, sees);
        }
        var structures = Structures.Where(structure => structure.Player == player || structure.IsKnownTo[player])
            .Select(structure => Describe(structure, isOwn: structure.Player == player)).ToArray();
        var trucks = Trucks.Where(truck => truck.Player == player || IsSeen(truck, player))
            .Select(truck => new TruckState(truck.Id, truck.Player, truck.Position, truck.Facing, truck.Load, truck.IsHeld, truck.IsWreck)).ToArray();
        return new OperationState(side.Supply, side.Inflow, side.Men, side.MenLimit, side.Support, Sides[1 - player].Support,
            side.IsBaseLinked, side.FallSeconds / Victory.BaseSeconds, Sides[1 - player].FallSeconds / Victory.BaseSeconds,
            sites, structures, side.Roads, Winner, Ending) { Force = Size, Victory = Victory, Trucks = trucks, Stretchers = [.. Stretchers(player)], Defence = Defence?.Report(player, Winner >= 0), Result = Result, Artillery = Artillery.Report(player) };
    }

    private IEnumerable<StretcherState> Stretchers(int player) => Medical.Stretchers
        .Where(stretcher => stretcher.Home is null && (stretcher.Keeper is null || stretcher.Patient is not null))
        .Where(stretcher => stretcher.Player == player || IsSeen(stretcher.Position, player))
        .Select(stretcher => new StretcherState(stretcher.Id, stretcher.Player, stretcher.Position, stretcher.Facing, stretcher.Patient?.Id ?? -1, stretcher.IsCarried));

    private bool IsSeen(Truck truck, int player) => IsSeen(truck.Position, player);

    private bool IsSeen(Vector2 place, int player) => _world.Soldiers.Any(soldier =>
        soldier.Squad.Player == player && soldier.Condition.IsConscious && Vector2.Distance(soldier.Position, place) <= Rules.KnowRange);

    private StructureState Describe(Structure structure, bool isOwn)
    {
        var queue = isOwn ? new SquadQueue([.. structure.Orders]) : default;
        return new StructureState(structure.Id, structure.Player, structure.Kind, structure.X, structure.Z, structure.Width, structure.Depth,
            structure.Raised, structure.Built, queue, isOwn ? structure.Trained : 0, structure.HasStood && !structure.IsDone,
            isOwn ? structure.Stock : 0, isOwn && structure.IsLinked, isOwn ? structure.Wanted : 0,
            isOwn && structure is { IsDone: false, HasStood: false } && !HasBuilders(structure));
    }

    private void Found(Simulation simulation)
    {
        FindSites();
        foreach (var side in Sides) side.Supply = Rules.StartSupply * Force.Supply * side.Share;
        var (west, east) = Hidden(HomesOf(Sides[0]), HomesOf(Sides[1]));
        Settle(simulation, Sides[0], west);
        Settle(simulation, Sides[1], east);
        Supply();
        foreach (var side in Sides) Provide(side);
    }

    private void FindSites()
    {
        var map = _world.Map;
        map.KeepRoads();
        if (!IsLesson) _world.Navigation.ExpectVehicles();
        foreach (var point in map.CapturePoints) Sites.Add(new Locality(point, SiteKinds.Of(map, point), Roads.NearestTo(point)));
    }

    /// <summary>
    /// The position is one of the sites, with the base, a barracks and the first squads in it. Its road leads to the
    /// edge of the map that is nearest to the west, as in an operation.
    /// </summary>
    private void Entrench(Simulation simulation, DefenceOptions options, uint seed)
    {
        var values = Balance.Default.Defence;
        var map = _world.Map;
        FindSites();
        foreach (var each in Sides) (each.ClosedUntil, each.Roads) = (new int[Roads.Points.Count], new byte[Roads.Points.Count]);
        var side = Sides[Defence.Defender];
        var size = Rules.Structures[StructureKind.Base];
        foreach (var site in Defence.Positions(map, Sites))
        {
            if (FindFree(site.Position, size.Width, size.Depth) is not { } place) continue;
            var lengths = Roads.LengthsFrom(site.Point);
            var borders = Roads.Borders.Where(border => lengths[border] < float.MaxValue).ToList();
            if (Roads.Points.Count > 0 && borders.Count == 0) continue;
            (side.BasePoint, side.Entry) = (site.Point, borders.Count > 0 ? Roads.NearestOf(borders, Armies.Start(map, side.Player)) : -1);
            side.Base = Complete(side.Player, StructureKind.Base, place.X, place.Z, size);
            (site.Owner, site.IsLinked, site.KnownOwner[0], site.KnownOwner[1]) = (side.Player, true, side.Player, side.Player);

            var road = side.Entry >= 0 ? Roads.Points[side.Entry] : (Vector2?)null;
            var barracks = Rules.Structures[StructureKind.Barracks];
            if (FindFree(side.Base.Centre + (road is { } from ? Vector2.Normalize(from - side.Base.Centre) * 14 : Vector2.Zero), barracks.Width, barracks.Depth) is { } next)
                Complete(side.Player, StructureKind.Barracks, next.X, next.Z, barracks);

            Garrison(simulation, side, values.Garrison);
            Defence = new Defence(_world, options, seed, site.Position, road);
            break;
        }
        if (Defence is null) throw new InvalidOperationException("No room for a position on this map.");
        side.Supply = values.StartSupply;
        Sides[Defence.Attacker].IsBaseLinked = false;
        Supply();
        foreach (var each in Sides) Provide(each);
    }

    private void Garrison(Simulation simulation, Side side, SquadType[] squads)
    {
        const float apart = 13;
        var middle = side.Base.Centre;
        for (var i = 0; i < squads.Length; i++)
        {
            var direction = MathF.Tau * i / squads.Length;
            simulation.AddSquad(side.Player, squads[i], middle + Formations.Direction(direction) * apart, direction);
        }
    }

    /// <summary>A building that stands from the start.</summary>
    private Structure Complete(int player, StructureKind kind, int x, int z, StructureValues values)
    {
        var structure = Raise(player, kind, x, z, values.Width, values.Depth);
        (structure.Built, structure.HasStood) = (1, true);
        structure.IsKnownTo[0] = structure.IsKnownTo[1] = true;
        Shape(structure);
        return structure;
    }

    /// <summary>What has become of a wave, and the lorries that come once it is beaten.</summary>
    private void Pass(News news)
    {
        var side = Sides[Defence.Defender];
        Tell(side.Player, news, Defence!.MainAxis);
        if (Defence.IsHeld) End(side.Player, Ending.Held);
        else if (news == News.WaveBeaten) Send(side, side.Entry, Balance.Default.Defence.SupplyPerWave * 60 / Rules.TruckSeconds);
    }

    /// <summary>A place for a base: where it stands, where its first squads wait, and how far off the road that is.</summary>
    private readonly record struct Home(int X, int Z, Vector2 Rally, float Aside);

    /// <summary>Where the base of a side could stand, the place at its road first. The others lie a little to the side of it.</summary>
    private List<Home> HomesOf(Side side)
    {
        var map = _world.Map;
        var start = Armies.Start(map, side.Player);
        var middle = new Vector2(map.Width, map.Depth) / 2;
        var anchor = start;
        var values = Rules.Structures[StructureKind.Base];
        side.ClosedUntil = new int[Roads.Points.Count];
        side.Roads = new byte[Roads.Points.Count];
        if (Roads.Points.Count > 0)
        {
            side.Entry = Roads.Borders.Count > 0 ? Roads.NearestOf(Roads.Borders, start) : Roads.NearestTo(start);
            // The base lies a little way down the road, where the land opens towards the middle.
            var inwards = Math.Clamp(map.Width * 0.08f, 22, 45);
            var lengths = Roads.LengthsFrom(side.Entry);
            var candidates = Enumerable.Range(0, lengths.Length).Where(point => lengths[point] >= inwards && lengths[point] < inwards + 8).ToList();
            side.BasePoint = candidates.Count > 0 ? Roads.NearestOf(candidates, middle) : side.Entry;
            anchor = Roads.Points[side.BasePoint];
            if (FindFree(anchor, values.Width, values.Depth, side.Player) is null)
            {
                // Steep land and woods may leave no room there. Then it lies further down the road, on its own half.
                var others = Enumerable.Range(0, lengths.Length)
                    .Where(point => lengths[point] < float.MaxValue && Vector2.Distance(Roads.Points[point], start) < Vector2.Distance(Roads.Points[point], Armies.Start(map, 1 - side.Player)))
                    .OrderBy(point => MathF.Abs(lengths[point] - inwards)).ThenBy(point => point);
                foreach (var point in others)
                {
                    if (FindFree(Roads.Points[point], values.Width, values.Depth, side.Player) is null) continue;
                    side.BasePoint = point;
                    anchor = Roads.Points[point];
                    break;
                }
            }
        }

        // The two sides look around turned towards each other, so that on equal land they come to equal places.
        var ahead = side.Player == 0 ? 0 : MathF.PI;
        var homes = new List<Home>();
        foreach (var aside in HideSteps)
        {
            for (var turn = 0; turn < (aside == 0 ? 1 : HideTurns); turn++)
            {
                var wish = anchor + aside * Formations.Direction(ahead + MathF.Tau * turn / HideTurns);
                // Sideways or back, but not towards the other one: a small map is short enough as it is.
                if (Vector2.Distance(wish, middle) < Vector2.Distance(anchor, middle) - HideSlack) continue;
                if (FindFree(wish, values.Width, values.Depth, side.Player) is not { } place) continue;
                var centre = new Vector2(place.X + values.Width / 2f, place.Z + values.Depth / 2f);
                var rally = Structure.Outside(centre, values.Width, values.Depth, middle, RallyDistance);
                // A place that the search has pushed far away, or one whose squads would stand in a wall, is none.
                if (aside > 0 && (Vector2.Distance(centre, wish) > HideSlack || !map.IsPassable(rally))) continue;
                homes.Add(new Home(place.X, place.Z, rally, aside));
            }
        }
        return homes.Count > 0 ? homes : throw new InvalidOperationException("No room for a base on this map.");
    }

    /// <summary>
    /// A base that can be seen from the other one, or from the roads and sites further off, is shot
    /// at before its owner has done anything, above all on a small map. So of all pairs of places
    /// it takes the one closest to the roads that is seen from nowhere, and where the land hides
    /// nothing, the pair that is seen least.
    /// </summary>
    private (Home West, Home East) Hidden(List<Home> west, List<Home> east)
    {
        var map = _world.Map;
        float[] Exposure(List<Home> homes)
        {
            var near = homes[0].Rally;
            var watchers = new List<Vector3>();
            foreach (var place in Sites.Select(site => site.Position).Concat(Roads.Points))
            {
                if (Vector2.Distance(place, near) is < HideFrom or > HideUpTo) continue;
                if (watchers.Any(watcher => Vector2.Distance(new Vector2(watcher.X, watcher.Z), place) < HideSpacing)) continue;
                watchers.Add(new Vector3(place.X, map.HeightAt(place) + StandingEyes, place.Y));
            }
            return [.. homes.Select(home => Eyes(home).Sum(eyes => watchers.Sum(watcher => Sim.Trace.Visibility(map, watcher, eyes))))];
        }

        float[] seenWest = Exposure(west), seenEast = Exposure(east);
        var pairs = Enumerable.Range(0, west.Count).SelectMany(a => Enumerable.Range(0, east.Count).Select(b => (a, b)))
            .OrderBy(pair => west[pair.a].Aside + east[pair.b].Aside)
            .ThenBy(pair => MathF.Abs(west[pair.a].Aside - east[pair.b].Aside)).ThenBy(pair => Math.Abs(pair.a - pair.b));
        var best = (west[0], east[0]);
        var least = float.MaxValue;
        foreach (var (a, b) in pairs)
        {
            // Each other they must not see at all, whatever that costs along the roads.
            var seen = seenWest[a] + seenEast[b];
            if (seen >= least - 0.01f) continue;
            if (Vector2.Distance(west[a].Rally, east[b].Rally) <= HideUpTo)
                foreach (var from in Eyes(west[a]))
                    foreach (var to in Eyes(east[b]))
                        seen += EachOtherCounts * Sim.Trace.Visibility(map, from, to);
            if (seen >= least - 0.01f) continue;
            (best, least) = ((west[a], east[b]), seen);
            if (seen <= 0.01f) break;
        }
        return best;
    }

    /// <summary>The eyes of men who stand where the first squads of a base wait.</summary>
    private IEnumerable<Vector3> Eyes(Home home)
    {
        var map = _world.Map;
        var forward = Vector2.Normalize(new Vector2(map.Width, map.Depth) / 2 - home.Rally);
        // The riflemen stand in a wedge some twenty metres wide, the engineers behind them, and
        // whoever looks for cover moves a few steps. So it is the ground around the place that counts.
        var places = new List<Vector2> { home.Rally };
        foreach (var ring in new[] { 7f, 14f })
            for (var turn = 0; turn < 6; turn++)
                places.Add(home.Rally - forward * 3 + ring * Formations.Direction(MathF.Tau * (turn + ring / 28) / 6));
        foreach (var place in places)
        {
            var spot = Vector2.Clamp(place, Vector2.One, new Vector2(map.Width - 1, map.Depth - 1));
            yield return new Vector3(spot.X, map.HeightAt(spot) + StandingEyes, spot.Y);
        }
    }

    private void Settle(Simulation simulation, Side side, Home home)
    {
        var middle = new Vector2(_world.Map.Width, _world.Map.Depth) / 2;
        var values = Rules.Structures[StructureKind.Base];
        // Everyone knows where the other one has to be: where his road comes onto the map.
        side.Base = Complete(side.Player, StructureKind.Base, home.X, home.Z, values);

        if (IsLesson && side.Player != 0) return;
        var facing = Formations.Facing(middle - home.Rally);
        for (var i = 0; i < (IsLesson ? 1 : Force.StartRifles); i++)
            simulation.AddSquad(side.Player, SquadType.Rifle, home.Rally + Formations.Right(facing) * RallySpace * ((i + 1) / 2 * (i % 2 == 0 ? 1 : -1)), facing);
        simulation.AddSquad(side.Player, SquadType.Engineer, home.Rally - Formations.Direction(facing) * 5, facing);
    }

    /// <summary>Marks out a building and sends the engineers named to it. Null when it cannot stand there or costs too much.</summary>
    public Structure? Order(int player, BuildCommand command)
    {
        var side = Sides[player];
        if (!Enum.IsDefined(command.Kind) || !float.IsFinite(command.Position.X) || !float.IsFinite(command.Position.Y)) return null;
        if (!CanBuild(player, command.Kind, command.Position, command.IsTurned)) return null;
        var values = Rules.Structures[command.Kind];
        if (side.Supply < values.Cost) return null;

        side.Supply -= values.Cost;
        var (x, z, width, depth) = BuildRules.Footprint(command.Kind, command.Position, command.IsTurned);
        var structure = Raise(player, command.Kind, x, z, width, depth);
        Shape(structure);
        if (structure.Kind == StructureKind.Outpost)
        {
            structure.Point = Roads.NearestTo(structure.Centre);
            _roadsAreDue = true;
        }
        foreach (var id in command.SquadIds.Distinct())
        {
            if (id < 0 || id >= _world.Squads.Count || _world.Squads[id] is not { Type: SquadType.Engineer, Leader: not null } squad) continue;
            if (squad.Player != player) continue;
            squad.Queue.Clear();
            // Whoever is at work finishes that first. The new site waits until somebody has time for it.
            if (IsAtWork(squad)) continue;
            if (squad.Tactics.HasWork) squad.TakeSite(-1);
            else SendToWork(squad, structure);
        }
        return structure;
    }

    private bool Order(int player, RecruitCommand command)
    {
        var side = Sides[player];
        if (!Enum.IsDefined(command.Type) || !Rules.Squads.TryGetValue(command.Type, out var values)) return false;
        var structure = Structures.FirstOrDefault(structure => structure.Id == command.StructureId);
        if (side.IsCutOff || structure is not { Serves: true } || structure.Player != player || structure.Kind != values.From) return false;
        if (structure.Orders.Count >= Rules.QueueLength || side.Supply < values.Cost) return false;
        side.Supply -= values.Cost;
        structure.Orders.Enqueue(command.Type);
        return true;
    }

    /// <summary>
    /// Engineers work standing in a line in front of the wall that is nearest to them. They keep
    /// to it: with more freedom they would look for cover too far away to work.
    /// </summary>
    public void SendToWork(Squad squad, Structure structure)
    {
        _world.Missions.Release(squad);
        var place = structure.Outside(squad.Centre, 2.5f);
        var facing = Formations.Facing(structure.Centre - place);
        squad.Follow(new Order(place, facing, Formation.Line, Freedom: Freedom.Tight), place, facing);
        squad.TakeSite(structure.Id);
    }

    /// <summary>True while a building the squad has taken on is not finished.</summary>
    public bool IsAtWork(Squad squad) =>
        squad.IsBuilding && Structures.Exists(structure => structure.Id == squad.Site && structure.Player == squad.Player && !structure.IsDone);

    /// <summary>True while somebody who can still work has taken the building on.</summary>
    private bool HasBuilders(Structure structure) =>
        _world.Squads.Any(squad => squad.IsBuilding && squad.Site == structure.Id && squad.Leader is not null);

    /// <summary>
    /// Engineers who have finished a building go on to the next one that nobody has taken on, in the
    /// order the buildings were asked for. Damaged ones are not among them: whether they are mended is up to the player.
    /// </summary>
    private void TakeNextSites()
    {
        foreach (var squad in _world.Squads)
        {
            // What the player has lined up comes first.
            if (!squad.IsBuilding || !squad.Queue.IsEmpty || squad.Leader is null || squad.Tactics.HasWork || IsAtWork(squad)) continue;
            var open = Structures.Where(structure => structure.Player == squad.Player && structure is { IsDone: false, HasStood: false } && !HasBuilders(structure))
                .OrderBy(structure => structure.Id).ToList();
            if (open.Count == 0) squad.LeaveSites();
            foreach (var structure in open)
            {
                SendToWork(squad, structure);
                // One they cannot get to must not keep them from the others.
                if (!squad.Reasons.IsCutOff) break;
            }
        }
    }

    /// <summary>Engineers who are sent to a building of their side that is not finished go on with it.</summary>
    public void Resume(Squad squad, Vector2 target)
    {
        if (squad.Type != SquadType.Engineer) return;
        var site = Structures.Where(structure => !structure.IsDone && structure.Player == squad.Player && structure.DistanceTo(target) <= ResumeRange)
            .MinBy(structure => structure.DistanceTo(target));
        if (site is not null) SendToWork(squad, site);
    }

    /// <summary>True while a squad on foot that was sent to the flag of a place, or to the base of the enemy, has not taken it yet.</summary>
    public bool IsTaking(Squad squad)
    {
        if (squad.Order is not { Target: var target } || !squad.HasDestination || squad.Vehicle is not null || Winner >= 0) return false;
        if (Defence is not null && squad.Player == Defence.Attacker) return false;
        return Sites.Exists(site => site.Owner != squad.Player && Vector2.Distance(site.Position, target) <= TargetOrders.FlagMetres)
            || Structures.Exists(structure => structure.Kind == StructureKind.Base && structure.Player != squad.Player && structure.DistanceTo(target) <= 0);
    }

    private Structure Raise(int player, StructureKind kind, int x, int z, int width, int depth)
    {
        var structure = new Structure(_raised++, player, kind, x, z, width, depth);
        structure.Ground = new Terrain[width * depth];
        for (var cz = 0; cz < depth; cz++)
            for (var cx = 0; cx < width; cx++)
                structure.Ground[cz * width + cx] = _world.Map[x + cx, z + cz];
        structure.IsKnownTo[player] = true;
        Structures.Add(structure);
        return structure;
    }

    /// <summary>
    /// An explosion reaches a cell with this force. If a building of a base stands there, it wears
    /// down, as the houses do: what was built is lost and has to be mended by engineers before it
    /// serves again, and at nothing the building is gone. A base cannot be destroyed, or the
    /// match would be decided by shells instead of by taking it. It loses supply instead.
    /// </summary>
    public void Hit(int x, int z, float force)
    {
        var structure = Structures.FirstOrDefault(structure => x >= structure.X && x < structure.X + structure.Width && z >= structure.Z && z < structure.Z + structure.Depth);
        if (structure is null || force <= 0) return;
        var side = Sides[structure.Player];
        var damage = force / (Rules.Structures[structure.Kind].Strength * 2 * (structure.Width + structure.Depth));
        if (structure.Kind == StructureKind.Base)
        {
            side.Supply -= side.Supply * Rules.BaseBurns * MathF.Min(1, damage);
            structure.Built = MathF.Max(Rules.BaseLeft, structure.Built - damage);
        }
        else structure.Built -= damage;

        if (structure.Built <= 0)
        {
            Remove(structure);
            Tell(structure.Player, structure.Kind == StructureKind.Outpost ? News.OutpostLost : News.StructureLost, structure.Centre);
            return;
        }
        Shape(structure);
        if (_world.Tick - structure.ToldOfHit < Rules.HitNewsSeconds * Simulation.TicksPerSecond) return;
        structure.ToldOfHit = _world.Tick;
        Tell(structure.Player, News.StructureHit, structure.Centre);
    }

    /// <summary>The building is gone, the ground is as it was, and what was ordered there is paid back.</summary>
    private void Remove(Structure structure)
    {
        Sides[structure.Player].Supply += structure.Orders.Sum(type => Rules.Squads[type].Cost);
        structure.Orders.Clear();
        for (var cz = 0; cz < structure.Depth; cz++)
            for (var cx = 0; cx < structure.Width; cx++)
                _world.Map.Set(structure.X + cx, structure.Z + cz, structure.Ground[cz * structure.Width + cx]);
        Structures.Remove(structure);
        _roadsAreDue = true;
    }

    /// <summary>Lets the building stand as high on the map as it has grown.</summary>
    private void Shape(Structure structure)
    {
        var full = Rules.Structures[structure.Kind].Height;
        var height = structure.Built >= 1 ? full : structure.Built >= 0.5f ? full / 2 : 0.5f;
        if (height == structure.Raised) return;
        structure.Raised = height;
        for (var z = structure.Z; z < structure.Z + structure.Depth; z++)
            for (var x = structure.X; x < structure.X + structure.Width; x++)
                _world.Map.Set(x, z, Terrain.Building, height);
    }

    /// <summary>Open, fairly level ground with a path left around it, and nobody standing or about to stand there.</summary>
    private bool IsFree(int x, int z, int width, int depth)
    {
        var map = _world.Map;
        if (BuildRules.CheckGround(map, x, z, width, depth) != BuildProblem.None) return false;
        for (var cz = z - BuildRules.Margin; cz < z + depth + BuildRules.Margin; cz++)
            for (var cx = x - BuildRules.Margin; cx < x + width + BuildRules.Margin; cx++)
                if (_world.Places.IsTaken(map.Index(cx, cz))) return false;
        return !_world.Soldiers.Any(soldier => soldier.Condition.IsAlive && BuildRules.IsWithin(soldier.Position, x, z, width, depth));
    }

    /// <summary>The free place for a building closest to the wish, searched in growing rings.</summary>
    private (int X, int Z)? FindFree(Vector2 wish, int width, int depth, int player = 0)
    {
        // Of two places equally near the side in the east takes the one that lies as the other side's would, turned around.
        var way = player == 0 ? 1 : -1;
        int wx = (int)MathF.Round(wish.X - width / 2f), wz = (int)MathF.Round(wish.Y - depth / 2f);
        for (var ring = 0; ring <= Rules.BuildRadius; ring++)
        {
            (int X, int Z)? best = null;
            var nearest = float.MaxValue;
            for (var down = -ring; down <= ring; down++)
            {
                var step = Math.Abs(down) == ring ? 1 : Math.Max(1, 2 * ring);
                for (var across = -ring; across <= ring; across += step)
                {
                    int x = wx + way * across, z = wz + way * down;
                    var distance = Vector2.DistanceSquared(new Vector2(x + width / 2f, z + depth / 2f), wish);
                    if (distance >= nearest || !IsFree(x, z, width, depth)) continue;
                    (best, nearest) = ((x, z), distance);
                }
            }
            if (best is not null) return best;
        }
        return null;
    }

    /// <summary>Who stands in a site alone takes it, in two steps when it belongs to the other one.</summary>
    private void Contest(Locality site)
    {
        Span<int> men = stackalloc int[2];
        // From inside a vehicle one can keep a place from the enemy, but not take it.
        Span<int> onFoot = stackalloc int[2];
        site.IsWatched[0] = site.IsWatched[1] = false;
        foreach (var soldier in _world.Soldiers)
        {
            if (!soldier.Condition.IsConscious) continue;
            var distance = Vector2.Distance(soldier.Position, site.Position);
            if (distance > Rules.KnowRange) continue;
            site.IsWatched[soldier.Squad.Player] = true;
            if (distance > site.Radius || !soldier.Condition.HoldsGround) continue;
            men[soldier.Squad.Player]++;
            if (soldier.Vehicle is null || site.Owner == soldier.Squad.Player) onFoot[soldier.Squad.Player]++;
        }
        for (var player = 0; player < 2; player++)
            if (site.IsWatched[player]) site.KnownOwner[player] = site.Owner;

        if (men[0] > 0 && men[1] > 0) return;
        var present = onFoot[0] > 0 ? 0 : onFoot[1] > 0 ? 1 : -1;
        if (present < 0 || present == site.Owner)
        {
            // Left alone, or with its owner back, a half taken site settles down again.
            var fade = present < 0 ? Step / Rules.FadeSeconds : 2 * Step / Rules.CaptureSeconds;
            site.Progress = MathF.Max(0, site.Progress - fade);
            if (site.Progress == 0) site.Taker = -1;
            return;
        }

        // The attackers of a defence throw others out of a place, but have no use for it themselves.
        if (Defence is not null && present == Defence.Attacker && site.Owner < 0) return;

        var rate = Step / Rules.CaptureSeconds * Math.Min(men[present], Rules.FullCaptureCrew) / Rules.FullCaptureCrew;
        if (site.Taker != present)
        {
            site.Progress -= rate;
            if (site.Progress <= 0) (site.Progress, site.Taker) = (0, present);
            return;
        }
        site.Progress += rate;
        if (site.Progress < 1) return;

        site.Progress = 0;
        _roadsAreDue = true;
        if (site.Owner >= 0)
        {
            // First the old owner loses it. Whoever drove him out then goes on to take it.
            Tell(site.Owner, News.SiteLost, site.Position);
            site.KnownOwner[site.Owner] = -1;
            (site.Owner, site.IsLinked) = (-1, false);
            return;
        }
        // Taken as reachable until the roads are looked at, so that only a way that is really closed makes news.
        (site.Owner, site.Taker, site.IsLinked) = (present, -1, true);
        site.KnownOwner[present] = present;
        Tell(present, News.SiteTaken, site.Position);
        var squad = _world.Squads.FirstOrDefault(squad => squad.Player == present
            && squad.Fit.Any(member => Vector2.Distance(member.Position, site.Position) <= site.Radius));
        if (squad is not null) _world.Report(squad, $"{NameOf(site.Kind)} gesichert.");
    }

    /// <summary>
    /// Works out which roads are closed to whom, and which sites and bases supply still reaches.
    /// A road is closed where an enemy stands close to it, for a while after he left, and where it
    /// runs through a site of the enemy.
    /// </summary>
    private void Supply()
    {
        _roadsAreDue = false;
        var roads = Roads;
        var count = roads.Points.Count;
        var until = _world.Tick + World.Ticks(Rules.BlockSeconds);
        foreach (var soldier in _world.Soldiers)
        {
            if (!soldier.Condition.IsConscious) continue;
            var closes = Sides[1 - soldier.Squad.Player].ClosedUntil;
            if (soldier.Condition.HoldsGround) roads.Near(soldier.Position, Rules.BlockRange, point => closes[point] = until);
            foreach (var structure in Structures)
                if (structure.Player != soldier.Squad.Player && structure.DistanceTo(soldier.Position) <= Rules.KnowRange)
                    structure.IsKnownTo[soldier.Squad.Player] = true;
        }

        foreach (var side in Sides.Where(side => side.HasBase))
        {
            var closed = new bool[count];
            for (var point = 0; point < count; point++) closed[point] = side.ClosedUntil[point] > _world.Tick;
            foreach (var bridge in _world.Map.Bridges.Where(_world.Map.IsDown)) CloseSpan(bridge, point => closed[point] = true);
            foreach (var place in _world.Works.ClosedToLorries(side.Player)) roads.Near(place, LorryClearance, point => closed[point] = true);
            foreach (var site in Sites)
                if (site.Owner == 1 - side.Player) roads.Near(site.Position, site.Radius, point => closed[point] = true);

            side.ToBase = roads.WaysFrom(side.BasePoint, closed);
            side.ToEntry = side.Entry >= 0 ? roads.WaysFrom(side.Entry, closed) : [];
            var use = new byte[count];
            var wasLinked = side.IsBaseLinked;
            side.IsBaseLinked = count == 0 || Trace(roads, side.Entry, side.BasePoint, closed, use);
            if (wasLinked != side.IsBaseLinked) Tell(side.Player, side.IsBaseLinked ? News.RoadFree : News.RoadCut, side.Base.Centre);

            foreach (var site in Sites)
            {
                if (site.Owner != side.Player) continue;
                var isLinked = count == 0 || Trace(roads, side.BasePoint, site.Point, closed, use);
                if (isLinked != site.IsLinked && _world.Tick > 0) Tell(side.Player, isLinked ? News.RoadFree : News.RoadCut, site.Position);
                site.IsLinked = isLinked;
            }
            foreach (var outpost in Structures)
            {
                if (outpost.Kind != StructureKind.Outpost || outpost.Player != side.Player || outpost.Point < 0) continue;
                outpost.WaysHere = roads.WaysFrom(outpost.Point, closed);
                // The way to one that is still going up is drawn as well, so that its owner sees whether lorries will reach it.
                var isLinked = Trace(roads, side.BasePoint, outpost.Point, closed, use);
                if (isLinked != outpost.IsLinked && outpost.IsDone) Tell(side.Player, isLinked ? News.RoadFree : News.RoadCut, outpost.Centre);
                outpost.IsLinked = isLinked;
            }
            // The same picture stays the same object, so that nothing has to be sent again.
            if (!use.AsSpan().SequenceEqual(side.Roads)) side.Roads = use;
        }
    }

    /// <summary>Calls back with every point of the road that lies on the bridge between its banks, or right before the gap.</summary>
    private void CloseSpan(Bridge bridge, Action<int> close) =>
        Roads.Near(bridge.Centre, MathF.Max(bridge.Width, bridge.Depth) / 2f, point => { if (bridge.DistanceToSpan(Roads.Points[point]) < Lorries.Half.X) close(point); });

    /// <summary>A bridge goes up. The lorries on it are lost, and those that were about to drive onto it look for another way.</summary>
    public void LoseBridge(Bridge bridge)
    {
        var gone = new HashSet<int>();
        CloseSpan(bridge, point => gone.Add(point));
        foreach (var truck in Trucks.Where(truck => !truck.IsWreck))
        {
            if (bridge.DistanceToSpan(truck.Position) < Lorries.Half.X / 2)
            {
                truck.Wreck(0);
                Sides[truck.Player].LorriesLost++;
                Tell(truck.Player, News.TruckWrecked, truck.Position);
            }
            else if (gone.Contains(truck.Next) && !gone.Contains(truck.Point)) truck.Next = -1;
        }
        foreach (var side in Sides) Tell(side.Player, News.BridgeBlown, bridge.Centre);
        _roadsAreDue = true;
    }

    public void WinBridge(Bridge bridge, int player)
    {
        Tell(player, News.BridgeMended, bridge.Centre);
        _roadsAreDue = true;
    }

    /// <summary>
    /// Marks the way between two points as in use when it is free. Otherwise marks where the
    /// shortest way is closed, and says so.
    /// </summary>
    private static bool Trace(SupplyRoads roads, int from, int to, bool[] closed, byte[] use)
    {
        var ways = roads.WaysFrom(from, closed);
        if (ways[to] >= 0)
        {
            for (var point = to; ; point = ways[point])
            {
                use[point] = 1;
                if (point == from) return true;
            }
        }
        ways = roads.WaysFrom(from);
        if (ways[to] < 0) return false;
        for (var point = to; ; point = ways[point])
        {
            if (closed[point]) use[point] = 2;
            if (point == from) return false;
        }
    }

    /// <summary>Buildings grow while engineers stand at them who are not being shot at.</summary>
    private void Build()
    {
        Working.Clear();
        foreach (var structure in Structures)
        {
            if (structure.IsDone) continue;
            var crew = 0;
            Squad? builders = null;
            foreach (var squad in _world.Squads)
            {
                if (squad.Player != structure.Player || squad.Type != SquadType.Engineer || squad.IsUnderFire(5)) continue;
                // Buildings stand close together: nobody works on two of them at once.
                if (squad.Site != structure.Id && IsAtWork(squad)) continue;
                var workers = squad.Fit.Count(member =>
                    member.Velocity.LengthSquared() < 0.25f && structure.DistanceTo(member.Position) <= Rules.WorkRange);
                if (workers == 0) continue;
                crew += workers;
                builders = squad;
                Working.Add(squad.Id);
            }
            if (builders is null) continue;

            var seconds = Rules.Structures[structure.Kind].Seconds;
            structure.Built = MathF.Min(1, structure.Built + Step / seconds * Math.Min(crew, Rules.FullCrew) / Rules.FullCrew);
            Shape(structure);
            if (!structure.IsDone) continue;
            Tell(structure.Player, structure.HasStood ? News.Repaired : News.Built, structure.Centre);
            _world.Report(builders, structure.HasStood ? $"{NameOf(structure.Kind)} ist repariert." : $"{NameOf(structure.Kind)} steht.");
            structure.HasStood = true;
            _roadsAreDue = true;
        }
    }

    /// <summary>
    /// New squads come up the own road. They set out only while it is free and step out of the
    /// building once there is room for them in the strength of the side.
    /// </summary>
    private void Train(Simulation simulation)
    {
        var middle = new Vector2(_world.Map.Width, _world.Map.Depth) / 2;
        foreach (var structure in Structures.ToArray())
        {
            if (!structure.Serves || !structure.Orders.TryPeek(out var type)) continue;
            var side = Sides[structure.Player];
            if (side.IsCutOff) continue;
            if (side.IsBaseLinked) structure.Trained = MathF.Min(1, structure.Trained + Step / Rules.Squads[type].Seconds);
            var size = Balance.Default.Squads[type].Size;
            if (structure.Trained < 1 || side.Men + size > side.MenLimit) continue;

            structure.Orders.Dequeue();
            structure.Trained = 0;
            var rally = structure.Outside(middle, RallyDistance);
            simulation.AddSquad(side.Player, type, rally, Formations.Facing(middle - rally));
            side.Men += size;
            Tell(side.Player, News.SquadReady, rally);
        }
    }

    private void Provide(Side side)
    {
        side.Men = _world.Soldiers.Count(soldier => soldier.Squad.Player == side.Player && soldier.Condition.IsAlive && soldier.Captor < 0);
        var linked = Sites.Where(site => site.Owner == side.Player && site.IsLinked).ToList();
        side.Inflow = Force.Supply * side.Share * ((side.IsBaseLinked ? Rules.BaseInflow : 0) + linked.Sum(site => Rules.SiteInflow[site.Kind]));
        side.MenLimit = Math.Min(Rules.MostMen, (Defence is null ? Force.StartMen : Balance.Default.Defence.StartMen) + Force.MenPerSite * linked.Count);
    }

    /// <summary>
    /// Supply comes by lorry: from the edge of the map and from every site that a road links to the
    /// base. It counts when the lorry has arrived. An enemy who stands at a lorry stops it, and
    /// takes its load when nobody defends it. A lorry that has unloaded drives back to the edge
    /// of the map and leaves there, so none appears or is gone in the middle of the map. On its
    /// way back it first takes a load from the base to an outpost that needs one.
    /// </summary>
    private void Haul(Simulation simulation)
    {
        var roads = Roads;
        foreach (var side in Sides.Where(side => side is { HasBase: true, IsCutOff: false }))
        {
            if (roads.Points.Count == 0)
            {
                // Without roads nothing can drive, so supply simply arrives, and new men with it.
                side.Supply += side.Inflow / 60 * Step;
                side.Loading += Step;
                if (side.Loading < Rules.TruckSeconds) continue;
                side.Loading -= Rules.TruckSeconds;
                Reinforce(simulation, side, side.Base, MenPerLorry);
                continue;
            }
            side.Loading = side.IsBaseLinked ? side.Loading + Step : 0;
            if (side.Loading >= Rules.TruckSeconds)
            {
                side.Loading -= Rules.TruckSeconds;
                // Where the road comes in at the base itself, there is no way to drive.
                if (!Send(side, side.Entry, Rules.BaseInflow)) Reinforce(simulation, side, side.Base, MenPerLorry);
            }
            // The base unloads one lorry at a time. With many sites each sends one less often and with more on it, or they would queue up on the roads.
            var pause = Rules.TruckSeconds * MathF.Max(1, (float)Sites.Count(site => site.Owner == side.Player && site.IsLinked) / Rules.TruckSites);
            foreach (var site in Sites)
            {
                if (site.Owner != side.Player) continue;
                site.Loading = site.IsLinked ? site.Loading + Step : 0;
                if (site.Loading < pause || IsTaken(site.Point)) continue;
                Send(side, site.Point, Rules.SiteInflow[site.Kind], site.Loading);
                site.Loading = 0;
            }
        }
        foreach (var truck in Trucks.Where(truck => !truck.IsWreck).ToArray()) Drive(simulation, truck, roads);

        // Two lorries on one spot hold each other up.
        bool IsTaken(int point) => point >= 0 && Trucks.Exists(truck => !truck.IsWreck && Vector2.Distance(truck.Position, roads.Points[point]) < 3 * Lorries.Half.X);
    }

    /// <summary>
    /// A lorry with what came in at the usual rate per minute since the last one, or in so many seconds, the more for a larger force. One from the
    /// edge of the map has room for new men as well. False when there is no way to drive, so
    /// that the load is simply there.
    /// </summary>
    private bool Send(Side side, int from, float perMinute, float? seconds = null)
    {
        var load = perMinute * Force.Supply * side.Share * (seconds ?? Rules.TruckSeconds) / 60;
        if (from < 0 || from == side.BasePoint)
        {
            side.Supply += load;
            return false;
        }
        Trucks.Add(new Truck(_trucksSent++, side.Player, from, Roads.Points[from], load) { Seats = from == side.Entry ? MenPerLorry : 0 });
        return true;
    }

    private void Drive(Simulation simulation, Truck truck, SupplyRoads roads)
    {
        var side = Sides[truck.Player];
        int foes = 0, guards = 0;
        foreach (var soldier in _world.Soldiers)
        {
            if (!soldier.Condition.HoldsGround || Vector2.Distance(soldier.Position, truck.Position) > Rules.AmbushRange) continue;
            if (soldier.Squad.Player == truck.Player) guards++;
            else foes++;
        }
        truck.IsHeld = foes > 0;
        truck.HeldSeconds = foes > 0 && guards == 0 ? truck.HeldSeconds + Step : 0;
        if (truck.HeldSeconds >= Rules.AmbushSeconds)
        {
            Sides[truck.Player].LorriesLost++;
            // An empty one is taken as well, but there is nothing on it to tell of.
            if (!truck.IsEmpty)
            {
                Sides[1 - truck.Player].Supply += truck.Load;
                Tell(truck.Player, News.TruckLost, truck.Position);
                Tell(1 - truck.Player, News.TruckTaken, truck.Position);
            }
            Trucks.Remove(truck);
            return;
        }
        if (truck.IsHeld) return;
        if (truck.Unloading > 0)
        {
            truck.Unloading -= Step;
            return;
        }

        if (truck.IsAtBase)
        {
            truck.IsAtBase = false;
            LoadFor(truck, side);
        }
        // An outpost that is gone gets nothing any more. What was meant for it goes back to the base.
        var outpost = truck.Outpost < 0 ? null : Structures.FirstOrDefault(structure => structure.Id == truck.Outpost);
        if (outpost is null) truck.Outpost = -1;

        // It is on its way with a load, or to an outpost where men are waited for. Otherwise it drives home.
        var isBound = !truck.IsEmpty || outpost is not null;
        var ways = !isBound ? side.ToEntry : outpost?.WaysHere ?? side.ToBase;
        var offset = truck.Offset;
        var left = _world.Lorries.Steer(truck, RoadAhead(truck, roads, ways)) * Step;
        var swing = truck.Offset - offset;
        var full = left;
        // From here on it is the place on the road that counts.
        truck.Position -= offset;
        Follow();
        truck.Position += truck.Offset;
        // It turns its front to where it goes.
        if (swing != Vector2.Zero) truck.Facing += MathF.Atan2(Vector2.Dot(swing, Formations.Right(truck.Facing)), full);
        return;

        void Follow()
        {
            while (left > 0)
            {
                if (truck.Next < 0)
                {
                    if (isBound && truck.Point == (outpost?.Point ?? side.BasePoint))
                    {
                        if (outpost is null)
                        {
                            side.Supply += truck.Load;
                            truck.IsAtBase = true;
                        }
                        else
                        {
                            // What does not fit into the outpost any more stays with the side.
                            var room = MathF.Max(0, Rules.Outpost.Stock - outpost.Stock);
                            outpost.Stock += MathF.Min(room, truck.Load);
                            side.Supply += MathF.Max(0, truck.Load - room);
                        }
                        (truck.Load, truck.Outpost) = (0, -1);
                        truck.Unloading = Rules.UnloadSeconds;
                        truck.Seats -= Reinforce(simulation, side, outpost ?? side.Base, truck.Seats, truck.Position);
                        return;
                    }
                    if (!isBound && (truck.Point == side.Entry || side.Entry < 0))
                    {
                        Trucks.Remove(truck);
                        return;
                    }
                    // Where the road is closed it waits for it to open again or for another way.
                    var next = truck.Point < ways.Length ? ways[truck.Point] : -1;
                    if (next < 0 || next == truck.Point) return;
                    truck.Next = next;
                }
                var goal = roads.Points[truck.Next];
                var distance = Vector2.Distance(truck.Position, goal);
                if (distance > 0.01f) truck.Facing = Formations.Facing(goal - truck.Position);
                if (distance > left)
                {
                    truck.Position += (goal - truck.Position) / distance * left;
                    return;
                }
                (truck.Position, truck.Point, truck.Next) = (goal, truck.Next, -1);
                left -= distance;
            }
        }
    }

    /// <summary>The middle of the road in front of a lorry, as far as its driver looks.</summary>
    private static List<(Vector2 Place, float Facing)> RoadAhead(Truck truck, SupplyRoads roads, int[] ways)
    {
        var place = truck.Position - truck.Offset;
        var next = truck.Next >= 0 ? truck.Next : After(truck.Point);
        List<(Vector2 Place, float Facing)> road = [];
        for (var metres = 0f; metres < Lorries.LookMetres && next >= 0; metres += Lorries.LookStep)
        {
            var left = metres == 0 ? 0 : Lorries.LookStep;
            while (next >= 0 && Vector2.Distance(place, roads.Points[next]) <= left + 0.01f)
            {
                left = MathF.Max(0, left - Vector2.Distance(place, roads.Points[next]));
                (place, next) = (roads.Points[next], After(next));
            }
            if (next < 0) break;
            var facing = Formations.Facing(roads.Points[next] - place);
            place += Formations.Direction(facing) * left;
            road.Add((place, facing));
        }
        return road;

        int After(int point) => point < ways.Length && ways[point] is var after && after != point ? after : -1;
    }

    /// <summary>The middle of all supply roads around the place, a step apart, and their direction there.</summary>
    internal List<(Vector2 Place, float Facing)> RoadAround(Vector2 place, float range)
    {
        const float longest = 12;
        List<(Vector2 Place, float Facing)> road = [];
        var near = new HashSet<int>();
        Roads.Near(place, range + longest, point => near.Add(point));
        foreach (var (from, to) in Roads.Stretches)
        {
            if (!near.Contains(from) && !near.Contains(to)) continue;
            Vector2 start = Roads.Points[from], way = Roads.Points[to] - start;
            var length = way.Length();
            for (var metres = 0f; metres <= length; metres += Lorries.LookStep)
                if (start + way / MathF.Max(length, 0.01f) * metres is var spot && Vector2.Distance(spot, place) <= range) road.Add((spot, Formations.Facing(way)));
        }
        return road;
    }

    /// <summary>True at the own base, in own places with an open road to it, and at own outposts that have something in stock.</summary>
    public bool IsSupplied(int player, Vector2 place) => IsAtHome(player, place) || StockAt(player, place, 0.01f) is not null;

    /// <summary>The middles of all places where the player gets ammunition now.</summary>
    public IEnumerable<Vector2> Depots(int player)
    {
        if (Sides[player].HasBase && Sides[player].Supply >= Rules.MagazineCost) yield return Sides[player].Base.Centre;
        foreach (var site in Sites.Where(site => site.Owner == player && site.IsLinked && Sides[player].Supply >= Rules.MagazineCost)) yield return site.Position;
        foreach (var outpost in Structures.Where(place => place.Kind == StructureKind.Outpost && place.Player == player && place.IsDone && place.Stock >= 1)) yield return outpost.Centre;
    }

    private bool IsAtHome(int player, Vector2 place) => (Sides[player].HasBase && Sides[player].Base.DistanceTo(place) <= Rules.RefillRange) || Sites.Exists(site =>
        site.Owner == player && site.IsLinked && Vector2.Distance(site.Position, place) <= site.Radius + Rules.RefillRange);

    /// <summary>The nearest finished outpost of the player around the place that has at least so much in stock.</summary>
    private Structure? StockAt(int player, Vector2 place, float least) => Structures
        .Where(structure => structure.Kind == StructureKind.Outpost && structure.Player == player && structure.IsDone && structure.Stock >= least
            && structure.DistanceTo(place) <= Rules.Outpost.Range)
        .MinBy(structure => structure.DistanceTo(place));

    /// <summary>
    /// Pays for something that is handed out at the place. At the base and in the sites it comes
    /// from the supply of the side, at an outpost from what lorries have brought there. False
    /// when the place is not supplied or there is not enough.
    /// </summary>
    public bool Draw(int player, Vector2 place, float cost)
    {
        var side = Sides[player];
        // An outpost in a place of one's own gives from its stock only what the side cannot.
        if (IsAtHome(player, place) && side.Supply >= cost)
        {
            side.Supply -= cost;
            return true;
        }
        if (StockAt(player, place, cost) is not { } outpost) return false;
        var wasLeft = outpost.Stock >= 1;
        outpost.Stock -= cost;
        if (wasLeft && outpost.Stock < 1) Tell(player, News.OutpostEmpty, outpost.Centre);
        return true;
    }

    /// <summary>
    /// Whoever carries a launcher or a mortar gets new rounds for supply, one after the other, and
    /// everybody on foot gets magazines for what he has fired.
    /// </summary>
    private void Refill()
    {
        var magazineTicks = World.Ticks(Rules.MagazineSeconds);
        // He is still busy with one magazine when the next one comes.
        var refillTicks = magazineTicks + World.Ticks(1);
        foreach (var soldier in _world.Soldiers)
        {
            if (!soldier.Condition.IsConscious) continue;
            if (soldier.Vehicle is null && (_world.Tick + soldier.Id) % magazineTicks == 0 && soldier.Weapon.SpareMagazines < soldier.Weapon.Values.SpareMagazines
                && Draw(soldier.Squad.Player, soldier.Position, Rules.MagazineCost))
            {
                soldier.Weapon.Receive();
                soldier.RefillsUntil = _world.Tick + refillTicks;
            }
            if (soldier.Gear is not { } gear || gear.Left >= gear.Values.Supply || _world.Tick < gear.RefillFrom) continue;
            if (!Draw(soldier.Squad.Player, soldier.Position, gear.Values.Cost)) continue;
            gear.Left++;
            soldier.RefillsUntil = _world.Tick + refillTicks;
            gear.RefillFrom = _world.Tick + World.Ticks(gear.Values.RefillSeconds);
        }
    }

    /// <summary>
    /// A lorry that has unloaded at the base takes supply along for the outpost that has the least,
    /// counting what is on its way there. The side keeps a reserve at home for its squads.
    /// </summary>
    private void LoadFor(Truck truck, Side side)
    {
        float Coming(Structure outpost) => outpost.Stock + Trucks.Where(other => other.Outpost == outpost.Id).Sum(other => other.Load);
        var outposts = Structures
            .Where(structure => structure.Kind == StructureKind.Outpost && structure.Player == side.Player && structure.IsDone && structure.IsLinked)
            .ToList();
        // Men it still has aboard go to the outpost where most are waited for, unless a lorry is on its way there with them already.
        var waiting = truck.Seats == 0 || side.Men >= side.MenLimit ? null : outposts
            .Where(outpost => outpost.Wanted > Trucks.Where(other => other.Outpost == outpost.Id).Sum(other => other.Seats))
            .MaxBy(outpost => outpost.Wanted);
        var neediest = waiting ?? outposts.MinBy(Coming);
        if (neediest is null) return;
        var load = MathF.Min(MathF.Min(Rules.Outpost.Load, Rules.Outpost.Stock - Coming(neediest)), side.Supply - Rules.Outpost.Reserve);
        if (load >= 1)
        {
            side.Supply -= load;
            truck.Load = load;
        }
        else if (waiting is null) return;
        truck.Outpost = neediest.Id;
    }

    /// <summary>The range around the base or an outpost in which squads get new men.</summary>
    /// <summary>True where new men come for a squad that waits: at the base and at every outpost that still serves.</summary>
    internal bool TakesInMenAt(int player, Vector2 place) => Structures.Exists(structure => structure.Player == player
        && structure is { Kind: StructureKind.Base or StructureKind.Outpost, Serves: true } && structure.DistanceTo(place) <= MusterRange(structure));

    private float MusterRange(Structure place) => place.Kind == StructureKind.Outpost ? Rules.Outpost.Range : Rules.RefillRange;

    private static int Missing(Squad squad) =>
        Balance.Default.Squads[squad.Type].Size - squad.Members.Count(member => member.Condition.IsAlive);

    /// <summary>
    /// The squads on foot that stand at the base or the outpost and have lost men. Crews of
    /// vehicles are not among them: their place is in the vehicle, and that does not come by lorry.
    /// </summary>
    private IEnumerable<Squad> Waiting(Structure place)
    {
        var range = MusterRange(place);
        return _world.Squads.Where(squad => squad.Player == place.Player && Balance.Default.Squads[squad.Type].Vehicle is null && Missing(squad) > 0
            && squad.Members.Any(member => member is { IsAway: false, Vehicle: null, Condition.IsConscious: true } && place.DistanceTo(member.Position) <= range));
    }

    /// <summary>Counts once a second how many men are waited for at the base and at every outpost, for lorries and for the display.</summary>
    private void Muster()
    {
        foreach (var structure in Structures)
        {
            if (structure.Kind is not (StructureKind.Base or StructureKind.Outpost)) continue;
            structure.Wanted = structure.Serves ? Waiting(structure).Sum(Missing) : 0;
        }
    }

    /// <summary>
    /// New men get off at the base or an outpost, for the squads that wait there, the weakest
    /// first. Each of them costs supply, at an outpost out of its stock, and the side cannot have
    /// more men than it can keep. Returns how many got off.
    /// </summary>
    private int Reinforce(Simulation simulation, Side side, Structure? place, int seats, Vector2? from = null)
    {
        // A side without a base, as the attackers of a defence, has nowhere to get them.
        if (place is not { Serves: true }) return 0;
        var middle = new Vector2(_world.Map.Width, _world.Map.Depth) / 2;
        var arrived = 0;
        while (arrived < seats && side.Men < side.MenLimit)
        {
            var squad = Waiting(place).MaxBy(Missing);
            if (squad is null || !Draw(side.Player, place.Centre, Rules.Squads[squad.Type].Replacement)) break;
            simulation.Join(squad, from ?? place.Outside(middle, RallyDistance));
            side.Men++;
            arrived++;
        }
        if (arrived > 0) Tell(side.Player, News.MenArrived, from ?? place.Centre);
        place.Wanted = Math.Max(0, place.Wanted - arrived);
        return arrived;
    }

    /// <summary>
    /// An outpost has no walls to hold. An enemy who stands at it on foot, with none of its own
    /// men around, takes it after a while, with all that is stored in it.
    /// </summary>
    private void Guard()
    {
        foreach (var outpost in Structures.Where(structure => structure.Kind == StructureKind.Outpost).ToArray())
        {
            int foes = 0, guards = 0;
            foreach (var soldier in _world.Soldiers)
            {
                if (!soldier.Condition.IsConscious) continue;
                var distance = outpost.DistanceTo(soldier.Position);
                if (soldier.Squad.Player == outpost.Player) guards += distance <= Rules.Outpost.Range ? 1 : 0;
                else if (soldier.Vehicle is null && distance <= Rules.Outpost.FallRange) foes++;
            }
            outpost.HeldSeconds = foes > 0 && guards == 0 ? outpost.HeldSeconds + 1 : 0;
            if (outpost.HeldSeconds < Rules.Outpost.FallSeconds) continue;
            Sides[1 - outpost.Player].Supply += outpost.Stock;
            Remove(outpost);
            Tell(outpost.Player, News.OutpostLost, outpost.Centre);
            Tell(1 - outpost.Player, News.OutpostTaken, outpost.Centre);
        }
    }

    /// <summary>A vehicle that stands at a supplied place gets new magazines, and its hull is mended bit by bit.</summary>
    private void Service()
    {
        foreach (var vehicle in _world.Vehicles.All)
        {
            var weapon = vehicle.Commander.Weapon;
            var needsRounds = weapon.SpareMagazines < vehicle.Values.SpareMagazines && _world.Tick >= vehicle.RefillFrom;
            if (vehicle.IsWreck || vehicle.Speed != 0 || (!needsRounds && vehicle.Damage <= 0)) continue;
            var player = vehicle.Squad.Player;
            if (needsRounds && Draw(player, vehicle.Position, vehicle.Values.MagazineCost))
            {
                weapon.SpareMagazines++;
                vehicle.RefillFrom = _world.Tick + World.Ticks(vehicle.Values.MagazineSeconds);
            }
            // Nobody works on it while it is shot at.
            var share = MathF.Min(vehicle.Damage, 1 / (vehicle.Values.RepairSeconds * Simulation.TicksPerSecond));
            if (share <= 0 || vehicle.Squad.IsUnderFire(5) || !Draw(player, vehicle.Position, share * vehicle.Values.RepairCost)) continue;
            vehicle.Damage -= share;
        }
    }

    /// <summary>A lorry this close to an explosion burns out with its load.</summary>
    public void HitLorries(Vector2 place, Explosive explosive)
    {
        var within = Balance.Default.Destruction.Charges[explosive].WrecksLorry;
        foreach (var truck in Trucks.Where(truck => !truck.IsWreck && Vector2.Distance(truck.Position, place) < within))
        {
            truck.Wreck(WreckMetres);
            Sides[truck.Player].LorriesLost++;
            Tell(truck.Player, News.TruckWrecked, truck.Position);
        }
    }

    /// <summary>
    /// Where the lorries of the enemy that the player has in view will be when something fired at
    /// them from the place arrives. The nearest comes first.
    /// </summary>
    public IEnumerable<Vector2> LorriesSeenBy(int player, float secondsPerMetre, Vector2 from, float delay) =>
        Trucks.Where(truck => !truck.IsWreck && truck.Player != player && IsSeen(truck, player))
            .OrderBy(truck => Vector2.Distance(truck.Position, from))
            .Select(truck => truck.IsHeld || truck.Next < 0 ? truck.Position : truck.Position
                + Formations.Direction(truck.Facing) * Rules.TruckSpeed * (delay + secondsPerMetre * Vector2.Distance(truck.Position, from)));

    private void Judge()
    {
        foreach (var side in Sides.Where(side => side.HasBase))
        {
            int attackers = 0, defenders = 0;
            foreach (var soldier in _world.Soldiers)
            {
                if (!soldier.Condition.HoldsGround || side.Base.DistanceTo(soldier.Position) > Rules.BaseRadius) continue;
                if (soldier.Squad.Player == side.Player) defenders++;
                else if (soldier.Vehicle is null) attackers++;
            }
            if (attackers > 0 && defenders == 0)
            {
                if (side.FallSeconds == 0) Tell(side.Player, News.BaseAttacked, side.Base.Centre);
                side.FallSeconds = MathF.Min(Victory.BaseSeconds, side.FallSeconds + Step);
            }
            else if (attackers == 0 && side.IsCutOff)
            {
                // A base that was lost stays so until somebody comes back for it.
                if (defenders > 0) (side.IsCutOff, side.FallSeconds) = (false, 0);
            }
            else if (attackers == 0)
            {
                side.FallSeconds = MathF.Max(0, side.FallSeconds - Step);
            }
            if (side.FallSeconds < Victory.BaseSeconds) continue;
            if (Victory.Goal == VictoryGoal.LastMan) side.IsCutOff = true;
            else if (Victory.Goal != VictoryGoal.Endless) End(1 - side.Player, Ending.BaseTaken);
        }
        if (Winner >= 0 || Defence is not null) return;

        foreach (var side in Sides)
            if (side.IsCutOff && _world.Soldiers.Count(man => man.Squad.Player == side.Player && man.Condition.HoldsGround) <= Rules.LastMen)
                End(1 - side.Player, Ending.WipedOut);

        var lead = Count(0) - Count(1);
        if (lead == 0) return;
        var (ahead, behind) = lead > 0 ? (Sides[0], Sides[1]) : (Sides[1], Sides[0]);
        if (Victory.Goal == VictoryGoal.BaseOrSupport)
        {
            // Half of all sites more than the other side is as bad as it gets, on a map with few sites as on one with many.
            var step = Rules.Support * MathF.Min(1, 2f * Math.Abs(lead) / Sites.Count) * Step / (60 * Victory.SupportMinutes);
            behind.Support = MathF.Max(0, behind.Support - step);
            ahead.Support = MathF.Min(Rules.Support, ahead.Support + step * Rules.SupportRegain);
            if (behind.Support <= 0) End(ahead.Player, Ending.SupportLost);
        }
        if (Victory.LimitMinutes > 0 && _world.Tick >= Victory.LimitMinutes * 60 * Simulation.TicksPerSecond) End(ahead.Player, Ending.TimeUp);

        int Count(int player) => Sites.Count(site => site.Owner == player && site.IsLinked);
    }

    /// <summary>The players want to go on fighting although it is decided. Then it is over when they leave.</summary>
    private bool PlayOn()
    {
        if (Winner < 0 || Defence is not null) return false;
        (Winner, Ending, Result) = (-1, Ending.None, null);
        Victory = Victory with { Goal = VictoryGoal.Endless, LimitMinutes = 0 };
        foreach (var side in Sides) side.IsCutOff = false;
        return true;
    }

    private void End(int winner, Ending ending)
    {
        if (Winner >= 0) return;
        (Winner, Ending) = (winner, ending);
        Result = new OperationResult(_world.Tick, [.. Sides.Select(Sum)]);
    }

    private SideResult Sum(Side side)
    {
        var men = _world.Soldiers.Where(man => man.Squad.Player == side.Player).ToList();
        return new SideResult(
            _world.Squads.Count(squad => squad.Player == side.Player), men.Count,
            men.Count(man => man.Condition.Wound >= Wound.Critical || man.Captor >= 0), men.Count(man => !man.Condition.IsAlive),
            _world.Vehicles.All.Count(vehicle => vehicle.IsWreck && vehicle.Squad.Player == side.Player), side.LorriesLost,
            Sites.Count(site => site.Owner == side.Player && site.IsLinked), men.Count(man => man.Captor >= 0));
    }

    private void Tell(int player, News news, Vector2 place) => _world.Events.Add(new NewsEvent(player, news, place));

    private static string NameOf(SiteKind kind) => kind switch
    {
        SiteKind.Farm => "Hof",
        SiteKind.Village => "Dorf",
        _ => "Stadt",
    };

    private static string NameOf(StructureKind kind) => kind switch
    {
        StructureKind.Barracks => "Baracke",
        StructureKind.Armoury => "Waffenkammer",
        StructureKind.AidStation => "Sanitätszelt",
        StructureKind.Outpost => "Vorposten",
        _ => "Stützpunkt",
    };
}
