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

    [Theory]
    [InlineData("gen7-400-hilly-1.1.4-1.1-12.medium-medium-medium-5")]
    [InlineData("gen7-400-hilly-0.1.4-0.1-8.medium-medium-medium-2")]
    [InlineData("gen7-400-hilly-0.1.4-0.1-8.medium-medium-medium-4")]
    public void Between_trees_and_houses_vehicles_get_wherever_they_are_sent(string code)
    {
        var map = MapGenerator.Create(MapSettings.FromCode(code)!);
        var simulation = new Simulation(map, 1);
        var random = new Random(1);
        Vector2 Somewhere() => simulation.World.Navigation.NearestDrivable(new(random.Next(5, map.Width - 5), random.Next(5, map.Depth - 5)));
        var goals = new Dictionary<Squad, Vector2>();
        for (var i = 0; i < 6; i++) goals[simulation.AddSquad(0, i % 2 == 0 ? SquadType.Tank : SquadType.Carrier, Somewhere(), 0)] = default;
        for (var round = 0; round < 6; round++)
        {
            foreach (var squad in goals.Keys) Go(simulation, squad, goals[squad] = Somewhere());
            Run(simulation, 1);
            for (var i = 0; i < 300 && goals.Keys.Any(squad => squad.Vehicle!.Way is not null); i++) Run(simulation, 1);
            foreach (var (squad, goal) in goals)
                Assert.True(Vector2.Distance(squad.Vehicle!.Position, goal) < 5, $"Round {round}: {squad.Type} {squad.Id} at {squad.Vehicle.Position} instead of {goal}");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.2f)]
    [InlineData(MathF.PI / 2)]
    public void One_that_stands_in_the_way_is_not_pushed_along(float facing)
    {
        var simulation = new Simulation(new GameMap(160, 80), 1);
        var standing = simulation.AddSquad(0, SquadType.Carrier, new(60, 40), facing);
        var driving = simulation.AddSquad(0, SquadType.Tank, new(20, 40), 0);
        var place = standing.Vehicle!.Position;
        Run(simulation, 1);
        Go(simulation, driving, new(130, 40));
        var farthest = 0f;
        for (var i = 0; i < 60; i++)
        {
            Run(simulation, 1);
            farthest = MathF.Max(farthest, Vector2.Distance(standing.Vehicle.Position, place));
        }
        Assert.True(Vector2.Distance(driving.Vehicle!.Position, new(130, 40)) < 3, driving.Vehicle.Position.ToString());
        Assert.True(farthest < 13, $"{farthest} m");
        Assert.True(Vector2.Distance(standing.Vehicle.Position, place) < 3, standing.Vehicle.Position.ToString());
    }

    [Fact]
    public void Pushed_off_its_place_it_drives_back_but_not_once_it_was_told_to_halt_elsewhere()
    {
        var simulation = new Simulation(new GameMap(160, 80), 1);
        var squad = simulation.AddSquad(0, SquadType.Tank, new(60, 40), 0);
        Run(simulation, 1);
        var place = squad.Vehicle!.Position;
        squad.Vehicle.Position += new Vector2(3, 8);
        Run(simulation, 20);
        Assert.True(Vector2.Distance(squad.Vehicle.Position, place) < 3, squad.Vehicle.Position.ToString());

        Go(simulation, squad, new(120, 40));
        Run(simulation, 4);
        simulation.Submit(0, new StopCommand([squad.Id]));
        Run(simulation, 3);
        place = squad.Vehicle.Position;
        Run(simulation, 15);
        Assert.True(Vector2.Distance(squad.Vehicle.Position, place) < 0.5f);
    }

    /// <summary>How deep the hull reaches into a rectangle, measured along its axes and those of the hull.</summary>
    private static float DepthIn(Vehicle vehicle, Vector2 middle, Vector2 half, float facing)
    {
        Vector2 ahead = Formations.Direction(vehicle.Facing), side = Formations.Right(vehicle.Facing), front = Formations.Direction(facing), flank = Formations.Right(facing);
        return new[] { ahead, side, front, flank }.Min(axis => vehicle.Values.Length / 2 * MathF.Abs(Vector2.Dot(ahead, axis)) + vehicle.Values.Width / 2 * MathF.Abs(Vector2.Dot(side, axis))
            + half.X * MathF.Abs(Vector2.Dot(front, axis)) + half.Y * MathF.Abs(Vector2.Dot(flank, axis)) - MathF.Abs(Vector2.Dot(middle - vehicle.Position, axis)));
    }

    [Fact]
    public void No_part_of_a_vehicle_gets_into_a_house_the_water_or_another_vehicle()
    {
        const float scrape = 0.25f;
        var map = MapGenerator.Create(MapSettings.FromCode("gen7-400-hilly-1.1.4-1.1-12.medium-medium-medium-5")!);
        var simulation = new Simulation(map, 3);
        var random = new Random(3);
        Vector2 Somewhere() => simulation.World.Navigation.NearestDrivable(new(random.Next(5, map.Width - 5), random.Next(5, map.Depth - 5)));
        var squads = Enumerable.Range(0, 6).Select(i => simulation.AddSquad(0, i % 2 == 0 ? SquadType.Tank : SquadType.Carrier, Somewhere(), i)).ToList();
        for (var round = 0; round < 4; round++)
        {
            foreach (var squad in squads) Go(simulation, squad, Somewhere());
            Run(simulation, 60, () =>
            {
                foreach (var vehicle in simulation.World.Vehicles.All)
                {
                    for (var z = (int)vehicle.Position.Y - 5; z <= vehicle.Position.Y + 5; z++)
                        for (var x = (int)vehicle.Position.X - 5; x <= vehicle.Position.X + 5; x++)
                            if (map.StopsVehicles(x, z)) Assert.True(DepthIn(vehicle, new(x + 0.5f, z + 0.5f), new(0.5f), 0) < scrape, $"{vehicle.Type} {vehicle.Position} in {map[x, z]}");
                    foreach (var other in simulation.World.Vehicles.All)
                        if (other != vehicle) Assert.True(DepthIn(vehicle, other.Position, new Vector2(other.Values.Length, other.Values.Width) / 2, other.Facing) < 2 * scrape, $"{vehicle.Position} in {other.Position}");
                }
            });
        }
    }

    [Theory]
    [InlineData(Terrain.LowWall, Terrain.Rubble)]
    [InlineData(Terrain.Hedge, Terrain.Grass)]
    [InlineData(Terrain.Tree, Terrain.FallenTree)]
    [InlineData(Terrain.Sandbags, Terrain.Grass)]
    public void Walls_hedges_and_trees_go_down_where_a_tank_drives_through_them(Terrain before, Terrain after)
    {
        var map = new GameMap(120, 60);
        map.Fill(60, 0, 1, 60, before);
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.Tank, new(30, 30), 0);
        Go(simulation, squad, new(90, 30));
        Run(simulation, 30);
        Assert.True(Vector2.Distance(squad.Vehicle!.Position, new(90, 30)) < 5, squad.Vehicle.Position.ToString());
        Assert.InRange(Enumerable.Range(0, 60).Count(z => map[60, z] == after), 3, 6);
        Assert.Equal(before, map[60, 5]);
        Assert.True(before == Terrain.Sandbags || simulation.TakeSnapshot(0).Wrecks.Any(wreck => wreck.X == 60));
    }

    [Fact]
    public void In_a_street_too_narrow_to_turn_round_in_a_vehicle_backs_out()
    {
        var map = new GameMap(120, 60);
        map.Fill(20, 20, 60, 8, Terrain.Building);
        map.Fill(20, 33, 60, 8, Terrain.Building);
        map.Fill(20, 28, 4, 5, Terrain.Building);
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.Tank, new(40, 30.5f), MathF.PI);
        Go(simulation, squad, new(110, 10));
        Run(simulation, 60);
        Assert.True(Vector2.Distance(squad.Vehicle!.Position, new(110, 10)) < 5, squad.Vehicle.Position.ToString());
    }

    [Fact]
    public void Nobody_drives_over_a_man_who_lies_in_the_way()
    {
        var map = new GameMap(120, 60);
        // In the open it steers round him, between the walls somebody has to pull him aside.
        map.Fill(60, 20, 30, 8, Terrain.Building);
        map.Fill(60, 34, 30, 8, Terrain.Building);
        var simulation = new Simulation(map, 1);
        var men = simulation.AddSquad(0, SquadType.MachineGun, new(20, 50), 0).Members;
        foreach (var man in men) simulation.World.Combat.Strike(man, Wound.Critical);
        (men[0].Position, men[1].Position, men[2].Position) = (new(35, 31), new(48, 30.6f), new(75, 31));
        var squad = simulation.AddSquad(0, SquadType.Tank, new(20, 31), 0);
        Go(simulation, squad, new(110, 31));
        Run(simulation, 60, () => Assert.All(men, man => Assert.True(squad.Vehicle!.DistanceTo(man.Position) > 0, $"{squad.Vehicle.Position} over {man.Position}")));
        Assert.True(Vector2.Distance(squad.Vehicle!.Position, new(110, 31)) < 5, squad.Vehicle.Position.ToString());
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

    /// <summary>How often the tank won and how often it was lost, with nobody moving on order.</summary>
    private static (int Won, int Lost) TankAgainst(SquadType enemies, int runs, float tankFacing = 0, float distance = 150)
    {
        int won = 0, lost = 0;
        for (var run = 1u; run <= runs; run++)
        {
            var simulation = new Simulation(new GameMap(320, 120), run);
            var tank = simulation.AddSquad(0, SquadType.Tank, new(60, 60), tankFacing);
            var others = simulation.AddSquad(1, enemies, new(60 + distance, 60), MathF.PI);
            Run(simulation, 90);
            if (tank.Vehicle is null) lost++;
            if (others.Vehicle is null && others.Members.Count(man => man.Condition.IsConscious) * 2 <= others.Members.Count) won++;
        }
        return (won, lost);
    }

    [Fact]
    public void A_tank_shoots_a_carrier_to_pieces_and_is_not_harmed()
    {
        var (won, lost) = TankAgainst(SquadType.Carrier, 12);
        Assert.Equal(0, lost);
        Assert.InRange(won, 8, 12);
    }

    [Fact]
    public void Two_tanks_are_a_match_for_each_other()
    {
        var (won, lost) = TankAgainst(SquadType.Tank, 24);
        Assert.InRange(lost, 3, 21);
        Assert.InRange(won, 3, 21);
    }

    [Fact]
    public void A_tank_holds_out_against_rockets_from_the_front_but_not_from_behind()
    {
        float front = 0, rear = 0;
        for (var run = 1u; run <= 20; run++)
        {
            foreach (var isRear in new[] { false, true })
            {
                var simulation = new Simulation(new GameMap(100, 60), run);
                var vehicle = simulation.AddSquad(0, SquadType.Tank, new(50, 30), 0).Vehicle!;
                simulation.World.Vehicles.Strike(vehicle.Position + new Vector2(isRear ? -3.8f : 3.8f, 0), Explosive.Rocket);
                if (isRear) rear += vehicle.Damage;
                else front += vehicle.Damage;
            }
        }
        Assert.InRange(front / 20, 0.2f, 0.4f);
        Assert.InRange(rear / 20, 0.75f, 1.1f);
    }

    [Fact]
    public void Told_to_bombard_a_house_a_tank_fires_shells_at_it()
    {
        var map = new GameMap(200, 80);
        map.AddBuilding(Houses.Plan(120, 34, 12, 12, 6, -1, 0));
        var simulation = new Simulation(map, 1);
        var tank = simulation.AddSquad(0, SquadType.Tank, new(40, 40), 0);
        simulation.Submit(0, new ActCommand([tank.Id], Deed.Bombard, new(126, 40)));
        var events = Run(simulation, 40);
        Assert.Equal(3, events.OfType<CannonEvent>().Count());
        Assert.Equal(3, events.OfType<BlastEvent>().Count(blast => blast.Explosive == Explosive.TankShell && Vector2.Distance(new(blast.Position.X, blast.Position.Z), new(126, 40)) < 10));
        Assert.Equal(27, tank.Members[0].Gear!.Left);
        Assert.Contains(simulation.TakeSnapshot(0).Wrecks, wreck => wreck.Kind == WreckKind.House);
    }

    [Theory]
    [InlineData(SquadType.Tank, Deed.Suppress)]
    [InlineData(SquadType.Tank, Deed.Bombard)]
    [InlineData(SquadType.Carrier, Deed.Suppress)]
    public void Told_to_fire_at_the_spot_where_it_stands_a_vehicle_says_that_it_is_too_near(SquadType type, Deed deed)
    {
        var simulation = new Simulation(new GameMap(120, 60), 1);
        var squad = simulation.AddSquad(0, type, new(30, 30), 0);
        simulation.Step();
        var vehicle = simulation.World.Vehicles.All.Single();
        simulation.Submit(0, new ActCommand([squad.Id], deed, vehicle.Position));
        simulation.Step();
        Assert.Equal("Zu nah dran, mehr Abstand nötig", squad.Reasons.Refusal);
        Assert.Empty(Run(simulation, 20).OfType<ShotEvent>());
        Assert.True(float.IsFinite(vehicle.TurretFacing));
    }

    [Fact]
    public void A_tank_fires_no_shell_next_to_its_own_men()
    {
        var simulation = new Simulation(new GameMap(300, 80), 1);
        var tank = simulation.AddSquad(0, SquadType.Tank, new(40, 40), 0);
        simulation.AddSquad(0, SquadType.Rifle, new(150, 46), 0);
        simulation.Submit(0, new ActCommand([tank.Id], Deed.Bombard, new(155, 40)));
        Assert.Empty(Run(simulation, 20).OfType<CannonEvent>());
    }

    [Fact]
    public void Rifles_do_nothing_to_a_carrier_but_its_gun_hurts_them()
    {
        var (men, vehicles, stopped) = Fight(SquadType.Rifle, 20);
        Assert.Equal((0, 0), (vehicles, stopped));
        Assert.True(men >= 40, $"{men} of 160 men");
    }

    [Fact]
    public void Nobody_wastes_his_rounds_on_a_wreck_in_front_of_him()
    {
        int shots = 0, wasted = 0;
        for (var run = 1u; run <= 8; run++)
        {
            var simulation = new Simulation(new GameMap(200, 80), run);
            var vehicle = simulation.AddSquad(0, SquadType.Carrier, new(50, 40), MathF.PI / 2).Vehicle!;
            while (!vehicle.IsWreck) simulation.World.Vehicles.Strike(vehicle.Position, Explosive.Shell);
            simulation.AddSquad(0, SquadType.Rifle, new(46, 40), 0);
            simulation.AddSquad(1, SquadType.Rifle, new(130, 40), MathF.PI);
            foreach (var shot in Run(simulation, 40).OfType<ShotEvent>())
            {
                shots++;
                if (vehicle.DistanceTo(new(shot.To.X, shot.To.Z)) < 0.1f && Vector3.Distance(shot.From, shot.To) < 6) wasted++;
            }
        }
        Assert.True(shots > 100, $"{shots} shots");
        Assert.True(wasted <= shots / 50, $"{wasted} of {shots} shots");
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

    private static (Simulation Simulation, Squad Carrier, Squad Riders) Boarded(uint run = 1, GameMap? map = null)
    {
        var simulation = new Simulation(map ?? new GameMap(300, 80), run);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(50, 40), 0);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(25, 45), 0);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, carrier.Vehicle!.Position));
        Run(simulation, 40);
        Assert.All(riders.Members, man => Assert.Same(carrier.Vehicle, man.Vehicle));
        return (simulation, carrier, riders);
    }

    [Fact]
    public void A_squad_gets_in_rides_along_and_gets_out()
    {
        var (simulation, carrier, riders) = Boarded();
        Assert.Equal(8, simulation.TakeSnapshot(0).Vehicles[0].Aboard);
        Go(simulation, carrier, new(230, 40));
        Run(simulation, 40);
        Assert.All(riders.Members, man => Assert.InRange(man.Position.X, 225, 235));

        simulation.Submit(0, new ActCommand([carrier.Id], Deed.Dismount, default));
        Run(simulation, 2);
        Assert.True(simulation.TakeSnapshot(0).Vehicles[0].IsOpen);
        Run(simulation, 15);
        Assert.Null(riders.Ride);
        Assert.All(riders.Members, man => Assert.True(man.Vehicle is null && carrier.Vehicle!.DistanceTo(man.Position) is > 0 and < 20, man.Position.ToString()));
        Assert.False(simulation.TakeSnapshot(0).Vehicles[0].IsOpen);
    }

    [Fact]
    public void Sent_somewhere_the_passengers_get_out_and_walk_there()
    {
        var (simulation, carrier, riders) = Boarded();
        Go(simulation, riders, new(90, 40));
        Run(simulation, 45);
        Assert.All(riders.Members, man => Assert.True(man.Vehicle is null && Vector2.Distance(man.Position, new(90, 40)) < 20, man.Position.ToString()));
        Assert.Equal(new Vector2(50, 40), carrier.Vehicle!.Position);
    }

    [Fact]
    public void Sent_off_together_with_the_vehicle_they_stay_inside()
    {
        var (simulation, carrier, riders) = Boarded();
        simulation.Submit(0, new MoveCommand([riders.Id, carrier.Id], new Order(new(200, 40)) { Approach = Approach.Fast }));
        Run(simulation, 40);
        Assert.All(riders.Members, man => Assert.Same(carrier.Vehicle, man.Vehicle));
        Assert.True(Vector2.Distance(carrier.Vehicle!.Position, new(200, 40)) < 6);
    }

    [Fact]
    public void A_vehicle_told_to_go_waits_until_everybody_is_in()
    {
        var simulation = new Simulation(new GameMap(300, 80), 1);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(50, 40), 0);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(25, 45), 0);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, new(50, 40)));
        Run(simulation, 1);
        Go(simulation, carrier, new(230, 40));
        Run(simulation, 80);
        Assert.All(riders.Members, man => Assert.Same(carrier.Vehicle, man.Vehicle));
        Assert.True(Vector2.Distance(carrier.Vehicle!.Position, new(230, 40)) < 6);
    }

    [Fact]
    public void Told_to_stop_while_they_get_in_they_all_stay_outside()
    {
        var simulation = new Simulation(new GameMap(300, 80), 1);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(50, 40), 0);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(38, 40), 0);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, new(50, 40)));
        for (var i = 0; i < 1000 && riders.Members.Count(man => man.Vehicle is not null) < 3; i++) simulation.Step();
        Assert.Equal(3, riders.Members.Count(man => man.Vehicle is not null));
        simulation.Submit(0, new StopCommand([riders.Id]));
        Run(simulation, 10);
        Assert.Null(riders.Ride);
        Assert.All(riders.Members, man => Assert.Null(man.Vehicle));
    }

    [Fact]
    public void There_is_room_for_one_squad_only()
    {
        var (simulation, carrier, _) = Boarded();
        var others = simulation.AddSquad(0, SquadType.Medic, new(40, 50), 0);
        simulation.Submit(0, new ActCommand([others.Id], Deed.Board, carrier.Vehicle!.Position));
        Run(simulation, 20);
        Assert.Null(others.Ride);
        Assert.Empty(TargetOrders.For(simulation.Map, simulation.TakeSnapshot(0), 0, [others.Id], new OrderTarget(TargetKind.Vehicle, new(50, 40)), new Order(default)));
    }

    [Fact]
    public void Right_click_on_a_carrier_has_the_nearest_squad_get_in()
    {
        var simulation = new Simulation(new GameMap(200, 80), 1);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(50, 40), 0);
        var far = simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
        var near = simulation.AddSquad(0, SquadType.Rifle, new(40, 50), 0);
        var commands = TargetOrders.For(simulation.Map, simulation.TakeSnapshot(0), 0, [carrier.Id, far.Id, near.Id], new OrderTarget(TargetKind.Vehicle, new(50, 40)), new Order(default));
        var board = Assert.IsType<ActCommand>(Assert.Single(commands));
        Assert.Equal((near.Id, Deed.Board), (Assert.Single(board.SquadIds), board.Deed));
    }

    [Fact]
    public void Passengers_get_out_of_a_badly_damaged_carrier_and_some_out_of_a_burning_one()
    {
        var (simulation, carrier, riders) = Boarded();
        while (carrier.Vehicle!.Damage < 0.5f) carrier.Vehicle.Damage += 0.1f;
        simulation.Submit(0, new ActCommand([carrier.Id], Deed.BreakAway, default));
        Run(simulation, 60);
        Assert.All(riders.Members, man => Assert.Null(man.Vehicle));

        var free = 0;
        for (var run = 1u; run <= 10; run++)
        {
            (simulation, carrier, riders) = Boarded(run);
            var vehicle = carrier.Vehicle!;
            while (!vehicle.IsWreck) simulation.World.Vehicles.Strike(vehicle.Position, Explosive.Shell);
            Run(simulation, 2);
            Assert.Null(riders.Ride);
            Assert.All(riders.Fit, man => Assert.Null(man.Vehicle));
            free += riders.Fit.Count();
        }
        Assert.InRange(free, 20, 60);
    }

    [Fact]
    public void Nobody_takes_a_site_from_inside_a_vehicle()
    {
        var simulation = OperationTests.Quiet();
        var site = simulation.World.Operation!.Sites.First(site => site.Owner < 0);
        var place = Enumerable.Range(0, 32).Select(i => site.Position + Formations.Direction(i * MathF.Tau / 32) * (site.Radius * 0.7f))
            .First(place => Pathfinder.IsDrivable(simulation.Map, (int)place.X, (int)place.Y));
        simulation.AddSquad(0, SquadType.Carrier, place, 0);
        Run(simulation, 60);
        Assert.Equal(-1, site.Owner);
        simulation.AddSquad(0, SquadType.Rifle, place, 0);
        Run(simulation, 60);
        Assert.Equal(0, site.Owner);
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

    /// <summary>A carrier and a rifle squad that gets in while one of its men lies badly wounded beside the way.</summary>
    private static (Simulation Simulation, Squad Carrier, Squad Riders, Soldier Wounded) WithOneWhoCannotWalk()
    {
        var simulation = new Simulation(new GameMap(300, 80), 1);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(50, 40), 0);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(30, 45), 0);
        var wounded = riders.Members[^1];
        simulation.World.Combat.Strike(wounded, Wound.Severe);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, new(50, 40)));
        return (simulation, carrier, riders, wounded);
    }

    [Fact]
    public void Nobody_waits_for_a_man_who_cannot_walk()
    {
        var (simulation, carrier, riders, wounded) = WithOneWhoCannotWalk();
        Run(simulation, 1);
        Go(simulation, carrier, new(230, 40));
        Run(simulation, 70);
        Assert.Null(wounded.Vehicle);
        Assert.All(riders.Members.Where(man => man != wounded), man => Assert.Same(carrier.Vehicle, man.Vehicle));
        Assert.True(Vector2.Distance(carrier.Vehicle!.Position, new(230, 40)) < 6, carrier.Vehicle.Position.ToString());
    }

    /// <summary>However it stands in front of the door, whoever is inside finds a way out, through another door or because it makes room.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_vehicle_in_front_of_the_door_locks_nobody_in(int storey)
    {
        List<string> lockedIn = [];
        for (var turn = 0; turn < 8; turn++)
        {
            for (var gap = 1.5f; gap <= 4.5f; gap += 1)
            {
                var map = new GameMap(120, 80);
                var house = Houses.Plan(60, 30, 9, 8, 4, -1, 0);
                map.AddBuilding(house);
                var other = Houses.Plan(60, 60, 9, 8, 6, -1, 0);
                map.AddBuilding(other);
                var (x, z) = other.UpperRooms()[0][0];
                var simulation = new Simulation(map, 1);
                var squad = simulation.AddSquad(0, SquadType.Rifle, new(64, 34), 0);
                var door = house.Openings.First(opening => opening.Kind == OpeningKind.Door && opening.X == house.X);
                var carrier = simulation.AddSquad(0, SquadType.Carrier, new(20, 20), 0);
                (carrier.Vehicle!.Position, carrier.Vehicle.Facing) = (new(house.X - gap, door.Z + 0.5f), turn * MathF.PI / 8);
                if (!simulation.World.Hulls.Fits(carrier.Vehicle, carrier.Vehicle.Position, carrier.Vehicle.Facing)) continue;
                simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(35, 60))));
                simulation.Step();
                if (storey > 0) foreach (var man in squad.Members) man.Receive(new(x + 0.5f, z + 0.5f), 0, storey);
                Run(simulation, 90);
                var inside = squad.Members.Count(man => map.HouseAt(man.Position) == house);
                if (inside > 0) lockedIn.Add($"{inside} with it at {gap}, turned {turn}");
            }
        }
        Assert.Empty(lockedIn);
    }

    [Fact]
    public void A_man_walks_round_a_lorry_that_stands_across_his_way()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 3);
        simulation.BeginLesson();
        simulation.Step();
        var world = simulation.World;
        var lorry = new Truck(99, 0, 0, new(60, 60), 10) { Unloading = 30 };
        world.Operation!.Trucks.Add(lorry);
        Vector2 from = lorry.Position - 5 * Formations.Right(lorry.Facing), to = lorry.Position + 5 * Formations.Right(lorry.Facing);
        var corner = world.Vehicles.Around(from, to);
        Assert.NotNull(corner);
        Assert.True(MathF.Abs(Vector2.Dot(corner.Value - lorry.Position, Formations.Direction(lorry.Facing))) > Lorries.Half.X, corner.ToString());
        lorry.Unloading = 0;
        Assert.Equal(to, world.Vehicles.Around(from, to));
    }

    [Fact]
    public void A_lorry_does_not_swing_out_into_a_wall_to_get_past_what_stands_in_its_way()
    {
        // A road between open fields at first, then between houses. A tank stands in the road where they begin.
        var map = new GameMap(160, 80);
        map.Fill(66, 24, 60, 14, Terrain.Building);
        map.Fill(66, 43, 60, 14, Terrain.Building);
        var simulation = new Simulation(map, 3);
        simulation.BeginLesson();
        var tank = simulation.AddSquad(0, SquadType.Tank, new(64, 40.5f), 0).Vehicle!;
        var lorry = new Truck(99, 0, 0, new(30, 40.5f), 10);
        simulation.World.Operation!.Trucks.Add(lorry);
        for (var tick = 0; tick < 6 * Simulation.TicksPerSecond; tick++)
        {
            var middle = lorry.Position - lorry.Offset;
            var ahead = Enumerable.Range(0, 11).Select(i => (middle + new Vector2(i * Lorries.LookStep, 0), 0f)).ToList();
            middle.X += simulation.World.Lorries.Steer(lorry, ahead) * Simulation.TickSeconds;
            lorry.Position = middle + lorry.Offset;
        }
        Assert.InRange(lorry.Position.X, 45, tank.Position.X);
        Assert.InRange(MathF.Abs(lorry.Offset.Y), 0, 2.7f);
    }

    [Fact]
    public void Nobody_drives_off_the_map()
    {
        var simulation = new Simulation(new GameMap(120, 80), 1);
        int[] tanks = [.. Enumerable.Range(0, 4).Select(i => simulation.AddSquad(0, SquadType.Tank, new(30, 20 + 12 * i), 0).Id)];
        foreach (var target in new Vector2[] { new(119, 79), new(1, 1), new(60, 1) })
        {
            simulation.Submit(0, new MoveCommand(tanks, new Order(target)));
            Run(simulation, 60, () => Assert.All(simulation.World.Vehicles.All, tank => Assert.True(tank.Position is { X: >= 0 and < 120, Y: >= 0 and < 80 }, tank.Position.ToString())));
        }
    }

    [Fact]
    public void Told_to_drive_a_second_time_it_leaves_without_those_who_are_not_inside()
    {
        var simulation = new Simulation(new GameMap(400, 80), 1);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(200, 40), 0);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(30, 40), 0);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, new(200, 40)));
        Run(simulation, 3);
        Go(simulation, carrier, new(350, 40));
        Run(simulation, 5);
        Assert.Equal(new Vector2(200, 40), carrier.Vehicle!.Position);
        Assert.Equal("Wartet, bis alle eingestiegen sind", simulation.TakeSnapshot(0).Squads.Single(squad => squad.Id == carrier.Id).Trouble);

        Go(simulation, carrier, new(350, 40));
        Run(simulation, 1);
        Assert.Null(riders.Ride);
        Assert.Equal("Nicht eingestiegen, das Fahrzeug wartet nicht länger", simulation.TakeSnapshot(0).Squads.Single(squad => squad.Id == riders.Id).Trouble);
        Run(simulation, 40);
        Assert.True(Vector2.Distance(carrier.Vehicle!.Position, new(350, 40)) < 6);
    }

    [Theory]
    [InlineData(SquadType.Tank)]
    [InlineData(SquadType.Carrier)]
    public void Told_to_attack_it_fires_from_where_it_is_or_goes_forward_but_never_back(SquadType type)
    {
        foreach (var distance in new[] { 35, 90, 170, 260 })
        {
            foreach (var hasWall in new[] { false, true })
            {
                var map = new GameMap(400, 160);
                // A row of houses between them, with the way round it at the side.
                if (hasWall) for (var z = 60; z < 90; z++) for (var x = 0; x < 4; x++) map.Set(340 - distance / 2 + x, z, Terrain.Building);
                var simulation = new Simulation(map, 1);
                var vehicle = simulation.AddSquad(0, type, new(340 - distance, 75), 0).Vehicle!;
                var enemy = simulation.AddSquad(1, SquadType.Rifle, new(340, 75), MathF.PI);
                simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
                var start = vehicle.Position;
                var from = Vector2.Distance(start, enemy.Centre);
                simulation.Submit(0, new AttackCommand([vehicle.Squad.Id], new Order(enemy.Centre)));
                Run(simulation, 0.5f);
                var goal = vehicle.Way is [.., var end] ? end : vehicle.Position;
                if (!hasWall && distance <= 170) Assert.InRange(Vector2.Distance(goal, start), 0, 1);
                else Assert.InRange(Vector2.Distance(goal, start), 5, 200);
                Assert.True(Vector2.Distance(goal, enemy.Centre) <= from + 6, $"{distance} {hasWall}: from {start} to {goal}");
            }
        }
    }

    [Fact]
    public void Whoever_gets_into_a_vehicle_is_no_longer_in_view_and_no_longer_sees()
    {
        var simulation = new Simulation(new GameMap(300, 80), 1);
        var watcher = simulation.AddSquad(0, SquadType.Rifle, new(30, 40), 0);
        var carrier = simulation.AddSquad(1, SquadType.Carrier, new(130, 40), 0);
        var riders = simulation.AddSquad(1, SquadType.Rifle, new(115, 45), MathF.PI);
        simulation.Submit(0, new ConductCommand([watcher.Id], FireRule: FireRule.Hold));
        simulation.Submit(1, new ConductCommand([carrier.Id, riders.Id], FireRule: FireRule.Hold));
        Run(simulation, 10);
        Assert.Contains(simulation.TakeSnapshot(0).Soldiers, man => man.SquadId == riders.Id);
        Assert.Contains(riders.Members, man => man.Knowledge.Contacts.Any(contact => contact.IsVisible));

        simulation.Submit(1, new ActCommand([riders.Id], Deed.Board, new(130, 40)));
        Run(simulation, 40);
        Assert.All(riders.Members, man => Assert.Same(carrier.Vehicle, man.Vehicle));
        Assert.DoesNotContain(simulation.TakeSnapshot(0).Soldiers, man => man.SquadId == riders.Id);
        Assert.All(riders.Members, man => Assert.DoesNotContain(man.Knowledge.Contacts, contact => contact.IsVisible));
    }

    /// <summary>A squad that was sent somewhere before gets into a carrier, which is sent off for good when three of its men are inside.</summary>
    private static (Simulation Simulation, Squad Carrier, Squad Riders, List<Soldier> Left) SentOffTooEarly()
    {
        var simulation = new Simulation(new GameMap(300, 80), 1);
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(60, 40), 0);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(35, 45), 0);
        Go(simulation, riders, new(30, 45));
        Run(simulation, 8);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, new(60, 40)));
        for (var i = 0; i < 1000 && !riders.Members.Any(man => man.Vehicle is not null); i++) simulation.Step();
        Go(simulation, carrier, new(230, 40));
        Run(simulation, 2.1f);
        Go(simulation, carrier, new(230, 40));
        var news = Run(simulation, 0.5f).OfType<NewsEvent>();
        Assert.Equal(News.LeftBehind, Assert.Single(news).News);
        var left = riders.Members.Where(man => man.Vehicle is null).ToList();
        Assert.InRange(left.Count, 1, 7);
        return (simulation, carrier, riders, left);
    }

    private static string? TroubleOf(Simulation simulation, Squad squad) => simulation.TakeSnapshot(0).Squads.Single(state => state.Id == squad.Id).Trouble;

    [Fact]
    public void Whoever_is_left_behind_follows_on_foot_and_the_others_stay_where_they_got_out()
    {
        const string missing = "Männer zurückgeblieben, kommen zu Fuß nach";
        var (simulation, carrier, riders, left) = SentOffTooEarly();
        Assert.Equal((missing, missing), (TroubleOf(simulation, carrier), TroubleOf(simulation, riders)));
        Assert.DoesNotContain(riders.Leader, left);
        for (var i = 0; i < 2000 && carrier.Vehicle!.Way is not null; i++) simulation.Step();
        simulation.Submit(0, new ActCommand([carrier.Id], Deed.Dismount, default));
        Run(simulation, 15);
        Assert.Null(riders.Ride);
        Assert.Equal(missing, TroubleOf(simulation, riders));
        var there = riders.Members.Except(left).ToList();
        // A leader who takes up his order again must not lead them back to where they came from.
        Assert.True(Vector2.Distance(riders.OrderCentre, new(230, 40)) < 25, riders.OrderCentre.ToString());
        Run(simulation, 200, () => Assert.All(there, man => Assert.True(man.Position.X > 205, $"{man.Id} at {man.Position}")));
        Assert.All(left, man => Assert.True(!man.IsAway && man.Position.X > 205, $"{man.Id} at {man.Position}"));
        Assert.Null(TroubleOf(simulation, riders));
    }

    [Fact]
    public void Whoever_was_left_behind_gets_in_once_the_vehicle_stands_somewhere()
    {
        var (simulation, carrier, riders, left) = SentOffTooEarly();
        Run(simulation, 240);
        Assert.All(left, man => Assert.Same(carrier.Vehicle, man.Vehicle));
        Assert.Null(TroubleOf(simulation, carrier));
        Go(simulation, carrier, new(100, 40));
        Run(simulation, 40);
        Assert.All(riders.Members, man => Assert.InRange(man.Position.X, 90, 110));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(60, 0)]
    [InlineData(120, 0)]
    [InlineData(0, 12)]
    public void After_a_short_ride_with_one_man_the_others_come_to_him_and_not_back_to_their_old_place(uint seed, float seconds)
    {
        var map = VillageMatch.CreateMap();
        var simulation = new Simulation(map, seed);
        simulation.BeginOperation(ForceSize.Medium);
        foreach (var enemy in simulation.Soldiers.Where(man => man.Squad.Player == 1).ToList()) simulation.World.Combat.Strike(enemy, Wound.Dead);
        var riders = simulation.Squads.First(squad => squad.Player == 0 && squad.Type == SquadType.Engineer);
        var home = riders.Centre;
        var carrier = simulation.AddSquad(0, SquadType.Carrier, home + new Vector2(18, 0), 0);
        var goal = home + Vector2.Normalize(new Vector2(map.Width, map.Depth) / 2 - home) * 25;
        Run(simulation, 3);
        Go(simulation, riders, home + new Vector2(-10, 5));
        Run(simulation, 10);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, carrier.Vehicle!.Position));
        Run(simulation, 1);
        Go(simulation, carrier, goal);
        for (var i = 0; i < 1500 && !riders.Members.Any(man => man.Vehicle is not null); i++) simulation.Step();
        Go(simulation, carrier, goal);
        Run(simulation, 1);
        Assert.Equal(3, riders.Members.Count(man => man.Vehicle is null));
        void Listen()
        {
            if (simulation.Events.OfType<RadioEvent>().Any(call => call.Text == "Sind an Bord."))
                Assert.All(riders.Members, man => Assert.Same(carrier.Vehicle, man.Vehicle));
        }
        for (var i = 0; i < 3000 && carrier.Vehicle!.Way is not null; i++) Run(simulation, 0.05f, Listen);
        Run(simulation, seconds, Listen);
        simulation.Submit(0, new ActCommand([carrier.Id], Deed.Dismount, default));
        Run(simulation, 90, Listen);
        Assert.Null(riders.Ride);
        Assert.All(riders.Members, man => Assert.True(Vector2.Distance(man.Position, carrier.Vehicle!.Position) < 20, $"{man.Id} at {man.Position}, vehicle at {carrier.Vehicle!.Position}"));
        Assert.Null(TroubleOf(simulation, riders));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whoever_ran_far_away_in_a_fight_comes_back_to_the_others_once_it_is_quiet(bool hasDestination)
    {
        var simulation = new Simulation(new GameMap(200, 80), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(100, 40), 0);
        if (hasDestination) Go(simulation, squad, new(105, 40));
        Run(simulation, 20);
        var stray = squad.Members[^1];
        stray.Position = new Vector2(68, 45);
        stray.OrderedPlace = null;
        squad.LastUnderFireTick = simulation.Tick;
        Run(simulation, 15);
        Assert.True(Vector2.Distance(stray.Position, squad.Leader!.Position) > 25, "came back under fire");
        Run(simulation, 60);
        Assert.True(Vector2.Distance(stray.Position, squad.Leader!.Position) < 18, $"still at {stray.Position}");
    }

    [Theory]
    [InlineData(8)]
    [InlineData(13)]
    public void A_squad_lying_in_its_holes_before_the_enemy_gets_in_when_told_to(float metres)
    {
        var map = new GameMap(200, 80);
        for (var x = 40; x < 48; x++)
            for (var z = 36; z < 44; z++) map.Dig(x, z, Balance.Default.Works.FoxholeDepth);
        var simulation = new Simulation(map, 3);
        var riders = simulation.AddSquad(0, SquadType.Engineer, new(44, 40), 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(110, 40), MathF.PI);
        foreach (var squad in simulation.Squads) simulation.Submit(squad.Player, new ConductCommand([squad.Id], FireRule: FireRule.Hold));
        Run(simulation, 20);
        Assert.Contains(riders.Members, man => man.Knowledge.Contacts.Any());
        var carrier = simulation.AddSquad(0, SquadType.Carrier, new(44, 40 + metres), 0);
        Run(simulation, 1);
        simulation.Submit(0, new ActCommand([riders.Id], Deed.Board, carrier.Vehicle!.Position));
        Run(simulation, 40);
        Assert.All(riders.Members, man => Assert.Same(carrier.Vehicle, man.Vehicle));
    }
}
