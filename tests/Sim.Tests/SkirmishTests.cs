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

    [Fact]
    public void Another_skirmish_can_follow_on_the_same_map_and_shows_both_sides()
    {
        var first = new Skirmish(7);
        var next = Enumerable.Range(1, 20).Select(seed => new Skirmish((uint)seed, first.Simulation.Map)).First(skirmish => skirmish.Kind == SkirmishKind.Encounter);
        var session = new SkirmishSession(next);
        var ticks = 0;
        session.Ticked += _ => ticks++;

        // However long nobody looked, it goes on from there.
        session.Advance(100);

        Assert.InRange(ticks, 1, 10);
        Assert.Equal(next.Simulation.Soldiers.Count(), session.Current.Soldiers.Length);
        Assert.Equal(2, session.Current.Soldiers.Select(man => man.Player).Distinct().Count());
    }
}
