using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

public class SkirmishTests
{
    [Fact]
    public void Skirmishes_differ_end_in_time_and_usually_see_a_fight()
    {
        const int runs = 60;
        var kinds = new SkirmishKind[runs];
        var centres = new Vector2[runs];
        var shots = new int[runs];
        Parallel.For(0, runs, i =>
        {
            var skirmish = new Skirmish((uint)i + 1);
            (kinds[i], centres[i]) = (skirmish.Kind, skirmish.Centre);
            while (!skirmish.IsOver)
            {
                skirmish.Step();
                shots[i] += skirmish.Simulation.Events.Count(e => e is ShotEvent);
                Assert.True(skirmish.Simulation.Tick < 200 * Simulation.TicksPerSecond);
            }
        });

        Assert.Equal(3, kinds.Distinct().Count());
        Assert.Equal(runs, centres.Distinct().Count());
        Assert.All(Enumerable.Range(0, runs).Where(i => kinds[i] == SkirmishKind.Patrol), i => Assert.Equal(0, shots[i]));
        var battles = Enumerable.Range(0, runs).Where(i => kinds[i] != SkirmishKind.Patrol).ToList();
        var fought = battles.Count(i => shots[i] > 20);
        Assert.True(fought >= 0.8 * battles.Count, $"Only {fought} of {battles.Count} saw a fight.");
    }

    [Fact]
    public void The_same_seed_plays_the_same_skirmish()
    {
        Skirmish first = new(7), second = new(7);
        for (var i = 0; i < 30 * Simulation.TicksPerSecond; i++)
        {
            first.Step();
            second.Step();
        }
        Assert.Equal(first.Simulation.StateHash(), second.Simulation.StateHash());
    }
}
