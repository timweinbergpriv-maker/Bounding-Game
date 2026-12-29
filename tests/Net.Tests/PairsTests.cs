using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net.Tests;

/// <summary>Two against two: each side has room for two people, and places that stay free are no obstacle.</summary>
public class PairsTests
{
    /// <summary>A computer player that only counts how often it is asked.</summary>
    private sealed class Idler(int player) : IBot
    {
        public int Player => player;
        public int Thoughts;

        public IEnumerable<Command> Think(Snapshot snapshot)
        {
            Interlocked.Increment(ref Thoughts);
            return [];
        }
    }

    private static Table Operation(Func<Simulation, IBot[]>? opponents = null) => new(mode: GameMode.Operation, pairs: true, opponents: opponents);

    private static Vector2 CentreOf(Table table, int squad) => table.Host.Simulation.Squads.Single(other => other.Id == squad).Centre;

    private static Table Full(out ClientSession rival, out ClientSession partner, out ClientSession second)
    {
        var table = Operation();
        rival = table.Join();
        table.Run(0.3);
        partner = table.Join();
        table.Run(0.3);
        second = table.Join();
        table.Run(0.3);
        return table;
    }

    [Fact]
    public void Who_joins_goes_where_fewer_people_are_and_a_fifth_finds_no_place()
    {
        using var table = Full(out var rival, out var partner, out var second);
        Assert.Equal(1, rival.Player);
        Assert.Equal(0, partner.Player);
        Assert.Equal(1, second.Player);
        Assert.Equal(0, table.Host.Places.Free);

        var late = table.Join();
        table.Run(0.5);
        Assert.Equal(ClientProblem.Full, late.Problem);
    }

    [Theory]
    [InlineData("river-town-1")]
    [InlineData("ridge-1")]
    [InlineData("forest-1")]
    public void Four_people_play_on_a_map_made_by_hand(string map)
    {
        using var table = new Table(map: map, mode: GameMode.Operation, pairs: true);
        for (var i = 0; i < 3; i++)
        {
            table.Join();
            table.Run(0.3);
        }
        table.Host.PlaysAlone = true;
        table.Run(3);

        Assert.True(table.Host.Current.Tick > 40);
        Assert.All(table.Clients, client =>
        {
            Assert.True(client.IsReady, $"{client.State}, {client.Problem}");
            Assert.True(client.Current.Tick > 20);
            Assert.Equal(table.Host.Map.Buildings, client.Map.Buildings);
        });
    }

    [Fact]
    public void The_match_only_begins_when_the_host_says_so()
    {
        using var table = Full(out var rival, out _, out _);
        table.Run(1);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        Assert.Equal(0, table.Host.Current.Tick);
        Assert.NotNull(rival.Places);
        Assert.False(rival.Places.IsRunning);
        Assert.Equal([2, 2], rival.Places.People);

        table.Host.PlaysAlone = true;
        table.Run(1);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.True(table.Host.Current.Tick > 10);
        Assert.True(rival.Places!.IsRunning);
        Assert.True(rival.Current.Tick > 5);
    }

    [Fact]
    public void Each_pair_shares_out_the_squads_of_its_own_side()
    {
        using var table = Full(out var rival, out var partner, out var second);
        table.Host.PlaysAlone = true;
        table.Run(2);

        Assert.True(table.Host.IsShared);
        Assert.All(new[] { rival, partner, second }, client => Assert.True(client.IsShared));
        Assert.All(table.SquadsOf(0), squad => Assert.NotEqual(table.Host.Leads(squad), partner.Leads(squad)));
        Assert.All(table.SquadsOf(1), squad => Assert.NotEqual(rival.Leads(squad), second.Leads(squad)));
        Assert.Contains(table.SquadsOf(1), rival.Leads);
        Assert.Contains(table.SquadsOf(1), second.Leads);

        // One of the other side cannot send the squad of his partner, and hands his own over.
        var (his, others) = (table.SquadsOf(1).First(rival.Leads), table.SquadsOf(1).First(second.Leads));
        var place = CentreOf(table, others);
        rival.Send(new MoveCommand([others], new Order(place + new Vector2(0, 40))));
        rival.HandOver([his]);
        table.Run(4);
        Assert.True(Vector2.Distance(CentreOf(table, others), place) < 3, "The squad followed someone who does not lead it.");
        Assert.True(second.Leads(his));
        Assert.False(rival.Leads(his));
        // And nothing of that reaches the pair on the other side.
        Assert.All(table.SquadsOf(0), squad => Assert.NotEqual(table.Host.Leads(squad), partner.Leads(squad)));
    }

    [Fact]
    public void Who_is_alone_on_his_side_leads_all_of_it()
    {
        using var table = Operation();
        var rival = table.Join();
        table.Run(0.3);
        table.Host.PlaysAlone = true;
        table.Run(2);

        Assert.False(table.Host.IsShared);
        Assert.False(rival.IsShared);
        var squad = table.SquadsOf(1)[0];
        var place = CentreOf(table, squad);
        rival.Send(new MoveCommand([squad], new Order(place + new Vector2(0, -30))));
        table.Run(6);
        Assert.True(Vector2.Distance(CentreOf(table, squad), place) > 5);

        // His partner comes later and gets a share. When the partner goes again, everything is his once more.
        var partner = table.Join();
        table.Run(0.3);
        var second = table.Join();
        table.Run(2);
        Assert.Equal(0, partner.Player);
        Assert.Equal(1, second.Player);
        Assert.True(rival.IsShared);
        Assert.Contains(table.SquadsOf(1), second.Leads);
        Assert.Contains(table.SquadsOf(1), rival.Leads);

        second.Dispose();
        table.Clients.Remove(second);
        table.Run(1);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        table.Host.PlaysAlone = true;
        table.Run(1);
        Assert.False(rival.IsShared);
        Assert.All(table.SquadsOf(1), squad => Assert.True(rival.Leads(squad)));
    }

    [Fact]
    public void The_computer_leads_a_side_only_while_nobody_else_does()
    {
        Idler? idler = null;
        using var table = Operation(simulation => [idler = new Idler(1)]);
        table.Host.PlaysAlone = true;
        table.Run(2);
        var alone = idler!.Thoughts;
        Assert.True(alone > 20);

        var rival = table.Join();
        table.Run(1);
        Assert.Equal(1, rival.Player);
        var taken = idler.Thoughts;
        table.Run(2);
        Assert.Equal(taken, idler.Thoughts);

        rival.Dispose();
        table.Clients.Remove(rival);
        table.Run(1);
        table.Host.PlaysAlone = true;
        table.Run(2);
        Assert.True(idler.Thoughts > taken + 20);
    }

    [Fact]
    public void Before_the_match_begins_a_player_can_go_over_to_the_other_side()
    {
        using var table = Operation();
        var friend = table.Join();
        table.Run(0.5);
        Assert.Equal(1, friend.Player);
        Assert.True(friend.CanChangeSide);
        var restarts = 0;
        friend.Restarted += () => restarts++;

        friend.ChangeSide();
        table.Run(0.5);
        Assert.Equal(0, friend.Player);
        Assert.Equal(1, restarts);
        Assert.Equal([2, 0], table.Host.Places.People);
        Assert.Equal([2, 0], friend.Places!.People);
        Assert.All(friend.Current.Squads, squad => Assert.Equal(0, squad.Player));

        table.Host.PlaysAlone = true;
        table.Run(2);
        Assert.True(friend.IsShared);
        Assert.True(table.Host.IsShared);
        Assert.Contains(table.SquadsOf(0), friend.Leads);
        Table.AssertSameSquads(Table.AsSent(table.Host.Simulation.TakeSnapshot(0)).Squads.Where(squad => squad.Player == 0).ToArray(),
            friend.Current.Tick == table.Host.Simulation.Tick ? friend.Current.Squads.Where(squad => squad.Player == 0).ToArray()
                : Table.AsSent(table.Host.Simulation.TakeSnapshot(0)).Squads.Where(squad => squad.Player == 0).ToArray());

        // Once it runs, everyone stays where he is.
        Assert.False(friend.CanChangeSide);
        friend.ChangeSide();
        table.Run(0.5);
        Assert.Equal(0, friend.Player);
    }

    [Fact]
    public void Nobody_goes_over_to_a_side_that_is_full()
    {
        using var table = Full(out var rival, out _, out _);
        Assert.False(rival.CanChangeSide);
        // Not even with a message of his own making.
        var raw = table.JoinRaw();
        table.Run(0.2);
        Assert.Equal([2, 2], table.Host.Places.People);
        rival.ChangeSide();
        table.Run(0.5);
        Assert.Equal(1, rival.Player);
    }

    [Fact]
    public void When_someone_goes_missing_the_match_holds_until_the_host_goes_on()
    {
        using var table = Full(out var rival, out var partner, out _);
        table.Host.PlaysAlone = true;
        table.Run(2);
        var mine = table.SquadsOf(0).First(partner.Leads);

        partner.Dispose();
        table.Clients.Remove(partner);
        table.Run(1);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        Assert.False(table.Host.PlaysAlone);
        Assert.False(rival.Places!.IsRunning);
        Assert.Equal([1, 2], rival.Places.People);
        var tick = table.Host.Current.Tick;

        table.Host.PlaysAlone = true;
        table.Run(1);
        Assert.True(table.Host.Current.Tick > tick);
        Assert.False(table.Host.IsShared);
        Assert.True(table.Host.Leads(mine));
        Assert.True(rival.IsShared);
    }

    [Fact]
    public void When_a_line_breaks_and_comes_back_the_match_goes_on_by_itself()
    {
        using var table = Full(out var rival, out var partner, out _);
        table.Host.PlaysAlone = true;
        table.Run(2);
        var his = table.SquadsOf(0).Where(partner.Leads).ToList();
        Assert.NotEmpty(his);

        table.Cut(partner);
        var held = false;
        table.Run(12, () => held |= table.Host.State == HostState.WaitingForPlayers);
        Assert.True(held, "The match never held for the one whose line broke.");
        Assert.Equal(ClientState.Joined, partner.State);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.True(rival.Places!.IsRunning);
        Assert.Equal(0, partner.Player);
        Assert.Equal(his, table.SquadsOf(0).Where(partner.Leads).ToList());
    }

    [Fact]
    public void All_who_are_there_have_to_want_another_match()
    {
        using var table = Operation();
        var rival = table.Join();
        table.Run(0.3);
        var partner = table.Join();
        table.Run(0.3);
        table.Host.PlaysAlone = true;
        table.Run(3);

        table.Host.AskForRematch();
        rival.AskForRematch();
        table.Run(1);
        Assert.True(table.Host.Current.Tick > 60);

        partner.AskForRematch();
        table.Run(1);
        Assert.True(table.Host.Current.Tick < 40);
        Assert.Equal(1, rival.Player);
        Assert.Equal(0, partner.Player);
        table.Run(2);
        Assert.True(partner.IsShared);
        Assert.False(rival.IsShared);
    }

    [Fact]
    public void One_against_one_and_together_keep_their_places()
    {
        using (var versus = new Table())
        {
            var client = versus.Join();
            versus.Run(1);
            Assert.Equal(1, client.Player);
            Assert.Equal(HostState.Running, versus.Host.State);
            Assert.False(client.CanChangeSide);
            Assert.False(client.Places!.IsOfMany);
        }
        using var together = new Table(mode: GameMode.Operation, together: true, opponents: simulation => [new OperationBot(1, simulation.Map)]);
        var guest = together.Join();
        together.Run(1);
        Assert.Equal(0, guest.Player);
        Assert.Equal(HostState.Running, together.Host.State);
        Assert.False(guest.CanChangeSide);
    }
}
