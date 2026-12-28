using System.Diagnostics;
using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Tests that look at the clock. They run after all others and one by one, because tests at the same time would slow them down.</summary>
[CollectionDefinition(nameof(TimingTests), DisableParallelization = true)]
public class TimingCollection;

[Collection(nameof(TimingTests))]
public class TimingTests
{
    private static int[] SquadsOf(Simulation simulation, int player) =>
        [.. simulation.Squads.Where(s => s.Player == player).Select(s => s.Id)];

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    [Fact]
    public void A_full_army_fits_easily_into_real_time()
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand(SquadsOf(simulation, 0), new Order(new(170, 100), null, Formation.Line, Approach.Fast)));
        simulation.Submit(1, new MoveCommand(SquadsOf(simulation, 1), new Order(new(30, 100), null, Formation.Line, Approach.Fast)));
        var watch = Stopwatch.StartNew();
        Run(simulation, 60);
        Assert.True(watch.Elapsed.TotalSeconds < 15, $"60 s of match took {watch.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void An_operation_costs_little_time_to_compute()
    {
        var map = MapGenerator.Create(MapSettings.FromCode("gen4-800-hilly-2.4.5-2.3-20.medium-medium-medium-7")!);
        var simulation = new Simulation(map, 1);
        simulation.BeginOperation();
        Run(simulation, 5);
        // The computer may be busy with something else for a moment, so the quickest round counts.
        var perTick = Enumerable.Range(0, 5).Min(_ =>
        {
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 200; i++) simulation.World.Operation!.Update(simulation);
            return watch.Elapsed.TotalMilliseconds / 200;
        });
        Assert.True(perTick < 1, $"{perTick:0.00} ms per tick.");
    }
}
