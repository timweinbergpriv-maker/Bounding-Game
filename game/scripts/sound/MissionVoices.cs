using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The recordings of what is said in the campaign, each in the folder of its speaker. They are found by the words themselves:
/// a line whose text has changed since is only read, and never says something else than what is written.
/// </summary>
public static class MissionVoices
{
    private const string Folder = "res://audio/campaign/de";

    /// <summary>Speaks for whoever leads a squad after its first leader is out.</summary>
    private const string Successor = "nachfolger";

    private const int ReadableLength = 48;

    /// <summary>What is said over the radio, already sounding like it.</summary>
    public static AudioStream? OverRadio(string speaker, string text) => Load("funk", Slug(speaker), text) ?? Load("funk", Successor, text);

    /// <summary>What is said face to face. A line that was put together may have a recording for each of its sentences. Empty when something is missing.</summary>
    public static IReadOnlyList<AudioStream> FaceToFace(string speaker, string text)
    {
        // The rank is part of the title of a briefing, but not of the person.
        var name = Slug(speaker[(speaker.LastIndexOf(' ') + 1)..]);
        if (Load("gespraech", name, text) is { } whole) return [whole];
        var sentences = text.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(sentence => Load("gespraech", name, sentence + ".")).ToList();
        return sentences.Contains(null) ? [] : [.. sentences.OfType<AudioStream>()];
    }

    private static AudioStream? Load(string kind, string speaker, string text)
    {
        var path = $"{Folder}/{kind}/{speaker}/{FileOf(text)}.ogg";
        return ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;
    }

    /// <summary>Has to match name_of in tools/audio/build_campaign.py.</summary>
    private static string FileOf(string text)
    {
        var hash = 2166136261u;
        foreach (var part in Encoding.UTF8.GetBytes(text)) hash = unchecked((hash ^ part) * 16777619u);
        var readable = Slug(text);
        return $"{readable[..Math.Min(ReadableLength, readable.Length)].Trim('_')}_{hash:x8}";
    }

    private static string Slug(string text)
    {
        var slug = new StringBuilder();
        foreach (var sign in text.ToLowerInvariant())
        {
            var plain = sign switch { 'ä' => "ae", 'ö' => "oe", 'ü' => "ue", 'ß' => "ss", _ => char.IsAsciiLetterOrDigit(sign) ? sign.ToString() : "_" };
            if (plain != "_" || (slug.Length > 0 && slug[^1] != '_')) slug.Append(plain);
        }
        return slug.ToString().Trim('_');
    }
}
