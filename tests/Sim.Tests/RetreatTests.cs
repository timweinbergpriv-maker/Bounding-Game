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
    private static List<float> WaysBack(int squadX, int wallX, float settleSeconds) => [.. Ends(squadX, wallX, settleSeconds).Select(end => end.Way)];

    /// <summary>The same, with where each man is in the end.</summary>
    private static List<(float Way, float X)> Ends(int squadX, int wallX, float settleSeconds)
    {
        var ways = new List<(float Way, float X)>();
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
                    .Select(m => (start[m.Id] - m.Position.X, m.Position.X)));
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
        // The wall stands twelve metres behind them. Some set out for it before they lose their nerve,
        // so where they end up counts, not how far they still had to go.
        var ways = Ends(squadX: 52, wallX: 40, settleSeconds: 3);
        var behindTheWall = ways.Count(end => end.X is > 32 and < 40);
        var ranOn = ways.Count(end => end.X <= 32);
        Assert.True(behindTheWall > 0.5 * ways.Count, $"{behindTheWall} of {ways.Count} men stopped behind the wall. ");
        Assert.True(ranOn < 0.15 * ways.Count, $"{ranOn} of {ways.Count} men ran on past the wall.");
    }

    [Fact]
    public void A_way_round_is_planned_against_every_group_of_enemies_the_leader_knows()
    {
        var simulation = new Simulation(new GameMap(200, 200), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 100), 0);
        var leader = squad.Leader!;
        // Three groups of three: at the objective, to the north of it and far behind it.
        Vector2[] groups = [new(120, 100), new(125, 60), new(170, 110)];
        for (var i = 0; i < 9; i++)
            leader.Knowledge.Learn(100 + i, ContactKind.Infantry, groups[i / 3] + new Vector2(i % 3 * 2, i % 2 * 3), 0, 0);
        var threats = leader.Knowledge.Contacts.ToList();

        var spots = Tactics.Groups(groups[0], threats);

        Assert.Equal(groups[0], spots[0]);
        Assert.All(groups, group => Assert.Contains(spots, spot => Vector2.Distance(spot, group) < 12));
        // One group gives one place, however many men it has.
        var alone = threats.Where(c => Vector2.Distance(c.Position, groups[0]) < 12).ToList();
        Assert.Single(Tactics.Groups(groups[0], alone));
    }
}
