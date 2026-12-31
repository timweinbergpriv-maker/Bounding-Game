using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net.Tests;

/// <summary>A host and its clients on a network inside the test, with a clock the test moves.</summary>
internal sealed class Table : IDisposable
{
    public const double Frame = 1 / 60.0;

    private readonly MemoryNetwork _network;
    private readonly LineQuality _line;
    private readonly Dictionary<ClientSession, ITransport> _ends = [];
    private int _lines;

    public Table(LineQuality? line = null, HostOptions? options = null, int packetSize = 1200, uint seed = 3, string map = MatchSetup.Village,
        GameMode mode = GameMode.Battle, Conditions conditions = default, bool together = false, Func<Simulation, IBot[]>? opponents = null, bool pairs = false, int enemySupply = 100, VictoryRules? victory = null)
    {
        _line = line ?? new LineQuality();
        _network = new MemoryNetwork(packetSize);
        Host = new HostSession(new MatchSetup(map, seed, mode, Conditions: conditions, Together: together, Pairs: pairs, Victory: victory, EnemySupply: enemySupply), Line(_network.Host), options: options, opponents: opponents);
    }

    public double Now { get; private set; }
    public HostSession Host { get; }
    public List<ClientSession> Clients { get; } = [];

    /// <summary>What the host's simulation reports for a player at every tick so far, as it would arrive.</summary>
    public Dictionary<int, Snapshot> Truth { get; } = [];

    public int TruthFor { get; set; } = 1;

    public ClientSession Join(ClientOptions? options = null)
    {
        var end = _network.Join();
        var client = new ClientSession(Line(end), options);
        Clients.Add(client);
        _ends[client] = end;
        return client;
    }

    /// <summary>The line to this client breaks without a word from either side.</summary>
    public void Cut(ClientSession client) => _network.Cut(_ends[client]);

    /// <summary>While true nobody gets through to the host.</summary>
    public bool IsDown
    {
        get => _network.IsDown;
        set => _network.IsDown = value;
    }

    /// <summary>A bare end of the line, to say things no proper client would.</summary>
    public ITransport JoinRaw() => _network.Join();

    public void Run(double seconds, Action? eachFrame = null)
    {
        for (var until = Now + seconds; Now < until;)
        {
            Now += Frame;
            Host.Advance(Frame);
            if (!Truth.ContainsKey(Host.Simulation.Tick)) Truth[Host.Simulation.Tick] = AsSent(Host.Simulation.TakeSnapshot(TruthFor));
            foreach (var client in Clients) client.Advance(Frame);
            eachFrame?.Invoke();
        }
    }

    /// <summary>Both sides run for the village centre and meet there.</summary>
    public void StartBattle()
    {
        Host.Send(new MoveCommand(SquadsOf(0), new Order(new Vector2(92, 100), null, Formation.Line, Approach.Fast)));
        Clients[0].Send(new MoveCommand(SquadsOf(1), new Order(new Vector2(108, 100), null, Formation.Line, Approach.Fast)));
    }

    public int[] SquadsOf(int player) => [.. Host.Simulation.Squads.Where(squad => squad.Player == player).Select(squad => squad.Id)];

    public void Dispose()
    {
        foreach (var client in Clients) client.Dispose();
        Host.Dispose();
    }

    /// <summary>A snapshot with its values rounded the way the wire rounds them.</summary>
    public static Snapshot AsSent(Snapshot snapshot)
    {
        var texts = new TextTable();
        var wire = WireForm.ToWire(snapshot, texts);
        var events = new List<WireEvent>();
        WireForm.ToWire(snapshot, events, texts);
        foreach (var (number, text) in texts.Unannounced) texts.Learn(number, text);
        return WireForm.ToSnapshot(wire, events, texts);
    }

    public static void AssertSameState(Snapshot expected, Snapshot actual)
    {
        Assert.Equal(expected.Tick, actual.Tick);
        Assert.Equal(expected.Soldiers, actual.Soldiers);
        AssertSameSquads(expected.Squads, actual.Squads);
        Assert.Equal(expected.Suspicions, actual.Suspicions);
        Assert.Equal(expected.Smoke, actual.Smoke);
        AssertSameMissions(expected.Missions, actual.Missions);
    }

    public static void AssertSameMissions(MissionState[] expected, MissionState[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        foreach (var (wanted, found) in expected.Zip(actual))
        {
            Assert.Equal(wanted with { Points = found.Points, Tasks = found.Tasks, Facing = 0 }, found with { Facing = 0 });
            Assert.Equal(wanted.Facing, found.Facing, 0.0002f);
            Assert.Equal(wanted.Points, found.Points);
            Assert.Equal(wanted.Tasks, found.Tasks);
        }
    }

    /// <summary>Records compare their arrays by identity, so the ways are compared apart.</summary>
    public static void AssertSameSquads(SquadState[] expected, SquadState[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        foreach (var (wanted, found) in expected.Zip(actual))
        {
            Assert.Equal(wanted with { Plan = null, Next = null }, found with { Plan = null, Next = null });
            Assert.Equal(wanted.Next, found.Next);
            Assert.Equal(wanted.Plan is null, found.Plan is null);
            if (wanted.Plan is null || found.Plan is null) continue;
            Assert.Equal(wanted.Plan.Way, found.Plan.Way);
            Assert.Equal(wanted.Plan with { Way = found.Plan.Way }, found.Plan);
        }
    }

    private ITransport Line(ITransport end) =>
        _line.IsPerfect ? end : new LaggyTransport(end, _line, () => Now, seed: ++_lines);
}
