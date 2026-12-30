using System.Numerics;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>A defence: a position with a base that one side holds against waves of the other.</summary>
public class DefenceTests
{
    private static readonly DefenceValues Rules = Balance.Default.Defence;
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static Simulation Create(string? code = null, DefenceOptions? options = null, uint seed = 1)
    {
        var simulation = new Simulation(code is null ? VillageMatch.CreateMap() : MapGenerator.Create(MapSettings.FromCode(code)!), seed);
        simulation.BeginDefence(options);
        return simulation;
    }

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static OperationState StateOf(Simulation simulation, int player = 0) => simulation.TakeSnapshot(player).Operation!;

    private static DefenceState WavesOf(Simulation simulation, int player = 0) => StateOf(simulation, player).Defence!;

    private static List<Soldier> MenOf(Simulation simulation, int player) => [.. simulation.World.Soldiers.Where(man => man.Squad.Player == player)];

    /// <summary>The next wave comes at once, and everybody in it is out of action.</summary>
    private static void Destroy(Simulation simulation)
    {
        simulation.Submit(0, new CallWaveCommand());
        Run(simulation, 0.1f);
        Assert.Equal(WavePhase.Assault, WavesOf(simulation).Phase);
        TakeOut(simulation, player: 1);
        Run(simulation, 0.1f);
    }

    private static void TakeOut(Simulation simulation, int player)
    {
        foreach (var man in MenOf(simulation, player).Where(man => man.Condition.IsAlive)) simulation.World.Combat.Strike(man, Wound.Dead);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("gen7-200-steep-1.2.0-0.1-4.large-little-little-644")]
    [InlineData("gen7-400-steep-1.6.0-2.3-12.small-little-little-476")]
    [InlineData("gen7-400-hilly-0.1.4-0.1-8.medium-medium-medium-1")]
    [InlineData("gen7-600-hilly-0.3.4-0.2-14.medium-medium-medium-3")]
    public void The_defender_starts_with_a_base_that_supply_reaches_and_the_attacker_with_nothing(string? code)
    {
        var simulation = Create(code);
        simulation.Step();

        Assert.Equal(GameMode.Defence, simulation.Mode);
        var state = StateOf(simulation);
        Assert.True(state.IsBaseLinked);
        Assert.Contains(state.Sites, site => site.Owner == 0 && site.IsLinked);
        Assert.Equal(Rules.Garrison, simulation.Squads.Where(squad => squad.Player == 0).Select(squad => squad.Type));
        Assert.All(state.Structures, structure => Assert.Equal(0, structure.Player));
        Assert.Contains(state.Structures, structure => structure.Kind == StructureKind.Barracks && structure.Built >= 1);
        Assert.Empty(MenOf(simulation, 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("gen7-200-steep-1.2.0-0.1-4.large-little-little-644")]
    [InlineData("gen7-600-hilly-0.3.4-0.2-14.medium-medium-medium-3")]
    public void A_wave_comes_over_the_edge_of_the_map_where_it_is_expected(string? code)
    {
        var simulation = Create(code);
        Run(simulation, 1);
        var expected = Assert.Single(WavesOf(simulation).Axes);
        simulation.Submit(0, new CallWaveCommand());
        Run(simulation, 0.1f);

        Assert.Equal((1, WavePhase.Assault), (WavesOf(simulation).Wave, WavesOf(simulation).Phase));
        var home = simulation.World.Operation!.Sides[0].Base.Centre;
        var map = simulation.Map;
        Assert.All(MenOf(simulation, 1), man =>
        {
            Assert.True(Vector2.Distance(man.Position, expected) < 70);
            Assert.True(Vector2.Distance(man.Position, home) > 50);
            Assert.True(map.AreConnected(map.CellOf(man.Position), map.CellOf(MenOf(simulation, 0)[0].Position)));
        });
    }

    [Fact]
    public void The_first_wave_comes_by_itself_after_the_time_that_was_told()
    {
        var simulation = Create();
        Run(simulation, 1);
        Assert.Equal(Rules.FirstLullSeconds - 1, WavesOf(simulation).SecondsLeft, 0.2f);
        Run(simulation, Rules.FirstLullSeconds - 2);
        Assert.Equal(WavePhase.Lull, WavesOf(simulation).Phase);
        Run(simulation, 2);
        Assert.Equal(WavePhase.Assault, WavesOf(simulation).Phase);
    }

    [Fact]
    public void Only_the_defender_can_call_a_wave_and_only_between_two()
    {
        var simulation = Create();
        simulation.Step();
        simulation.Submit(1, new CallWaveCommand());
        Run(simulation, 0.2f);
        Assert.Equal(WavePhase.Lull, WavesOf(simulation).Phase);

        simulation.Submit(0, new CallWaveCommand());
        Run(simulation, 0.2f);
        var men = MenOf(simulation, 1).Count;
        Assert.True(men > 0);
        simulation.Submit(0, new CallWaveCommand());
        Run(simulation, 0.2f);
        Assert.Equal((1, men), (WavesOf(simulation).Wave, MenOf(simulation, 1).Count));
    }

    [Fact]
    public void Waves_grow_and_the_defence_is_won_with_the_last()
    {
        var simulation = Create(options: new DefenceOptions(3));
        simulation.Step();
        var strengths = new List<int>();
        for (var wave = 1; wave <= 3; wave++)
        {
            Assert.Equal((wave, WavePhase.Lull, -1), (WavesOf(simulation).Wave, WavesOf(simulation).Phase, StateOf(simulation).Winner));
            var before = MenOf(simulation, 1).Count;
            Destroy(simulation);
            strengths.Add(MenOf(simulation, 1).Count - before);
        }
        Assert.True(strengths[0] < strengths[1] && strengths[1] < strengths[2], string.Join(", ", strengths));
        var end = StateOf(simulation);
        Assert.Equal((0, Ending.Held), (end.Winner, end.Ending));
        Assert.Equal(strengths.Sum(), end.Defence!.Fallen);
    }

    [Fact]
    public void The_level_decides_how_strong_the_waves_are_and_is_saved()
    {
        var men = Enum.GetValues<BotLevel>().Select(level =>
        {
            var simulation = Create(options: new DefenceOptions(5, level));
            simulation.Step();
            for (var wave = 1; wave <= 4; wave++) Destroy(simulation);
            return MenOf(simulation, 1).Count;
        }).ToList();
        Assert.True(men[0] < men[1] * 0.85f && men[1] < men[2] * 0.85f, string.Join(", ", men));

        var hard = Create(options: new DefenceOptions(5, BotLevel.Hard));
        using var file = new MemoryStream();
        new LocalSession(hard, 0, new WaveBot(1, hard.Map)).Save(file, "Test", new DateTime(2026, 12, 29, 12, 0, 0), "Kamera");
        Assert.Equal(BotLevel.Hard, LocalSession.Load(new MemoryStream(file.ToArray())).Session.Level);
    }

    [Fact]
    public void Without_an_end_the_waves_go_on()
    {
        var simulation = Create(options: new DefenceOptions(0));
        simulation.Step();
        for (var wave = 1; wave <= 14; wave++) Destroy(simulation);
        Assert.Equal((15, -1), (WavesOf(simulation).Wave, StateOf(simulation).Winner));
    }

    [Fact]
    public void Nobody_is_told_the_losses_of_the_attackers_before_the_end()
    {
        var simulation = Create();
        simulation.Step();
        Destroy(simulation);
        Assert.Equal(0, WavesOf(simulation).Fallen);
    }

    [Fact]
    public void A_beaten_wave_brings_supply_by_lorry()
    {
        var simulation = Create();
        simulation.Step();
        var before = StateOf(simulation).Trucks.Length;
        Destroy(simulation);
        Assert.Contains(StateOf(simulation).Trucks[before..], truck => Math.Abs(truck.Load - Rules.SupplyPerWave) < 0.5f);
    }

    /// <summary>A man too badly hurt to fight does not hold the base either, or the defence would never end.</summary>
    [Fact]
    public void The_position_falls_when_nobody_fit_is_left_to_hold_it()
    {
        var simulation = Create();
        simulation.Step();
        simulation.Submit(0, new CallWaveCommand());
        Run(simulation, 0.1f);
        TakeOut(simulation, player: 0);
        var home = simulation.World.Operation!.Sides[0].Base.Centre;
        foreach (var man in MenOf(simulation, 1)) man.Position = man.Destination = home + new Vector2(8, 0);
        Run(simulation, Balance.Default.Defence.BaseFallSeconds + 2);

        var end = StateOf(simulation);
        Assert.Equal((1, Ending.BaseTaken), (end.Winner, end.Ending));
    }

    /// <summary>The real thing with the computer on the attack, saved in the middle and played twice to the same end.</summary>
    [Fact]
    public void The_attackers_reach_the_position_and_a_saved_defence_goes_on_the_same()
    {
        var simulation = Create(seed: 4);
        var session = new LocalSession(simulation, 0, new WaveBot(1, simulation.Map));
        session.Send(new CallWaveCommand());
        for (var i = 0; i < 30 * Simulation.TicksPerSecond; i++) session.Advance(Simulation.TickSeconds);
        using var file = new MemoryStream();
        session.Save(file, "Test", new DateTime(2026, 12, 29, 12, 0, 0), "Kamera");
        var loaded = LocalSession.Load(new MemoryStream(file.ToArray())).Session;

        var nearest = float.MaxValue;
        var home = simulation.World.Operation!.Sides[0].Base.Centre;
        for (var i = 0; i < 90 * Simulation.TicksPerSecond; i++)
        {
            session.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
            if (i % 20 == 0) nearest = MathF.Min(nearest, MenOf(simulation, 1).Min(man => Vector2.Distance(man.Position, home)));
        }
        // Close enough to be in the middle of the fight, wherever the defenders stop them.
        Assert.True(nearest < 75, $"{nearest:0} m");
        Assert.Equal(JsonSerializer.Serialize(session.Current with { Events = [] }, Json), JsonSerializer.Serialize(loaded.Current with { Events = [] }, Json));
    }

    /// <summary>A closed ring of wire around the base, except on the roads.</summary>
    private static void Fence(Simulation simulation, float radius)
    {
        var home = simulation.World.Operation!.Sides[0].Base.Centre;
        for (var angle = 0f; angle < MathF.Tau; angle += 0.5f / radius)
        {
            var place = home + Formations.Direction(angle) * radius;
            var cell = simulation.Map.CellOf(place);
            if (simulation.Map.TerrainAt(place) != Terrain.Road && !simulation.World.Works.IsObstacle(cell) && simulation.World.Works.IsOpen(cell, WorkKind.Wire))
                simulation.World.Works.Raise(0, WorkKind.Wire, place);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_wave_brings_engineers_only_against_obstacles(bool hasWire)
    {
        var simulation = Create();
        if (hasWire) Fence(simulation, 40);
        simulation.Submit(0, new CallWaveCommand());
        Run(simulation, 1);

        Assert.Equal(WavePhase.Assault, WavesOf(simulation).Phase);
        Assert.Equal(hasWire ? 1 : 0, simulation.Squads.Count(squad => squad is { Player: 1, Type: SquadType.Engineer }));
    }

    [Fact]
    public void Its_engineers_open_a_way_through_wire_that_closes_the_whole_way_in_behind_smoke()
    {
        var simulation = Create();
        Fence(simulation, 40);
        // Nobody shoots, but somebody is still there.
        foreach (var man in MenOf(simulation, 0).Where(man => man.Squad.Type != SquadType.Medic)) man.Condition.Evacuate();
        var bot = new WaveBot(1, simulation.Map);
        simulation.Submit(0, new CallWaveCommand());
        Run(simulation, 1);

        Vector2? gap = null;
        var smokes = 0;
        for (var i = 0; i < 300 * Simulation.TicksPerSecond && (gap is null || simulation.World.Works.ObstaclesNear(gap.Value, 3, 1).Count > 0); i++)
        {
            foreach (var command in bot.Think(simulation.TakeSnapshot(1)).ToList())
            {
                if (command is ActCommand { Deed: Deed.Clear } clear) gap ??= clear.Target;
                if (command is ActCommand { Deed: Deed.Smoke } && gap is null) smokes++;
                simulation.Submit(1, command);
            }
            simulation.Step();
        }

        Assert.NotNull(gap);
        Assert.True(smokes > 0, "They went to work without smoke.");
        Assert.Empty(simulation.World.Works.ObstaclesNear(gap.Value, 3, 1));
    }
}
