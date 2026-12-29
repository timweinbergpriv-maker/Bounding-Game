using System.Net;
using System.Text.RegularExpressions;

namespace Bounding.Net;

/// <summary>Takes out of a text what tells who the player is, before the player passes it on.</summary>
public static partial class Discretion
{
    /// <summary>Hides the user's folder and name and every address of a computer.</summary>
    public static string Hide(string text, string home, string user)
    {
        if (home.Length > 3)
        {
            text = text.Replace(home, "~", StringComparison.OrdinalIgnoreCase);
            text = text.Replace(home.Replace('\\', '/'), "~", StringComparison.OrdinalIgnoreCase);
            // As it stands in quoted text.
            text = text.Replace(home.Replace("\\", "\\\\"), "~", StringComparison.OrdinalIgnoreCase);
        }
        // Shorter names are parts of too many words.
        if (user.Length > 2) text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(user)}(?!\w)", "<Name>", RegexOptions.IgnoreCase);
        text = FourNumbers().Replace(text, match => IPAddress.TryParse(match.Value, out _) ? "<Adresse>" : match.Value);
        return ManyColons().Replace(text, match => IPAddress.TryParse(match.Value, out _) ? "<Adresse>" : match.Value);
    }

    [GeneratedRegex(@"(?<![\w.])\d{1,3}(\.\d{1,3}){3}(?![\w.]*\d)")]
    private static partial Regex FourNumbers();

    [GeneratedRegex(@"(?<![\w:])[0-9a-fA-F]{0,4}(:[0-9a-fA-F]{0,4}){2,7}(?![\w:])")]
    private static partial Regex ManyColons();
}
