using System.Diagnostics;
using System.Numerics;
using Bounding.Sim;
using Activity = Bounding.Sim.Activity;

namespace Bounding.Tests;

public class SimulationTests
{
    private static int[] SquadsOf(Simulation simulation, int player) =>
        [.. simulation.Squads.Where(s => s.Player == player).Select(s => s.Id)];

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    [Theory]
    [InlineData(Formation.Line)]
    [InlineData(Formation.Wedge)]
    [InlineData(Formation.Column)]
    public void Both_armies_cross_the_village_and_everyone_arrives(Formation formation)
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand(SquadsOf(simulation, 0), new(170, 100), null, formation, Gait.Run));
        simulation.Submit(1, new MoveCommand(SquadsOf(simulation, 1), new(30, 100), null, formation, Gait.Run));
        for (var tick = 0; tick < 150 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            Assert.All(simulation.Soldiers, s => Assert.True(simulation.Map.IsPassable(s.Position)));
        }

        Assert.All(simulation.Soldiers, s => Assert.False(s.IsUnderway, $"{s.Id} at {s.Position} to {s.Destination}"));
        Assert.All(simulation.Soldiers, s => Assert.True(Vector2.Distance(s.Position, s.Destination) < 0.5f));
        Assert.Equal(simulation.Soldiers.Count, simulation.Soldiers.Select(s => s.Destination).Distinct().Count());
    }

    [Fact]
    public void Replaying_the_commands_gives_the_same_match()
    {
        var original = VillageMatch.Create(7);
        original.Submit(0, new MoveCommand(SquadsOf(original, 0), new(120, 60), 1.2f, Formation.Wedge, Gait.Run));
        Run(original, 9);
        original.Submit(1, new MoveCommand(SquadsOf(original, 1), new(100, 100), null, Formation.Column, Gait.Walk));
        Run(original, 6);
        original.Submit(0, new StopCommand([0, 2]));
        Run(original, 20);

        var replayed = Replay.FromJson(original.TakeReplay().ToJson()).Play(VillageMatch.Create);

        Assert.Equal(original.Tick, replayed.Tick);
        Assert.Equal(original.StateHash(), replayed.StateHash());
        Assert.NotEqual(VillageMatch.Create(7).StateHash(), replayed.StateHash());
    }

    [Fact]
    public void Commands_for_foreign_or_unknown_squads_are_ignored()
    {
        var simulation = VillageMatch.Create(1);
        var before = simulation.StateHash();
        simulation.Submit(0, new MoveCommand([.. SquadsOf(simulation, 1), 999, -1], new(50, 50), null, Formation.Line, Gait.Run));
        simulation.Submit(0, new MoveCommand(SquadsOf(simulation, 0), new(float.NaN, 0), null, Formation.Line, Gait.Run));
        Run(simulation, 2);
        Assert.Equal(before, simulation.StateHash());
        Assert.Empty(simulation.TakeReplay().Commands);
    }

    [Fact]
    public void Targets_inside_houses_or_outside_the_map_become_reachable_places()
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand([0], new(88, 86), null, Formation.Line, Gait.Run));
        simulation.Submit(0, new MoveCommand([2], new(-500, 900), null, Formation.Line, Gait.Run));
        Run(simulation, 90);
        Assert.All(simulation.Soldiers, s => Assert.False(s.IsUnderway));
    }

    [Fact]
    public void Stop_halts_a_squad_where_it_is()
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand([0], new(150, 100), null, Formation.Column, Gait.Run));
        Run(simulation, 5);
        var centre = simulation.Squads[0].Centre;
        simulation.Submit(0, new StopCommand([0]));
        Run(simulation, 5);
        Assert.All(simulation.Squads[0].Members, m => Assert.Equal(Activity.Idle, m.Activity));
        Assert.True(Vector2.Distance(centre, simulation.Squads[0].Centre) < 3);
    }

    [Fact]
    public void A_full_army_fits_easily_into_real_time()
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand(SquadsOf(simulation, 0), new(170, 100), null, Formation.Line, Gait.Run));
        simulation.Submit(1, new MoveCommand(SquadsOf(simulation, 1), new(30, 100), null, Formation.Line, Gait.Run));
        var watch = Stopwatch.StartNew();
        Run(simulation, 60);
        Assert.True(watch.Elapsed.TotalSeconds < 15, $"60 s of match took {watch.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void The_view_blends_between_two_ticks_and_the_bot_plays_through_commands()
    {
        var simulation = VillageMatch.Create(1);
        var session = new LocalSession(simulation, 0, new PatrolBot(1, simulation.Map));
        session.Send(new MoveCommand([0], new(60, 60), null, Formation.Line, Gait.Walk));
        for (var i = 0; i < 100; i++) session.Advance(0.016);

        Assert.Equal(session.Previous.Tick + 1, session.Current.Tick);
        Assert.InRange(session.Blend, 0f, 1f);
        Assert.Equal([0, 1], simulation.TakeReplay().Commands.Select(c => c.Player).Order());
    }
}
