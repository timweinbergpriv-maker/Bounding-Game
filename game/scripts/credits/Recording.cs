using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bounding.Game;

/// <summary>A recording that sounds of the game are made of, as listed in <c>game/audio/QUELLEN.md</c>.</summary>
/// <param name="Source">Where it was published, without https://.</param>
/// <remarks>Free of the engine, so that the tests can use it.</remarks>
public sealed partial record Recording(string Title, string Author, string Source)
{
    private const int Columns = 4;

    /// <summary>
    /// Reads the tables above the voices, which are nobody's recordings. The first column holds the numbers at
    /// freesound.org or a file name, the second the title, as a link where there is no number, the third the author.
    /// </summary>
    public static IReadOnlyList<Recording> Read(string markdown)
    {
        var recordings = new List<Recording>();
        foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n').TakeWhile(line => line != "## Stimmen"))
        {
            if (!line.StartsWith('|') || line.StartsWith("| ---", StringComparison.Ordinal)) continue;
            var cells = line.Trim('|').Split('|', StringSplitOptions.TrimEntries);
            if (cells[0] is "Nummer" or "Datei") continue;
            if (cells.Length != Columns) throw new FormatException(line);
            if (Link().Match(cells[1]) is { Success: true } link) recordings.Add(new(link.Groups[1].Value, cells[2], link.Groups[2].Value));
            else recordings.AddRange(cells[0].Split(", ").Select((number, i) => new Recording(i == 0 ? cells[1] : "", cells[2], $"freesound.org/s/{int.Parse(number)}")));
        }
        return recordings;
    }

    [GeneratedRegex(@"^\[(.+)\]\(https://(.+?)\)")]
    private static partial Regex Link();
}
