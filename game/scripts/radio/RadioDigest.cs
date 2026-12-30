using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;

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

    /// <summary>The same words within this time after the last go into the line that already has them.</summary>
    public const double SecondsToJoin = 30;

    /// <summary>A line that is said again after this time comes down to the latest ones. Before that it stays where it is being read.</summary>
    public const double SecondsBeforeMoving = 10;

    /// <summary>With so many unread lines of more weight nothing is added that nobody would miss.</summary>
    private const int LinesThatMatter = 2;

    private const double SecondsAtLeast = 3;

    private readonly List<RadioEntry> _entries = [];

    /// <summary>What is to be read now, the latest at the bottom.</summary>
    public IReadOnlyList<RadioEntry> Entries => _entries;

    /// <param name="squad">Whose words these are; null for somebody who is not on the map.</param>
    /// <param name="to">The squad that is spoken to; null for everyone.</param>
    /// <param name="news">What of the operation it tells, if it comes from there.</param>
    public void Add(double time, int? squad, string sender, int? to, string text, RadioWeight weight, NewsEvent? news = null)
    {
        if (weight != RadioWeight.Story && _entries.Find(entry => entry.Text == text && entry.To == to && entry.News?.Place == news?.Place
                && time - entry.Latest < SecondsToJoin) is { } same)
        {
            same.Join(time, squad, sender);
            if (time - same.Time < SecondsBeforeMoving) return;
            same.Time = time;
            _entries.Remove(same);
            _entries.Add(same);
            return;
        }

        // While there is enough to read that matters more, the rest is only in the way.
        if (weight == RadioWeight.Routine && _entries.Count(entry => RankOf(entry, time) > (int)RadioWeight.Routine) >= LinesThatMatter) return;
        if (_entries.Count >= MostLines)
        {
            // Whoever has been read makes room first, then whoever matters least, then the oldest.
            var least = _entries.MinBy(entry => (RankOf(entry, time), entry.Time))!;
            if (RankOf(least, time) > (int)weight) return;
            _entries.Remove(least);
        }
        _entries.Add(new RadioEntry(time, to, text, weight, squad, sender, news));
    }

    /// <summary>How long a line keeps its place against others that matter as much or less.</summary>
    public static double SecondsToRead(RadioWeight weight) => weight switch
    {
        RadioWeight.Routine => 4,
        RadioWeight.Normal => 7,
        RadioWeight.Urgent => 40,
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
public sealed class RadioEntry(double time, int? to, string text, RadioWeight weight, int? squad, string sender, NewsEvent? news = null)
{
    private readonly List<(int? Squad, string Name)> _senders = [(squad, sender)];

    /// <summary>When it was said, or said again after a while.</summary>
    public double Time { get; internal set; } = time;

    /// <summary>When somebody said it last.</summary>
    public double Latest { get; private set; } = time;

    public NewsEvent? News => news;
    public int? To => to;
    public string Text => text;
    public RadioWeight Weight => weight;

    /// <summary>Everyone once, in the order in which they reported.</summary>
    public IReadOnlyList<(int? Squad, string Name)> Senders => _senders;

    /// <summary>How often it was said. More than there are senders when one of them lost two men, for instance.</summary>
    public int Times { get; private set; } = 1;

    internal void Join(double now, int? squad, string sender)
    {
        Latest = now;
        Times++;
        if (!_senders.Contains((squad, sender))) _senders.Add((squad, sender));
    }
}
