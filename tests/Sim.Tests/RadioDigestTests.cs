using System.Runtime.CompilerServices;
using Bounding.Game;

namespace Bounding.Sim.Tests;

/// <summary>What stands in the radio log when more is reported than anyone can read.</summary>
public class RadioDigestTests
{
    private readonly RadioDigest _digest = new();

    [Fact]
    public void With_little_traffic_the_latest_stand_there_in_order()
    {
        string[] said = ["Rücken vor.", "Feindkontakt. Ost.", "Liegen fest.", "Ein Mann gefallen.", "Weichen aus.", "Halten Stellung.", "Sitzen auf.", "Stürmen jetzt."];
        for (var i = 0; i < said.Length; i++) Say(i * 10, i, said[i]);

        Assert.Equal(said[^RadioDigest.MostLines..], _digest.Entries.Select(entry => entry.Text));
    }

    [Fact]
    public void The_same_words_of_several_squads_share_a_line()
    {
        Say(0, 1, "Erbitten Verstärkung.");
        Say(3, 2, "Erbitten Verstärkung.");
        Say(5, 2, "Erbitten Verstärkung.");

        var entry = Assert.Single(_digest.Entries);
        Assert.Equal([1, 2], entry.Senders.Select(sender => sender.Squad));
        Assert.Equal(3, entry.Times);
    }

    [Fact]
    public void After_a_while_the_same_words_are_news_again()
    {
        Say(0, 1, "Erbitten Verstärkung.");
        Say(RadioDigest.SecondsToJoin, 2, "Erbitten Verstärkung.");

        Assert.Equal(2, _digest.Entries.Count);
    }

    /// <summary>A squad that calls for the same thing all the time takes one line, not all of them.</summary>
    [Fact]
    public void Words_that_are_said_again_and_again_stay_one_line_and_come_down_to_the_latest()
    {
        for (var i = 0; i < 10; i++)
        {
            Say(20 * i, 1, "Erbitten Verstärkung.");
            if (i % 3 == 0) Say(20 * i + 1, 2, $"Feindkontakt. {i}.");
        }

        var entry = Assert.Single(_digest.Entries, entry => entry.Text == "Erbitten Verstärkung.");
        Assert.Equal((10, 180), (entry.Times, entry.Time));
        Say(200, 1, "Erbitten Verstärkung.");
        Assert.Same(entry, _digest.Entries[^1]);
    }

    [Fact]
    public void A_lost_place_stands_through_a_flood_of_losses()
    {
        _digest.Add(0, null, "Lage", null, "Du hast ein Dorf verloren.", RadioWeight.Urgent, new NewsEvent(0, News.SiteLost, new(5, 5)));
        for (var i = 0; i < 100; i++) Say(0.25 * i, i, $"Ein Mann gefallen. {i}.");

        Assert.Contains(_digest.Entries, entry => entry.Weight == RadioWeight.Urgent);
    }

    [Fact]
    public void News_from_two_places_are_two_lines()
    {
        foreach (var x in new[] { 5, 90 })
            _digest.Add(0, null, "Lage", null, "Du hast ein Dorf verloren.", RadioWeight.Urgent, new NewsEvent(0, News.SiteLost, new(x, 5)));

        Assert.Equal(2, _digest.Entries.Count);
    }

    [Fact]
    public void What_squads_settle_among_themselves_is_quiet()
    {
        Assert.False(RadioWeights.IsWorthReading("Negativ. Eigener Auftrag geht vor.", isToSquad: true));
        Assert.True(RadioWeights.IsWorthReading("Rauch kommt.", isToSquad: true));
        Assert.Equal(RadioWeight.Routine, RadioWeights.Of("Verstärkung kommt.", isToSquad: true));
    }

    [Theory]
    [InlineData("Liegen fest. Erbitten Feuerschutz.", "Liegen fest.")]
    [InlineData("Erbitten Verstärkung.", "Erbitten Verstärkung.")]
    [InlineData("Ein Mann verwundet. Erbitten Sanitäter.", "Ein Mann verwundet. Erbitten Sanitäter.")]
    [InlineData("Angriffsdrohne im Anflug!", "Angriffsdrohne im Anflug!")]
    public void What_a_squad_asks_the_others_for_is_left_out_beside_what_matters(string said, string read) => Assert.Equal(read, RadioWeights.ToRead(said));

    [Fact]
    public void Answers_to_different_squads_stay_apart()
    {
        Say(0, 1, "Rauch kommt.", to: 5);
        Say(1, 2, "Rauch kommt.", to: 6);

        Assert.Equal(2, _digest.Entries.Count);
    }

    [Fact]
    public void A_loss_stands_through_a_flood_of_lesser_reports()
    {
        Say(0, 1, "Ein Mann gefallen.");
        for (var i = 0; i < 40; i++) Say(0.25 * i, i, $"Feindkontakt. {i}.");

        Assert.Contains(_digest.Entries, entry => entry.Text == "Ein Mann gefallen.");
    }

    [Fact]
    public void No_line_goes_before_it_can_be_read_as_long_as_nothing_grave_comes()
    {
        var since = new Dictionary<RadioEntry, double>();
        for (var i = 0; i < 200; i++)
        {
            var time = i * 0.3;
            Say(time, i, i % 3 == 0 ? $"Feindkontakt. {i}." : "Negativ. Liegen selbst fest.", to: i);
            foreach (var gone in since.Keys.Except(_digest.Entries).ToList())
            {
                Assert.True(time - gone.Time >= 3, $"„{gone.Text}“ stand nur {time - gone.Time:0.0} s da.");
                since.Remove(gone);
            }
            foreach (var entry in _digest.Entries) since.TryAdd(entry, entry.Time);
        }
    }

    [Fact]
    public void What_the_people_of_a_mission_say_always_comes()
    {
        for (var i = 0; i < 6; i++) Say(0, i, $"Ein Mann gefallen. {i}.");
        _digest.Add(0.1, null, "Leutnant Berg", null, "Haltet durch.", RadioWeight.Story);

        Assert.Equal("Haltet durch.", _digest.Entries[^1].Text);
    }

    [Theory]
    [InlineData("Weichen aus.", RadioWeight.Normal)]
    [InlineData("Weichen aus. Erbitten Feuerschutz.", RadioWeight.Normal)]
    [InlineData("Ein Mann verwundet. Erbitten Sanitäter.", RadioWeight.Grave)]
    [InlineData("Negativ. Kein Schussfeld.", RadioWeight.Routine)]
    [InlineData("Kein Schussfeld. Brauchen neue Stellung.", RadioWeight.Grave)]
    [InlineData("Feindlicher Panzer. Ost.", RadioWeight.Grave)]
    [InlineData("Angriffsdrohne im Anflug!", RadioWeight.Grave)]
    public void The_weightiest_sentence_counts(string message, RadioWeight weight) => Assert.Equal(weight, RadioWeights.Of(message));

    /// <summary>A sentence that is worded anew in the simulation would silently lose its weight.</summary>
    [Fact]
    public void Every_sorted_sentence_is_still_said()
    {
        var folder = Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "src", "Sim");
        var source = string.Concat(Directory.EnumerateFiles(folder, "*.cs").Select(File.ReadAllText));

        Assert.All(RadioWeights.Known, sentence => Assert.Contains(sentence, source));
    }

    private void Say(double time, int squad, string text, int? to = null) => _digest.Add(time, squad, $"Trupp {squad}", to, text, RadioWeights.Of(text));

    private static string Here([CallerFilePath] string file = "") => file;
}
