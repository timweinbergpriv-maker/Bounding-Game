using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The anti-tank squad: what its rockets do, and when it fires them by itself.</summary>
public class RocketTests
{
    private const int Runs = 60;

    private static (Simulation Simulation, Building House, Squad Rockets) Meadow(uint seed, float distance = 70, float height = 6)
    {
        var map = new GameMap(200, 80);
        var house = Houses.Plan(130, 35, 10, 8, height, -1, 0);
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

    /// <summary>
    /// Behind a wall and beside a rifle squad, as a leader would place them. Upstairs a machine gun is easier to hit with bullets, too.
    /// Whoever lives through a rocket gets out of the house, so fewer of them fall in it than before they did that.
    /// </summary>
    [Theory]
    [InlineData(4, 0.1f)]
    [InlineData(6, 0.1f)]
    public void Rockets_drive_a_machine_gun_out_of_a_house_when_bullets_do_not(float height, float more)
    {
        var (with, without) = (Fight(hasLauncher: true, height), Fight(hasLauncher: false, height));
        Assert.True(with.Losses > without.Losses + more, $"{with.Losses:P0} statt {without.Losses:P0} Ausfälle");
        Assert.True(with.StillInside < without.StillInside * 0.7f, $"{with.StillInside:P0} statt {without.StillInside:P0} der Einsatzfähigen sind noch im Haus");

        static (float Losses, float StillInside) Fight(bool hasLauncher, float height)
        {
            int losses = 0, fit = 0, inside = 0;
            Parallel.For(1, Runs + 1, seed =>
            {
                var (simulation, house, squad) = Meadow((uint)seed, height: height);
                for (var z = 20; z < 62; z++) simulation.Map.Set(62, z, Terrain.LowWall);
                simulation.AddSquad(0, SquadType.Rifle, new(60, 52), 0);
                var enemy = simulation.AddSquad(1, SquadType.MachineGun, Middle(house), MathF.PI);
                if (!hasLauncher) foreach (var man in squad.Members) man.Gear = null;
                Run(simulation, 90);
                Interlocked.Add(ref losses, enemy.Members.Count(man => !man.Condition.IsConscious));
                Interlocked.Add(ref fit, enemy.Fit.Count());
                Interlocked.Add(ref inside, enemy.Fit.Count(man => simulation.Map.HouseAt(man.Position) is not null));
            });
            return (losses / (3f * Runs), fit == 0 ? 0 : inside / (float)fit);
        }
    }

    /// <summary>The carrier holds its fire, so nothing but the order keeps the gunner from firing.</summary>
    [Fact]
    public void On_the_march_the_gunner_stops_for_armour_in_view_but_for_nothing_else()
    {
        int atArmour = 0, atHouse = 0;
        for (var seed = 1u; seed <= 20; seed++)
        {
            atArmour += RocketsOnTheWay(seed, SquadType.Carrier);
            atHouse += RocketsOnTheWay(seed, SquadType.MachineGun);
        }
        Assert.True(atArmour >= 18, $"{atArmour} rockets at the carrier in 20 marches");
        Assert.Equal(0, atHouse);

        static int RocketsOnTheWay(uint seed, SquadType enemies)
        {
            var map = new GameMap(320, 120);
            var house = Houses.Plan(170, 20, 10, 8, 6, -1, 0);
            map.AddBuilding(house);
            var simulation = new Simulation(map, seed);
            var squad = simulation.AddSquad(0, SquadType.AntiTank, new(30, 90), 0);
            var enemy = simulation.AddSquad(1, enemies, enemies == SquadType.Carrier ? new(170, 50) : Middle(house), MathF.PI);
            simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(300, 90))));
            // Counted only while the gunner still has a way to go.
            var rockets = 0;
            for (var tick = 0; tick < 30 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                var gunner = squad.Members.First(man => man.Gear is not null);
                if (gunner.OrderedPlace is not null) rockets += simulation.Events.OfType<RocketEvent>().Count();
            }
            return rockets;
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
