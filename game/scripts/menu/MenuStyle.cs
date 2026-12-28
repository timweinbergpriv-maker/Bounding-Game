using Godot;

namespace Bounding.Game;

/// <summary>Colours, fonts and the dash sign that all menus share.</summary>
public static class MenuStyle
{
    public static readonly Color Ink = new("171a16");
    public static readonly Color FaintInk = new("4d5049");
    public static readonly Color Paper = new("eee9de");
    public static readonly Color Light = new("ffffff");
    public static readonly Color FaintLight = new("d9dbd2");
    public static readonly Color Night = new("0f120d");

    public static readonly Font Regular = Weight("res://ui/fonts/SofiaSans.ttf", 400);
    public static readonly Font Bold = Weight("res://ui/fonts/SofiaSans.ttf", 750);
    public static readonly Font Display = Weight("res://ui/fonts/SofiaSansExtraCondensed.ttf", 800);

    private const int Dashes = 8;

    /// <summary>Two teams that advance by turns: dashes that alternate between two rows.</summary>
    public static void DrawDashes(CanvasItem canvas, Vector2 position, float width, float drop, float thickness, Color color)
    {
        var step = width / Dashes;
        for (var i = 0; i < Dashes; i++)
        {
            var corner = position + new Vector2(i * step, i % 2 == 0 ? 0 : drop);
            canvas.DrawRect(new Rect2(corner, step - Mathf.Max(2, step * 0.06f), thickness), color);
        }
    }

    public static Label Text(string text, int size, Color color) => new()
    {
        Text = text,
        LabelSettings = new LabelSettings { Font = Regular, FontSize = size, FontColor = color },
    };

    /// <summary>A button that is only text, without any box around it.</summary>
    public static void MakePlain(Button button, int size, Color color, Color faint, int marginBelow, int marginAbove = 0)
    {
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            button.AddThemeStyleboxOverride(state, new StyleBoxEmpty { ContentMarginTop = marginAbove, ContentMarginBottom = marginBelow });
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(state, color);
        button.AddThemeColorOverride("font_disabled_color", faint);
        button.AddThemeFontOverride("font", Regular);
        button.AddThemeFontSizeOverride("font_size", size);
        button.Alignment = HorizontalAlignment.Left;
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
    }

    private static FontVariation Weight(string path, int weight) => new()
    {
        BaseFont = GD.Load<FontFile>(path),
        VariationOpentype = new Godot.Collections.Dictionary
        {
            [TextServerManager.GetPrimaryInterface().NameToTag("wght")] = weight,
        },
    };
}
