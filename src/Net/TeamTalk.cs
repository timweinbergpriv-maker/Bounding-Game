using System.Numerics;
using System.Text;

namespace Bounding.Net;

/// <summary>Someone in a network match: the side he leads, his seat on it and the name he chose.</summary>
/// <param name="Seat">0 for the first on his side, 1 for the one who leads it with him.</param>
/// <param name="Name">May be empty. Whoever shows it then says something like "player 2" instead.</param>
public sealed record Member(int Side, int Seat, string Name)
{
    public const int LongestName = 16;

    /// <summary>True for who set up the match.</summary>
    public bool IsHost => Side == 0 && Seat == 0;

    /// <summary>A name as it may be shown to others: one short line.</summary>
    public static string Clean(string? name) => Talk.Clean(name, LongestName);
}

/// <summary>A line someone wrote to the others.</summary>
/// <param name="IsToAll">False for a line that only his own side reads.</param>
public sealed record Talk(Member From, bool IsToAll, string Text)
{
    public const int LongestText = 160;

    /// <summary>What someone typed, as one line without anything that is no letter, and not longer than allowed.</summary>
    public static string Clean(string? text, int longest = LongestText)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var line = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            // Line breaks and other control characters would let a line pass for several, or for something else.
            line.Append(Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.Surrogate
                or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator ? " " : rune.ToString());
        }
        var clean = string.Join(' ', line.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length <= longest) return clean;
        // Not through the middle of a character that takes two places.
        var cut = char.IsHighSurrogate(clean[longest - 1]) ? longest - 1 : longest;
        return clean[..cut].TrimEnd();
    }
}

/// <summary>
/// What the people in a network match say to each other besides the match itself: who they are, lines
/// of text, and a place on the map they point out to who leads their side with them. None of it
/// changes the match.
/// </summary>
public interface ITeamTalk
{
    /// <summary>This player.</summary>
    Member Self { get; }

    /// <summary>Everyone in the match just now, this player included.</summary>
    IReadOnlyList<Member> Members { get; }

    /// <summary>The lines this player could read so far, the oldest first. Only the newest are kept.</summary>
    IReadOnlyList<Talk> Lines { get; }

    /// <summary>Writes a line to everyone, or only to the own side.</summary>
    void Say(string text, bool toAll);

    /// <summary>Points out a place on the map to the own side.</summary>
    void Point(Vector2 place);

    /// <summary>A line has arrived that this player may read, his own included.</summary>
    event Action<Talk>? Said;

    /// <summary>Someone of the own side has pointed out a place, this player included.</summary>
    event Action<Member, Vector2>? Pointed;
}

/// <summary>The lines a player could read, and how they travel.</summary>
internal sealed class TalkLog
{
    private const int MostKept = 50;
    private readonly List<Talk> _lines = [];

    public IReadOnlyList<Talk> Lines => _lines;

    public void Add(Talk talk)
    {
        if (_lines.Count == MostKept) _lines.RemoveAt(0);
        _lines.Add(talk);
    }

    public static void WriteSay(ByteWriter writer, string text, bool toAll)
    {
        writer.Byte((byte)MessageType.Say);
        writer.Flag(toAll);
        writer.Text(text);
    }

    public static void WritePoint(ByteWriter writer, Vector2 place)
    {
        writer.Byte((byte)MessageType.Point);
        WritePlace(writer, place);
    }

    public static void Write(ByteWriter writer, Talk talk)
    {
        writer.Byte((byte)MessageType.Said);
        writer.Byte((byte)talk.From.Side);
        writer.Byte((byte)talk.From.Seat);
        writer.Text(talk.From.Name);
        writer.Flag(talk.IsToAll);
        writer.Text(talk.Text);
    }

    public static void Write(ByteWriter writer, Member from, Vector2 place)
    {
        writer.Byte((byte)MessageType.Pointed);
        writer.Byte((byte)from.Side);
        writer.Byte((byte)from.Seat);
        writer.Text(from.Name);
        WritePlace(writer, place);
    }

    public static Member ReadMember(ref ByteReader reader) => new(reader.Byte(), reader.Byte(), Member.Clean(reader.Text(4 * Member.LongestName)));

    public static string ReadText(ref ByteReader reader) => Talk.Clean(reader.Text(4 * Talk.LongestText));

    /// <summary>A place on the map, to the centimetre.</summary>
    public static Vector2 ReadPlace(ref ByteReader reader) => new(reader.Int() / 100f, reader.Int() / 100f);

    /// <summary>Whether a place can be pointed out at all. What is no number, or far from any map, is not passed on.</summary>
    public static bool IsPlace(Vector2 place) => float.IsFinite(place.X) && float.IsFinite(place.Y) && MathF.Abs(place.X) < 100_000 && MathF.Abs(place.Y) < 100_000;

    private static void WritePlace(ByteWriter writer, Vector2 place)
    {
        writer.Int((int)MathF.Round(place.X * 100));
        writer.Int((int)MathF.Round(place.Y * 100));
    }
}
