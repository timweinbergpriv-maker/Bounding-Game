using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net.Tests;

/// <summary>Two people on one side against the computer.</summary>
public class TogetherTests
{
    private static Table Operation(List<IBot>? made = null) => new(mode: GameMode.Operation, together: true, opponents: simulation =>
    {
        var bot = new OperationBot(1, simulation.Map);
        made?.Add(bot);
        return [bot];
    });

    [Fact]
    public void Both_lead_the_same_side_and_see_the_same()
    {
        using var table = Operation();
        table.TruthFor = 0;
        var client = table.Join();
        table.Run(3);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.Equal(0, table.Host.Player);
        Assert.Equal(0, client.Player);
        Assert.NotEmpty(client.Current.Squads);
        Assert.All(client.Current.Squads, squad => Assert.Equal(0, squad.Player));
        Table.AssertSameState(table.Truth[client.Current.Tick], client.Current);
        Assert.NotNull(client.Current.Operation);
    }

    [Fact]
    public void Each_of_the_two_can_send_any_squad_of_their_side()
    {
        using var table = Operation();
        var client = table.Join();
        table.Run(2);
        var squad = table.SquadsOf(0)[0];
        var before = table.Host.Simulation.Squads.Single(other => other.Id == squad).Centre;

        client.Send(new MoveCommand([squad], new Order(before + new Vector2(30, 0))));
        table.Run(8);
        var between = table.Host.Simulation.Squads.Single(other => other.Id == squad).Centre;
        Assert.True(Vector2.Distance(before, between) > 5, "The squad did not follow the other player.");

        table.Host.Send(new MoveCommand([squad], new Order(before)));
        table.Run(12);
        var after = table.Host.Simulation.Squads.Single(other => other.Id == squad).Centre;
        Assert.True(Vector2.Distance(after, before) < Vector2.Distance(between, before), "The squad did not follow the host.");
    }

    [Fact]
    public void The_computer_leads_the_other_side_on_the_host()
    {
        using var table = Operation();
        table.Join();
        table.Run(2);
        var enemies = table.SquadsOf(1);
        Assert.NotEmpty(enemies);
        var starts = enemies.ToDictionary(id => id, id => table.Host.Simulation.Squads.Single(squad => squad.Id == id).Centre);
        table.Run(60);
        Assert.Contains(enemies, id => table.Host.Simulation.Squads.SingleOrDefault(squad => squad.Id == id) is { } squad
            && Vector2.Distance(squad.Centre, starts[id]) > 20);
    }

    [Fact]
    public void A_third_player_finds_the_match_full()
    {
        using var table = Operation();
        table.Join();
        table.Run(1);
        var late = table.Join();
        table.Run(1);
        Assert.Equal(ClientState.Lost, late.State);
        Assert.Equal(ClientProblem.Full, late.Problem);
    }

    [Fact]
    public void The_host_may_go_on_alone_and_the_other_player_drops_in_later()
    {
        using var table = Operation();
        table.TruthFor = 0;
        table.Run(2);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        Assert.Equal(0, table.Host.Current.Tick);

        table.Host.PlaysAlone = true;
        table.Run(10);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.False(table.Host.CanRematch);
        var alone = table.Host.Current.Tick;
        Assert.InRange(alone, 190, 201);

        var client = table.Join();
        table.Run(3);
        Assert.Equal(ClientState.Joined, client.State);
        Assert.True(client.Current.Tick > alone);
        Table.AssertSameState(table.Truth[client.Current.Tick], client.Current);

        // He goes again, and the host is not held up.
        client.Dispose();
        table.Clients.Clear();
        table.Run(2);
        var tick = table.Host.Current.Tick;
        table.Run(2);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.True(table.Host.Current.Tick > tick + 30);

        // Until he would rather wait for him.
        table.Host.PlaysAlone = false;
        table.Run(1);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
    }

    [Fact]
    public void A_broken_line_brings_the_other_player_back_into_the_match_that_went_on_without_him()
    {
        using var table = Operation();
        table.TruthFor = 0;
        var client = table.Join();
        table.Run(3);
        table.Host.PlaysAlone = true;

        table.Cut(client);
        table.Run(0.5);
        Assert.Equal(ClientState.Joined, client.State);
        var before = client.Current.Tick;
        table.Run(4);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.Equal(0, client.Player);
        Assert.True(client.Current.Tick > before + 50, $"The picture stands at tick {client.Current.Tick}, it was at {before} before.");
        Table.AssertSameState(table.Truth[client.Current.Tick], client.Current);
    }

    [Fact]
    public void Going_on_alone_means_nothing_against_each_other()
    {
        using var table = new Table();
        table.Host.PlaysAlone = true;
        table.Run(2);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        Assert.Equal(0, table.Host.Current.Tick);
    }

    [Fact]
    public void A_rematch_brings_a_new_computer_opponent()
    {
        var made = new List<IBot>();
        using var table = Operation(made);
        var client = table.Join();
        table.Run(20);
        Assert.Single(made);
        client.AskForRematch();
        table.Host.AskForRematch();
        table.Run(2);
        Assert.Equal(2, made.Count);
        Assert.NotSame(made[0], made[1]);
        Assert.InRange(client.Current.Tick, 0, 45);
        Assert.Equal(0, client.Player);

        // The new one leads his side as the first one did.
        var enemies = table.SquadsOf(1);
        var starts = enemies.ToDictionary(id => id, id => table.Host.Simulation.Squads.Single(squad => squad.Id == id).Centre);
        table.Run(60);
        Assert.Contains(enemies, id => table.Host.Simulation.Squads.SingleOrDefault(squad => squad.Id == id) is { } squad
            && Vector2.Distance(squad.Centre, starts[id]) > 20);
    }

    [Fact]
    public void A_defence_is_held_together_and_either_may_call_the_wave()
    {
        using var table = new Table(mode: GameMode.Defence, together: true, opponents: simulation => [new WaveBot(1, simulation.Map)]);
        var client = table.Join();
        table.Run(3);
        Assert.Equal(0, client.Player);
        var defence = client.Current.Operation?.Defence;
        Assert.NotNull(defence);
        Assert.Equal(WavePhase.Lull, defence.Phase);

        client.Send(new CallWaveCommand());
        table.Run(3);
        Assert.NotEqual(WavePhase.Lull, client.Current.Operation!.Defence!.Phase);
        Assert.NotEmpty(table.SquadsOf(1));
    }

    [Fact]
    public void The_host_has_to_lead_a_side_that_people_lead()
    {
        var network = new MemoryNetwork();
        Assert.Throws<ArgumentException>(() => new HostSession(new MatchSetup(MatchSetup.Village, 3, Together: true), network.Host, player: 1));
    }
}
