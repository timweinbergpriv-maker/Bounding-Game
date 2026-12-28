using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Armoured vehicles: how they drive, what they do to infantry and what stops them.</summary>
public class VehicleTests
{
    private static List<SimEvent> Run(Simulation simulation, float seconds, Action? each = null)
    {
        var events = new List<SimEvent>();
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            events.AddRange(simulation.Events);
            each?.Invoke();
        }
        return events;
    }

    private static void Go(Simulation simulation, Squad squad, Vector2 place, FireRule rule = FireRule.Free) =>
        simulation.Submit(squad.Player, new MoveCommand([squad.Id], new Order(place) { Approach = Approach.Fast, FireRule = rule }));

    [Fact]
    public void A_carrier_drives_round_houses_and_never_through_them()
    {
        var map = new GameMap(200, 120);
        map.AddBuilding(Houses.Plan(90, 45, 12, 30, 6, -1, 0));
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.Carrier, new(20, 60), 0);
        var vehicle = squad.Vehicle!;
        Go(simulation, squad, new(170, 60));
        Run(simulation, 60, () => Assert.Null(map.HouseAt(vehicle.Position)));
        Assert.True(Vector2.Distance(vehicle.Position, new(170, 60)) < 4, vehicle.Position.ToString());
        Assert.All(squad.Members, man => Assert.Equal(vehicle.Position, man.Position));
    }

    [Fact]
    public void Two_carriers_meeting_head_on_get_past_each_other()
    {
        var simulation = new Simulation(new GameMap(200, 60), 1);
        var (a, b) = (simulation.AddSquad(0, SquadType.Carrier, new(20, 30), 0), simulation.AddSquad(0, SquadType.Carrier, new(180, 30), MathF.PI));
        Go(simulation, a, new(180, 30));
        Go(simulation, b, new(20, 30));
        Run(simulation, 60);
        Assert.True(Vector2.Distance(a.Vehicle!.Position, new(180, 30)) < 6, a.Vehicle.Position.ToString());
        Assert.True(Vector2.Distance(b.Vehicle!.Position, new(20, 30)) < 6, b.Vehicle.Position.ToString());
    }

    private static (int Men, int Vehicles, int Stopped) Fight(SquadType enemies, int runs)
    {
        int men = 0, vehicles = 0, stopped = 0;
        for (var run = 1; run <= runs; run++)
        {
            var simulation = new Simulation(new GameMap(300, 120), (uint)run);
            var carrier = simulation.AddSquad(0, SquadType.Carrier, new(30, 60), 0);
            var others = simulation.AddSquad(1, enemies, new(200, 60), MathF.PI);
            Go(simulation, carrier, new(120, 60));
            Run(simulation, 90);
            men += others.Members.Count(man => !man.Condition.IsConscious);
            if (carrier.Vehicle is null) vehicles++;
            if (carrier.Vehicle is not { } vehicle || Vector2.Distance(vehicle.Position, new(120, 60)) > 20) stopped++;
        }
        return (men, vehicles, stopped);
    }

    [Fact]
    public void Rifles_do_nothing_to_a_carrier_but_its_gun_hurts_them()
    {
        var (men, vehicles, stopped) = Fight(SquadType.Rifle, 20);
        Assert.Equal((0, 0), (vehicles, stopped));
        Assert.True(men >= 40, $"{men} of 160 men");
    }

    [Fact]
    public void An_anti_tank_squad_stops_a_carrier_more_often_than_not()
    {
        var (men, vehicles, stopped) = Fight(SquadType.AntiTank, 30);
        // Some burn, others back out of reach of the rockets with a hole in the hull.
        Assert.InRange(vehicles, 6, 25);
        Assert.InRange(stopped, 18, 30);
        Assert.True(men > 0);
    }

    [Fact]
    public void Of_a_burnt_out_carrier_some_get_away_on_foot()
    {
        var free = 0;
        for (var run = 1u; run <= 20; run++)
        {
            var simulation = new Simulation(new GameMap(100, 60), run);
            var squad = simulation.AddSquad(0, SquadType.Carrier, new(50, 30), 0);
            var vehicle = squad.Vehicle!;
            while (!vehicle.IsWreck) simulation.World.Vehicles.Strike(vehicle.Position, Explosive.Shell);
            Assert.Null(squad.Vehicle);
            Run(simulation, 2);
            var men = squad.Fit.ToList();
            Assert.All(men, man => Assert.True(man.Vehicle is null && vehicle.DistanceTo(man.Position) > 0));
            free += men.Count;
        }
        Assert.InRange(free, 18, 42);
    }

    [Fact]
    public void A_squad_walks_around_a_wreck()
    {
        var simulation = new Simulation(new GameMap(100, 60), 1);
        var wreck = simulation.AddSquad(0, SquadType.Carrier, new(50, 30), 0.4f).Vehicle!;
        while (!wreck.IsWreck) simulation.World.Vehicles.Strike(wreck.Position, Explosive.Shell);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        Go(simulation, squad, new(70, 30));
        Run(simulation, 60);
        Assert.All(squad.Members, man => Assert.True(man.Position.X > 58, $"{man.Id} at {man.Position}"));
    }

    [Fact]
    public void The_enemy_sees_a_vehicle_but_not_the_men_in_it()
    {
        var simulation = new Simulation(new GameMap(200, 60), 1);
        simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        var crew = simulation.AddSquad(1, SquadType.Carrier, new(150, 30), MathF.PI);
        simulation.Submit(1, new ConductCommand([crew.Id], FireRule: FireRule.Hold));
        Run(simulation, 10);
        var snapshot = simulation.TakeSnapshot(0);
        var vehicle = Assert.Single(snapshot.Vehicles);
        Assert.Equal(crew.Id, vehicle.SquadId);
        Assert.All(snapshot.Soldiers.Where(man => man.Player == 1), man => Assert.True(man.IsAboard));
        Assert.Empty(new Simulation(new GameMap(50, 50), 1).TakeSnapshot(0).Vehicles);
    }

    [Fact]
    public void Right_click_sends_a_carrier_to_fire_at_an_enemy_but_not_into_a_house()
    {
        var simulation = new Simulation(new GameMap(300, 60), 1);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(30, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(270, 30), MathF.PI);
        var commands = TargetOrders.For(simulation.Map, simulation.TakeSnapshot(0), 0, [carrier.Id], new OrderTarget(TargetKind.Enemy, new(270, 30)), new Order(default));
        Assert.Equal([carrier.Id], Assert.IsType<AttackCommand>(Assert.Single(commands)).SquadIds);
        simulation.Submit(0, commands[0]);
        Run(simulation, 40);
        // Near enough to fire, but not in the middle of them.
        Assert.InRange(Vector2.Distance(carrier.Vehicle!.Position, new(270, 30)), 30, 200);

        Assert.Empty(TargetOrders.For(simulation.Map, simulation.TakeSnapshot(0), 0, [carrier.Id], new OrderTarget(TargetKind.Wounded, new(30, 40)), new Order(default)));
    }

    [Fact]
    public void Drones_damage_a_carrier_and_several_destroy_it()
    {
        int damaged = 0, wrecks = 0;
        for (var run = 1u; run <= 12; run++)
        {
            var map = new GameMap(200, 80);
            for (var z = 0; z < map.Depth; z++) map.Set(90, z, Terrain.Building);
            var simulation = new Simulation(map, run);
            var pilots = simulation.AddSquad(0, SquadType.Drone, new(40, 40), 0);
            var vehicle = simulation.AddSquad(1, SquadType.Carrier, new(150, 40), MathF.PI).Vehicle!;
            simulation.Submit(0, new ActCommand([pilots.Id], Deed.DroneStrike, vehicle.Position));
            Run(simulation, 25);
            if (vehicle.Damage > 0.2f) damaged++;
            for (var i = 0; i < 5; i++)
            {
                simulation.Submit(0, new ActCommand([pilots.Id], Deed.DroneStrike, vehicle.Position));
                Run(simulation, 25);
            }
            if (vehicle.IsWreck) wrecks++;
        }
        Assert.InRange(damaged, 4, 12);
        Assert.InRange(wrecks, 6, 12);
    }

    [Fact]
    public void At_the_base_a_carrier_gets_magazines_and_is_mended()
    {
        var simulation = OperationTests.Quiet();
        var side = simulation.World.Operation!.Sides[0];
        var vehicle = simulation.AddSquad(0, SquadType.Carrier, side.Base.Centre + new Vector2(0, 14), 0).Vehicle!;
        var far = simulation.AddSquad(0, SquadType.Carrier, side.Base.Centre + new Vector2(0, 80), 0).Vehicle!;
        (vehicle.Damage, far.Damage, vehicle.Commander.Weapon.SpareMagazines) = (0.5f, 0.5f, 18);
        side.Supply = 200;
        Run(simulation, 60);
        Assert.Equal(vehicle.Values.SpareMagazines, vehicle.Commander.Weapon.SpareMagazines);
        Assert.Equal(0, vehicle.Damage, 0.01f);
        Assert.Equal(0.5f, far.Damage);
        Assert.True(side.Supply < 200);
    }
}
