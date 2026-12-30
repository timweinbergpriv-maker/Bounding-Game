using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>An attack gets to the enemy whatever pace the player has set for the way.</summary>
public class AttackPaceTests
{
    private const int Runs = 24;

    [Theory]
    [InlineData(Approach.Careful)]
    [InlineData(Approach.Stealthy)]
    public void Two_squads_and_a_machine_gun_fight_their_way_to_a_squad_behind_a_wall(Approach approach)
    {
        // Creeping, the bounds were made at a crawl of two men at a time: after five minutes the squads
        // still lay 60 m in front of the wall. Under fire a bound is run.
        var won = 0;
        Parallel.For(0, Runs, seed =>
        {
            var map = new GameMap(300, 160);
            for (var z = 40; z < 120; z += 3)
            {
                map.Set(110, z, Terrain.LowWall);
                map.Set(150, z + 1, Terrain.Hedge);
            }
            for (var z = 70; z < 92; z++) map.Set(199, z, Terrain.LowWall);
            var simulation = new Simulation(map, (uint)seed + 1);
            var defenders = simulation.AddSquad(1, SquadType.Rifle, new(201, 80), MathF.PI);
            for (var i = 0; i < 30 * Simulation.TicksPerSecond; i++) simulation.Step();
            Squad[] attackers =
            [
                simulation.AddSquad(0, SquadType.Rifle, new(60, 66), 0), simulation.AddSquad(0, SquadType.Rifle, new(60, 94), 0),
                simulation.AddSquad(0, SquadType.MachineGun, new(56, 80), 0),
            ];
            var start = attackers.Sum(squad => squad.Fit.Count());
            simulation.Submit(0, new AttackCommand([.. attackers.Select(squad => squad.Id)], new Order(new(201, 80), 0, Formation.Line, approach)));
            for (var i = 0; i < 300 * Simulation.TicksPerSecond; i++) simulation.Step();
            if (defenders.Fit.Count() <= 1 && attackers.Sum(squad => squad.Fit.Count()) * 2 >= start) Interlocked.Increment(ref won);
        });
        Assert.True(won >= Runs * 3 / 4, $"The attack succeeded in {won} of {Runs} battles.");
    }
}
