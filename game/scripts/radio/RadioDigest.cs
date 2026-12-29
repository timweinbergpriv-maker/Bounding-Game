using System;
using System.Collections.Generic;
using System.Linq;

namespace Bounding.Game;

/// <summary>
/// Chooses what stands in the radio log. With few squads that is simply the latest. With many of them
/// more comes in than anyone can read, so the same words of several squads share a line, what matters
/// stands longer, and what does not gives way first.
/// </summary>
/// <remarks>Free of the engine, so that the tests can use it. All times are in seconds of the battle.</remarks>
public sealed class RadioDigest
{
    public const int MostLines = 6;

    /// <summary>The same words within this time after the first go into the line that already has them.</summary>
    public const double SecondsToJoin = 15;

    private const double SecondsAtLeast = 3;

    private readonly List<RadioEntry> _entries = [];

    /// <summary>What is to be read now, the latest at the bottom.</summary>
    public IReadOnlyList<RadioEntry> Entries => _entries;

    /// <param name="squad">Whose words these are; null for somebody who is not on the map.</param>
    /// <param name="to">The squad that is spoken to; null for everyone.</param>
    public void Add(double time, int? squad, string sender, int? to, string text, RadioWeight weight)
    {
        if (weight != RadioWeight.Story && _entries.Find(entry => entry.Text == text && entry.To == to && time - entry.Time < SecondsToJoin) is { } same)
        {
            same.Join(squad, sender);
            return;
        }

        if (_entries.Count >= MostLines)
        {
            // Whoever has been read makes room first, then whoever matters least, then the oldest.
            var least = _entries.MinBy(entry => (RankOf(entry, time), entry.Time))!;
            if (RankOf(least, time) > (int)weight) return;
            _entries.Remove(least);
        }
        _entries.Add(new RadioEntry(time, to, text, weight, squad, sender));
    }

    /// <summary>How long a line keeps its place against others that matter as much or less.</summary>
    public static double SecondsToRead(RadioWeight weight) => weight switch
    {
        RadioWeight.Routine => 4,
        RadioWeight.Normal => 7,
        _ => 12,
    };

    private static int RankOf(RadioEntry entry, double time)
    {
        var age = time - entry.Time;
        if (age >= SecondsToRead(entry.Weight)) return -1;
        // A line that is gone before it can be read is only a flicker, whatever it says.
        return age < SecondsAtLeast ? Math.Max((int)entry.Weight, (int)RadioWeight.Grave) : (int)entry.Weight;
    }
}

/// <summary>A line of the radio log: words, and everyone who said them.</summary>
public sealed class RadioEntry(double time, int? to, string text, RadioWeight weight, int? squad, string sender)
{
    private readonly List<(int? Squad, string Name)> _senders = [(squad, sender)];

    public double Time => time;
    public int? To => to;
    public string Text => text;
    public RadioWeight Weight => weight;

    /// <summary>Everyone once, in the order in which they reported.</summary>
    public IReadOnlyList<(int? Squad, string Name)> Senders => _senders;

    /// <summary>How often it was said. More than there are senders when one of them lost two men, for instance.</summary>
    public int Times { get; private set; } = 1;

    internal void Join(int? squad, string sender)
    {
        Times++;
        if (!_senders.Contains((squad, sender))) _senders.Add((squad, sender));
    }
}
