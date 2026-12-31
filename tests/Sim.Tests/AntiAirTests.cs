using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The anti-aircraft vehicle: its radar finds drones from afar, and its gun brings them down.</summary>
public class AntiAirTests
{
    private static readonly VehicleValues Values = Balance.Default.Vehicles[VehicleType.AntiAir];
    private static readonly DroneRules Rules = Balance.Default.Drones;

    private static List<SimEvent> Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        var events = new List<SimEvent>();
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            events.AddRange(simulation.Events);
            afterEachStep?.Invoke();
        }
        return events;
    }

    private static Squad Team(Simulation simulation, Vector2 place)
    {
        var squad = simulation.AddSquad(0, SquadType.Drone, place, 0);
        simulation.Submit(0, new ConductCommand([squad.Id], Freedom: Freedom.Tight));
        return squad;
    }

    /// <summary>Strike drones on ordered targets among men who stand so far beside the vehicle and do not fire themselves.</summary>
    private static (int Sent, int Burst) Strikes(uint seed, float beside, bool hasVehicle = true, bool isMoving = false)
    {
        var map = new GameMap(400, 200);
        // It hides the pilots, or they would be shot and not their drones.
        for (var z = 0; z < 200; z++) map.Set(90, z, Terrain.Building);
        var simulation = new Simulation(map, seed);
        var team = Team(simulation, new(40, 100));
        var men = simulation.AddSquad(1, SquadType.Medic, new(260, 100), MathF.PI);
        simulation.Submit(1, new ConductCommand([men.Id], Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        foreach (var man in men.Members)
        {
            while (man.Weapon.Rounds > 0) man.Weapon.Spend();
            man.Weapon.SpareMagazines = 0;
        }
        if (hasVehicle)
        {
            var vehicle = simulation.AddSquad(1, SquadType.AntiAir, new(270, 100 + beside), MathF.PI);
            if (isMoving) simulation.Submit(1, new MoveCommand([vehicle.Id], new Order(new(270, 100 - beside), Approach: Approach.Careful)));
        }
        var burst = 0;
        for (var i = 0; i < 6; i++)
        {
            simulation.Submit(0, new ActCommand([team.Id], Deed.DroneStrike, new(260, 100)));
            burst += Run(simulation, 30).OfType<BlastEvent>().Count(blast => blast.Explosive == Explosive.DroneCharge
                && Vector2.Distance(new(blast.Position.X, blast.Position.Z), new(260, 100)) < 20);
        }
        return (Rules.Kinds[DroneKind.Strike].Stock - simulation.TakeSnapshot(0).Air.Teams.Single().Strikes, burst);
    }

    [Theory]
    [InlineData(20, false, 0.25f)]
    [InlineData(70, false, 0.55f)]
    [InlineData(40, true, 0.45f)]
    public void Few_strike_drones_get_through_to_men_near_it(float beside, bool isMoving, float most)
    {
        var with = Enumerable.Range(1, 12).Select(seed => Strikes((uint)seed, beside, isMoving: isMoving)).ToList();
        var without = Enumerable.Range(1, 12).Select(seed => Strikes((uint)seed, beside, hasVehicle: false)).ToList();
        float through = (float)with.Sum(run => run.Burst) / with.Sum(run => run.Sent), before = (float)without.Sum(run => run.Burst) / without.Sum(run => run.Sent);
        Assert.True(through < before * most, $"{through:0.00} statt {before:0.00}, {with.Sum(run => run.Sent)} statt {without.Sum(run => run.Sent)} geflogen");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Its_radar_shows_a_drone_that_nobody_hears_but_not_behind_a_wall(bool hasWall)
    {
        var map = new GameMap(400, 120);
        // High enough to hide a scout drone from the vehicle right behind it.
        if (hasWall) map.AddBuilding(Houses.Plan(292, 40, 6, 40, 4, -1, 0));
        var simulation = new Simulation(map, 1);
        var team = Team(simulation, new(60, 60));
        var place = hasWall ? new Vector2(301, 60) : new Vector2(300, 60);
        var vehicle = simulation.AddSquad(1, SquadType.AntiAir, place, MathF.PI);
        simulation.Submit(1, new ConductCommand([vehicle.Id], FireRule: FireRule.Hold));
        simulation.Submit(0, new ActCommand([team.Id], Deed.Scout, new(120, 60)));
        var seen = 0;
        var events = Run(simulation, 40, () => seen += simulation.TakeSnapshot(1).Air.Drones.Length);
        Assert.Equal(!hasWall, seen > 0);
        Assert.Empty(events.OfType<CannonEvent>());
    }

    [Theory]
    [InlineData(FireRule.Free, true)]
    [InlineData(FireRule.Hold, false)]
    public void A_scout_drone_comes_down_unless_the_crew_is_to_hold_its_fire(FireRule rule, bool isLost)
    {
        var simulation = new Simulation(new GameMap(300, 120), 1);
        var team = Team(simulation, new(40, 60));
        var vehicle = simulation.AddSquad(1, SquadType.AntiAir, new(260, 60), MathF.PI);
        simulation.Submit(1, new ConductCommand([vehicle.Id], FireRule: rule));
        simulation.Submit(0, new ActCommand([team.Id], Deed.Scout, new(200, 60)));
        Run(simulation, 60);
        Assert.Equal(isLost, simulation.TakeSnapshot(0).Air.Drones.Length == 0);
        Assert.Equal(isLost, vehicle.Vehicle!.Commander.Gear!.Left < Balance.Default.Gear[GearType.AirGun].Supply);
    }

    [Fact]
    public void Its_last_shells_are_for_drones()
    {
        var simulation = new Simulation(new GameMap(260, 100), 1);
        var vehicle = simulation.AddSquad(0, SquadType.AntiAir, new(40, 50), 0);
        var gear = vehicle.Members[0].Gear!;
        gear.Left = Values.AirDefence!.Reserve + 5;
        simulation.AddSquad(1, SquadType.Rifle, new(160, 50), MathF.PI);
        Run(simulation, 60);
        Assert.Equal(Values.AirDefence.Reserve, gear.Left);
        simulation.Submit(0, new ActCommand([vehicle.Id], Deed.Bombard, new(160, 50)));
        Run(simulation, 60);
        Assert.True(gear.Left < Values.AirDefence.Reserve);
    }

    [Fact]
    public void A_drone_team_keeps_away_from_where_it_lost_one()
    {
        var simulation = new Simulation(new GameMap(300, 120), 1);
        var team = simulation.AddSquad(0, SquadType.Drone, new(40, 60), 0);
        simulation.AddSquad(1, SquadType.AntiAir, new(200, 60), MathF.PI);
        var flights = 0;
        var last = -1;
        Run(simulation, 50, () =>
        {
            foreach (var drone in simulation.World.Drones.Flying.Where(drone => drone.Id > last && drone.Player == 0)) (last, flights) = (drone.Id, flights + 1);
        });
        Assert.InRange(flights, 1, 2);
        Assert.True(simulation.World.Drones.TeamOf(team)!.Scouts > 0);
    }

    [Fact]
    public void Against_men_it_is_no_substitute_for_a_fighting_vehicle()
    {
        Assert.True(Fallen(SquadType.AntiAir) < Fallen(SquadType.FightingVehicle));

        static int Fallen(SquadType type) => Enumerable.Range(1, 16).Sum(seed =>
        {
            var simulation = new Simulation(new GameMap(260, 100), (uint)seed);
            simulation.AddSquad(0, type, new(40, 50), 0);
            var men = simulation.AddSquad(1, SquadType.Rifle, new(180, 50), MathF.PI);
            Run(simulation, 60);
            return men.Members.Count(man => !man.Condition.IsConscious);
        });
    }
}
