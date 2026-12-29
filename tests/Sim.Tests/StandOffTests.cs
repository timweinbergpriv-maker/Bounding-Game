using System.Numerics;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests;

/// <summary>What a leader does not ask of his squad: to lie in fire it cannot answer, or to attack with a handful of men.</summary>
public class StandOffTests(ITestOutputHelper output)
{
    private const int Runs = 40;
    private static readonly Vector2 Goal = new(300, 100);

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    [Fact]
    public void Caught_in_the_open_by_a_gun_it_cannot_find_a_squad_gets_out_of_the_fire_and_keeps_its_goal()
    {
        int caught = 0, gotOut = 0, keptGoal = 0, down = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            // Bare ground, and a machine gun behind a wall that sees further than the squad can make it out.
            var map = new GameMap(340, 200);
            map.Fill(296, 92, 1, 16, Terrain.LowWall);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 100), 0);
            simulation.AddSquad(1, SquadType.MachineGun, Goal, MathF.PI);
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(Goal, 0, Formation.Line)));
            bool wasCaught = false, hasGotOut = false, hadGoalThroughout = true;
            Run(simulation, 150, () =>
            {
                wasCaught |= squad.Tactics.Report == "Unter Beschuss, Gegner nicht zu sehen";
                hasGotOut |= squad.Tactics.Report == "Zieht sich zurück, liegt ohne Deckung im Feuer";
                hadGoalThroughout &= squad.HasDestination && squad.OrderCentre == Goal;
            });
            if (!wasCaught) return;
            Interlocked.Increment(ref caught);
            if (hasGotOut) Interlocked.Increment(ref gotOut);
            if (hadGoalThroughout) Interlocked.Increment(ref keptGoal);
            Interlocked.Add(ref down, squad.Members.Count(man => !man.Condition.IsConscious));
        });
        output.WriteLine($"caught {caught} of {Runs}, got out {gotOut}, kept the goal {keptGoal}, down {down / (float)Math.Max(caught, 1):0.0} each");
        Assert.True(caught >= Runs / 2, $"Only {caught} squads were caught by the gun.");
        Assert.True(gotOut >= caught * 0.8, $"Only {gotOut} of {caught} squads got out of the fire.");
        Assert.Equal(caught, keptGoal);
    }

    [Fact]
    public void A_handful_of_men_does_not_attack_even_beside_a_whole_squad()
    {
        int met = 0, attacked = 0, keptGoal = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(220, 80);
            map.Fill(147, 30, 1, 20, Terrain.LowWall);
            map.Fill(60, 5, 1, 70, Terrain.Hedge);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
            var whole = simulation.AddSquad(0, SquadType.Rifle, new(30, 50), 0);
            var enemy = simulation.AddSquad(1, SquadType.Rifle, new(150, 40), MathF.PI);
            // Two men of the squad are still on their feet when it is sent on together with a whole one,
            // against three behind a wall. They have had the time to steady themselves behind the hedge.
            foreach (var man in enemy.Members.Skip(3).ToList()) simulation.World.Combat.Strike(man, Wound.Dead);
            foreach (var man in squad.Members.Skip(2).ToList()) simulation.World.Combat.Strike(man, Wound.Severe);
            Run(simulation, 120);
            var goal = new Vector2(190, 40);
            simulation.Submit(0, new MoveCommand([squad.Id, whole.Id], new Order(goal, 0, Formation.Line)));
            bool hasMet = false, hasAttacked = false, hadGoalThroughout = true;
            Run(simulation, 150, () =>
            {
                hasMet |= squad.IsInCombat;
                hasAttacked |= squad.Tactics.Drill is Drill.Bounding or Drill.Assault or Drill.Flank;
                hadGoalThroughout &= squad.HasDestination && Vector2.Distance(squad.OrderCentre, goal) < 30;
            });
            if (!hasMet) return;
            Interlocked.Increment(ref met);
            if (hasAttacked) Interlocked.Increment(ref attacked);
            if (hadGoalThroughout) Interlocked.Increment(ref keptGoal);
        });
        output.WriteLine($"met the enemy {met} of {Runs}, attacked {attacked}, kept the goal {keptGoal}");
        Assert.True(met >= Runs / 2, $"Only {met} squads met the enemy.");
        Assert.True(attacked <= met / 10, $"{attacked} of {met} squads of two men attacked.");
        Assert.Equal(met, keptGoal);
    }
}
