using System.Diagnostics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Tests that hold the simulation to the clock. They run alone, after all the others: next to the
/// rest of the suite the same match took three times as long, and the limit measured the machine's load.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class Unhurried
{
    public const string Name = "Unhurried";
}

[Collection(Unhurried.Name)]
public class PaceTests
{
    private static int[] SquadsOf(Simulation simulation, int player) =>
        [.. simulation.Squads.Where(s => s.Player == player).Select(s => s.Id)];

    [Fact]
    public void A_full_army_fits_easily_into_real_time()
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand(SquadsOf(simulation, 0), new Order(new(170, 100), null, Formation.Line, Approach.Fast)));
        simulation.Submit(1, new MoveCommand(SquadsOf(simulation, 1), new Order(new(30, 100), null, Formation.Line, Approach.Fast)));
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 60 * Simulation.TicksPerSecond; i++) simulation.Step();
        Assert.True(watch.Elapsed.TotalSeconds < 15, $"60 s of match took {watch.Elapsed.TotalSeconds:F1} s");
    }
}
