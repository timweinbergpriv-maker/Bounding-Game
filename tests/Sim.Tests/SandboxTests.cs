using System.Numerics;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The practice ground: the player puts both sides on the map and watches.</summary>
public class SandboxTests
{
    private static readonly GameMap Map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Seed = 1 });

    private static SandboxPlan Platoons(SandboxStance own, SandboxStance enemy) =>
        (SandboxPlan.Empty with { Own = own, Enemy = enemy }).AddPlatoon(Map, 0).AddPlatoon(Map, 1);

    private static (Simulation Match, LocalSession Session) Begin(SandboxPlan plan, GameMap? map = null, uint seed = 3)
    {
        map ??= MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Seed = 1 });
        var match = new Simulation(map, seed: seed);
        match.BeginSandbox(plan);
        return (match, new LocalSession(match, 0, SandboxBot.For(map, plan)));
    }

    private static void Run(LocalSession session, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) session.Advance(Simulation.TickSeconds);
    }

    [Fact]
    public void The_match_begins_exactly_as_it_was_set_up()
    {
        var plan = SandboxPlan.Empty.Add(1, SquadType.Rifle, new(60, 60), 1).AddPlatoon(Map, 0).AddPlatoon(Map, 1).Add(0, SquadType.Tank, new(90, 100), 2);
        var setup = new SandboxSetup(Map, SandboxPlan.Empty);
        foreach (var part in new[] { SandboxPlan.Empty.AddPlatoon(Map, 0), plan.Clear(1), plan }) setup.Change(part);

        var shown = setup.Current;
        var start = Begin(plan).Match.TakePicture(0);
        Assert.Equal(plan.MenOf(0) + plan.MenOf(1), shown.Soldiers.Length);
        Assert.Equal(start.Soldiers.Select(man => (man.Player, man.Position, man.Facing)), shown.Soldiers.Select(man => (man.Player, man.Position, man.Facing)));
        Assert.Equal(start.Vehicles.Select(vehicle => (vehicle.Position, vehicle.Facing)), shown.Vehicles.Select(vehicle => (vehicle.Position, vehicle.Facing)));
        Assert.Equal(GameMode.Sandbox, Begin(plan).Match.Mode);
    }

    [Fact]
    public void Everybody_keeps_his_number_when_another_squad_goes()
    {
        var setup = new SandboxSetup(Map, Platoons(SandboxStance.Attack, SandboxStance.Hold).Add(0, SquadType.Carrier, new(100, 100), 0));
        var before = setup.Current;
        Assert.Equal(before.Soldiers.Length, before.Soldiers.Select(man => man.Id).Distinct().Count());

        setup.Change(setup.Plan.Remove(setup.Plan.Squads[2].Key));
        var after = setup.Current;
        Assert.DoesNotContain(after.Soldiers, man => man.SquadId == 2);
        Assert.All(after.Soldiers.Where(man => man.SquadId > 6), man =>
            Assert.Contains(before.Soldiers, other => other.Id == man.Id && other.SquadId == man.SquadId && other.Player == man.Player));
        Assert.Equal(before.Vehicles[0].Id, after.Vehicles[0].Id);
        Assert.Equal(after.Vehicles[0].SquadId, after.Vehicles[0].Id);

        setup.Undo();
        Assert.Equal(before.Soldiers.Select(man => (man.Id, man.Position)), setup.Current.Soldiers.Select(man => (man.Id, man.Position)));
        Assert.False(setup.CanUndo);
    }

    [Fact]
    public void A_second_platoon_stands_beside_the_first()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Medium, Seed = 4 });
        var plan = SandboxPlan.Empty.AddPlatoon(map, 0).AddPlatoon(map, 0).AddPlatoon(map, 0);
        foreach (var squad in plan.Squads)
        {
            Assert.InRange(squad.Place.Y, 0, map.Depth);
            Assert.All(plan.Squads.Where(other => other.Key != squad.Key), other => Assert.True(Vector2.Distance(squad.Place, other.Place) > 10));
        }
    }

    [Fact]
    public void A_side_takes_only_so_many_men()
    {
        var plan = SandboxPlan.Empty;
        for (var i = 0; i < 60; i++) plan = plan.AddPlatoon(Map, 0);
        Assert.InRange(plan.MenOf(0), SandboxPlan.MostMen - 8, SandboxPlan.MostMen);
        Assert.False(plan.HasRoomFor(0, SquadType.Rifle));
        Assert.True(plan.HasRoomFor(1, SquadType.Rifle));
        Assert.False(plan.IsReady);
        Assert.Equal(plan.MenOf(0), new SandboxSetup(Map, plan).Current.Soldiers.Length);
    }

    [Fact]
    public void The_player_sees_both_sides_but_the_sides_do_not()
    {
        var (match, session) = Begin(Platoons(SandboxStance.Hold, SandboxStance.Hold));
        Run(session, 1);
        Assert.Contains(session.Current.Soldiers, man => man.Player == 1);
        Assert.True(match.TakeSnapshot(0).Soldiers.Count(man => man.Player == 1) < session.Current.Soldiers.Count(man => man.Player == 1));

        session.Send(new WatchCommand(false));
        Run(session, 0.5f);
        Assert.False(session.Current.Sandbox!.SeesAll);
        Assert.Equal(match.TakeSnapshot(0).Soldiers.Length, session.Current.Soldiers.Length);
    }

    [Fact]
    public void Nobody_but_the_practice_ground_shows_the_enemy()
    {
        var match = VillageMatch.Create(1);
        match.Submit(0, new WatchCommand(true));
        match.Step();
        Assert.DoesNotContain(match.TakePicture(0).Soldiers, man => man.Player == 1);
        Assert.Null(match.TakePicture(0).Sandbox);
    }

    [Fact]
    public void Attackers_go_for_the_enemy_and_the_others_wait()
    {
        // How far a squad gets in forty seconds depends on who is shot at first, so several fights count.
        const int fights = 8;
        var ways = new (float Attackers, float Holders)[fights];
        Parallel.For(0, fights, i =>
        {
            var plan = Platoons(SandboxStance.Attack, SandboxStance.Hold);
            var (match, session) = Begin(plan, seed: (uint)(3 + i));
            var starts = match.Squads.ToDictionary(squad => squad.Id, squad => squad.Centre);
            Run(session, 40);
            float Way(int player) => match.Squads.Where(squad => squad.Player == player && squad.Type == SquadType.Rifle).Average(squad => Vector2.Distance(squad.Centre, starts[squad.Id]));
            ways[i] = (Way(0), Way(1));
        });
        // Under fire those who hold may still fall back a little.
        Assert.True(ways.Average(way => way.Attackers) > 15, $"{ways.Average(way => way.Attackers)}");
        Assert.True(ways.Average(way => way.Holders) < 8, $"{ways.Average(way => way.Holders)}");
    }

    [Fact]
    public void Many_attackers_all_find_a_way()
    {
        var plan = Platoons(SandboxStance.Attack, SandboxStance.Hold).AddPlatoon(Map, 0).AddPlatoon(Map, 0);
        var (_, session) = Begin(plan);
        Run(session, 2);
        Assert.DoesNotContain(session.Current.Squads, squad => squad.Trouble == "Findet keinen Weg zum Ziel");
    }

    [Fact]
    public void An_order_of_the_player_stands()
    {
        var plan = SandboxPlan.Empty.Add(0, SquadType.Rifle, new(30, 30), 0).Add(1, SquadType.Rifle, new(170, 170), MathF.PI);
        var (match, session) = Begin(plan);
        var goal = new Vector2(30, 60);
        session.Send(new MoveCommand([0], new Order(goal)));
        Run(session, 4);
        Assert.True(Vector2.Distance(match.TakeSnapshot(0).Squads[0].Plan!.Goal!.Value, goal) < 10);
    }

    [Fact]
    public void Two_attacking_sides_come_to_a_decision_that_is_noted_once()
    {
        var plan = SandboxPlan.Empty with { Own = SandboxStance.Attack, Enemy = SandboxStance.Attack };
        foreach (var x in new[] { 80, 100, 120 }) plan = plan.Add(0, SquadType.Rifle, new(x, 50), 0);
        plan = plan.Add(1, SquadType.Rifle, new(100, 130), MathF.PI);
        var (_, session) = Begin(plan);
        for (var i = 0; i < 60 && session.Current.Sandbox!.Decided < 0; i++) Run(session, 10);
        var state = session.Current.Sandbox!;
        Assert.True(state.Decided > 0, "Nobody has won after ten minutes.");
        Assert.True(state.Winner >= 0 && state.Fit[1 - state.Winner] * 5 <= state.Men[1 - state.Winner]);
        Run(session, 5);
        Assert.Equal(state.Decided, session.Current.Sandbox!.Decided);
    }

    [Fact]
    public void A_match_goes_on_in_the_same_way_after_loading()
    {
        var (_, session) = Begin(Platoons(SandboxStance.Attack, SandboxStance.Attack));
        Run(session, 20);
        using var file = new MemoryStream();
        session.Save(file, "Test", new DateTime(2026, 12, 29));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        Assert.Equal(session.Current.Sandbox!.Plan.Squads, loaded.Current.Sandbox!.Plan.Squads);
        Assert.Equal(session.Current.Soldiers.Length, loaded.Current.Soldiers.Length);
        Run(session, 20);
        Run(loaded, 20);
        Assert.Equal(session.Current.Soldiers.Select(man => man.Position), loaded.Current.Soldiers.Select(man => man.Position));
    }

    [Fact]
    public void A_plan_can_be_kept_in_a_file()
    {
        var plan = Platoons(SandboxStance.Hold, SandboxStance.Attack);
        var json = new JsonSerializerOptions { IncludeFields = true };
        var read = JsonSerializer.Deserialize<SandboxPlan>(JsonSerializer.Serialize(plan, json), json)!;
        Assert.Equal(plan.Squads, read.Squads);
        Assert.Equal((plan.Own, plan.Enemy), (read.Own, read.Enemy));
    }
}
