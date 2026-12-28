using System.Diagnostics;
using System.Numerics;
using Bounding.Sim;
using Activity = Bounding.Sim.Activity;

namespace Bounding.Tests;

public class SimulationTests
{
    private static int[] SquadsOf(Simulation simulation, int player) =>
        [.. simulation.Squads.Where(s => s.Player == player).Select(s => s.Id)];

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static Order Peaceful(Vector2 target, Formation formation) =>
        new(target, null, formation, Approach.Fast, FireRule: FireRule.Hold);

    [Theory]
    [InlineData(Formation.Line)]
    [InlineData(Formation.Wedge)]
    [InlineData(Formation.Column)]
    public void Both_armies_cross_the_village_and_everyone_arrives(Formation formation)
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand(SquadsOf(simulation, 0), Peaceful(new(170, 100), formation)));
        simulation.Submit(1, new MoveCommand(SquadsOf(simulation, 1), Peaceful(new(30, 100), formation)));
        for (var tick = 0; tick < 150 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            Assert.All(simulation.Soldiers, s => Assert.True(simulation.Map.IsPassable(s.Position)));
        }

        Assert.All(simulation.Soldiers, s => Assert.True(s.OrderedPlace is null, $"{s.Id} at {s.Position} to {s.Destination}"));
        Assert.All(simulation.Soldiers, s => Assert.True(Vector2.Distance(s.Position, s.Destination) < 0.5f));
        Assert.Equal(simulation.Soldiers.Count, simulation.Soldiers.Select(s => s.Destination).Distinct().Count());
    }

    [Fact]
    public void Replaying_the_commands_gives_the_same_match()
    {
        var original = VillageMatch.Create(7);
        original.Submit(0, new MoveCommand(SquadsOf(original, 0), new Order(new(120, 60), 1.2f, Formation.Wedge, Approach.Fast)));
        Run(original, 9);
        original.Submit(1, new MoveCommand(SquadsOf(original, 1), new Order(new(100, 100), null, Formation.Column, Approach.Careful)));
        Run(original, 6);
        original.Submit(0, new StopCommand([0, 2]));
        Run(original, 20);

        var replayed = Replay.FromJson(original.TakeReplay().ToJson()).Play(VillageMatch.Create);

        Assert.Equal(original.Tick, replayed.Tick);
        Assert.Equal(original.StateHash(), replayed.StateHash());
        Assert.NotEqual(VillageMatch.Create(7).StateHash(), replayed.StateHash());
    }

    [Fact]
    public void Commands_for_foreign_or_unknown_squads_are_ignored()
    {
        var simulation = VillageMatch.Create(1);
        var before = simulation.Soldiers.Select(s => s.Position).ToList();
        simulation.Submit(0, new MoveCommand([.. SquadsOf(simulation, 1), 999, -1], new Order(new(50, 50), null, Formation.Line, Approach.Fast)));
        simulation.Submit(0, new MoveCommand(SquadsOf(simulation, 0), new Order(new(float.NaN, 0), null, Formation.Line, Approach.Fast)));
        Run(simulation, 2);
        Assert.Equal(before, simulation.Soldiers.Select(s => s.Position));
        Assert.Empty(simulation.TakeReplay().Commands);
    }

    [Fact]
    public void Targets_inside_houses_or_outside_the_map_become_reachable_places()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 1);
        var first = simulation.AddSquad(0, SquadType.Rifle, new(30, 100), 0);
        var second = simulation.AddSquad(0, SquadType.Rifle, new(30, 120), 0);
        simulation.Submit(0, new MoveCommand([first.Id], new Order(new(88, 86), null, Formation.Line, Approach.Fast)));
        simulation.Submit(0, new MoveCommand([second.Id], new Order(new(-500, 900), null, Formation.Line, Approach.Fast)));
        Run(simulation, 90);
        Assert.All(simulation.Soldiers, s => Assert.Null(s.OrderedPlace));
        Assert.All(first.Members, m => Assert.True(Vector2.Distance(m.Position, new(88, 86)) < 20));
        Assert.All(second.Members, m => Assert.True(m.Position is { X: < 20, Y: > 180 }));
    }

    [Fact]
    public void Stop_halts_a_squad_where_it_is()
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand([0], new Order(new(150, 100), null, Formation.Column, Approach.Fast)));
        Run(simulation, 5);
        var centre = simulation.Squads[0].Centre;
        simulation.Submit(0, new StopCommand([0]));
        Run(simulation, 5);
        // The enemy is in view by then, so a man may still be on his way to cover. Nobody marches on.
        Assert.All(simulation.Squads[0].Members, m => Assert.NotEqual(ActionKind.FollowOrder, m.Action?.Kind));
        Assert.True(Vector2.Distance(centre, simulation.Squads[0].Centre) < 3);
    }

    [Fact]
    public void A_full_army_fits_easily_into_real_time()
    {
        var simulation = VillageMatch.Create(1);
        simulation.Submit(0, new MoveCommand(SquadsOf(simulation, 0), new Order(new(170, 100), null, Formation.Line, Approach.Fast)));
        simulation.Submit(1, new MoveCommand(SquadsOf(simulation, 1), new Order(new(30, 100), null, Formation.Line, Approach.Fast)));
        var watch = Stopwatch.StartNew();
        Run(simulation, 60);
        Assert.True(watch.Elapsed.TotalSeconds < 15, $"60 s of match took {watch.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void The_view_blends_between_two_ticks_and_the_bot_plays_through_commands()
    {
        var simulation = VillageMatch.Create(1);
        var session = new LocalSession(simulation, 0, new GarrisonBot(1, simulation.Map));
        session.Send(new MoveCommand([0], new Order(new(60, 60), null, Formation.Line, Approach.Careful)));
        for (var i = 0; i < 100; i++) session.Advance(0.016);
        var players = simulation.TakeReplay().Commands.Select(c => c.Player).Distinct();

        Assert.Equal(session.Previous.Tick + 1, session.Current.Tick);
        Assert.InRange(session.Blend, 0f, 1f);
        Assert.Equal([0, 1], players.Order());
    }

    [Fact]
    public void An_order_is_kept_with_everything_it_carries()
    {
        var simulation = VillageMatch.Create(1);
        var order = new Order(new(60, 60), 1, Formation.Line, Approach.Stealthy, Freedom.Free, FireRule.ReturnFire);
        simulation.Submit(0, new MoveCommand([0], order));
        Run(simulation, 3);

        var squad = simulation.Squads[0];
        Assert.Equal(order, squad.Order);
        Assert.All(squad.Members, m => Assert.Equal(Stance.Kneeling, m.Stance));
        Assert.All(squad.Members, m => Assert.Equal("Befehl: Bewegen", m.Action?.Reason));
        Assert.Equal([0, 0, 0, 0, 1, 1, 1, 1], squad.Members.Select(m => m.Fireteam));
        var replayed = Replay.FromJson(simulation.TakeReplay().ToJson());
        Assert.Equal(order, Assert.IsType<MoveCommand>(replayed.Commands[0].Command).Order);
    }

    [Fact]
    public void Commands_wait_for_the_next_tick_while_a_match_is_held()
    {
        var simulation = VillageMatch.Create(seed: 1);
        var session = new LocalSession(simulation, 0);
        var squad = simulation.Squads.First(squad => squad.Player == 0);
        var command = new MoveCommand([squad.Id], new Order(squad.Centre + new Vector2(20, 0)));

        session.Send(command);
        Assert.Equal([command], session.Waiting);
        session.Advance(Simulation.TickSeconds);

        Assert.Empty(session.Waiting);
        Assert.Contains(session.Current.Soldiers, man => man.SquadId == squad.Id && Vector2.Distance(man.Position, man.Details!.Destination) > 5);
    }
}
