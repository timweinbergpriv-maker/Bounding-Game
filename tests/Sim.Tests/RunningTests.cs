using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>A squad told to run: how far its breath carries it, and what it does when it is gone.</summary>
public class RunningTests
{
    private const string OutOfBreath = "Außer Atem, rennt gleich weiter";

    /// <summary>The squad runs that far over open ground. Per second: how fast it went and what its status line said.</summary>
    private static List<(float Speed, string? Trouble, int Tired)> Run(float metres, SquadType type = SquadType.Rifle)
    {
        var simulation = new Simulation(new GameMap((int)metres + 150, 120), 1);
        var squad = simulation.AddSquad(0, type, new Vector2(50, 60), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new Vector2(50 + metres, 60), 0, Formation.Line, Approach.Fast)));
        var seconds = new List<(float, string?, int)>();
        var last = squad.Centre;
        for (var tick = 1; tick <= 600 * Simulation.TicksPerSecond && squad.Centre.X < 50 + metres - 3; tick++)
        {
            simulation.Step();
            if (tick % Simulation.TicksPerSecond != 0) continue;
            seconds.Add((Vector2.Distance(last, squad.Centre), simulation.TakeSnapshot(0).Squads[0].Trouble, squad.Fit.Count(man => man.Condition.IsTired)));
            last = squad.Centre;
        }
        return seconds;
    }

    [Theory]
    [InlineData(SquadType.Rifle)]
    [InlineData(SquadType.MachineGun)]
    public void Told_to_run_a_squad_runs_all_the_way_to_a_place_three_hundred_metres_off(SquadType type)
    {
        var seconds = Run(300, type);
        Assert.InRange(seconds.Count, 60, 85);
        Assert.All(seconds, second => Assert.Equal(0, second.Tired));
        Assert.DoesNotContain(seconds, second => second.Trouble == OutOfBreath);
    }

    [Fact]
    public void Out_of_breath_the_squad_walks_says_so_and_runs_on_when_it_has_its_wind_back()
    {
        var seconds = Run(800);
        var firstWalk = seconds.FindIndex(second => second.Tired > 0);
        Assert.True(firstWalk * 4 > 300, $"Außer Atem schon nach {firstWalk} s");
        var runsAgain = seconds.FindIndex(firstWalk, second => second.Tired == 0);
        Assert.InRange(runsAgain - firstWalk, 30, 90);
        // While most of them walk the player reads why, and not a second longer.
        Assert.All(seconds.Skip(firstWalk + 5).Take(runsAgain - firstWalk - 10), second => Assert.Equal(OutOfBreath, second.Trouble));
        Assert.All(seconds.Skip(runsAgain + 5).Take(15), second =>
        {
            Assert.Null(second.Trouble);
            Assert.True(second.Speed > 3.5f, $"{second.Speed} m/s");
        });
        // Running and walking in turns still beats walking all the way by far.
        Assert.True(800f / seconds.Count > 3, $"{800f / seconds.Count} m/s");
    }
}
