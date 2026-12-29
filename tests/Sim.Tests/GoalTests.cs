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
        var reported = new HashSet<string?>();
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
            reported.Add(loaded.Current.Squads[0].Trouble);
        }
        // Only in the original the gun is gone. In both the squad still knows where it was sent.
        Assert.Equal(Flag, original.Current.Squads[0].Plan!.Goal);
        Assert.Equal(Flag, loaded.Current.Squads[0].Plan!.Goal);
        // The gun may pin it down again in between: what counts is that it still waits.
        Assert.Contains("Kommt allein nicht ans Ziel, wartet auf Unterstützung", reported);
        Assert.True(StateSchema.Match.Problems.Count == 0, string.Join('\n', StateSchema.Match.Problems));
    }

    private static readonly Vector2 Behind = new(210, 185);

    /// <summary>
    /// The straight way to the flag leads across a field that a machine gun on a rise overlooks
    /// from 120 m. Beyond a long hedge there is a way it does not see, and the flag lies there too.
    /// </summary>
    private static (Simulation Simulation, Squad Squad, Squad Gun) WithWayRound(uint seed, Freedom freedom = Freedom.Normal)
    {
        var map = new GameMap(240, 200);
        map.Fill(0, 160, 240, 1, Terrain.Hedge);
        // A second hedge hides where the squad starts.
        map.Fill(10, 125, 50, 1, Terrain.Hedge);
        map.Fill(110, 23, 20, 1, Terrain.LowWall);
        var simulation = new Simulation(map, seed);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 140), 0);
        var gun = simulation.AddSquad(1, SquadType.MachineGun, new(120, 20), MathF.PI / 2);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(Behind, 0, Formation.Line, Freedom: freedom)));
        return (simulation, squad, gun);
    }

    [Fact]
    public void Thrown_back_a_squad_takes_a_way_to_its_goal_that_the_enemy_does_not_see()
    {
        int round = 0, roundAndThere = 0, fit = 0, fitAndThere = 0, shown = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad, _) = WithWayRound((uint)seed);
            bool wentRound = false, isThere = false, isShown = false;
            Run(simulation, 900, () =>
            {
                wentRound |= squad.Tactics.OnBypass;
                // The plan the player sees leads along the far side of the hedge, like the squad.
                isShown |= squad.Tactics.OnBypass && squad.Tactics.Plan.Way.Count(corner => corner.Y > 160) >= 2;
                if (isThere || simulation.World.Tick % Simulation.TicksPerSecond != 0) return;
                var able = squad.Fit.Where(man => man.Condition.Wound < Wound.Severe).ToList();
                isThere = able.Count > 0 && able.Count(man => Vector2.Distance(man.Position, Behind) < 20) * 4 >= able.Count * 3;
            });
            if (wentRound) Interlocked.Increment(ref round);
            if (wentRound && isThere) Interlocked.Increment(ref roundAndThere);
            if (isShown) Interlocked.Increment(ref shown);
            // The machine gun is never put out here. Whoever has half his men left could get there round it.
            if (squad.Fit.Count(man => man.Condition.Wound < Wound.Severe) * 2 < squad.Members.Count) return;
            Interlocked.Increment(ref fit);
            if (isThere) Interlocked.Increment(ref fitAndThere);
        });
        output.WriteLine($"went round {round}, of them arrived {roundAndThere}, half the men left {fit}, of them arrived {fitAndThere}");
        // Over 1,500 runs about one squad in nine goes round and two in three of those arrive. With
        // 100 runs that is 11 and 7, give or take 3: the bars leave room for that.
        Assert.True(round >= 5, $"Only {round} squads looked for a way round.");
        Assert.Equal(round, shown);
        Assert.True(roundAndThere >= 0.4 * round, $"{roundAndThere} of {round} squads that went round arrived.");
        Assert.True(fitAndThere >= 0.7 * fit, $"{fitAndThere} of {fit} squads with half their men left arrived.");
    }

    [Fact]
    public void Told_to_do_exactly_as_ordered_a_squad_does_not_leave_its_way()
    {
        var round = 0;
        Parallel.For(1, 41, seed =>
        {
            var (simulation, squad, _) = WithWayRound((uint)seed, Freedom.Tight);
            var wentRound = false;
            Run(simulation, 400, () => wentRound |= squad.Tactics.OnBypass);
            if (wentRound) Interlocked.Increment(ref round);
        });
        Assert.Equal(0, round);
    }

    private static readonly Vector2 Village = new(100, 118);

    /// <summary>
    /// The picture the player sent: the squad is to take a village on this side of a river. One
    /// enemy squad is known on the far side, beyond the only bridge.
    /// </summary>
    private static (Simulation Simulation, Squad Squad, Squad Enemy) AcrossTheRiver(uint seed, Approach approach)
    {
        var map = new GameMap(200, 200);
        map.Fill(0, 95, 200, 10, Terrain.Water);
        map.Fill(98, 95, 5, 10, Terrain.Road);
        // The houses of the village hide it from the far bank, all but the road to the bridge.
        map.Fill(60, 107, 36, 6, Terrain.Building);
        map.Fill(105, 107, 36, 6, Terrain.Building);
        map.Fill(84, 124, 8, 8, Terrain.Building);
        map.Fill(110, 124, 8, 8, Terrain.Building);
        // A farm beyond the river, where the enemy sits.
        map.Fill(108, 52, 10, 8, Terrain.Building);
        map.Fill(124, 60, 10, 8, Terrain.Building);
        map.Fill(120, 43, 14, 1, Terrain.LowWall);
        var simulation = new Simulation(map, seed);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(100, 165), -MathF.PI / 2);
        // Two men are left of them, and they look the other way.
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(128, 40), -MathF.PI / 2);
        foreach (var man in enemy.Members.Skip(2).ToList()) simulation.World.Combat.Strike(man, Wound.Dead);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(Village, -MathF.PI / 2, Formation.Line, approach)));
        return (simulation, squad, enemy);
    }

    [Theory]
    [InlineData(Approach.Fast)]
    [InlineData(Approach.Careful)]
    public void Sent_to_a_village_a_squad_does_not_cross_the_river_for_an_enemy_beyond_it(Approach approach)
    {
        int crossed = 0, planned = 0, arrived = 0, couldArrive = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad, enemy) = AcrossTheRiver((uint)seed, approach);
            bool hasCrossed = false, hasPlanned = false;
            Run(simulation, 300, () =>
            {
                // The enemy is known all the time, as if somebody watched him and passed it on.
                if (simulation.World.Tick % Simulation.TicksPerSecond == 0 && squad.Leader is { } leader)
                    foreach (var man in enemy.Fit) leader.Knowledge.Learn(man.Id, ContactKind.Infantry, man.Position, 0, simulation.World.Tick);
                hasCrossed |= squad.Fit.Any(man => man.Position.Y < 95);
                hasPlanned |= squad.Tactics.Drill is Drill.Flank or Drill.Assault;
            });
            if (hasCrossed) Interlocked.Increment(ref crossed);
            if (hasPlanned) Interlocked.Increment(ref planned);
            var able = squad.Fit.Where(man => man.Condition.Wound < Wound.Severe).ToList();
            if (able.Count * 2 < squad.Members.Count) return;
            Interlocked.Increment(ref couldArrive);
            if (able.Count(man => Vector2.Distance(man.Position, Village) < 25) * 4 >= able.Count * 3) Interlocked.Increment(ref arrived);
        });
        output.WriteLine($"RIVER {approach}: crossed the river {crossed}, went round or stormed {planned}, could arrive {couldArrive}, arrived {arrived}");
        Assert.Equal(0, crossed);
        Assert.Equal(0, planned);
        Assert.True(arrived >= 0.9 * couldArrive, $"{arrived} of {couldArrive} squads that still could are in the village.");
    }
}
