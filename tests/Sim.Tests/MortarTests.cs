using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The mortar squad: bombs on order, bombs on what others report, and what it leaves alone.</summary>
public class MortarTests
{
    private const int Runs = 60;
    private static readonly MortarValues Rules = Balance.Default.Mortar;

    private static List<SimEvent> Run(Simulation simulation, float seconds)
    {
        var events = new List<SimEvent>();
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            events.AddRange(simulation.Events);
        }
        return events;
    }

    private static Soldier Gunner(Squad squad) => squad.Members.Single(man => man.Gear is not null);

    [Fact]
    public void An_order_brings_a_salvo_that_gets_closer_while_somebody_watches()
    {
        var target = new Vector2(230, 40);
        var (first, last) = (0f, 0f);
        for (uint seed = 1; seed <= 20; seed++)
        {
            var simulation = new Simulation(new GameMap(300, 80), seed);
            var squad = simulation.AddSquad(0, SquadType.Mortar, new(50, 40), 0);
            simulation.AddSquad(0, SquadType.Rifle, new(150, 40), 0);
            simulation.Submit(0, new ActCommand([squad.Id], Deed.Bombard, target));
            var bombs = Run(simulation, 60).OfType<MortarEvent>().Select(bomb => new Vector2(bomb.To.X, bomb.To.Z)).ToList();
            Assert.Equal(Rules.BombsOrdered, bombs.Count);
            Assert.All(bombs, bomb => Assert.True(Vector2.Distance(bomb, target) <= Rules.Scatter + 0.1f));
            first += Vector2.Distance(bombs[0], target);
            last += Vector2.Distance(bombs[^1], target);
        }
        Assert.True(last < first * 0.7f, $"{last / 20:0.0} statt {first / 20:0.0} m");
    }

    [Fact]
    public void No_bombs_near_the_own_men_too_close_or_from_under_a_roof()
    {
        var map = new GameMap(300, 80);
        var house = Houses.Plan(40, 35, 10, 8, 6, -1, 0);
        map.AddBuilding(house);
        var simulation = new Simulation(map, 4);
        var inside = simulation.AddSquad(0, SquadType.Mortar, new(45, 39), 0);
        var outside = simulation.AddSquad(0, SquadType.Mortar, new(80, 60), 0);
        simulation.AddSquad(0, SquadType.Rifle, new(200, 60), 0);
        simulation.Submit(0, new ActCommand([outside.Id], Deed.Bombard, new(210, 60)));
        Assert.Empty(Run(simulation, 20).OfType<MortarEvent>());
        simulation.Submit(0, new ActCommand([outside.Id], Deed.Bombard, new(110, 60)));
        Assert.Empty(Run(simulation, 20).OfType<MortarEvent>());
        Assert.False(simulation.World.Mortars.CanFireFrom(Gunner(inside).Position));
    }

    [Fact]
    public void Bombs_on_a_machine_gun_that_others_report_help_them_without_hitting_them()
    {
        var (with, ownWith) = Losses(hasMortar: true);
        var (without, ownWithout) = Losses(hasMortar: false);
        Assert.True(with > without + 0.15f, $"Gegner: {with:P0} statt {without:P0} Ausfälle");
        Assert.True(ownWith < ownWithout + 0.05f, $"Eigene: {ownWith:P0} statt {ownWithout:P0} Ausfälle");

        static (float Enemy, float Own) Losses(bool hasMortar)
        {
            int enemies = 0, own = 0;
            Parallel.For(1, Runs + 1, seed =>
            {
                var map = new GameMap(300, 80);
                for (var z = 20; z < 60; z++)
                {
                    map.Set(140, z, Terrain.LowWall);
                    map.Set(230, z, Terrain.LowWall);
                }
                var simulation = new Simulation(map, (uint)seed);
                var rifles = simulation.AddSquad(0, SquadType.Rifle, new(138, 40), 0);
                var mortar = simulation.AddSquad(0, SquadType.Mortar, new(25, 40), 0);
                var gun = simulation.AddSquad(1, SquadType.MachineGun, new(232, 40), MathF.PI);
                if (!hasMortar) foreach (var man in mortar.Members) man.Gear = null;
                Run(simulation, 150);
                Interlocked.Add(ref enemies, gun.Members.Count(man => !man.Condition.IsConscious));
                Interlocked.Add(ref own, rifles.Members.Count(man => !man.Condition.IsConscious));
            });
            return (enemies / (3f * Runs), own / (8f * Runs));
        }
    }
}
