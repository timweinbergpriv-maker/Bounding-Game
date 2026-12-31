using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net.Tests;

public class PlayOnTests
{
    /// <summary>An operation that the clock decides after a minute.</summary>
    private static Table Short(bool together = false, bool pairs = false, GameMode mode = GameMode.Operation) =>
        new(mode: mode, together: together, pairs: pairs, victory: new(VictoryGoal.Endless, LimitMinutes: 1));

    private static bool IsDecided(IGameSession session) => session.Current.Operation is { Winner: >= 0 };

    /// <summary>The host takes the nearest site, so that he is ahead when the time is up.</summary>
    private static void Decide(Table table)
    {
        table.Run(1);
        var own = table.Host.Simulation.Squads.Where(squad => squad.Player == 0).ToList();
        var site = table.Host.Current.Operation!.Sites.MinBy(site => Vector2.Distance(site.Position, own[0].Centre))!;
        table.Host.Simulation.Submit(0, new MoveCommand([.. own.Select(squad => squad.Id)], new Order(site.Position, null, Formation.Line, Approach.Fast)));
        for (var seconds = 0; seconds < 400 && !IsDecided(table.Host); seconds++) table.Run(1);
        table.Run(1);
        Assert.True(IsDecided(table.Host));
    }

    [Fact]
    public void A_decided_operation_goes_on_once_both_have_asked()
    {
        using var table = Short();
        var client = table.Join();
        table.Run(30);

        // Before the end there is nothing to go on with.
        table.Host.AskToPlayOn();
        client.AskToPlayOn();
        table.Run(1);
        Assert.False(table.Host.CanPlayOn || client.CanPlayOn);
        Assert.False(table.Host.WantsToPlayOn || table.Host.OthersWantToPlayOn || client.WantsToPlayOn || client.OthersWantToPlayOn);

        Decide(table);
        Assert.True(IsDecided(table.Host) && IsDecided(client));
        Assert.True(table.Host.CanPlayOn && client.CanPlayOn);

        // One wish alone changes nothing, and it can be taken back.
        table.Host.AskToPlayOn();
        table.Run(1);
        Assert.True(client.OthersWantToPlayOn);
        Assert.False(table.Host.OthersWantToPlayOn);
        Assert.True(IsDecided(table.Host));
        table.Host.TakeBackPlayOn();
        table.Run(1);
        Assert.False(client.OthersWantToPlayOn);

        client.AskToPlayOn();
        table.Run(1);
        Assert.True(table.Host.OthersWantToPlayOn);
        Assert.True(IsDecided(table.Host) && IsDecided(client));

        var tick = client.Current.Tick;
        table.Host.AskToPlayOn();
        table.Run(2);
        Assert.False(IsDecided(table.Host) || IsDecided(client));
        Assert.Equal(VictoryGoal.Endless, client.Current.Operation!.Victory.Goal);
        Assert.Equal(0, client.Current.Operation.Victory.LimitMinutes);
        Assert.Null(client.Current.Operation.Result);
        Assert.True(client.Current.Tick > tick);
        Assert.False(table.Host.CanPlayOn || client.CanPlayOn);
        Assert.False(table.Host.WantsToPlayOn || table.Host.OthersWantToPlayOn || client.WantsToPlayOn || client.OthersWantToPlayOn);

        // It is never decided again, and both still lead their men.
        table.Run(70);
        Assert.False(IsDecided(table.Host) || IsDecided(client));
    }

    [Fact]
    public void One_player_cannot_take_the_end_away_with_a_command()
    {
        using var table = Short();
        var client = table.Join();
        Decide(table);
        client.Send(new PlayOnCommand());
        table.Host.Send(new PlayOnCommand());
        table.Run(2);
        Assert.True(IsDecided(table.Host) && IsDecided(client));
    }

    [Fact]
    public void Two_who_fight_the_computer_together_go_on_together()
    {
        using var table = Short(together: true);
        var client = table.Join();
        Decide(table);
        Assert.True(IsDecided(client));
        client.AskToPlayOn();
        table.Run(1);
        Assert.True(table.Host.OthersWantToPlayOn);
        table.Host.AskToPlayOn();
        table.Run(2);
        Assert.False(IsDecided(table.Host) || IsDecided(client));
        // Each still leads his own squads.
        Assert.True(table.Host.IsShared && client.IsShared);
    }

    [Fact]
    public void A_host_who_plays_alone_goes_on_at_once()
    {
        using var table = Short(together: true);
        table.Host.PlaysAlone = true;
        Decide(table);
        Assert.True(table.Host.CanPlayOn);
        table.Host.AskToPlayOn();
        table.Run(1);
        Assert.False(IsDecided(table.Host));
        Assert.False(table.Host.WantsToPlayOn);
    }

    [Fact]
    public void Among_four_everyone_has_to_ask_and_hears_of_the_others()
    {
        using var table = Short(pairs: true);
        var rival = table.Join();
        var partner = table.Join();
        table.Run(1);
        table.Host.PlaysAlone = true;
        Decide(table);
        Assert.True(IsDecided(rival) && IsDecided(partner));

        rival.AskToPlayOn();
        table.Run(1);
        Assert.True(table.Host.OthersWantToPlayOn && partner.OthersWantToPlayOn);
        Assert.False(rival.OthersWantToPlayOn);

        table.Host.AskToPlayOn();
        table.Run(1);
        Assert.True(rival.OthersWantToPlayOn);
        Assert.True(IsDecided(table.Host));

        partner.AskToPlayOn();
        table.Run(2);
        Assert.False(IsDecided(table.Host) || IsDecided(rival) || IsDecided(partner));
        Assert.False(rival.OthersWantToPlayOn || partner.OthersWantToPlayOn || rival.WantsToPlayOn || partner.WantsToPlayOn);
    }

    [Fact]
    public void Who_comes_back_hears_what_the_others_want_and_has_to_ask_again()
    {
        using var table = Short(together: true);
        var client = table.Join();
        Decide(table);
        client.AskToPlayOn();
        table.Host.PlaysAlone = true;
        table.Run(1);
        table.Cut(client);
        table.Run(12);
        Assert.False(table.Host.OthersWantToPlayOn);

        // The line comes back by itself. What he wanted before it broke no longer counts.
        table.Run(3);
        Assert.Equal(ClientState.Joined, client.State);
        Assert.False(client.WantsToPlayOn);
        table.Host.AskToPlayOn();
        table.Run(1);
        Assert.True(client.OthersWantToPlayOn);
        Assert.True(IsDecided(table.Host));
        client.AskToPlayOn();
        table.Run(2);
        Assert.False(IsDecided(table.Host) || IsDecided(client));
    }

    [Fact]
    public void A_defence_that_is_over_stays_over()
    {
        using var table = new Table(mode: GameMode.Defence, together: true);
        table.Host.PlaysAlone = true;
        table.Run(5);
        Assert.False(table.Host.CanPlayOn);
        table.Host.AskToPlayOn();
        Assert.False(table.Host.WantsToPlayOn);
    }
}
