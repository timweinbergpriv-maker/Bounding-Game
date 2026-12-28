using System.Numerics;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests;

/// <summary>The order of the player stays the goal of a squad, whatever happens to it on the way.</summary>
public class GoalTests(ITestOutputHelper output)
{
    private const int Runs = 100;
    private static readonly Vector2 Flag = new(190, 40);

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    /// <summary>A rifle squad is sent across open ground to a flag. A machine gun behind a wall bars the way.</summary>
    private static (Simulation Simulation, Squad Squad, Squad Gun) Barred(uint seed)
    {
        var map = new GameMap(220, 80);
        map.Fill(147, 30, 1, 20, Terrain.LowWall);
        map.Fill(60, 20, 1, 40, Terrain.Hedge);
        var simulation = new Simulation(map, seed);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 40), 0);
        var gun = simulation.AddSquad(1, SquadType.MachineGun, new(150, 40), MathF.PI);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(Flag, 0, Formation.Line)));
        return (simulation, squad, gun);
    }

    [Fact]
    public void Thrown_back_on_the_way_a_squad_keeps_its_goal_and_takes_it_up_again()
    {
        int thrownBack = 0, keptGoal = 0, arrived = 0, couldArrive = 0, down = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad, gun) = Barred((uint)seed);
            var wasThrownBack = false;
            var hadGoalThroughout = true;
            Run(simulation, 240, () =>
            {
                wasThrownBack |= squad.Tactics.Drill == Drill.BreakAway;
                if (squad.Leader is not null) hadGoalThroughout &= squad.Tactics.Plan.Goal == Flag || Vector2.Distance(squad.Centre, Flag) < 15;
            });
            if (!wasThrownBack) return;
            Interlocked.Increment(ref thrownBack);
            if (hadGoalThroughout) Interlocked.Increment(ref keptGoal);
            Interlocked.Add(ref down, squad.Members.Count(man => !man.Condition.IsConscious));
            // Another squad deals with the gun and stands where it was. The way is free now.
            foreach (var man in gun.Members.ToList()) simulation.World.Combat.Strike(man, Wound.Dead);
            simulation.AddSquad(0, SquadType.Rifle, new(152, 40), 0);
            Run(simulation, 300);
            // Whoever can still walk is at the flag in the end. The badly wounded stay where they fell.
            var able = squad.Fit.Where(man => man.Condition.Wound < Wound.Severe).ToList();
            if (able.Count * 2 < squad.Members.Count) return;
            Interlocked.Increment(ref couldArrive);
            // A man who lost his nerve or looks after a wounded comrade may still be behind.
            if (able.Count(man => Vector2.Distance(man.Position, Flag) < 20) * 4 >= able.Count * 3) Interlocked.Increment(ref arrived);
        });
        output.WriteLine($"thrown back {thrownBack}, kept the goal {keptGoal}, down after four minutes {down / (float)thrownBack:0.0}, could arrive {couldArrive}, arrived {arrived}");
        Assert.True(thrownBack >= 20, $"Only {thrownBack} squads were thrown back, too few to tell.");
        Assert.Equal(thrownBack, keptGoal);
        Assert.True(arrived >= 0.9 * couldArrive, $"{arrived} of {couldArrive} squads that still could went on to the flag.");
    }

    [Fact]
    public void A_squad_does_not_run_again_into_an_enemy_who_threw_it_back_and_is_stronger()
    {
        int thrownBack = 0, downEarly = 0, downLate = 0, waiting = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad, _) = Barred((uint)seed);
            var wasThrownBack = false;
            Run(simulation, 240, () => wasThrownBack |= squad.Tactics.Drill == Drill.BreakAway);
            if (!wasThrownBack) return;
            Interlocked.Increment(ref thrownBack);
            Interlocked.Add(ref downEarly, squad.Members.Count(man => !man.Condition.IsConscious));
            Run(simulation, 360);
            Interlocked.Add(ref downLate, squad.Members.Count(man => !man.Condition.IsConscious));
            if (squad.Tactics.Report == "Kommt allein nicht ans Ziel, wartet auf Unterstützung" && squad.Tactics.Plan.Goal == Flag) Interlocked.Increment(ref waiting);
        });
        output.WriteLine($"thrown back {thrownBack}, down after four minutes {downEarly / (float)thrownBack:0.0}, after ten {downLate / (float)thrownBack:0.0}, waiting {waiting}");
        Assert.True(downLate - downEarly < 0.5f * thrownBack, $"Another {(downLate - downEarly) / (float)thrownBack:0.0} men down per squad after the first four minutes.");
        Assert.True(waiting >= 0.7 * thrownBack, $"{waiting} of {thrownBack} squads wait with their goal in mind.");
    }

    [Fact]
    public void A_squad_that_waits_to_take_up_its_goal_again_is_saved_as_it_is()
    {
        // The first match in which the squad has been thrown back by now.
        var (simulation, squad, gun, original) = Enumerable.Range(1, 20).Select(seed =>
        {
            var (simulation, squad, gun) = Barred((uint)seed);
            var session = new LocalSession(simulation, 0);
            for (var tick = 0; tick < 200 * Simulation.TicksPerSecond; tick++) session.Advance(Simulation.TickSeconds);
            return (simulation, squad, gun, session);
        }).First(match => match.squad.Tactics.HasGivenUp);

        using var file = new MemoryStream();
        original.Save(file, "Test", new DateTime(2026, 12, 28, 18, 0, 0));
        var loaded = LocalSession.Load(new MemoryStream(file.ToArray())).Session;
        foreach (var man in gun.Members.ToList()) simulation.World.Combat.Strike(man, Wound.Dead);
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
        }
        // Only in the original the gun is gone. In both the squad still knows where it was sent.
        Assert.Equal(Flag, original.Current.Squads[0].Plan!.Goal);
        Assert.Equal(Flag, loaded.Current.Squads[0].Plan!.Goal);
        Assert.Equal("Kommt allein nicht ans Ziel, wartet auf Unterstützung", loaded.Current.Squads[0].Trouble);
        Assert.True(StateSchema.Match.Problems.Count == 0, string.Join('\n', StateSchema.Match.Problems));
    }
}
