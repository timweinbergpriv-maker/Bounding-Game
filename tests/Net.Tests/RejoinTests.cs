using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net.Tests;

public class RejoinTests
{
    private static readonly LineQuality Poor = new(DelaySeconds: 0.08, JitterSeconds: 0.03, Loss: 0.05);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_client_whose_line_broke_comes_back_into_the_same_match(bool overPoorLine)
    {
        using var table = new Table(overPoorLine ? Poor : null);
        var client = table.Join();
        table.Run(2);
        table.StartBattle();
        table.Run(6);
        var before = client.Current.Tick;
        var mapBefore = client.Map;

        table.Cut(client);
        table.Run(0.5);
        // The host keeps the place and the match stands still, the client is back within moments.
        Assert.Equal(ClientState.Joined, client.State);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.Equal(Absence.NotYetThere, table.Host.Missing);
        Assert.True(client.IsReady);

        var shown = new List<Snapshot>();
        client.Ticked += shown.Add;
        table.Run(8);
        Assert.Same(mapBefore, client.Map);
        Assert.True(client.Current.Tick > before + 100, $"The picture stands at tick {client.Current.Tick}, it was at {before} before.");
        // Nothing is shown twice or backwards, and what is shown is what the host has, texts included:
        // they carry new numbers on the new line.
        Assert.Equal(shown.Select(snapshot => snapshot.Tick).Order().Distinct(), shown.Select(snapshot => snapshot.Tick));
        Table.AssertSameState(table.Truth[client.Current.Tick], client.Current);
        // And he can still give orders.
        var squad = table.SquadsOf(1)[0];
        client.Send(new MoveCommand([squad], new Order(new Vector2(150, 150))));
        table.Run(1);
        Assert.NotNull(table.Host.Simulation.Squads.Single(other => other.Id == squad).Order);
    }

    [Fact]
    public void While_the_line_is_down_the_picture_stands_and_the_host_knows_why_he_waits()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(3);
        table.IsDown = true;
        table.Cut(client);
        table.Run(1);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        Assert.Equal(Absence.LineBroke, table.Host.Missing);
        // No way back: the memory network says so at once, a real one after two minutes.
        Assert.Equal(ClientState.Lost, client.State);
        Assert.Equal(ClientProblem.ConnectionLost, client.Problem);
        Assert.True(client.IsReady);
        var tick = table.Host.Current.Tick;
        table.Run(1);
        Assert.Equal(tick, table.Host.Current.Tick);
    }

    [Fact]
    public void A_host_who_ends_the_match_is_not_called_again()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(3);
        table.Host.Dispose();
        foreach (var _ in Enumerable.Range(0, 30)) client.Advance(Table.Frame);
        Assert.Equal(ClientState.Lost, client.State);
        Assert.Equal(ClientProblem.HostLeft, client.Problem);
    }

    [Fact]
    public void A_client_who_leaves_is_missed_as_one_who_left()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(3);
        client.Dispose();
        table.Clients.Clear();
        table.Run(1);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        Assert.Equal(Absence.Left, table.Host.Missing);

        table.Join();
        table.Run(1);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.Equal(Absence.NotYetThere, table.Host.Missing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void When_both_want_a_rematch_a_new_match_begins_on_the_same_line(bool overPoorLine)
    {
        using var table = new Table(overPoorLine ? Poor : null);
        var client = table.Join();
        table.Run(2);
        table.StartBattle();
        table.Run(20);
        var oldMap = client.Map;
        Assert.True(client.Current.Tick > 300);
        Assert.Contains(client.Current.Soldiers, soldier => soldier.Player == 0);

        int hostRestarts = 0, clientRestarts = 0, oldTicks = 0;
        table.Host.Restarted += () => hostRestarts++;
        client.Restarted += () => clientRestarts++;
        client.Ticked += _ => oldTicks++;

        // One wish alone starts nothing, and it can be taken back.
        table.Host.AskForRematch();
        table.Run(1);
        Assert.True(client.OtherWantsRematch);
        Assert.False(table.Host.OtherWantsRematch);
        table.Host.TakeBackRematch();
        table.Run(1);
        Assert.False(client.OtherWantsRematch);
        Assert.Equal(0, hostRestarts);

        client.AskForRematch();
        table.Run(1);
        Assert.True(table.Host.OtherWantsRematch);
        Assert.Equal(0, hostRestarts);
        var ticksBefore = oldTicks;
        table.Host.AskForRematch();
        table.Run(1);

        Assert.Equal(1, hostRestarts);
        Assert.Equal(1, clientRestarts);
        Assert.False(table.Host.WantsRematch || table.Host.OtherWantsRematch || client.WantsRematch || client.OtherWantsRematch);
        Assert.InRange(table.Host.Current.Tick, 1, 25);
        Assert.InRange(client.Current.Tick, 0, 25);
        Assert.NotSame(oldMap, client.Map);
        // The new match is the one from its start: every man alive and the enemy out of sight.
        Assert.All(client.Current.Soldiers, soldier => Assert.Equal(1, soldier.Player));
        Assert.Equal(table.Host.Simulation.TakeSnapshot(1).Soldiers.Length, client.Current.Soldiers.Length);
        // Whoever listened to the old match hears nothing of the new one.
        table.Run(2);
        Assert.InRange(oldTicks, ticksBefore, ticksBefore + 25);
        var heard = oldTicks;
        table.Run(1);
        Assert.Equal(heard, oldTicks);

        // The new match plays like any other.
        var shown = new List<Snapshot>();
        client.Ticked += shown.Add;
        table.Truth.Clear();
        table.StartBattle();
        table.Run(15);
        Assert.Equal(ClientState.Joined, client.State);
        Assert.Equal(shown.Select(snapshot => snapshot.Tick).Order().Distinct(), shown.Select(snapshot => snapshot.Tick));
        Assert.Contains(client.Current.Soldiers, soldier => soldier.Player == 0);
        // The client is a few steps behind, and men come into view and go out of it all the time.
        Table.AssertSameState(table.Truth[client.Current.Tick], client.Current);
    }

    [Fact]
    public void A_second_rematch_follows_the_first()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(2);
        for (var round = 1; round <= 3; round++)
        {
            var restarts = 0;
            client.Restarted += () => restarts++;
            table.StartBattle();
            table.Run(5);
            client.AskForRematch();
            table.Host.AskForRematch();
            table.Run(1);
            Assert.Equal(1, restarts);
            Assert.InRange(client.Current.Tick, 0, 25);
        }
    }

    [Fact]
    public void Nobody_gets_a_rematch_alone_or_without_the_other_player()
    {
        using var table = new Table();
        Assert.False(table.Host.CanRematch);
        table.Host.AskForRematch();
        table.Run(1);
        var client = table.Join();
        table.Run(2);
        // He hears of the wish that was there before him, and still has to agree himself.
        Assert.True(table.Host.CanRematch);
        Assert.True(client.CanRematch);
        Assert.True(client.OtherWantsRematch);
        Assert.InRange(table.Host.Current.Tick, 30, 45);

        client.AskForRematch();
        table.Run(0.5);
        Assert.InRange(table.Host.Current.Tick, 1, 12);

        // A wish goes with the player who had it.
        client.AskForRematch();
        table.Run(0.5);
        Assert.True(table.Host.OtherWantsRematch);
        client.Dispose();
        table.Clients.Clear();
        table.Run(0.5);
        Assert.False(table.Host.OtherWantsRematch);
        Assert.False(table.Host.CanRematch);
    }

    [Fact]
    public void A_wish_for_a_rematch_does_not_outlive_a_broken_line()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(2);
        client.AskForRematch();
        table.Run(0.5);
        Assert.True(table.Host.OtherWantsRematch);
        table.Cut(client);
        table.Run(1);
        Assert.Equal(ClientState.Joined, client.State);
        Assert.False(client.WantsRematch);
        Assert.False(table.Host.OtherWantsRematch);
        var tick = table.Host.Current.Tick;
        table.Host.AskForRematch();
        table.Run(1);
        Assert.True(table.Host.Current.Tick > tick);
        Assert.True(client.OtherWantsRematch);
    }
}
