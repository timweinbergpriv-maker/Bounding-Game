using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What a right click means, depending on what is under the mouse, and the commands that came with it.</summary>
public class TargetOrderTests
{
    private static void Run(Simulation simulation, float seconds, Func<bool>? isDone = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond && isDone?.Invoke() != true; i++) simulation.Step();
    }

    private static Command[] Click(Simulation simulation, OrderTarget target, params Squad[] squads) =>
        TargetOrders.For(simulation.Map, simulation.TakeSnapshot(0), 0, [.. squads.Select(squad => squad.Id)], target, new Order(default));

    private static Command[] Click(Simulation simulation, Vector2 place, params Squad[] squads) =>
        Click(simulation, TargetOrders.At(simulation.Map, simulation.TakeSnapshot(0), place)!.Value, squads);

    [Fact]
    public void Bare_ground_means_nothing_special()
    {
        var simulation = new Simulation(new GameMap(100, 100), 1);
        simulation.AddSquad(0, SquadType.Rifle, new(20, 50), 0);
        Assert.Null(TargetOrders.At(simulation.Map, simulation.TakeSnapshot(0), new(60, 50)));
    }

    [Fact]
    public void A_click_beside_a_flag_sends_the_squads_to_the_flag()
    {
        var map = new GameMap(100, 100);
        map.CapturePoints.Add(new(60, 50));
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 50), 0);
        var move = Assert.IsType<MoveCommand>(Assert.Single(Click(simulation, new Vector2(62, 51), squad)));
        Assert.Equal(new Vector2(60, 50), move.Order.Target);
    }

    [Fact]
    public void One_squad_goes_into_a_small_house_and_the_next_into_the_house_beside_it()
    {
        var map = new GameMap(160, 80);
        var first = Houses.Plan(60, 30, 7, 6, 4, -1, 0);
        var second = Houses.Plan(60, 45, 7, 6, 4, -1, 0);
        map.AddBuilding(first);
        map.AddBuilding(second);
        var simulation = new Simulation(map, 1);
        var squads = new[] { 20, 33, 50 }.Select(z => simulation.AddSquad(0, SquadType.Rifle, new(30, z), 0)).ToArray();
        var medics = simulation.AddSquad(0, SquadType.Medic, new(40, 33), 0);

        var commands = Click(simulation, new Vector2(62, 32), [.. squads, medics]).Cast<MoveCommand>().ToList();

        Assert.Same(first, map.HouseAt(commands[0].Order.Target));
        Assert.Equal([squads[1].Id], commands[0].SquadIds);
        Assert.Same(second, map.HouseAt(commands[1].Order.Target));
        // Both houses are full, and the medics never go first.
        Assert.Null(map.HouseAt(commands[2].Order.Target));
        Assert.Contains(medics.Id, commands[2].SquadIds);
        Assert.Equal(4, commands.Sum(command => command.SquadIds.Length));

        foreach (var command in commands) simulation.Submit(0, command);
        Run(simulation, 60);
        Assert.All(squads[1].Members, man => Assert.Same(first, map.HouseAt(man.Position)));
    }

    [Theory]
    [InlineData(20, 0)]
    [InlineData(80, MathF.PI)]
    public void A_squad_sent_to_a_wall_lines_up_on_its_own_side_and_looks_over_it(float from, float facing)
    {
        var map = new GameMap(100, 60);
        map.Fill(50, 20, 1, 20, Terrain.LowWall);
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(from, 30), 0);
        var order = Assert.IsType<MoveCommand>(Assert.Single(Click(simulation, new Vector2(50.4f, 30.5f), squad))).Order;
        Assert.Equal(Formation.Line, order.Formation);
        Assert.Equal(MathF.Cos(facing), MathF.Cos(order.Facing!.Value), 0.01f);
        Assert.Equal(from < 50 ? 49.5f : 51.5f, order.Target.X, 0.1f);
    }

    [Fact]
    public void Only_engineers_go_on_building()
    {
        var simulation = new Simulation(new GameMap(100, 60), 1);
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(20, 40), 0);
        var site = new OrderTarget(TargetKind.Construction, new(50, 30), 0);
        Assert.Equal([engineers.Id], Assert.Single(Click(simulation, site, rifles, engineers)).SquadIds);
        Assert.Empty(Click(simulation, site, rifles));
        Assert.Empty(Click(simulation, site with { Owner = 1 }, engineers));
    }

    [Fact]
    public void Medics_do_not_attack()
    {
        var simulation = new Simulation(new GameMap(100, 60), 1);
        var medics = simulation.AddSquad(0, SquadType.Medic, new(20, 30), 0);
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
        var enemy = new OrderTarget(TargetKind.Enemy, new(80, 30));
        Assert.Empty(Click(simulation, enemy, medics));
        Assert.IsType<AttackCommand>(Assert.Single(Click(simulation, enemy, medics, rifles)));
    }

    [Fact]
    public void Medics_fetch_the_wounded_man_of_another_squad_from_far_away_and_the_rifles_stay()
    {
        var simulation = new Simulation(new GameMap(260, 60), 1);
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new(205, 30), 0);
        var others = simulation.AddSquad(0, SquadType.Rifle, new(200, 40), 0);
        var medics = simulation.AddSquad(0, SquadType.Medic, new(110, 30), 0);
        // Nobody of his own squad is left to help him.
        foreach (var man in rifles.Members.Skip(1)) simulation.World.Combat.Strike(man, Wound.Dead);
        var victim = rifles.Members[0];
        simulation.World.Combat.Strike(victim, Wound.Critical);

        var command = Assert.IsType<ActCommand>(Assert.Single(Click(simulation, new OrderTarget(TargetKind.Wounded, victim.Position), others, medics)));
        Assert.Equal([medics.Id], command.SquadIds);
        simulation.Submit(0, command);
        Run(simulation, 150, () => !victim.Condition.IsBleeding);
        Assert.False(victim.Condition.IsBleeding);
        Assert.True(Vector2.Distance(medics.Centre, victim.Position) < 40);
    }

    [Fact]
    public void An_attack_follows_the_enemy_and_a_march_does_not()
    {
        Assert.True(DistanceAfter(isAttack: true) < 20);
        Assert.True(DistanceAfter(isAttack: false) > 25);

        // From where the squad is sent to where the enemy is by then.
        static float DistanceAfter(bool isAttack)
        {
            var simulation = new Simulation(new GameMap(200, 200), 5);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 60), 0);
            var enemy = simulation.AddSquad(1, SquadType.Medic, new(110, 60), 0);
            Run(simulation, 3);
            var order = new Order(new(110, 60), FireRule: FireRule.Hold);
            simulation.Submit(0, isAttack ? new AttackCommand([squad.Id], order) : new MoveCommand([squad.Id], order));
            simulation.Submit(1, new MoveCommand([enemy.Id], new Order(new(110, 110), Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
            Run(simulation, 40);
            return Vector2.Distance(squad.OrderCentre, enemy.Centre);
        }
    }

    [Fact]
    public void A_machine_gun_attacks_from_where_it_can_fire_and_does_not_close_in()
    {
        var map = new GameMap(260, 100);
        // A wood hides the enemy from where the gun is.
        map.Fill(70, 0, 10, 60, Terrain.Building);
        var simulation = new Simulation(map, 2);
        var gun = simulation.AddSquad(0, SquadType.MachineGun, new(40, 30), 0);
        var enemy = simulation.AddSquad(1, SquadType.Medic, new(180, 30), MathF.PI);
        simulation.Submit(0, new AttackCommand([gun.Id], new Order(new(180, 30))));
        var hasFired = false;
        Run(simulation, 120, () => hasFired |= gun.HasFired(1));
        Assert.True(hasFired);
        Assert.InRange(Vector2.Distance(gun.Centre, enemy.Members[0].Position), 38, 185);
    }

    [Fact]
    public void What_an_attack_leaves_open_goes_the_squads_own_way()
    {
        var simulation = new Simulation(new GameMap(200, 100), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 50), 0);
        simulation.Submit(0, new ConductCommand([squad.Id], Formation.Column, Approach.Stealthy, Freedom.Tight, FireRule.Hold));
        simulation.Submit(0, new AttackCommand([squad.Id], new Order(new(150, 50), null, null, Approach.Fast, null, null)));
        Run(simulation, 1);
        Assert.Equal((Formation.Column, Approach.Fast, Freedom.Tight, FireRule.Hold),
            (squad.Order!.Formation, squad.Order.Approach, squad.Order.Freedom, squad.Order.FireRule));
        Assert.Equal(Formation.Column, squad.Formation);
    }

    [Fact]
    public void An_attack_survives_the_way_over_the_network_and_into_a_replay()
    {
        var command = new AttackCommand([3], new Order(new(12, 34)));
        var replay = Replay.FromJson(new Replay(1, 2, [new IssuedCommand(0, 0, command)]).ToJson());
        var read = Assert.IsType<AttackCommand>(replay.Commands[0].Command);
        Assert.Equal(command.Order, read.Order);
    }
}
