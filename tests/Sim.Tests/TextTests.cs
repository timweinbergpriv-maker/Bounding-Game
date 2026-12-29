using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Bounding.Game;
using Bounding.Texts;

namespace Bounding.Sim.Tests;

/// <summary>Every text of the game can be translated. What the rules are stands in the README under "Texte und Sprachen".</summary>
public sealed partial class TextTests : IDisposable
{
    /// <summary>Files that still have to be brought into line. Take one out as soon as it is done.</summary>
    private static readonly HashSet<string> Pending =
    [
        "game/scripts/DroneView.cs",
        "game/scripts/Hud.cs",
        "game/scripts/Main.cs",
        "game/scripts/MissionPlans.cs",
        "game/scripts/MissionTool.cs",
        "game/scripts/PlanPen.cs",
        "game/scripts/Planning.cs",
        "game/scripts/TargetHint.cs",
        "game/scripts/campaign/BriefingMap.cs",
        "game/scripts/campaign/EndingScreen.cs",
        "game/scripts/campaign/RosterScreen.cs",
        "game/scripts/guide/GuideMarks.cs",
        "game/scripts/guide/GuidePanel.cs",
        "game/scripts/guide/GuideText.cs",
        "game/scripts/hud/KeyButton.cs",
        "game/scripts/hud/ManText.cs",
        "game/scripts/hud/OrderCard.cs",
        "game/scripts/hud/RadioLog.cs",
        "game/scripts/map/MapMarks.cs",
        "game/scripts/map/MissionSigns.cs",
        "game/scripts/map/SignStack.cs",
        "game/scripts/operation/BuildPlacement.cs",
        "game/scripts/operation/EndScreen.cs",
        "game/scripts/operation/OperationMarks.cs",
        "game/scripts/operation/OperationPanel.cs",
        "game/scripts/operation/OperationText.cs",
        "game/scripts/vehicles/VehicleView.cs",
    ];

    private static readonly string Root = FindRoot();

    public void Dispose() => Words.UseGerman();

    [Fact]
    public void Every_text_can_be_translated()
    {
        var slips = SourceTexts.Read(Root).Slips;

        var isNew = slips.Where(slip => !Pending.Contains(slip.File)).Select(slip => $"{slip.File}:{slip.Line}: „{slip.Text}“: {slip.Remedy}").ToList();
        Assert.True(isNew.Count == 0, "Bliebe in anderen Sprachen deutsch:\n" + string.Join("\n", isNew));
        var isDone = Pending.Except(slips.Select(slip => slip.File)).ToList();
        Assert.True(isDone.Count == 0, "Fertig, bitte aus Pending streichen: " + string.Join(", ", isDone));
    }

    [Fact]
    public void Translations_keep_the_gaps_and_the_keys_of_the_German_text()
    {
        var english = Words.Read(File.ReadAllText(Path.Combine(Root, "game", "text", "en.json")));

        foreach (var (german, translation) in english)
            Assert.True(translation.Length == 0 || Gaps(german).SetEquals(Gaps(translation)), $"Andere Lücken als im Deutschen: „{german}“ und „{translation}“");

        static HashSet<string> Gaps(string text) => [.. Gap().Matches(text).Select(gap => gap.Value)];
    }

    [Fact]
    public void German_stays_as_it_stands_in_the_code()
    {
        Assert.Equal("3 von 8 einsatzfähig", Words.Of($"{3} von {8} einsatzfähig"));
        Assert.Equal("Weiter", Words.Of("Weiter"));
        Assert.Null(Words.Find("Weiter"));
    }

    [Fact]
    public void Gaps_may_change_places_and_their_words_are_translated()
    {
        Speak(("{0} nach {1} schicken", "Send to {1}: {0}"), ("Pioniere", "Engineers"), ("Dorf", "village"));

        Assert.Equal("Send to village: Engineers", Words.Of($"{"Pioniere"} nach {"Dorf"} schicken"));
        Assert.Equal("Send to 7: Engineers", Words.Of($"{"Pioniere"} nach {7} schicken"));
    }

    [Fact]
    public void Numbers_are_written_as_in_the_language()
    {
        Speak(("{0} Sekunden", "{0} seconds"));

        Assert.Equal("1.5 seconds", Words.Of($"{1.52f:0.0} Sekunden"));
    }

    [Fact]
    public void Texts_of_the_simulation_are_recognised_as_a_whole_by_sentence_or_by_their_gaps()
    {
        Speak(("Verstanden.", "Copy."), ("Rücken vor.", "Moving up."), ("{0} gesichert.", "{0} secured."), ("Dorf", "Village"), ("Feindliches MG.", "Enemy machine gun."));

        Assert.Equal("Copy. Moving up.", Words.Of("Verstanden. Rücken vor."));
        Assert.Equal("Village secured.", Words.Of("Dorf gesichert."));
        Assert.Equal("Enemy machine gun. Unbekannt.", Words.Of("Feindliches MG. Unbekannt."));
    }

    [Fact]
    public void What_has_no_translation_stays_German()
    {
        Speak(("Weiter", "Continue"), ("Zurück", ""));

        Assert.Equal("Zurück", Words.Of("Zurück"));
        Assert.Equal("Noch 3 übrig", Words.Of($"Noch {3} übrig"));
        Assert.Null(Words.Find("Alfa"));
    }

    [Fact]
    public void Blanks_around_a_text_are_kept()
    {
        Speak(("und blutet", "and bleeding"));

        Assert.Equal(" and bleeding", Words.Of(" und blutet"));
    }

    [Fact]
    public void A_text_kept_for_later_is_recognised_when_it_is_shown()
    {
        Speak(("Trupp oder Gruppe {0}", "Squad or group {0}"));

        var kept = Words.Later($"Trupp oder Gruppe {4}");

        Assert.Equal("Trupp oder Gruppe 4", kept);
        Assert.Equal("Squad or group 4", Words.Of(kept));
    }

    [Theory]
    [InlineData("label.Text = $\"{count} Trupps ausgewählt\";", 1)]
    [InlineData("label.Text = Words.Of($\"{count} Trupps ausgewählt\");", 0)]
    [InlineData("label.Text = \"Schütze\" + state;", 1)]
    [InlineData("label.Text = name + (isHurt ? \", schwer verwundet\" : \"\");", 1)]
    [InlineData("label.Text = \"Ein langer Text, \" + \"der umbrochen ist.\";", 0)]
    [InlineData("label.Text = isOn ? \"Stumm\" : \"Stumm schalten\";", 0)]
    [InlineData("label.Text = $\"{minutes}:{seconds:00}\";", 0)]
    [InlineData("throw new Exception($\"Kein Trupp {id}\");", 0)]
    [InlineData("DrawString(font, place, text);", 1)]
    [InlineData("DrawString(font, place, Words.Of(text));", 0)]
    public void The_check_finds_what_would_stay_German(string statement, int slips)
    {
        var texts = new SourceTexts();
        texts.Add("game/scripts/Probe.cs", $"class Probe {{ void Show() {{ {statement} }} }}");

        Assert.Equal(slips, texts.Slips.Count);
    }

    private static void Speak(params (string German, string English)[] texts) =>
        Words.Use(texts.ToDictionary(text => text.German, text => text.English), CultureInfo.GetCultureInfo("en-GB"));

    private static string FindRoot([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [GeneratedRegex(@"\{(\d+|key:\w+)\}")]
    private static partial Regex Gap();
}
