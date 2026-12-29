using System.Numerics;

namespace Bounding.Sim;

public enum SkirmishKind : byte
{
    /// <summary>One side crosses the area by bounds and meets nobody.</summary>
    Patrol,

    /// <summary>Both sides advance and run into each other.</summary>
    Encounter,

    /// <summary>One side holds a position that the other attacks.</summary>
    Attack,
}

/// <summary>
/// A small engagement that plays itself: a random map and a piece of it, random squads and one of
/// several situations, all drawn from the seed. For watching, not for playing.
/// </summary>
public sealed class Skirmish
{
    private const float MapMargin = 116;

    /// <summary>A piece of land with a house this near is more to look at than bare fields.</summary>
    private const float NearHouse = 30;
    private const int PlacesToTry = 12;

    private const float SquadSpacing = 16;
    private const float BoundLength = 14;
    private const int TicksPerBound = 7 * Simulation.TicksPerSecond;
    private const int LongestTicks = 100 * Simulation.TicksPerSecond;
    private const int TicksAfterDecision = 12 * Simulation.TicksPerSecond;

    private static readonly SquadType[] Types = [SquadType.Rifle, SquadType.MachineGun, SquadType.Rifle, SquadType.Engineer];

    private readonly List<Advance> _advances = [];
    private int _decidedAt = -1;

    /// <param name="ground">The map to fight on. Without one a new one is made, which takes a moment.</param>
    public Skirmish(uint seed, GameMap? ground = null)
    {
        var random = new RandomStream(seed, 0);
        var map = ground ?? CreateMap(random);
        Simulation = new Simulation(map, seed);
        Kind = (SkirmishKind)Pick(random, 5) switch
        {
            SkirmishKind.Patrol => SkirmishKind.Patrol,
            SkirmishKind.Encounter => SkirmishKind.Encounter,
            _ => SkirmishKind.Attack,
        };
        for (var i = 0; i < PlacesToTry; i++)
        {
            Centre = new Vector2(
                MapMargin + random.Next() * (map.Width - 2 * MapMargin), MapMargin + random.Next() * (map.Depth - 2 * MapMargin));
            if (map.Buildings.Any(house => Vector2.Distance(new(house.X + house.Width / 2f, house.Z + house.Depth / 2f), Centre) < NearHouse)) break;
        }
        var facing = random.Next() * MathF.Tau;

        switch (Kind)
        {
            case SkirmishKind.Patrol:
                Deploy(0, facing, distance: 40, squads: 3, goal: 36, random);
                break;
            case SkirmishKind.Encounter:
                Deploy(0, facing, distance: 40, squads: 2, goal: 8, random);
                Deploy(1, facing + MathF.PI, distance: 40, squads: 2, goal: 8, random);
                break;
            default:
                Deploy(0, facing, distance: 40, squads: 3, goal: 16, random);
                Deploy(1, facing + MathF.PI, distance: 14, squads: 1 + Pick(random, 2), goal: null, random);
                break;
        }
    }

    public SkirmishKind Kind { get; }
    public Simulation Simulation { get; }

    /// <summary>The middle of what happens.</summary>
    public Vector2 Centre { get; }

    /// <summary>True when there is nothing more to see.</summary>
    public bool IsOver => Simulation.Tick >= LongestTicks || (_decidedAt >= 0 && Simulation.Tick >= _decidedAt + TicksAfterDecision);

    public void Step()
    {
        foreach (var advance in _advances) advance.Lead(Simulation);
        Simulation.Step();
        if (_decidedAt < 0 && IsDecided()) _decidedAt = Simulation.Tick;
    }

    /// <summary>A map so large that the piece around the battle never reaches beyond its border. A river would keep the sides apart.</summary>
    private static GameMap CreateMap(RandomStream random)
    {
        var (towns, villages) = Pick(random, 4) switch { 0 => (0, 0), 1 => (0, 1), 2 => (0, 3), _ => (1, 0) };
        // Six places in all: what is no town or village is a farm.
        return MapGenerator.Create(new MapSettings(
            MapSize.Medium, (Relief)Pick(random, 3), towns, villages, Farms: 6 - towns - villages, Rivers: 0, Streams: Pick(random, 3),
            Woods: 3 + Pick(random, 8), WoodSize.Medium, (Amount)(1 + Pick(random, 3)), (Amount)(1 + Pick(random, 3)), (uint)Pick(random, int.MaxValue)));
    }

    private static int Pick(RandomStream random, int count) => Math.Min((int)(random.Next() * count), count - 1);

    /// <summary>Lines up squads side by side; with a goal they set out for it, without one they hold.</summary>
    private void Deploy(int player, float facing, float distance, int squads, float? goal, RandomStream random)
    {
        var forward = Formations.Direction(facing);
        var right = Formations.Right(facing);
        var first = Pick(random, Types.Length);
        for (var i = 0; i < squads; i++)
        {
            var lane = Centre + right * ((i - (squads - 1) / 2f) * SquadSpacing);
            var squad = Simulation.AddSquad(player, Types[(first + i) % Types.Length], lane - forward * distance, facing);
            if (goal is { } metres) _advances.Add(new Advance(squad, lane, facing, -distance, metres, i));
            else Simulation.Submit(player, new MoveCommand([squad.Id], new Order(lane - forward * distance, facing, Formation.Line)));
        }
    }

    private bool IsDecided()
    {
        if (Kind == SkirmishKind.Patrol) return _advances.TrueForAll(advance => advance.HasArrived);
        var sides = Simulation.Squads.GroupBy(squad => squad.Player);
        return sides.Any(side => !side.Any(squad => squad.Fit.Any(man => man.Condition.Spirit != Spirit.Broken)));
    }

    /// <summary>Leads one squad to its goal bound by bound, taking turns with its neighbours.</summary>
    private sealed class Advance(Squad squad, Vector2 lane, float facing, float start, float goal, int turn)
    {
        private float _reached = start;

        public bool HasArrived => _reached >= goal;

        public void Lead(Simulation simulation)
        {
            if (HasArrived || simulation.Tick % (2 * TicksPerBound) != turn % 2 * TicksPerBound) return;
            _reached = MathF.Min(_reached + 2 * BoundLength, goal);
            var target = lane + Formations.Direction(facing) * _reached;
            simulation.Submit(squad.Player, new MoveCommand([squad.Id], new Order(target, facing, Formation.Line, Approach.Fast)));
        }
    }
}

/// <summary>Shows a skirmish like a match: both sides, and nobody can be led.</summary>
public sealed class SkirmishSession : IGameSession
{
    private readonly Skirmish _skirmish;
    private double _waiting;

    public SkirmishSession(Skirmish skirmish)
    {
        _skirmish = skirmish;
        skirmish.Simulation.ShowsAll = true;
        Previous = Current = skirmish.Simulation.TakePicture(Player);
    }

    public event Action<Snapshot>? Ticked;

    public int Player => 0;
    public GameMap Map => _skirmish.Simulation.Map;
    public Snapshot Previous { get; private set; }
    public Snapshot Current { get; private set; }
    public float Blend => Math.Clamp((float)(_waiting / Simulation.TickSeconds), 0, 1);
    public bool CanCommand => false;
    public bool SeesAll => true;

    public void Send(Command command)
    {
    }

    /// <summary>After a long halt it goes on from where it was instead of catching up.</summary>
    public void Advance(double seconds)
    {
        const int mostAtOnce = 4;
        _waiting = Math.Min(_waiting + seconds, mostAtOnce * Simulation.TickSeconds);
        while (_waiting >= Simulation.TickSeconds)
        {
            _waiting -= Simulation.TickSeconds;
            _skirmish.Step();
            (Previous, Current) = (Current, _skirmish.Simulation.TakePicture(Player));
            Ticked?.Invoke(Current);
        }
    }
}
