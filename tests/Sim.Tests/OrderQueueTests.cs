using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Orders given with Shift are carried out one after the other.</summary>
public class OrderQueueTests
{
    private static readonly Vector2 Start = new(30, 50);

    public static TheoryData<SquadType> Kinds => [.. Enum.GetValues<SquadType>()];

    [Theory, MemberData(nameof(Kinds))]
    public void Every_squad_goes_from_place_to_place(SquadType type)
    {
        var (simulation, squad) = Field(type);
        Vector2[] places = [new(80, 30), new(80, 80), new(140, 50)];
        foreach (var place in places) Later(simulation, Go(squad, place));
        foreach (var place in places) RunUntil(simulation, 120, () => Vector2.Distance(squad.Centre, place) < 9, $"{type} {place}");
        Assert.True(squad.Queue.IsEmpty);
        Run(simulation, 20);
        Assert.True(Vector2.Distance(squad.Centre, places[^1]) < 9);
    }

    [Fact]
    public void It_waits_for_the_order_before_and_shows_what_is_to_come()
    {
        var (simulation, squad) = Field();
        simulation.Submit(0, Go(squad, new(90, 50)));
        Run(simulation, 3);
        Later(simulation, Go(squad, new(90, 90), Approach.Fast));
        Later(simulation, new FortifyCommand([squad.Id], WorkKind.Foxhole, new(130, 90), new(130, 90)));
        Run(simulation, 1);
        Assert.Equal(new(90, 50), squad.OrderCentre);
        Assert.Equal([new(StepKind.Move, (byte)Approach.Fast, new(90, 90)), new(StepKind.Fortify, (byte)WorkKind.Foxhole, new(130, 90))], simulation.TakeSnapshot(0).Squads[0].Next!);

        RunUntil(simulation, 60, () => squad.OrderCentre == new Vector2(90, 90), "second");
        Assert.Equal(Approach.Fast, squad.Order!.Approach);
        RunUntil(simulation, 300, () => simulation.World.Works.Count(WorkKind.Foxhole, new(130, 90), 15) >= 6, "holes");
        Assert.Null(simulation.TakeSnapshot(0).Squads[0].Next);
    }

    [Fact]
    public void An_order_without_shift_ends_what_still_waits()
    {
        foreach (var plain in new Func<Squad, Command>[]
        {
            squad => Go(squad, new(40, 85)), squad => new StopCommand([squad.Id]), squad => new ActCommand([squad.Id], Deed.BreakAway, default),
            squad => new AttackCommand([squad.Id], new Order(new(40, 85))), squad => new FortifyCommand([squad.Id], WorkKind.Foxhole, new(40, 60), new(40, 60)),
            squad => new SetMissionCommand([squad.Id], 1, MissionKind.SecureArea, [new(40, 80)], 15),
        })
        {
            var (simulation, squad) = Field();
            Later(simulation, Go(squad, new(120, 50)));
            Later(simulation, Go(squad, new(120, 90)));
            Run(simulation, 2);
            Assert.False(squad.Queue.IsEmpty);
            simulation.Submit(0, plain(squad));
            Run(simulation, 1);
            Assert.True(squad.Queue.IsEmpty, plain(squad).ToString());
        }
    }

    [Fact]
    public void Smoke_on_the_way_leaves_the_rest_alone()
    {
        var (simulation, squad) = Field();
        Later(simulation, Go(squad, new(120, 50)));
        Later(simulation, Go(squad, new(120, 90)));
        Run(simulation, 2);
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Smoke, squad.Centre + new Vector2(20, 0)));
        Run(simulation, 1);
        Assert.False(squad.Queue.IsEmpty);
        RunUntil(simulation, 120, () => Vector2.Distance(squad.Centre, new(120, 90)) < 9, "end");
    }

    [Fact]
    public void An_attack_beyond_the_edge_goes_to_the_edge()
    {
        foreach (var target in new Vector2[] { new(100, -40), new(1e30f, -1e30f) })
        {
            var (simulation, squad) = Field();
            Later(simulation, new AttackCommand([squad.Id], new Order(target)));
            Run(simulation, 5);
            var edge = Vector2.Clamp(target, Vector2.One, new Vector2(simulation.Map.Width - 1, simulation.Map.Depth - 1));
            Assert.True(Vector2.Distance(squad.OrderCentre, edge) < 2, squad.OrderCentre.ToString());
        }
    }

    [Fact]
    public void Squads_told_together_do_not_end_up_at_one_place_and_do_not_wait_for_each_other()
    {
        var (simulation, first) = Field();
        var second = simulation.AddSquad(0, SquadType.Rifle, new(30, 85), 0);
        int[] both = [first.Id, second.Id];
        Later(simulation, new MoveCommand(both, new Order(new(90, 50))));
        Later(simulation, new MoveCommand(both, new Order(new(150, 50))));
        Run(simulation, 120);
        Assert.All([first, second], squad => Assert.True(Vector2.Distance(squad.Centre, new(150, 50)) < 25, $"{squad.Centre}"));
        Assert.True(Vector2.Distance(first.Centre, second.Centre) > 8);
    }

    [Fact]
    public void A_second_click_at_the_same_place_only_changes_the_pace()
    {
        var (simulation, squad) = Field();
        Later(simulation, Go(squad, new(120, 50)));
        Run(simulation, 0.3f);
        Later(simulation, Go(squad, new(120.5f, 50), Approach.Fast));
        Run(simulation, 0.3f);
        Assert.True(squad.Queue.IsEmpty);
        Assert.Equal(Approach.Fast, squad.Order!.Approach);
        Later(simulation, Go(squad, new(120, 90)));
        Later(simulation, Go(squad, new(120, 90.5f), Approach.Fast));
        Run(simulation, 0.3f);
        Assert.Single(simulation.TakeSnapshot(0).Squads[0].Next!);
    }

    [Fact]
    public void What_cannot_be_reached_is_named_and_left_out()
    {
        var map = new GameMap(200, 100);
        map.Fill(100, 0, 12, 100, Terrain.Water);
        var (simulation, squad) = Field(SquadType.Rifle, map);
        Later(simulation, Go(squad, new(150, 50)));
        Later(simulation, Go(squad, new(60, 80)));
        RunUntil(simulation, 150, () => squad.OrderCentre == new Vector2(60, 80), "next");
        Run(simulation, 0.1f);
        Assert.Equal("Kein Weg zum letzten Ziel, macht mit dem nächsten Befehl weiter", simulation.TakeSnapshot(0).Squads[0].Trouble);
        RunUntil(simulation, 120, () => Vector2.Distance(squad.Centre, new(60, 80)) < 9, "end");
    }

    [Fact]
    public void What_a_squad_can_never_do_is_refused_at_once()
    {
        var (simulation, squad) = Field();
        Later(simulation, Go(squad, new(120, 50)));
        Later(simulation, new ActCommand([squad.Id], Deed.Clear, new(120, 50)));
        Run(simulation, 1);
        Assert.True(squad.Queue.IsEmpty);
        Assert.Equal("Das können nur Pioniere", simulation.TakeSnapshot(0).Squads[0].Trouble);
    }

    [Fact]
    public void An_attack_comes_first_and_then_the_way_on()
    {
        var (simulation, squad) = Field();
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(110, 50), MathF.PI, [new Recruit(null, Experience.New), new Recruit(null, Experience.New)]);
        Later(simulation, new AttackCommand([squad.Id], new Order(new(110, 50))));
        Later(simulation, Go(squad, new(60, 80)));
        while (simulation.Tick < 400 * Simulation.TicksPerSecond && squad.OrderCentre != new Vector2(60, 80)) simulation.Step();
        Assert.Equal(new(60, 80), squad.OrderCentre);
        Assert.True(enemy.Fit.Count() == 0 || enemy.Tactics.HasGivenUp, $"{enemy.Fit.Count()} {simulation.Tick}");
    }

    /// <summary>One who can hardly crawl is far behind: the others have reached the place all the same, and nobody is left there.</summary>
    [Fact]
    public void An_attack_is_over_even_if_a_wounded_man_is_far_behind()
    {
        var (simulation, squad) = Field();
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(110, 50), MathF.PI, [new Recruit(null, Experience.New)]);
        Later(simulation, new AttackCommand([squad.Id], new Order(new(110, 50))));
        Later(simulation, Go(squad, new(60, 80)));
        RunUntil(simulation, 60, () => squad.Tactics.Prey is not null, "attack");
        RunUntil(simulation, 300, () => Vector2.Distance(squad.Centre, squad.OrderCentre) < 30, "near");
        foreach (var man in enemy.Members) man.Position = new(195, 5);
        var straggler = squad.Fit.Last();
        straggler.Condition.Suffer(Wound.Severe, new RandomStream(1, 0));
        for (var tick = 0; tick < 300 * Simulation.TicksPerSecond && squad.OrderCentre != new Vector2(60, 80); tick++)
        {
            straggler.Position = new(3, 3);
            simulation.Step();
        }
        Assert.Equal(new(60, 80), squad.OrderCentre);
    }

    [Fact]
    public void Riders_get_in_and_the_vehicle_drives_from_place_to_place_with_them()
    {
        var (simulation, carrier) = Field(SquadType.Carrier);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(20, 70), 0);
        int[] both = [carrier.Id, riders.Id];
        Later(simulation, Go(riders, new(30, 75)));
        Later(simulation, new ActCommand([riders.Id], Deed.Board, Start));
        Later(simulation, new MoveCommand(both, new Order(new(90, 50))));
        Later(simulation, new MoveCommand(both, new Order(new(150, 60))));
        Later(simulation, new ActCommand([carrier.Id], Deed.Dismount, default));
        RunUntil(simulation, 60, () => riders.Ride is not null && riders.Fit.All(man => man.Vehicle is not null), "aboard");
        Assert.True(Vector2.Distance(carrier.Centre, Start) < 5);
        RunUntil(simulation, 90, () => Vector2.Distance(carrier.Centre, new(150, 60)) < 5, "there");
        RunUntil(simulation, 30, () => riders.Ride is null, "out");
        Assert.True(Vector2.Distance(riders.Centre, new(150, 60)) < 20);
    }

    [Fact]
    public void A_vehicle_that_waits_for_riders_says_so()
    {
        var (simulation, carrier) = Field(SquadType.Carrier);
        var riders = simulation.AddSquad(0, SquadType.Rifle, new(20, 70), 0);
        Later(simulation, Go(riders, new(90, 75)));
        Later(simulation, new ActCommand([riders.Id], Deed.Board, Start));
        Later(simulation, Go(carrier, new(90, 50)));
        Run(simulation, 5);
        Assert.Equal("Wartet auf einen Trupp, der hier noch einsteigen soll", simulation.TakeSnapshot(0).Squads[carrier.Id].Trouble);
        RunUntil(simulation, 240, () => Vector2.Distance(carrier.Centre, new(90, 50)) < 5, "there");
        Assert.Null(simulation.TakeSnapshot(0).Squads[carrier.Id].Trouble);
    }

    [Fact]
    public void Drones_look_at_one_place_after_the_other()
    {
        var (simulation, squad) = Field(SquadType.Drone);
        Later(simulation, new ActCommand([squad.Id], Deed.Scout, new(110, 30)));
        Later(simulation, Go(squad, new(60, 80)));
        Run(simulation, 30);
        Assert.NotEmpty(simulation.World.Drones.Flying);
        Assert.False(squad.Queue.IsEmpty);
        RunUntil(simulation, 600, () => squad.OrderCentre == new Vector2(60, 80), "on");
    }

    [Fact]
    public void A_place_is_taken_before_the_squad_goes_on()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 3);
        simulation.BeginLesson();
        simulation.Step();
        var operation = simulation.World.Operation!;
        var squad = simulation.Squads.First(squad => squad.Player == 0 && squad.Type == SquadType.Rifle);
        var sites = operation.Sites.OrderBy(site => Vector2.Distance(site.Position, squad.Centre)).Take(2).ToList();
        foreach (var site in sites) Later(simulation, Go(squad, site.Position, Approach.Fast));
        RunUntil(simulation, 400, () => squad.Order?.Target == sites[1].Position, "second");
        Assert.Equal(0, sites[0].Owner);
    }

    [Fact]
    public void Engineers_go_first_and_build_then()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 3);
        simulation.BeginLesson();
        simulation.Step();
        var operation = simulation.World.Operation!;
        var squad = simulation.Squads.First(squad => squad.Player == 0 && squad.Type == SquadType.Engineer);
        var from = squad.Centre;
        var place = Enumerable.Range(-40, 80).SelectMany(x => Enumerable.Range(-40, 80).Select(z => from + new Vector2(x, z)))
            .Where(spot => simulation.CanBuild(0, StructureKind.Barracks, spot)).MinBy(spot => Vector2.Distance(spot, from));
        Later(simulation, new BuildCommand([squad.Id], StructureKind.Barracks, place));
        Later(simulation, Go(squad, from));
        Run(simulation, 1);
        var site = operation.Structures.Single(structure => structure.Kind == StructureKind.Barracks && structure.Player == 0);
        RunUntil(simulation, 300, () => squad.Order?.Target == from, "back");
        Assert.True(site.IsDone);
    }

    [Fact]
    public void What_is_lined_up_comes_before_a_site_nobody_has_taken_on()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 3);
        simulation.BeginLesson();
        simulation.Step();
        var squad = simulation.Squads.First(squad => squad.Player == 0 && squad.Type == SquadType.Engineer);
        var from = squad.Centre;
        Vector2 Free() => Enumerable.Range(-40, 80).SelectMany(x => Enumerable.Range(-40, 80).Select(z => from + new Vector2(x, z)))
            .Where(spot => simulation.CanBuild(0, StructureKind.Barracks, spot)).MinBy(spot => Vector2.Distance(spot, from));
        simulation.Submit(0, new BuildCommand([squad.Id], StructureKind.Barracks, Free()));
        simulation.Step();
        simulation.Submit(0, new BuildCommand([], StructureKind.Barracks, Free()));
        Later(simulation, Go(squad, from));
        Run(simulation, 1);
        var sites = simulation.World.Operation!.Structures.Where(structure => structure.Kind == StructureKind.Barracks && structure.Player == 0).ToList();
        Assert.Equal(2, sites.Count);
        RunUntil(simulation, 300, () => sites[0].IsDone, "first building");
        Run(simulation, 2);
        Assert.Equal(from, squad.Order?.Target);
        Assert.False(sites[1].IsDone);
    }

    [Fact]
    public void It_survives_saving_and_the_wire_format_of_commands()
    {
        var (simulation, squad) = Field();
        Later(simulation, Go(squad, new(90, 50)));
        Later(simulation, new FortifyCommand([squad.Id], WorkKind.Trench, new(90, 70), new(100, 70)));
        Later(simulation, Go(squad, new(60, 80)));
        Run(simulation, 5);
        var replay = Replay.FromJson(simulation.TakeReplay().ToJson());
        var again = replay.Play(_ => Field().Simulation);
        Assert.Equal(simulation.StateHash(), again.StateHash());
        Assert.Equal(simulation.TakeSnapshot(0).Squads[0].Next, again.TakeSnapshot(0).Squads[0].Next);
    }

    private static (Simulation Simulation, Squad Squad) Field(SquadType type = SquadType.Rifle, GameMap? map = null)
    {
        var simulation = new Simulation(map ?? new GameMap(200, 100), 7);
        return (simulation, simulation.AddSquad(0, type, Start, 0));
    }

    private static MoveCommand Go(Squad squad, Vector2 place, Approach approach = Approach.Careful) => new([squad.Id], new Order(place, Approach: approach));

    private static void Later(Simulation simulation, Command command) => simulation.Submit(0, QueueCommand.Of(command));

    private static void Run(Simulation simulation, float seconds)
    {
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++) simulation.Step();
    }

    private static void RunUntil(Simulation simulation, float seconds, Func<bool> isSo, string what)
    {
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond && !isSo(); tick++) simulation.Step();
        Assert.True(isSo(), $"{what}: {string.Join("; ", simulation.Squads.Select(squad => $"{squad.Type} {squad.Centre} {simulation.TakeSnapshot(0).Squads.FirstOrDefault(state => state.Id == squad.Id).Trouble}"))}");
    }
}
