using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Worked out in the background, a match must be the same as step by step, and never hold up a picture.</summary>
public class SimulationLoopTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static string Describe(Snapshot snapshot) =>
        JsonSerializer.Serialize(snapshot with { Events = [] }, Json) + JsonSerializer.Serialize(snapshot.Events.Cast<object>(), Json);

    /// <summary>Two armies that meet in the village, one of them led by a bot.</summary>
    private static (Simulation Simulation, LocalSession Session) Battle(bool inBackground)
    {
        var simulation = VillageMatch.Create(7);
        simulation.AllowsTrials = true;
        var session = new LocalSession(simulation, 0, new GarrisonBot(1, simulation.Map));
        if (inBackground) session.RunInBackground();
        return (simulation, session);
    }

    /// <summary>Orders, digging and shells on houses, given after certain steps.</summary>
    private static Command? OrderAt(int tick, Simulation simulation)
    {
        int[] own = [.. simulation.Squads.Where(squad => squad.Player == 0).Select(squad => squad.Id)];
        if (tick == 10) return new MoveCommand(own, new Order(new(95, 100), 0, Formation.Line, Approach.Fast));
        if (tick == 20) return new FortifyCommand([own[2]], WorkKind.Trench, new(20, 60), new(20, 66));
        if (tick < 40 || tick % 40 != 0) return null;
        var house = simulation.Map.Buildings[tick / 40 % 3];
        return new TrialShellCommand(new Vector2(house.X + house.Width / 2f, house.Z + house.Depth / 2f));
    }

    [Fact]
    public void A_match_in_the_background_is_the_same_with_orders_one_step_later()
    {
        var (steps, plain) = Battle(inBackground: false);
        var (_, background) = Battle(inBackground: true);
        Assert.Same(steps.Map, plain.Map);
        Assert.NotSame(steps.Map, background.Map);
        for (var tick = 0; tick < 1200; tick++)
        {
            // The step that follows is already running in the background, so the order counts for the one after it.
            if (OrderAt(tick, steps) is { } early) background.Send(early);
            if (OrderAt(tick - 1, steps) is { } order) plain.Send(order);
            plain.Advance(Simulation.TickSeconds);
            background.Advance(Simulation.TickSeconds);
            Assert.Equal(tick + 1, background.Current.Tick);
            if (tick % 20 == 0) Assert.Equal(Describe(plain.Current), Describe(background.Current));
        }
        Assert.Equal(Describe(plain.Current), Describe(background.Current));
        Assert.Contains(plain.Map.Buildings, house => house.Damage > 0);
        Assert.Equal(plain.Map.Buildings, background.Map.Buildings);
        for (var cell = 0; cell < plain.Map.Width * plain.Map.Depth; cell++)
        {
            GameMap.CellState expected = plain.Map.Read(cell), shown = background.Map.Read(cell);
            Assert.Equal(expected with { Gaps = null }, shown with { Gaps = null });
            Assert.Equal(expected.Gaps ?? [], shown.Gaps ?? []);
        }
    }

    /// <summary>Fails when the map gets a new field that <see cref="GameMap.Read"/>, Write or Copy leaves out.</summary>
    [Fact]
    public void The_copy_of_the_map_has_everything_that_the_map_has()
    {
        var map = VillageMatch.CreateMap();
        map.Set(5, 5, Terrain.TankTrap, 1);
        map.Mark(8, 5, MineKind.Men, 1, isThere: true);
        var mirror = new MapMirror(map);
        Compare();

        map.Set(12, 5, Terrain.TankTrap, 1);
        map.Set(5, 5, Terrain.Grass, 0);
        map.Mark(8, 5, MineKind.Men, 1, isThere: false);
        map.Mark(9, 9, MineKind.Vehicles, 0, isThere: true);
        mirror.Apply(mirror.Collect());
        Compare();

        void Compare()
        {
            foreach (var field in typeof(GameMap).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (field.IsDefined(typeof(NotSavedAttribute))) continue;
                object? expected = field.GetValue(map), copied = field.GetValue(mirror.Copy);
                if (expected is Building?[] houses) Assert.True(houses.Select(house => house is null).SequenceEqual(((Building?[])copied!).Select(house => house is null)));
                else if (expected is byte[] or float[] or int[] or bool[]) Assert.True(StructuralComparisons.StructuralEqualityComparer.Equals(expected, copied), field.Name);
                else Assert.Equal(expected, copied);
            }
        }
    }

    [Fact]
    public void A_picture_never_waits_for_a_long_step()
    {
        using var gate = new ManualResetEventSlim();
        var simulation = VillageMatch.Create(1);
        var session = new LocalSession(simulation, 0, new SlowBot(gate));
        session.RunInBackground();
        for (var i = 0; i < 30; i++) session.Advance(1 / 60d);
        Assert.Equal(0, session.Current.Tick);
        Assert.Equal(1, session.Blend);
        gate.Set();
        for (var i = 0; i < 3000 && session.Current.Tick == 0; i++)
        {
            Thread.Sleep(10);
            session.Advance(1 / 60d);
        }
        Assert.NotEqual(0, session.Current.Tick);
    }

    [Fact]
    public void Orders_wait_visibly_and_are_saved_while_a_step_runs()
    {
        var (_, session) = Battle(inBackground: true);
        for (var i = 0; i < 20; i++) session.Advance(Simulation.TickSeconds);
        var command = new MoveCommand([0], new Order(new(60, 60), 0, Formation.Line, Approach.Fast));
        session.Send(command);
        Assert.Equal([command], session.Waiting);

        using var file = new MemoryStream();
        session.Save(file, "Test", new DateTime(2026, 12, 29));
        Assert.Equal([command], session.Waiting);
        file.Position = 0;
        var (loaded, info) = LocalSession.Load(file);
        Assert.Equal(info.Tick, loaded.Current.Tick);
        Assert.Single(loaded.Waiting);

        // One step until the running one is shown, one for the order.
        session.Advance(Simulation.TickSeconds);
        Assert.Equal([command], session.Waiting);
        session.Advance(Simulation.TickSeconds);
        Assert.Empty(session.Waiting);
        loaded.Advance(Simulation.TickSeconds);
        Assert.Equal(Describe(session.Current), Describe(loaded.Current));
    }

    private sealed class SlowBot(ManualResetEventSlim gate) : IBot
    {
        public int Player => 1;

        public IEnumerable<Command> Think(Snapshot snapshot)
        {
            gate.Wait();
            return [];
        }
    }
}
