using System.Text.RegularExpressions;

namespace Bounding.Game;

/// <summary>Puts the keys into the texts of a script, as the player has chosen them.</summary>
public static partial class GuideText
{
    /// <param name="mark">How a key is set, with {0} for its name.</param>
    public static string Fill(string text, string mark = "{0}") => KeyToken().Replace(Words.Of(text), token =>
        string.Format(null, mark, Words.Of(Controls.Find(token.Groups[1].Value)!.KeyName)));

    [GeneratedRegex(@"\{key:(\w+)\}")]
    private static partial Regex KeyToken();
}
