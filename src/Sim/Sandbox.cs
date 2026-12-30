using System.Numerics;

namespace Bounding.Sim;

/// <summary>What the computer does with a side on the practice ground.</summary>
public enum SandboxStance : byte
{
    /// <summary>It looks for the enemy and goes for him.</summary>
    Attack,

    /// <summary>Everybody stays where he was put and fights from there.</summary>
    Hold,
}

/// <summary>A squad as the player has put it on the map. The key stays the same while he moves and turns it.</summary>
public sealed record SandboxSquad(int Key, int Player, SquadType Type, Vector2 Place, float Facing);

/// <summary>A trench, an obstacle or the like that already stands when the match begins.</summary>
/// <param name="Path">The line it follows, bends and all.</param>
/// <param name="HasCoveredWay">A position: behind the trench a covered way leads back.</param>
public sealed record SandboxWork(int Key, int Player, WorkKind Kind, Vector2[] Path, float Facing, bool HasCoveredWay = false)
{
    /// <summary>For how many men the usual length is, as nobody in particular digs here.</summary>
    public const int UsualMen = 8;

    /// <summary>How many men the holes along a line are for, as far apart as they stand in the field.</summary>
    public static int MenAlong(IReadOnlyList<Vector2> path) => (int)MathF.Round(WorkLayout.Length(path) / Balance.Default.Formations.LineSpacing) + 1;

    /// <summary>The whole of it that much farther on.</summary>
    public SandboxWork Move(Vector2 by) => this with { Path = [.. Path.Select(place => place + by)] };

    /// <summary>Turned on the spot.</summary>
    public SandboxWork Turn(float by)
    {
        var middle = WorkLayout.Middle(Path);
        var (ahead, right) = (Formations.Direction(by), Formations.Right(by));
        return this with { Path = [.. Path.Select(place => middle + ahead * (place.X - middle.X) + right * (place.Y - middle.Y))], Facing = Facing + by };
    }
}

/// <summary>Both sides of a match on the practice ground, before it begins. Every change makes a new one.</summary>
public sealed record SandboxPlan(SandboxSquad[] Squads, SandboxStance Own = SandboxStance.Attack, SandboxStance Enemy = SandboxStance.Hold)
{
    /// <summary>More men than this on one side are too much for the computer that has to think for them.</summary>
    public static int MostMen => Balance.Default.Operation.MostMen;

    /// <summary>More trenches and obstacles than this on one side are more than a map has use for.</summary>
    public const int MostWorks = 60;

    public static SandboxPlan Empty { get; } = new([]);

    /// <summary>What stands on the map from the beginning, in the order it was put there.</summary>
    public SandboxWork[] Works { get; init => field = value ?? []; } = [];

    /// <summary>A platoon with everything that belongs to it, and how far each squad stands behind the first ones.</summary>
    private static readonly (SquadType Type, int Row)[] Platoon =
    [
        (SquadType.Rifle, 0), (SquadType.MachineGun, 0), (SquadType.Rifle, 0), (SquadType.AntiTank, 0), (SquadType.Rifle, 0),
        (SquadType.Medic, 1), (SquadType.Mortar, 1), (SquadType.Drone, 1),
    ];

    public SandboxStance StanceOf(int player) => player == 0 ? Own : Enemy;

    public SandboxPlan With(int player, SandboxStance stance) => player == 0 ? this with { Own = stance } : this with { Enemy = stance };

    public int MenOf(int player) => Squads.Where(squad => squad.Player == player).Sum(squad => Balance.Default.Squads[squad.Type].Size);

    public bool HasRoomFor(int player, SquadType type) => MenOf(player) + Balance.Default.Squads[type].Size <= MostMen;

    /// <summary>The match can begin once there is somebody on both sides.</summary>
    public bool IsReady => Squads.Any(squad => squad.Player == 0) && Squads.Any(squad => squad.Player == 1);

    /// <summary>Unchanged if the side is full.</summary>
    public SandboxPlan Add(int player, SquadType type, Vector2 place, float facing) => !HasRoomFor(player, type) ? this
        : this with { Squads = [.. Squads, new SandboxSquad(Squads.Select(squad => squad.Key).DefaultIfEmpty(-1).Max() + 1, player, type, place, facing)] };

    public SandboxPlan Change(int key, Func<SandboxSquad, SandboxSquad> change) =>
        this with { Squads = [.. Squads.Select(squad => squad.Key == key ? change(squad) : squad)] };

    public SandboxPlan Remove(int key) => this with { Squads = [.. Squads.Where(squad => squad.Key != key)] };

    public bool HasRoomForWork(int player) => Works.Count(work => work.Player == player) < MostWorks;

    /// <summary>Unchanged if the side has as many as it may.</summary>
    public SandboxPlan Build(int player, WorkKind kind, Vector2[] path, float facing, bool hasCoveredWay = false) => !HasRoomForWork(player) || path.Length == 0 ? this
        : this with { Works = [.. Works, new SandboxWork(Works.Select(work => work.Key).DefaultIfEmpty(-1).Max() + 1, player, kind, path, facing, hasCoveredWay)] };

    public SandboxPlan ChangeWork(int key, Func<SandboxWork, SandboxWork> change) => this with { Works = [.. Works.Select(work => work.Key == key ? change(work) : work)] };

    public SandboxPlan RemoveWork(int key) => this with { Works = [.. Works.Where(work => work.Key != key)] };

    /// <summary>Takes away all that belongs to a side.</summary>
    public SandboxPlan Clear(int player) => this with
    {
        Squads = [.. Squads.Where(squad => squad.Player != player)],
        Works = Works.Any(work => work.Player == player) ? [.. Works.Where(work => work.Player != player)] : Works,
    };

    /// <summary>Adds a platoon to a side, where that side starts in other matches or beside those who stand there already.</summary>
    public SandboxPlan AddPlatoon(GameMap map, int player)
    {
        const float between = 14, behind = 16, width = 75;
        var start = Armies.Start(map, player);
        for (var step = 0; step * width / 2 < map.Depth; step++)
        {
            var beside = start + new Vector2(0, (step % 2 == 0 ? -1 : 1) * ((step + 1) / 2) * width);
            if (beside.Y < width / 2 || beside.Y > map.Depth - width / 2 || Squads.Any(squad => Vector2.Distance(squad.Place, beside) < width / 2)) continue;
            start = beside;
            break;
        }
        var facing = player == 0 ? 0 : MathF.PI;
        var (ahead, right) = (Formations.Direction(facing), Formations.Right(facing));
        var plan = this;
        foreach (var row in Platoon.GroupBy(squad => squad.Row))
        {
            var types = row.Select(squad => squad.Type).ToList();
            for (var i = 0; i < types.Count; i++)
                plan = plan.Add(player, types[i], start - ahead * (behind * row.Key) + right * ((i - (types.Count - 1) / 2f) * between), facing);
        }
        return plan;
    }
}

/// <summary>How a match on the practice ground goes, for both sides. The own one comes first.</summary>
/// <param name="Plan">How it was set up, to do the same once more.</param>
/// <param name="Decided">The tick at which one side was done for, or -1. The match goes on after that.</param>
/// <param name="Winner">The other side, or -1 if both were done for.</param>
public sealed record SandboxState(SandboxPlan Plan, bool SeesAll, int[] Fit, int[] Men, int Decided, int Winner);

/// <summary>What the practice ground adds to a match: the player sees both sides, and it is noted when one of them is done for.</summary>
internal sealed class Sandbox
{
    /// <summary>A side with only every fifth man left is done for. The last few would hide for a quarter of an hour.</summary>
    private const int DoneFor = 5;

    private readonly World _world;
    private readonly SandboxPlan _plan;
    private int _decided = -1;
    private int _winner = -1;

    private Sandbox(World world, SandboxPlan plan) => (_world, _plan) = (world, plan);

    public bool SeesAll { get; set; } = true;

    public static void Begin(Simulation simulation, SandboxPlan plan)
    {
        // Whoever loads the match has to find the same roads, also where something has been put on one.
        simulation.Map.KeepRoads();
        foreach (var work in plan.Works) Raise(simulation.World, work);
        Deploy(simulation, plan);
    }

    /// <summary>Puts the squads on the map. Whoever is put at a trench, a nest or sandbags stands in it or behind them at once.</summary>
    public static void Deploy(Simulation simulation, SandboxPlan plan)
    {
        foreach (var squad in plan.Squads) simulation.AddSquad(squad.Player, squad.Type, squad.Place, squad.Facing).TakePosts(squad.Place, squad.Facing);
        simulation.World.Sandbox = new Sandbox(simulation.World, plan);
    }

    /// <summary>Puts up a work, finished, as far as the ground allows it.</summary>
    /// <returns>The cells it has come to stand on.</returns>
    public static List<int> Raise(World world, SandboxWork work)
    {
        var cells = Lay(work.Kind, work.Path);
        if (work.HasCoveredWay) cells.AddRange(Lay(WorkKind.Dugout, WorkLayout.CoveredWay(work.Path, work.Facing)));
        return cells;

        List<int> Lay(WorkKind kind, Vector2[] path)
        {
            var open = WorkLayout.Cells(world.Map, kind, path, work.Facing, SandboxWork.MenAlong(path), cell => world.Works.IsOpen(cell, kind)).Open;
            foreach (var cell in open) world.Works.Raise(work.Player, kind, world.Map.Centre(cell));
            return open;
        }
    }

    public void Update()
    {
        if (_decided >= 0 || _world.Tick % Simulation.TicksPerSecond != 0 || !_plan.IsReady) return;
        bool isOwnDone = IsDone(0), isEnemyDone = IsDone(1);
        if (!isOwnDone && !isEnemyDone) return;
        _decided = _world.Tick;
        _winner = isOwnDone && isEnemyDone ? -1 : isOwnDone ? 1 : 0;
    }

    private bool IsDone(int player) => FitOf(player) * DoneFor <= _plan.MenOf(player);

    public SandboxState Report() => new(_plan, SeesAll, [FitOf(0), FitOf(1)], [_plan.MenOf(0), _plan.MenOf(1)], _decided, _winner);

    private int FitOf(int player) => _world.Soldiers.Count(man => man.Squad.Player == player && man.Condition.IsConscious);
}
