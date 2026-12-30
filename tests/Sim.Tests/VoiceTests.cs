using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Bounding.Sim;

namespace Bounding.Sim.Tests;

/// <summary>
/// Everything the men say needs a recording by every speaker, or the player only reads it. In the
/// simulation a text that ends with a full stop goes over the radio, one with an exclamation mark
/// is shouted.
/// </summary>
public partial class VoiceTests
{
    /// <summary>What still has to be recorded. Take a line out as soon as its recordings are there.</summary>
    private static readonly string[] Missing =
    [
        "Weiterbauen!",
        "Feuerschutz! Der Rest baut weiter!",
        "Bauen danach weiter.",
        "Bauen unter Feuerschutz weiter.",
        "Raus aus dem Haus!",
        "Bleib bei mir!",
        "Munition!",
        "Magazin kommt!",
    ];

    /// <summary>Texts that are put together in the game, with everything that can come out of them.</summary>
    private static readonly Dictionary<string, string[]> Composed = new()
    {
        ["{NameOf(site.Kind)} gesichert."] = ["Hof gesichert.", "Dorf gesichert.", "Stadt gesichert."],
        ["{NameOf(structure.Kind)} steht."] = ["Baracke steht.", "Waffenkammer steht.", "Sanitätszelt steht.", "Vorposten steht."],
        ["{NameOf(structure.Kind)} ist repariert."] =
            ["Baracke ist repariert.", "Waffenkammer ist repariert.", "Sanitätszelt ist repariert.", "Stützpunkt ist repariert.", "Vorposten ist repariert."],
    };

    private static readonly string Root = FindRoot();
    private static readonly string Audio = Path.Combine(Root, "game", "audio");

    [Fact]
    public void Everything_said_is_recorded_or_known_to_be_missing()
    {
        var silent = Spoken().Where(text => !IsRecorded(text)).ToHashSet();

        var isNew = silent.Except(Missing).ToList();
        Assert.True(isNew.Count == 0, "Ohne Aufnahme, bitte aufnehmen oder in Missing eintragen: " + string.Join(" | ", isNew));
        var isSettled = Missing.Except(silent).ToList();
        Assert.True(isSettled.Count == 0, "Aufgenommen oder nicht mehr im Spiel, bitte aus Missing streichen: " + string.Join(" | ", isSettled));
    }

    /// <summary>A message is spoken tensely as a whole when a part of it lacks the mood of the moment, so every part has to exist that way.</summary>
    [Fact]
    public void What_is_said_calmly_or_shouted_can_also_be_said_tensely()
    {
        foreach (var speaker in Directory.EnumerateDirectories(Path.Combine(Audio, "funk", "de")))
        {
            var tense = NamesIn("angespannt");
            Assert.NotEmpty(tense);
            Assert.Empty(NamesIn("ruhig").Union(NamesIn("geschrien")).Except(tense));

            string[] NamesIn(string mood) => [.. Directory.EnumerateFiles(Path.Combine(speaker, mood), "*.wav").Select(file => Path.GetFileName(file))];
        }
    }

    private static HashSet<string> Spoken()
    {
        var spoken = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "src", "Sim"), "*.cs", SearchOption.AllDirectories))
        {
            var folder = Path.GetRelativePath(Path.Combine(Root, "src", "Sim"), file).Split(Path.DirectorySeparatorChar)[0];
            // The campaign and the tutorial have speakers and a check of their own; "bin" and "obj" are not ours.
            if (folder is "Campaign" or "Script" or "bin" or "obj") continue;
            var source = File.ReadAllText(file);
            if (!Speaking().IsMatch(source)) continue;
            foreach (Match match in Sentence().Matches(source))
            {
                var text = match.Groups["text"].Value.Trim();
                if (match.Groups["error"].Success) continue;
                if (!match.Groups["composed"].Success) Add(text);
                else if (Composed.TryGetValue(text, out var results)) spoken.UnionWith(results);
                else Assert.Fail($"„{text}“ in {Path.GetFileName(file)} wird erst im Spiel zusammengesetzt, bitte in Composed eintragen.");
            }
        }
        foreach (var name in CallSigns.Names) spoken.Add(name + ".");
        for (var i = 0; i < 8; i++) spoken.Add(Compass.NameOf(new(MathF.Cos(i * MathF.PI / 4), MathF.Sin(i * MathF.PI / 4))) + ".");
        return spoken;

        // On the radio every sentence is a recording of its own; a shout is one as a whole.
        void Add(string text)
        {
            if (text.EndsWith('!')) spoken.Add(text);
            else foreach (var sentence in text.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) spoken.Add(sentence + ".");
        }
    }

    private static bool IsRecorded(string text)
    {
        var isShout = text.EndsWith('!');
        var key = isShout ? text : text.TrimEnd('.');
        var names = isShout ? Shouts : Radio;
        if (!names.TryGetValue(key, out var name))
        {
            if (isShout || !CallSigns.Names.Contains(key)) return false;
            name = key.ToLowerInvariant();
        }
        // The game falls back on the tense recording where a mood is missing.
        return Directory.GetDirectories(Path.Combine(Audio, isShout ? "stimmen" : "funk", "de"))
            .All(speaker => File.Exists(isShout ? Path.Combine(speaker, name + "_1.wav") : Path.Combine(speaker, "angespannt", name + ".wav")));
    }

    private static readonly Dictionary<string, string> Radio = NamesIn("RadioVoices.cs");
    private static readonly Dictionary<string, string> Shouts = NamesIn("Shouts.cs");

    /// <summary>The game itself cannot be loaded here without the engine, so its table is read from the source.</summary>
    private static Dictionary<string, string> NamesIn(string file) =>
        Entry().Matches(File.ReadAllText(Path.Combine(Root, "game", "scripts", "sound", file)))
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);

    private static string FindRoot([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    /// <summary>A text that begins like a sentence and ends like one. Messages of exceptions are nobody's words.</summary>
    [GeneratedRegex("""(?<error>Exception\(\s*)?(?<composed>\$)?"(?<text>(?:[A-ZÄÖÜ]|(?<=\$")\{)[^"\r\n]*[.!]) ?"(?!\w)""")]
    private static partial Regex Sentence();

    [GeneratedRegex("""\.(Say|Report|ReportOnce|Acknowledge)\(""")]
    private static partial Regex Speaking();

    [GeneratedRegex("""\["([^"]+)"\] = "([^"]+)",""")]
    private static partial Regex Entry();
}
