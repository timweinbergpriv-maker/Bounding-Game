using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net.Tests;

/// <summary>Names, lines of text and places pointed out: what the people in a match tell each other besides the match.</summary>
public class TeamTalkTests
{
    private static ClientOptions Named(string name) => new(Name: name);

    /// <summary>Two against two with all four in it: the host and "Ben" on side 0, "Ada" and "Cem" on side 1.</summary>
    private static Table Full(out ClientSession ada, out ClientSession ben, out ClientSession cem)
    {
        var table = new Table(mode: GameMode.Operation, pairs: true, options: new HostOptions(Name: "Tim"));
        ada = table.Join(Named("Ada"));
        table.Run(0.3);
        ben = table.Join(Named("Ben"));
        table.Run(0.3);
        cem = table.Join(Named("Cem"));
        table.Run(0.3);
        return table;
    }

    private static List<Talk> Hear(ITeamTalk who)
    {
        var heard = new List<Talk>();
        who.Said += heard.Add;
        return heard;
    }

    private static List<(Member From, Vector2 Place)> Watch(ITeamTalk who)
    {
        var seen = new List<(Member, Vector2)>();
        who.Pointed += (from, place) => seen.Add((from, place));
        return seen;
    }

    [Fact]
    public void Everyone_knows_who_is_in_the_match_and_where()
    {
        using var table = Full(out var ada, out var ben, out var cem);
        Member[] all = [new(0, 0, "Tim"), new(0, 1, "Ben"), new(1, 0, "Ada"), new(1, 1, "Cem")];
        Assert.Equal(all, table.Host.Members);
        foreach (var client in table.Clients) Assert.Equal(all, client.Members);
        Assert.Equal(new Member(0, 0, "Tim"), table.Host.Self);
        Assert.Equal(new Member(1, 0, "Ada"), ada.Self);
        Assert.Equal(new Member(0, 1, "Ben"), ben.Self);
        Assert.Equal(new Member(1, 1, "Cem"), cem.Self);
        Assert.True(table.Host.Self.IsHost);
        Assert.False(ben.Self.IsHost);
    }

    [Fact]
    public void A_line_to_all_reaches_everyone_once_and_in_the_order_written()
    {
        using var table = Full(out var ada, out var ben, out var cem);
        ITeamTalk[] all = [table.Host, ada, ben, cem];
        var heard = all.Select(Hear).ToList();

        table.Host.Say("Bereit?", toAll: true);
        table.Run(0.2);
        cem.Say("Gleich.", toAll: true);
        table.Run(0.2);

        Talk[] expected = [new(new Member(0, 0, "Tim"), true, "Bereit?"), new(new Member(1, 1, "Cem"), true, "Gleich.")];
        foreach (var lines in heard) Assert.Equal(expected, lines);
        foreach (var one in all) Assert.Equal(expected, one.Lines);
    }

    [Fact]
    public void A_line_to_the_own_side_is_not_read_by_the_other()
    {
        using var table = Full(out var ada, out var ben, out var cem);
        var (host, first, partner, second) = (Hear(table.Host), Hear(ada), Hear(ben), Hear(cem));

        ada.Say("Ich gehe links.", toAll: false);
        table.Host.Say("Wir halten die Mitte.", toAll: false);
        table.Run(0.3);

        Assert.Equal(["Ich gehe links."], first.Select(talk => talk.Text));
        Assert.Equal(["Ich gehe links."], second.Select(talk => talk.Text));
        Assert.Equal(["Wir halten die Mitte."], host.Select(talk => talk.Text));
        Assert.Equal(["Wir halten die Mitte."], partner.Select(talk => talk.Text));
        Assert.All(first.Concat(host), talk => Assert.False(talk.IsToAll));
        Assert.DoesNotContain(table.Host.Lines, talk => talk.Text == "Ich gehe links.");
    }

    [Fact]
    public void A_place_pointed_out_is_seen_by_the_own_side_only()
    {
        using var table = Full(out var ada, out var ben, out var cem);
        var (host, first, partner, second) = (Watch(table.Host), Watch(ada), Watch(ben), Watch(cem));

        ben.Point(new Vector2(81.25f, 140.5f));
        table.Run(0.3);
        Assert.Equal([(new Member(0, 1, "Ben"), new Vector2(81.25f, 140.5f))], host);
        Assert.Equal(host, partner);
        Assert.Empty(first);
        Assert.Empty(second);

        table.Host.Point(new Vector2(10, 20));
        cem.Point(new Vector2(30, 40));
        table.Run(0.3);
        Assert.Equal(new Vector2(10, 20), partner[^1].Place);
        Assert.Equal(new Vector2(10, 20), host[^1].Place);
        Assert.Equal([(new Member(1, 1, "Cem"), new Vector2(30, 40))], first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void Talking_and_pointing_change_nothing_in_the_match()
    {
        using var quiet = new Table(seed: 5);
        using var chatty = new Table(seed: 5);
        var silent = quiet.Join();
        var talker = chatty.Join(Named("Ada"));
        quiet.Run(0.5);
        chatty.Run(0.5);
        quiet.StartBattle();
        chatty.StartBattle();
        for (var i = 0; i < 20; i++)
        {
            talker.Say($"Zeile {i}", toAll: i % 2 == 0);
            talker.Point(new Vector2(100 + i, 100));
            chatty.Host.Say("Ja.", toAll: true);
            chatty.Host.Point(new Vector2(90, 90 + i));
            quiet.Run(0.5);
            chatty.Run(0.5);
        }
        Assert.True(silent.IsReady);
        Assert.Equal(quiet.Host.Simulation.Tick, chatty.Host.Simulation.Tick);
        Assert.Equal(quiet.Host.Simulation.StateHash(), chatty.Host.Simulation.StateHash());
    }

    [Theory]
    [InlineData("  Tim  ", "Tim")]
    [InlineData("Tim\nder Große", "Tim der Große")]
    [InlineData("Ein viel zu langer Name für die Liste", "Ein viel zu lang")]
    [InlineData("\u202EmiT\u0007", "miT")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void A_name_is_one_short_line(string? typed, string shown) => Assert.Equal(shown, Member.Clean(typed));

    [Fact]
    public void A_name_is_cut_between_characters_not_through_one()
    {
        var name = Member.Clean("Fünfzehn Zeichen😀😀");
        Assert.Equal("Fünfzehn Zeichen", name);
        Assert.Equal("Vierzehn Zeich😀", Member.Clean("Vierzehn Zeich😀😀"));
    }

    [Fact]
    public void What_others_send_as_a_name_or_a_line_is_cleaned_by_the_host()
    {
        using var table = new Table();
        var heard = Hear(table.Host);
        // A bare line says things no proper game would.
        var stranger = table.JoinRaw();
        stranger.Send(0, [(byte)MessageType.Hello, Protocol.Version], Delivery.Reliable);
        table.Run(0.3);
        var writer = new ByteWriter();
        writer.Byte((byte)MessageType.Name);
        writer.Text("A\tB\u202E " + new string('n', 40));
        stranger.Send(0, writer.Written, Delivery.Reliable);
        writer.Clear();
        writer.Byte((byte)MessageType.Say);
        writer.Flag(true);
        writer.Text("erste\nzweite " + new string('x', 400));
        stranger.Send(0, writer.Written, Delivery.Reliable);
        table.Run(0.3);

        Assert.Equal("A B nnnnnnnnnnnn", table.Host.Members[1].Name);
        var line = Assert.Single(heard);
        Assert.Equal(table.Host.Members[1], line.From);
        Assert.StartsWith("erste zweite xxx", line.Text);
        Assert.Equal(Talk.LongestText, line.Text.Length);
    }

    [Fact]
    public void A_line_far_too_long_to_be_one_gets_its_sender_dropped()
    {
        using var table = new Table();
        var stranger = table.JoinRaw();
        var wasDropped = false;
        stranger.Disconnected += (_, _) => wasDropped = true;
        stranger.Send(0, [(byte)MessageType.Hello, Protocol.Version], Delivery.Reliable);
        table.Run(0.3);
        var writer = new ByteWriter();
        writer.Byte((byte)MessageType.Say);
        writer.Flag(true);
        writer.Text(new string('x', 4 * Talk.LongestText + 1));
        stranger.Send(0, writer.Written, Delivery.Reliable);
        table.Run(0.3);
        stranger.Poll();
        Assert.True(wasDropped);
        Assert.Empty(table.Host.Lines);
    }

    [Fact]
    public void Who_writes_too_fast_is_not_passed_on_for_a_while()
    {
        using var table = new Table();
        var client = table.Join(Named("Ada"));
        table.Run(0.5);
        var heard = Hear(table.Host);

        for (var i = 0; i < 40; i++) client.Say($"Zeile {i}", toAll: true);
        table.Run(0.2);
        // The name took one of what he may send at once.
        Assert.InRange(heard.Count, HostSession.MostTalkAtOnce - 1, HostSession.MostTalkAtOnce);

        table.Run(3);
        client.Say("Jetzt wieder.", toAll: true);
        table.Run(0.2);
        Assert.Equal("Jetzt wieder.", heard[^1].Text);
        Assert.Equal(ClientState.Joined, client.State);
    }

    [Fact]
    public void Empty_lines_and_places_that_are_none_are_not_passed_on()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(0.5);
        var (heard, seen) = (Hear(table.Host), Watch(table.Host));
        var (own, ownSeen) = (Hear(client), Watch(client));

        client.Say("   ", toAll: true);
        client.Point(new Vector2(float.NaN, 3));
        client.Point(new Vector2(1e9f, 3));
        table.Host.Say("\n", toAll: true);
        table.Host.Point(new Vector2(float.PositiveInfinity, 0));
        table.Run(0.3);

        Assert.Empty(heard);
        Assert.Empty(own);
        Assert.Empty(seen);
        Assert.Empty(ownSeen);
    }

    [Fact]
    public void One_against_one_has_no_own_side_to_tell_apart()
    {
        using var table = new Table(options: new HostOptions(Name: "Tim"));
        var client = table.Join(Named("Ada"));
        table.Run(0.5);
        var (heard, seen) = (Hear(client), Watch(client));

        table.Host.Say("Nur für mich.", toAll: false);
        table.Host.Point(new Vector2(5, 5));
        table.Host.Say("Viel Glück.", toAll: true);
        table.Run(0.3);

        Assert.Equal(["Viel Glück."], heard.Select(talk => talk.Text));
        Assert.Empty(seen);
        Assert.Equal([new Member(0, 0, "Tim"), new Member(1, 0, "Ada")], client.Members);
    }

    [Fact]
    public void Together_against_the_computer_both_see_what_the_other_points_out()
    {
        using var table = new Table(mode: GameMode.Operation, together: true, options: new HostOptions(Name: "Tim"));
        var client = table.Join(Named("Ada"));
        table.Run(0.5);
        var (host, guest) = (Watch(table.Host), Watch(client));

        client.Point(new Vector2(50, 60));
        table.Run(0.3);

        Assert.Equal([(new Member(0, 1, "Ada"), new Vector2(50, 60))], host);
        Assert.Equal(host, guest);
    }

    [Fact]
    public void Who_changes_sides_is_listed_there_and_talks_to_his_new_side()
    {
        using var table = new Table(mode: GameMode.Operation, pairs: true, options: new HostOptions(Name: "Tim"));
        var ada = table.Join(Named("Ada"));
        table.Run(0.5);
        Assert.Equal(new Member(1, 0, "Ada"), ada.Self);

        ada.ChangeSide();
        table.Run(0.5);
        Assert.Equal(new Member(0, 1, "Ada"), ada.Self);
        Assert.Equal([new Member(0, 0, "Tim"), new Member(0, 1, "Ada")], table.Host.Members);
        Assert.Equal(table.Host.Members, ada.Members);

        var heard = Hear(table.Host);
        ada.Say("Bin jetzt bei dir.", toAll: false);
        table.Run(0.3);
        Assert.Equal(new Talk(new Member(0, 1, "Ada"), false, "Bin jetzt bei dir."), Assert.Single(heard));
    }

    [Fact]
    public void Who_leaves_is_no_longer_listed_and_who_comes_back_says_his_name_again()
    {
        using var table = new Table(options: new HostOptions(Name: "Tim"));
        var client = table.Join(Named("Ada"));
        table.Run(0.5);
        Assert.Equal(2, table.Host.Members.Count);

        // The line breaks and he is back within moments, on a new line that knows nothing of him.
        table.Cut(client);
        table.Run(1);
        Assert.Equal(ClientState.Joined, client.State);
        Assert.Equal([new Member(0, 0, "Tim"), new Member(1, 0, "Ada")], table.Host.Members);
        Assert.Equal(table.Host.Members, client.Members);

        client.Dispose();
        table.Clients.Clear();
        table.Run(1);
        Assert.Equal([new Member(0, 0, "Tim")], table.Host.Members);
    }

    [Fact]
    public void The_lines_stay_when_the_match_begins_anew_but_the_listeners_do_not()
    {
        using var table = new Table(options: new HostOptions(Name: "Tim"));
        var client = table.Join(Named("Ada"));
        table.Run(0.5);
        var (host, guest) = (Hear(table.Host), Hear(client));
        client.Say("Noch eine?", toAll: true);
        table.Run(0.3);

        table.Host.AskForRematch();
        client.AskForRematch();
        table.Run(1);
        table.Host.Say("Los.", toAll: true);
        table.Run(0.3);

        // Whoever listened did so for the view of the old match, which is gone.
        Assert.Single(host);
        Assert.Single(guest);
        Assert.Equal(["Noch eine?", "Los."], table.Host.Lines.Select(talk => talk.Text));
        Assert.Equal(["Noch eine?", "Los."], client.Lines.Select(talk => talk.Text));
    }

    [Fact]
    public void Only_the_newest_lines_are_kept()
    {
        using var table = new Table();
        table.Join();
        table.Run(0.3);
        for (var i = 0; i < 80; i++) table.Host.Say($"Zeile {i}", toAll: true);
        Assert.Equal(50, table.Host.Lines.Count);
        Assert.Equal("Zeile 79", table.Host.Lines[^1].Text);
        Assert.Equal("Zeile 30", table.Host.Lines[0].Text);
    }
}
