using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The anti-tank squad: what its rockets do, and when it fires them by itself.</summary>
public class RocketTests
{
    private const int Runs = 60;

    private static (Simulation Simulation, Building House, Squad Rockets) Meadow(uint seed, float distance = 70)
    {
        var map = new GameMap(200, 80);
        var house = Houses.Plan(130, 35, 10, 8, 6, -1, 0);
        map.AddBuilding(house);
        var simulation = new Simulation(map, seed);
        var squad = simulation.AddSquad(0, SquadType.AntiTank, new(130 - distance, 39), 0);
        return (simulation, house, squad);
    }

    private static Vector2 Middle(Building house) => new(house.X + house.Width / 2f, house.Z + house.Depth / 2f);

    private static List<SimEvent> Run(Simulation simulation, float seconds, Func<bool>? until = null)
    {
        var events = new List<SimEvent>();
        for (var i = 0; i < seconds * Simulation.TicksPerSecond && until?.Invoke() != true; i++)
        {
            simulation.Step();
            events.AddRange(simulation.Events);
        }
        return events;
    }

    private static int RocketsLeft(Squad squad) => squad.Members.Sum(man => man.Gear?.Left ?? 0);

    [Fact]
    public void Ordered_rockets_fly_hit_and_run_out()
    {
        var (simulation, house, squad) = Meadow(3);
        var wall = new Vector2(house.X + 0.5f, house.Z + 2.5f);
        for (var shot = 1; shot <= 5; shot++)
        {
            simulation.Submit(0, new ActCommand([squad.Id], Deed.Bombard, wall));
            var events = Run(simulation, 16);
            Assert.Equal(shot <= 4 ? 1 : 0, events.OfType<RocketEvent>().Count());
            Assert.Equal(4 - Math.Min(shot, 4), RocketsLeft(squad));
        }
        Assert.True(house.Damage > 0);
    }

    [Fact]
    public void Four_rockets_tear_a_hole_into_a_wall_but_leave_the_house_standing()
    {
        var (simulation, house, squad) = Meadow(11);
        var wall = new Vector2(house.X + 0.5f, house.Z + 2.5f);
        for (var shot = 0; shot < 4; shot++)
        {
            simulation.Submit(0, new ActCommand([squad.Id], Deed.Bombard, wall));
            Run(simulation, 16);
        }
        Assert.NotEqual(HouseCondition.Intact, house.Condition);
        Assert.NotEqual(HouseCondition.Ruin, house.Condition);
        var gaps = Enumerable.Range(house.Z, house.Depth).Count(z => simulation.Map[house.X, z] is not (Terrain.Building or Terrain.Window or Terrain.Door));
        Assert.True(gaps > 0);
    }

    [Fact]
    public void Nobody_fires_a_rocket_too_close_or_near_his_own_men()
    {
        var (simulation, house, squad) = Meadow(5, distance: 12);
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Bombard, new Vector2(house.X + 0.5f, house.Z + 2.5f)));
        Assert.Empty(Run(simulation, 10).OfType<RocketEvent>());
    }

    /// <summary>Behind a wall and beside a rifle squad, as a leader would place them.</summary>
    [Fact]
    public void Rockets_drive_a_machine_gun_out_of_a_house_when_bullets_do_not()
    {
        var (with, without) = (LossesInside(hasLauncher: true), LossesInside(hasLauncher: false));
        Assert.True(with > without + 0.25f, $"{with:P0} statt {without:P0} Ausfälle");

        static float LossesInside(bool hasLauncher)
        {
            var losses = 0;
            Parallel.For(1, Runs + 1, seed =>
            {
                var (simulation, house, squad) = Meadow((uint)seed);
                for (var z = 20; z < 62; z++) simulation.Map.Set(62, z, Terrain.LowWall);
                simulation.AddSquad(0, SquadType.Rifle, new(60, 52), 0);
                var enemy = simulation.AddSquad(1, SquadType.MachineGun, Middle(house), MathF.PI);
                if (!hasLauncher) foreach (var man in squad.Members) man.Gear = null;
                Run(simulation, 90);
                Interlocked.Add(ref losses, enemy.Members.Count(man => !man.Condition.IsConscious));
            });
            return losses / (3f * Runs);
        }
    }

    [Fact]
    public void The_next_man_takes_over_the_launcher()
    {
        var (simulation, _, squad) = Meadow(7);
        var gunner = squad.Members.Single(man => man.Gear is not null);
        simulation.World.Combat.Strike(gunner, Wound.Dead);
        Run(simulation, 60);
        Assert.Null(gunner.Gear);
        Assert.Contains(squad.Members, man => man != gunner && man.Gear is { Left: 4 });
    }

    [Fact]
    public void Only_riflemen_with_a_launcher_answer_the_order()
    {
        var (simulation, house, _) = Meadow(9);
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new(70, 50), 0);
        simulation.Submit(0, new ActCommand([rifles.Id], Deed.Bombard, Middle(house)));
        var events = Run(simulation, 10);
        Assert.Empty(events.OfType<RocketEvent>());
        Assert.Empty(events.OfType<RadioEvent>());
    }
}
