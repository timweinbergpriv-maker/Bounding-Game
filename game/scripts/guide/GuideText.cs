using System.Text.RegularExpressions;

namespace Bounding.Game;

/// <summary>Puts the keys into the texts of a script, as the player has chosen them.</summary>
public static partial class GuideText
{
    /// <param name="mark">How a key is set, with {0} for its name.</param>
    public static string Fill(string text, string mark = "{0}") => KeyToken().Replace(text, token =>
        string.Format(null, mark, Controls.Find(token.Groups[1].Value) is { Key: not Godot.Key.None } shortcut
            ? shortcut.KeyName
            : $"(keine Taste für „{Controls.Find(token.Groups[1].Value)?.Label ?? token.Groups[1].Value}“)"));

    [GeneratedRegex(@"\{key:(\w+)\}")]
    private static partial Regex KeyToken();
}
