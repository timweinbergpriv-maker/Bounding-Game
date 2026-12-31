using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Bounding.Game;

namespace Bounding.Sim.Tests;

/// <summary>What a squad says about itself has to fit into the narrow list of squads.</summary>
[Collection("Words")]
public partial class ShortReasonsTests : IDisposable
{
    private static readonly string[] Sources = [.. Directory.EnumerateFiles(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "src", "Sim"), "*.cs").Select(File.ReadAllText)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_reason_has_a_form_that_fits_into_the_list(bool isEnglish)
    {
        var reasons = Sources.SelectMany(source => Said().Matches(source)).SelectMany(said => Quoted().Matches(said.Value))
            .Select(text => text.Groups[1].Value).Where(text => !text.EndsWith('.')).Distinct().ToList();
        if (isEnglish) Words.Use(Words.Read(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "game", "text", "en.json"))), CultureInfo.GetCultureInfo("en-GB"));

        Assert.True(reasons.Count > 40, $"Only {reasons.Count} reasons found.");
        // A text that nobody has translated yet stays German and is not measured in English.
        Assert.All(reasons.Where(reason => !isEnglish || Words.Find(reason) is not null), reason => Assert.True(ShortReasons.Of(reason).Length <= ShortReasons.MostLetters, $"„{ShortReasons.Of(reason)}“ is too long for the list. Add a short form to ShortReasons."));
    }

    public void Dispose() => Words.UseGerman();

    [Fact]
    public void Every_reason_with_a_short_form_is_still_said()
    {
        var all = string.Concat(Sources);
        Assert.All(ShortReasons.Sentences, sentence => Assert.Contains($"\"{sentence}\"", all));
    }

    /// <summary>Everything from where a reason is given to the end of the statement, and the methods that only return reasons.</summary>
    [GeneratedRegex(@"(?:\bReport = |\bObstacle = |\.Refuse\(|\bHold\(|\bBreakAway\(|const string \w+ = )[^;]*;|string\?? (?:Trouble|WhyUnable|WhyNoFire|TooFarOrNear)\(.*?\n\n", RegexOptions.Singleline)]
    private static partial Regex Said();

    [GeneratedRegex("\"([A-ZÄÖÜ][^\"{]{3,})\"")]
    private static partial Regex Quoted();

    private static string Here([CallerFilePath] string file = "") => file;
}
