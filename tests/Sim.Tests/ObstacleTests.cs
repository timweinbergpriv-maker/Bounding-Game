using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Wire, tank traps and mines: who builds them, whom they hold up and how they are taken away.</summary>
public class ObstacleTests
{
    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    /// <summary>A field with an obstacle of the first player across its middle, from one edge to the other.</summary>
    private static Simulation Barred(WorkKind kind, uint seed = 2, int gap = 0)
    {
        var simulation = new Simulation(new GameMap(120, 40), seed);
        for (var z = 0.5f; z < 40 - gap; z += Balance.Default.Works.Engineering[kind].Spacing) simulation.World.Works.Raise(0, kind, new(60.5f, z));
        return simulation;
    }

    private static int Count(Simulation simulation, WorkKind kind, int player = 0) =>
        simulation.TakeSnapshot(player).Works.Count(work => work.Kind == kind && work.Progress >= 1);

    [Theory]
    [InlineData(WorkKind.Wire, 15)]
    [InlineData(WorkKind.TankTrap, 8)]
    [InlineData(WorkKind.Mine, 8)]
    [InlineData(WorkKind.TankMine, 7)]
    public void Engineers_put_up_an_obstacle_as_long_as_it_takes_and_step_back(WorkKind kind, int pieces)
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var squad = simulation.AddSquad(0, SquadType.Engineer, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], kind, new(60, 30), new(60, 30)));
        Run(simulation, 150);

        Assert.Equal(pieces, Count(simulation, kind));
        Assert.NotEqual(Drill.Build, squad.Tactics.Drill);
        Assert.All(squad.Members, man => Assert.InRange(man.Position.X, 50, 58));
        Assert.All(squad.Members, man => Assert.Equal(Wound.None, man.Condition.Wound));
    }

    [Fact]
    public void Riflemen_do_not_build_obstacles()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Wire, new(50, 30), new(50, 30)));
        Run(simulation, 60);
        Assert.Empty(simulation.TakeSnapshot(0).Works);
    }

    [Fact]
    public void Wire_holds_men_up_but_not_for_good()
    {
        float Crossing(Simulation simulation)
        {
            var squad = simulation.AddSquad(1, SquadType.Rifle, new(75, 20), MathF.PI);
            simulation.Submit(1, new MoveCommand([squad.Id], new Order(new(35, 20))));
            var seconds = 0f;
            Run(simulation, 120, () => seconds += squad.Members.Any(man => man.Position.X > 58) ? Simulation.TickSeconds : 0);
            Assert.All(squad.Members, man => Assert.InRange(man.Position.X, 25, 45));
            return seconds;
        }

        var open = Crossing(new Simulation(new GameMap(120, 40), 2));
        var wired = Crossing(Barred(WorkKind.Wire));
        Assert.True(wired > open + 8, $"With wire {wired} s, without {open} s.");
    }

    [Fact]
    public void Men_go_round_the_end_of_the_wire()
    {
        var simulation = Barred(WorkKind.Wire, gap: 13);
        var squad = simulation.AddSquad(1, SquadType.Rifle, new(75, 28), MathF.PI);
        simulation.Submit(1, new MoveCommand([squad.Id], new Order(new(40, 28))));
        // One who makes room for a comrade may brush against the end of it.
        var ticksInWire = 0;
        Run(simulation, 60, () => ticksInWire += squad.Members.Count(man => simulation.Map.TerrainAt(man.Position) == Terrain.Wire));
        Assert.InRange(ticksInWire, 0, 10);
        Assert.All(squad.Members, man => Assert.True(man.Position.X < 55));
    }

    [Theory]
    [InlineData(VehicleType.Carrier, SquadType.Carrier)]
    [InlineData(VehicleType.Tank, SquadType.Tank)]
    [InlineData(VehicleType.FightingVehicle, SquadType.FightingVehicle)]
    [InlineData(VehicleType.AntiAir, SquadType.AntiAir)]
    public void No_vehicle_gets_past_tank_traps_but_men_do(VehicleType _, SquadType type)
    {
        var simulation = Barred(WorkKind.TankTrap);
        var vehicle = simulation.AddSquad(1, type, new(90, 20), MathF.PI).Vehicle!;
        var squad = simulation.AddSquad(1, SquadType.Rifle, new(80, 10), MathF.PI);
        simulation.Submit(1, new MoveCommand([vehicle.Squad.Id, squad.Id], new Order(new(35, 20))));
        Run(simulation, 60, () => Assert.True(vehicle.Position.X > 61));
        Assert.All(squad.Members, man => Assert.True(man.Position.X < 55));
    }

    [Fact]
    public void A_vehicle_flattens_wire()
    {
        var simulation = Barred(WorkKind.Wire);
        var before = Count(simulation, WorkKind.Wire);
        var tank = simulation.AddSquad(1, SquadType.Tank, new(85, 20), MathF.PI).Vehicle!;
        simulation.Submit(1, new MoveCommand([tank.Squad.Id], new Order(new(35, 20))));
        Run(simulation, 40);
        Assert.True(tank.Position.X < 45);
        Assert.InRange(simulation.World.Works.ObstaclesNear(new(60, 20), 30, 0).Count, before - 9, before - 2);
    }

    [Fact]
    public void Mines_strike_whoever_does_not_know_of_them_and_his_side_then_finds_the_others()
    {
        var hurt = 0;
        for (uint seed = 1; seed <= 10; seed++)
        {
            var simulation = Barred(WorkKind.Mine, seed);
            Assert.Equal(0, Count(simulation, WorkKind.Mine, player: 1));
            var squad = simulation.AddSquad(1, SquadType.Rifle, new(75, 20), MathF.PI);
            simulation.Submit(1, new MoveCommand([squad.Id], new Order(new(35, 20))));
            var blasts = 0;
            Run(simulation, 60, () => blasts += simulation.Events.OfType<BlastEvent>().Count(blast => blast.Explosive == Explosive.Mine));
            Assert.InRange(blasts, 1, 4);
            Assert.True(Count(simulation, WorkKind.Mine, player: 1) > 0);
            hurt += squad.Members.Count(man => man.Condition.Wound > Wound.None);
        }
        Assert.InRange(hurt, 8, 35);
    }

    [Fact]
    public void The_side_that_laid_the_mines_walks_past_them_unharmed()
    {
        var simulation = Barred(WorkKind.Mine);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(75, 20), MathF.PI);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(35, 20))));
        Run(simulation, 90, () => Assert.Empty(simulation.Events.OfType<BlastEvent>()));
        Assert.All(squad.Members, man => Assert.True(man.Position.X < 55));
    }

    [Theory]
    [InlineData(SquadType.Carrier, 0.6f)]
    [InlineData(SquadType.Tank, 0.3f)]
    public void A_mine_against_tanks_goes_off_under_a_vehicle_only(SquadType type, float leastDamage)
    {
        var simulation = Barred(WorkKind.TankMine);
        var squad = simulation.AddSquad(1, SquadType.Rifle, new(70, 20), MathF.PI);
        simulation.Submit(1, new MoveCommand([squad.Id], new Order(new(35, 20))));
        Run(simulation, 60, () => Assert.Empty(simulation.Events.OfType<BlastEvent>()));

        var vehicle = simulation.AddSquad(1, type, new(90, 20), MathF.PI).Vehicle!;
        simulation.Submit(1, new MoveCommand([vehicle.Squad.Id], new Order(new(35, 20))));
        Run(simulation, 30);
        Assert.True(vehicle.Damage >= leastDamage);
    }

    [Fact]
    public void Engineers_find_mines_before_they_step_on_them_and_clear_a_lane()
    {
        var simulation = Barred(WorkKind.Mine);
        var squad = simulation.AddSquad(1, SquadType.Engineer, new(75, 20), MathF.PI);
        simulation.Submit(1, new MoveCommand([squad.Id], new Order(new(66, 20))));
        Run(simulation, 30);
        var known = Count(simulation, WorkKind.Mine, player: 1);
        Assert.True(known > 0);

        simulation.Submit(1, new ActCommand([squad.Id], Deed.Clear, new(60, 20)));
        Run(simulation, 120, () => Assert.Empty(simulation.Events.OfType<BlastEvent>()));
        Assert.Empty(simulation.World.Works.ObstaclesNear(new(60, 20), 5, 0));
        Assert.NotEqual(Drill.Build, squad.Tactics.Drill);
    }

    [Theory]
    [InlineData(WorkKind.Wire)]
    [InlineData(WorkKind.TankTrap)]
    public void What_is_cleared_leaves_the_ground_as_it_was(WorkKind kind)
    {
        var map = new GameMap(120, 40);
        map.Fill(60, 0, 1, 40, Terrain.Road);
        var simulation = new Simulation(map, 2);
        var squad = simulation.AddSquad(0, SquadType.Engineer, new(50, 20), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], kind, new(60.5f, 17), new(60.5f, 23)));
        Run(simulation, 120);
        Assert.NotEqual(Terrain.Road, map[60, 17]);
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Clear, new(60, 20)));
        Run(simulation, 150);
        for (var z = 0; z < 40; z++) Assert.Equal(Terrain.Road, map[60, z]);
        Assert.Empty(simulation.TakeSnapshot(0).Works);
    }

    [Fact]
    public void A_heavy_shell_tears_a_gap_into_wire_and_blows_up_mines()
    {
        foreach (var kind in new[] { WorkKind.Wire, WorkKind.Mine })
        {
            var simulation = Barred(kind);
            simulation.World.Grenades.Burst(new(60.5f, 20), Explosive.Shell, 1);
            Assert.Empty(simulation.World.Works.ObstaclesNear(new(60.5f, 20), 2, 0));
            Assert.NotEmpty(simulation.World.Works.ObstaclesNear(new(60.5f, 20), 15, 0));
        }
    }
}
