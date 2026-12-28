using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Men who have lost their nerve, and leaders who think before they send theirs forward.</summary>
public class RetreatTests
{
    private const int Runs = 40;

    /// <summary>A squad that has lost its nerve under the fire of an enemy in the east, with a wall somewhere.</summary>
    private static (Simulation Simulation, Squad Squad) BrokenSquad(int seed, int squadX, int wallX)
    {
        var map = new GameMap(160, 60);
        map.Fill(wallX, 14, 1, 32, Terrain.LowWall);
        var simulation = new Simulation(map, (uint)seed);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(squadX, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(130, 30), MathF.PI);
        return (simulation, squad);
    }

    /// <summary>How far west of where he lost his nerve each man is 20 s later, for all men who can still walk.</summary>
    private static List<float> WaysBack(int squadX, int wallX, float settleSeconds)
    {
        var ways = new List<float>();
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad) = BrokenSquad(seed, squadX, wallX);
            for (var tick = 0; tick < settleSeconds * Simulation.TicksPerSecond; tick++) simulation.Step();
            var start = squad.Members.ToDictionary(m => m.Id, m => m.Position.X);
            for (var tick = 0; tick < 20 * Simulation.TicksPerSecond; tick++)
            {
                // Their nerve is kept down, so that the question is only where they go.
                foreach (var man in squad.Members) man.Condition.ChangeMorale(-100);
                simulation.Step();
            }
            lock (ways)
                ways.AddRange(squad.Members.Where(m => m.Condition is { IsConscious: true, Wound: < Wound.Severe })
                    .Select(m => start[m.Id] - m.Position.X));
        });
        return ways;
    }

    [Fact]
    public void A_broken_man_behind_a_wall_stays_behind_it()
    {
        // The squad has ten seconds to get down behind the wall in front of it.
        var ways = WaysBack(squadX: 27, wallX: 30, settleSeconds: 10);
        var ran = ways.Count(way => way > 12);
        Assert.True(ran < 0.15 * ways.Count, $"{ran} of {ways.Count} men ran from behind the wall.");
    }

    [Fact]
    public void A_broken_man_in_the_open_runs_no_further_than_the_next_cover()
    {
        // The wall stands twelve metres behind them.
        var ways = WaysBack(squadX: 52, wallX: 40, settleSeconds: 3);
        var behindTheWall = ways.Count(way => way is > 8 and < 20);
        var ranOn = ways.Count(way => way >= 20);
        Assert.True(behindTheWall > 0.5 * ways.Count, $"{behindTheWall} of {ways.Count} men stopped behind the wall. ");
        Assert.True(ranOn < 0.15 * ways.Count, $"{ranOn} of {ways.Count} men ran on past the wall.");
    }

    [Fact]
    public void A_leader_does_not_send_his_men_round_into_a_stronger_enemy()
    {
        var flanked = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(220, 140);
            map.Fill(167, 52, 1, 16, Terrain.LowWall);
            map.Fill(30, 82, 175, 1, Terrain.Hedge);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 54), 0);
            var second = simulation.AddSquad(0, SquadType.Rifle, new(40, 70), 0);
            // A machine gun behind a wall, as in the battle they win by going round, but with two squads beside it.
            simulation.AddSquad(1, SquadType.MachineGun, new(170, 60), MathF.PI);
            simulation.AddSquad(1, SquadType.Rifle, new(170, 38), MathF.PI);
            simulation.AddSquad(1, SquadType.Rifle, new(174, 46), MathF.PI);
            simulation.Submit(0, new MoveCommand([squad.Id, second.Id], new Order(new(170, 60), 0, Formation.Line)));

            var hasFlanked = false;
            for (var tick = 0; tick < 150 * Simulation.TicksPerSecond; tick++)
            {
                var (before, beforeSecond) = (squad.Tactics.Drill, second.Tactics.Drill);
                simulation.Step();
                hasFlanked |= squad.Tactics.Drill == Drill.Flank && before != Drill.Flank;
                hasFlanked |= second.Tactics.Drill == Drill.Flank && beforeSecond != Drill.Flank;
            }
            if (hasFlanked) Interlocked.Increment(ref flanked);
        });
        Assert.True(flanked < 0.2 * Runs, $"Two squads went round three in {flanked} of {Runs} battles.");
    }
}
