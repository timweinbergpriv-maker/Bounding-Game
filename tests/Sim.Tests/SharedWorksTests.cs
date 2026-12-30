using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What is planned stays marked out until it stands, and others can be sent to help with it.</summary>
public class SharedWorksTests
{
    private static readonly Vector2 From = new(60.5f, 28.5f), To = new(60.5f, 52.5f), Middle = new(60.5f, 40.5f);

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static (Simulation Simulation, Squad First, Squad Second) Site(WorkKind kind = WorkKind.Trench, SquadType first = SquadType.Rifle, SquadType second = SquadType.Rifle)
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var one = simulation.AddSquad(0, first, new(48, 36), 0);
        var two = simulation.AddSquad(0, second, new(48, 46), 0);
        simulation.Submit(0, new FortifyCommand([one.Id], kind, From, To, 0));
        Run(simulation, 1);
        return (simulation, one, two);
    }

    private static PlannedWork[] Planned(Simulation simulation, int player = 0) => simulation.TakeSnapshot(player).Planned;

    private static void Help(Simulation simulation, Vector2 place, params Squad[] squads) =>
        simulation.Submit(0, new FortifyCommand([.. squads.Select(squad => squad.Id)], WorkKind.Trench, place, place, Joins: true));

    private static float SecondsUntilDone(Simulation simulation, int most = 1200)
    {
        for (var second = 0; second < most; second++)
        {
            if (Planned(simulation).Length == 0) return second;
            Run(simulation, 1);
        }
        return float.PositiveInfinity;
    }

    [Fact]
    public void The_whole_course_shows_at_once_and_shrinks_as_it_is_built()
    {
        var (simulation, _, _) = Site();
        var planned = Planned(simulation);
        Assert.True(planned.Length >= 24);
        Assert.Single(planned.Select(work => work.Plan).Distinct());
        Assert.Empty(Planned(simulation, 1));
        Run(simulation, 120);
        var snapshot = simulation.TakeSnapshot(0);
        Assert.InRange(snapshot.Planned.Length, 1, planned.Length - 1);
        Assert.DoesNotContain(snapshot.Planned, work => snapshot.Works.Any(built => built.X == work.X && built.Z == work.Z && built.Progress >= 1));
        Assert.True(SecondsUntilDone(simulation) < 1200);
    }

    [Fact]
    public void Another_squad_sent_later_makes_it_faster()
    {
        var alone = SecondsUntilDone(Site().Simulation);
        var (simulation, first, second) = Site();
        Help(simulation, Middle, second);
        Run(simulation, 1);
        Assert.Equal(Drill.Build, second.Tactics.Drill);
        var together = SecondsUntilDone(simulation);
        Assert.True(together < alone * 0.7f, $"{together} s together, {alone} s alone");
        Run(simulation, 1);
        Assert.False(first.Tactics.HasWork || second.Tactics.HasWork);
        // Side by side in it, not on top of each other.
        Run(simulation, 25);
        var men = first.Members.Concat(second.Members).ToList();
        Assert.All(men, man => Assert.DoesNotContain(men, other => other != man && Vector2.Distance(man.Position, other.Position) < 0.4f));
    }

    [Fact]
    public void Two_on_one_piece_are_faster_than_one()
    {
        var alone = Nest(false);
        var together = Nest(true);
        Assert.True(together < alone, $"{together} s together, {alone} s alone");

        static float Nest(bool withHelp)
        {
            var simulation = new Simulation(new GameMap(120, 80), 2);
            var one = simulation.AddSquad(0, SquadType.Engineer, new(50, 38), 0);
            var two = simulation.AddSquad(0, SquadType.Engineer, new(50, 42), 0);
            simulation.Submit(0, new FortifyCommand([one.Id], WorkKind.TankTrap, new(60.5f, 40.5f), new(60.5f, 44.5f), 0));
            Run(simulation, 1);
            var place = Planned(simulation)[0];
            if (withHelp) Help(simulation, new(place.X + 0.5f, place.Z + 0.5f), two);
            return SecondsUntilDone(simulation);
        }
    }

    [Fact]
    public void The_plan_stays_when_the_squad_leaves_and_somebody_else_finishes_it()
    {
        var (simulation, first, second) = Site();
        Run(simulation, 60);
        simulation.Submit(0, new MoveCommand([first.Id], new Order(new(20, 40))));
        Run(simulation, 60);
        Assert.False(first.Tactics.HasWork);
        var left = Planned(simulation);
        Assert.NotEmpty(left);
        Assert.Equal(left.Length, Planned(simulation).Length);
        Help(simulation, new(left[0].X + 0.5f, left[0].Z + 0.5f), second);
        Assert.True(SecondsUntilDone(simulation) < 1200);
    }

    [Fact]
    public void A_plan_can_be_given_up()
    {
        var (simulation, first, _) = Site();
        // Nobody else can do that.
        simulation.Submit(1, new DropWorkCommand(Middle));
        Run(simulation, 1);
        Assert.NotEmpty(Planned(simulation));
        simulation.Submit(0, new DropWorkCommand(Middle));
        Run(simulation, 1);
        Assert.Empty(Planned(simulation));
        Assert.False(first.Tactics.HasWork);
        simulation.Submit(0, new DropWorkCommand(new(float.NaN, 0)));
        Run(simulation, 1);
    }

    [Fact]
    public void Riflemen_help_with_the_trench_of_a_position_but_not_with_the_roofs()
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(48, 36), 0);
        var riflemen = simulation.AddSquad(0, SquadType.Rifle, new(48, 46), 0);
        simulation.Submit(0, new FortifyCommand([engineers.Id], WorkKind.Trench, From, To, 0, HasCoveredWay: true));
        Run(simulation, 1);
        Assert.Contains(Planned(simulation), work => work.Kind == WorkKind.Dugout);
        Help(simulation, Middle, riflemen);
        Run(simulation, 1);
        Assert.True(riflemen.Tactics.HasWork);
        for (var second = 0; second < 900 && riflemen.Tactics.HasWork; second++) Run(simulation, 1);
        Assert.All(Planned(simulation), work => Assert.Equal(WorkKind.Dugout, work.Kind));
        Assert.True(engineers.Tactics.HasWork);
        Assert.NotNull(riflemen.Reasons.WhyUnable(WorkKind.Dugout));
        var roof = Planned(simulation)[0];
        Help(simulation, new(roof.X + 0.5f, roof.Z + 0.5f), riflemen);
        Run(simulation, 1);
        Assert.False(riflemen.Tactics.HasWork);
        Assert.True(SecondsUntilDone(simulation) < 1200);
    }

    [Fact]
    public void A_new_order_over_an_old_plan_takes_its_place()
    {
        var (simulation, first, second) = Site();
        simulation.Submit(0, new FortifyCommand([second.Id], WorkKind.Trench, From, To, 0));
        Run(simulation, 1);
        // The same line again means more men for it.
        Assert.Single(Planned(simulation).Select(work => work.Plan).Distinct());
        Assert.True(first.Tactics.HasWork && second.Tactics.HasWork);
        simulation.Submit(0, new FortifyCommand([second.Id], WorkKind.Sandbags, From, To, 0));
        Run(simulation, 2);
        var planned = Planned(simulation);
        Assert.Equal(planned.Length, planned.Select(work => (work.X, work.Z)).Distinct().Count());
        Assert.True(SecondsUntilDone(simulation, 1800) < 1800);
    }

    [Fact]
    public void A_right_click_on_the_site_sends_whoever_can_help()
    {
        var (simulation, _, second) = Site(WorkKind.Wire, SquadType.Engineer, SquadType.Engineer);
        var riflemen = simulation.AddSquad(0, SquadType.Rifle, new(40, 40), 0);
        Run(simulation, 1);
        var snapshot = simulation.TakeSnapshot(0);
        var target = TargetOrders.At(simulation.Map, snapshot, Middle);
        Assert.Equal(TargetKind.WorkSite, target?.Kind);
        var commands = TargetOrders.For(simulation.Map, snapshot, 0, [second.Id, riflemen.Id], target!.Value, new Order(Middle));
        var help = Assert.IsType<FortifyCommand>(Assert.Single(commands));
        Assert.True(help.Joins);
        Assert.Equal([second.Id], help.SquadIds);
        Assert.Empty(TargetOrders.For(simulation.Map, snapshot, 0, [riflemen.Id], target.Value, new Order(Middle)));
    }

    [Fact]
    public void Plans_and_helpers_are_still_there_after_loading()
    {
        var (simulation, _, second) = Site();
        Help(simulation, Middle, second);
        var original = new LocalSession(simulation, 0);
        for (var tick = 0; tick < 40 * Simulation.TicksPerSecond; tick++) original.Advance(Simulation.TickSeconds);
        using var file = new MemoryStream();
        original.Save(file, "Test", new DateTime(2026, 12, 29));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        Assert.Equal(Planned(original.Simulation), Planned(loaded.Simulation));
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
        }
        Assert.Equal(original.Simulation.StateHash(), loaded.Simulation.StateHash());
    }

    [Fact]
    public void What_is_to_be_built_later_is_marked_out_at_once()
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 20), 0);
        var other = simulation.AddSquad(0, SquadType.Rifle, new(30, 60), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(70, 20))));
        simulation.Submit(0, QueueCommand.Of(new FortifyCommand([squad.Id], WorkKind.Trench, From, To, 0)));
        simulation.Submit(0, new MoveCommand([other.Id], new Order(new(30, 40))));
        simulation.Submit(0, QueueCommand.Of(new FortifyCommand([other.Id], default, Middle, Middle, Joins: true)));
        Run(simulation, 1);
        Assert.True(Planned(simulation).Length >= 24);
        Assert.False(squad.Tactics.HasWork || other.Tactics.HasWork);
        for (var second = 0; second < 90 && !(squad.Tactics.HasWork && other.Tactics.HasWork); second++) Run(simulation, 1);
        Assert.True(squad.Tactics.HasWork && other.Tactics.HasWork);
        Assert.Single(Planned(simulation).Select(work => work.Plan).Distinct());
        Assert.True(SecondsUntilDone(simulation) < 1200);
    }

    [Fact]
    public void Nobody_begins_later_with_what_has_been_given_up()
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 40), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(45, 40))));
        simulation.Submit(0, QueueCommand.Of(new FortifyCommand([squad.Id], WorkKind.Trench, From, To, 0)));
        Run(simulation, 1);
        simulation.Submit(0, new DropWorkCommand(Middle));
        for (var second = 0; second < 60; second++)
        {
            Run(simulation, 1);
            Assert.False(squad.Tactics.HasWork);
        }
        Assert.True(squad.Queue.IsEmpty);
    }

    [Fact]
    public void Work_that_lies_still_is_told_from_work_that_goes_on()
    {
        var (simulation, first, second) = Site();
        Assert.All(Planned(simulation), work => Assert.False(work.IsIdle));
        simulation.Submit(0, new MoveCommand([first.Id], new Order(new(20, 40))));
        Run(simulation, 1);
        Assert.All(Planned(simulation), work => Assert.True(work.IsIdle));

        // Somebody who comes later is enough.
        simulation.Submit(0, new MoveCommand([second.Id], new Order(new(20, 50))));
        simulation.Submit(0, QueueCommand.Of(new FortifyCommand([second.Id], default, Middle, Middle, Joins: true)));
        Run(simulation, 1);
        Assert.False(second.Tactics.HasWork);
        Assert.All(Planned(simulation), work => Assert.False(work.IsIdle));

        // Dead men build nothing.
        foreach (var man in second.Members) simulation.World.Combat.Strike(man, Wound.Dead);
        Run(simulation, 1);
        Assert.All(Planned(simulation), work => Assert.True(work.IsIdle));
    }

    [Fact]
    public void One_click_sends_the_chosen_squads_back_to_it_or_else_the_nearest_free_one()
    {
        var simulation = new Simulation(new GameMap(200, 80), 2);
        var builder = simulation.AddSquad(0, SquadType.Rifle, new(48, 36), 0);
        var medics = simulation.AddSquad(0, SquadType.Medic, new(62, 20), 0);
        var near = simulation.AddSquad(0, SquadType.Rifle, new(90, 40), 0);
        var far = simulation.AddSquad(0, SquadType.Rifle, new(150, 40), 0);
        simulation.Submit(0, new FortifyCommand([builder.Id], WorkKind.Trench, From, To, 0));
        Run(simulation, 30);
        simulation.Submit(0, new MoveCommand([builder.Id], new Order(new(10, 40))));
        Run(simulation, 3);
        var target = TargetOrders.At(simulation.Map, simulation.TakeSnapshot(0), Middle)!.Value;
        Assert.Equal(TargetKind.WorkSite, target.Kind);
        int[] own = [.. simulation.TakeSnapshot(0).Squads.Select(squad => squad.Id)];

        Assert.Equal([far.Id], Meant(far.Id));
        Assert.Equal([near.Id], Meant());
        // One that is on its way somewhere is not called off for it while another is free.
        simulation.Submit(0, new MoveCommand([near.Id], new Order(new(190, 20))));
        Run(simulation, 1);
        Assert.Equal([far.Id], Meant());
        Assert.Empty(TargetOrders.GoOn(simulation.Map, simulation.TakeSnapshot(0), 0, [], [], target));

        simulation.Submit(0, TargetOrders.GoOn(simulation.Map, simulation.TakeSnapshot(0), 0, [], own, target)[0]);
        Run(simulation, 1);
        Assert.True(far.Tactics.HasWork);
        Assert.False(medics.Tactics.HasWork);
        Assert.All(Planned(simulation), work => Assert.False(work.IsIdle));

        int[] Meant(params int[] chosen) => Assert.IsType<FortifyCommand>(Assert.Single(TargetOrders.GoOn(simulation.Map, simulation.TakeSnapshot(0), 0, chosen, own, target))).SquadIds;
    }
}
