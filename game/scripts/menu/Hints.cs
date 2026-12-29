using System.Text;
using Godot;

namespace Bounding.Game;

/// <summary>Short explanations that appear when the mouse rests on something.</summary>
public static class Hints
{
    private const int LettersPerLine = 46;

    /// <summary>
    /// Explains a control in a sentence or two. With a shortcut the key is named below, always the present one.
    /// Every button and slider should have one: <c>new ChoiceEntry(…).Explain("Was er tut.", Controls.Stop)</c>.
    /// </summary>
    public static T Explain<T>(this T control, string text, Shortcut? shortcut = null) where T : Control
    {
        control.TooltipText = Compose(text, shortcut);
        // The key and the language may have changed since.
        control.MouseEntered += () => control.TooltipText = Compose(text, shortcut);
        return control;
    }

    /// <summary>The explanation of a shortcut for a button that does the same.</summary>
    public static T Explain<T>(this T control, Shortcut shortcut) where T : Control => control.Explain(shortcut.Help, shortcut);

    public static string Compose(string text, Shortcut? shortcut = null) =>
        Wrap(Words.Of(text)) + (shortcut is null || shortcut.Key == Key.None ? "" : Words.Of($"\nTaste: {shortcut.KeyName}"));

    /// <summary>Gives the explanations the look of the menus. A theme of the window would not reach the overlay of the battle.</summary>
    public static void Style()
    {
        var theme = ThemeDB.GetDefaultTheme();
        theme.SetStylebox("panel", "TooltipPanel", new StyleBoxFlat
        {
            BgColor = new Color(MenuStyle.Night, 0.94f),
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 9,
            ContentMarginBottom = 10,
        });
        theme.SetFont("font", "TooltipLabel", MenuStyle.Regular);
        theme.SetFontSize("font_size", "TooltipLabel", 16);
        theme.SetColor("font_color", "TooltipLabel", MenuStyle.Light);
        theme.SetColor("font_shadow_color", "TooltipLabel", Colors.Transparent);
    }

    /// <summary>The engine shows an explanation in a single line unless it is broken up.</summary>
    private static string Wrap(string text)
    {
        var lines = new StringBuilder();
        var length = 0;
        foreach (var word in text.Split(' '))
        {
            if (length > 0 && length + 1 + word.Length > LettersPerLine)
            {
                lines.Append('\n');
                length = 0;
            }
            else if (length > 0)
            {
                lines.Append(' ');
                length++;
            }
            lines.Append(word);
            length += word.Length;
        }
        return lines.ToString();
    }
}
