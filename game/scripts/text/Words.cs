using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bounding.Game;

/// <summary>
/// The language of the game. All texts stand in the code in German, and the German text is the key
/// under which a translation is found. What has no translation yet stays German.
/// <para>
/// A plain text needs nothing: labels, buttons and explanations look it up by themselves. A text that is
/// put together goes through <see cref="Of(Phrase)"/>, one that is drawn by hand through <see cref="Of(string)"/>.
/// </para>
/// </summary>
/// <remarks>Free of the engine, so that the tests can use it.</remarks>
public static partial class Words
{
    /// <summary>How many letters a composed text needs besides its gaps before it is recognised by them.</summary>
    private const int LeastLetters = 4;
    private const int MostRemembered = 2000;

    private static IReadOnlyDictionary<string, string> _texts = new Dictionary<string, string>();
    private static (Regex German, string Translation)[] _patterns = [];
    private static readonly ConcurrentDictionary<string, string?> Remembered = new();

    /// <summary>Hears of every text that has no translation, once each, to find what has been forgotten.</summary>
    public static Action<string>? Unknown { get; set; }

    /// <summary>How numbers and dates are written.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.CurrentCulture;

    /// <summary>Whether the texts stay as they stand in the code.</summary>
    public static bool IsGerman => _texts.Count == 0;

    /// <summary>Goes back to the language of the code.</summary>
    public static void UseGerman() => Use(new Dictionary<string, string>(), CultureInfo.CurrentCulture);

    /// <param name="texts">The translations by their German text. Gaps stand in both as {0}, {1} and so on.</param>
    public static void Use(IReadOnlyDictionary<string, string> texts, CultureInfo culture)
    {
        _texts = texts.Where(text => text.Value.Length > 0).ToDictionary(text => text.Key, text => text.Value);
        // The more a text says besides its gaps, the surer it is the one that is meant.
        _patterns = [.. _texts.Where(text => Gap().IsMatch(text.Key) && Letters(text.Key) >= LeastLetters)
            .OrderByDescending(text => Letters(text.Key)).Select(text => (PatternOf(text.Key), text.Value))];
        Culture = culture;
        Remembered.Clear();
    }

    public static Dictionary<string, string> Read(string json) => JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];

    /// <summary>The text in the language of the player. Unknown texts, such as names, come back unchanged.</summary>
    public static string Of(string german) => Find(german) ?? german;

    /// <summary>
    /// A text with gaps: <c>Words.Of($"{men} von {all} einsatzfähig")</c>. The translation may order the gaps
    /// as it likes. German words in the gaps are translated too.
    /// </summary>
    public static string Of(Phrase phrase)
    {
        var values = phrase.Values.Select(value => value.IsText ? Of(value.Text) : value.Text).ToArray();
        var key = phrase.Key;
        var core = key.Trim();
        var isKnown = _texts.TryGetValue(core, out var translation);
        if (!isKnown && !IsGerman && Remembered.TryAdd(core, null)) Unknown?.Invoke(core);
        return Fill(isKnown ? key.Replace(core, translation) : key, values);
    }

    /// <summary>
    /// Puts a German text together that is kept and only translated where it is shown, such as the name of a
    /// setting. Shown texts use <see cref="Of(Phrase)"/>.
    /// </summary>
    public static string Later(Phrase phrase) => Fill(phrase.Key, [.. phrase.Values.Select(value => value.Text)]);

    /// <summary>The translation, or null when there is none.</summary>
    public static string? Find(string german)
    {
        if (IsGerman || german.Length == 0) return null;
        if (_texts.TryGetValue(german, out var translation)) return translation;
        if (Remembered.TryGetValue(german, out var known)) return known;
        if (Remembered.Count >= MostRemembered) Remembered.Clear();
        var found = Search(german);
        if (found is null) Unknown?.Invoke(german);
        return Remembered[german] = found;
    }

    private static string? Search(string german)
    {
        var core = german.Trim();
        if (core.Length == 0) return null;
        if (core.Length < german.Length)
        {
            var start = german.IndexOf(core, StringComparison.Ordinal);
            return Find(core) is { } inner ? german[..start] + inner + german[(start + core.Length)..] : null;
        }
        // On the radio a single word may be a sentence of its own.
        if (german[^1] == '.' && _texts.TryGetValue(german[..^1], out var word)) return word + ".";
        // What the simulation puts together arrives as a whole: a radio message is a row of sentences, others have gaps.
        foreach (var (pattern, translation) in _patterns)
            if (pattern.Match(german) is { Success: true } match)
                return Fill(translation, [.. pattern.GetGroupNumbers().Skip(1).Select(number => Of(match.Groups[number].Value))]);
        var sentences = BetweenSentences().Split(german);
        if (sentences.Length < 2) return null;
        var found = sentences.Select(Find).ToArray();
        return found.All(sentence => sentence is null) ? null : string.Join(' ', found.Select((sentence, i) => sentence ?? sentences[i]));
    }

    private static string Fill(string pattern, string[] values) => Gap().Replace(pattern, gap =>
        int.Parse(gap.Groups[1].ValueSpan, CultureInfo.InvariantCulture) is var number && number < values.Length ? values[number] : gap.Value);

    private static Regex PatternOf(string key)
    {
        var pattern = new StringBuilder("^");
        var end = 0;
        foreach (Match gap in Gap().Matches(key))
        {
            pattern.Append(Regex.Escape(key[end..gap.Index])).Append($"(?<g{gap.Groups[1].Value}>.+?)");
            end = gap.Index + gap.Length;
        }
        return new Regex(pattern.Append(Regex.Escape(key[end..])).Append('$').ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant);
    }

    private static int Letters(string key) => key.Count(char.IsLetter);

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Gap();

    [GeneratedRegex(@"(?<=[.!?]) (?=\p{Lu})")]
    private static partial Regex BetweenSentences();
}

/// <summary>A text with gaps, taken apart by the compiler: <c>$"{men} von {all}"</c> has the key "{0} von {1}".</summary>
[System.Runtime.CompilerServices.InterpolatedStringHandler]
public readonly struct Phrase
{
    private readonly StringBuilder _key;

    public Phrase(int literalLength, int formattedCount)
    {
        _key = new StringBuilder(literalLength + 3 * formattedCount);
        Values = new List<(string, bool)>(formattedCount);
    }

    public string Key => _key.ToString();
    internal List<(string Text, bool IsText)> Values { get; }

    public void AppendLiteral(string text) => _key.Append(text);

    public void AppendFormatted(string? text) => Add(text ?? "", isText: true);

    public void AppendFormatted<T>(T value, string? format = null) => Add(
        value is IFormattable number ? number.ToString(format, Words.Culture) : value?.ToString() ?? "", isText: false);

    private void Add(string text, bool isText)
    {
        _key.Append('{').Append(Values.Count).Append('}');
        Values.Add((text, isText));
    }
}
