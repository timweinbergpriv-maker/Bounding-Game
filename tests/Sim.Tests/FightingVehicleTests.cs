using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The infantry fighting vehicle stands between the carrier and the tank: it takes a squad along and fights with many small shells.</summary>
public class FightingVehicleTests
{
    private static readonly CannonValues Gun = CannonValues.Of(GearType.Autocannon)!;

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

    /// <summary>How often it won and was lost against others 140 m away, with nobody moving on order.</summary>
    private static (int Won, int Lost) Against(SquadType enemies, int runs, SquadType own = SquadType.FightingVehicle)
    {
        int won = 0, lost = 0;
        for (var run = 1u; run <= runs; run++)
        {
            var simulation = new Simulation(new GameMap(260, 100), run);
            var vehicle = simulation.AddSquad(0, own, new(40, 50), 0);
            var others = simulation.AddSquad(1, enemies, new(180, 50), MathF.PI);
            Run(simulation, 90);
            if (vehicle.Vehicle is null) lost++;
            if (others.Vehicle is null && others.Members.Count(man => !man.Condition.IsConscious) * 2 >= others.Members.Count) won++;
        }
        return (won, lost);
    }

    [Fact]
    public void It_shoots_a_carrier_to_pieces_and_is_no_match_for_a_tank()
    {
        var (won, lost) = Against(SquadType.Carrier, 12);
        Assert.Equal((0, true), (lost, won >= 10));
        (won, lost) = Against(SquadType.Tank, 12);
        Assert.Equal((0, true), (won, lost >= 10));
    }

    [Fact]
    public void Against_men_it_does_more_than_a_carrier()
    {
        var (won, lost) = Against(SquadType.Rifle, 24);
        Assert.Equal(0, lost);
        Assert.True(won >= Against(SquadType.Rifle, 24, SquadType.Carrier).Won + 6, $"{won}");
    }

    [Theory]
    [InlineData(SquadType.FightingVehicle, GearType.Autocannon, 3.5f)]
    [InlineData(SquadType.Tank, GearType.Cannon, 7)]
    public void Shells_go_off_among_men_in_the_open_and_not_far_behind_them(SquadType type, GearType gun, float most)
    {
        var distances = new List<float>();
        for (var run = 1u; run <= 12; run++)
        {
            var simulation = new Simulation(new GameMap(260, 100), run);
            simulation.AddSquad(0, type, new(40, 50), 0);
            var others = simulation.AddSquad(1, SquadType.MachineGun, new(180, 50), MathF.PI);
            for (var i = 0; i < 30 * Simulation.TicksPerSecond; i++)
            {
                simulation.Step();
                foreach (var blast in simulation.Events.OfType<BlastEvent>().Where(blast => blast.Explosive == CannonValues.Of(gun)!.Shell))
                    distances.Add(others.Members.Min(man => Vector2.Distance(man.Position, new(blast.Position.X, blast.Position.Z))));
            }
        }
        Assert.NotEmpty(distances);
        Assert.InRange(distances.Average(), 0, most);
    }

    [Fact]
    public void Its_shells_leave_in_bursts()
    {
        var map = new GameMap(200, 80);
        map.AddBuilding(Houses.Plan(120, 34, 12, 12, 6, -1, 0));
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.FightingVehicle, new(40, 40), 0);
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Bombard, new(126, 40)));
        var shots = new List<int>();
        for (var i = 0; i < 40 * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            if (simulation.Events.OfType<CannonEvent>().SingleOrDefault() is not { } shell) continue;
            Assert.True(shell.IsAutomatic);
            shots.Add(simulation.Tick);
        }
        Assert.Equal(Gun.ShellsOrdered, shots.Count);
        Assert.Equal(Gun.Shell, Explosive.AutocannonShell);
        Assert.Equal(Gun.ShellsOrdered, Balance.Default.Gear[GearType.Autocannon].Supply - squad.Members[0].Gear!.Left);
        var pauses = shots.Zip(shots.Skip(1), (one, next) => next - one).ToList();
        Assert.Equal(Gun.ShellsOrdered / Gun.Burst - 1, pauses.Count(pause => pause >= World.Ticks(Gun.ReloadSeconds)));
        Assert.All(pauses.Where(pause => pause < World.Ticks(Gun.ReloadSeconds)), pause => Assert.Equal(World.Ticks(Gun.SecondsPerShell), pause));
    }

    [Fact]
    public void It_spares_its_shells_when_a_tank_shows_its_front_but_not_when_it_shows_its_side()
    {
        Assert.Empty(ShellsAt(MathF.PI));
        Assert.NotEmpty(ShellsAt(MathF.PI / 2));

        static List<CannonEvent> ShellsAt(float facing)
        {
            var simulation = new Simulation(new GameMap(200, 80), 1);
            var squad = simulation.AddSquad(0, SquadType.FightingVehicle, new(40, 40), 0);
            var tank = simulation.AddSquad(1, SquadType.Tank, new(120, 40), facing);
            simulation.Submit(1, new MoveCommand([tank.Id], new Order(tank.Vehicle!.Position, facing, FireRule: FireRule.Hold)));
            return [.. Run(simulation, 3).OfType<CannonEvent>().Where(shell => shell.SoldierId == squad.Members[0].Id)];
        }
    }

    [Fact]
    public void The_shells_of_one_burst_make_a_damaged_vehicle_choose_only_one_way_out()
    {
        var simulation = new Simulation(new GameMap(200, 80), 1);
        var squad = simulation.AddSquad(0, SquadType.Carrier, new(100, 40), 0);
        var vehicle = squad.Vehicle!;
        vehicle.Damage = 0.6f;
        var orders = 0;
        for (var i = 0; i < 4; i++)
        {
            var before = vehicle.Way;
            simulation.World.Vehicles.Strike(vehicle.Position + new Vector2(3.8f, i), Explosive.AutocannonShell);
            if (!ReferenceEquals(before, vehicle.Way)) orders++;
            simulation.Step();
            Assert.NotNull(vehicle.Way);
        }
        Assert.Equal(1, orders);
    }

    [Fact]
    public void A_squad_rides_along_and_gets_out()
    {
        var simulation = new Simulation(new GameMap(200, 80), 1);
        var squad = simulation.AddSquad(0, SquadType.FightingVehicle, new(50, 40), 0);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(35, 40), 0);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, squad.Vehicle!.Position));
        Run(simulation, 30);
        Assert.All(riders.Members, man => Assert.Same(squad.Vehicle, man.Vehicle));
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(140, 40))));
        Run(simulation, 25);
        Assert.True(riders.Members[0].Position.X > 125, $"{riders.Members[0].Position}");
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Dismount, default));
        Run(simulation, 20);
        Assert.All(riders.Members, man => Assert.Null(man.Vehicle));
    }

    [Fact]
    public void The_view_tells_its_gun_from_that_of_a_tank()
    {
        var simulation = new Simulation(new GameMap(200, 80), 1);
        simulation.AddSquad(0, SquadType.FightingVehicle, new(40, 40), 0);
        simulation.Step();
        var arms = FieldOfFire.ArmsOf(simulation.TakeSnapshot(0).Soldiers);
        Assert.Contains(arms, arm => arm.Gear == GearType.Autocannon && arm.Range == Gun.Range);
    }
}
