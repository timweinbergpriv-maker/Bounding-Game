using System;
using Godot;

namespace Bounding.Game;

/// <summary>Colours, fonts, plates and the dash sign that all menus and the overlay of the battle share.</summary>
public static class MenuStyle
{
    public static readonly Color Light = new("eceee9");
    public static readonly Color FaintLight = new("b1b6b0");
    public static readonly Color Night = new("0e1112");
    public static readonly Color Alarm = new("ff8a76");

    /// <summary>Marks what is chosen and what comes next. Nothing else has this colour.</summary>
    public static readonly Color Amber = new("e8a92f");
    public static readonly Color OnAmber = new("17120a");

    /// <summary>The ground of everything that lies on the picture.</summary>
    public static readonly Color Panel = new(0.055f, 0.065f, 0.07f, 0.87f);
    public static readonly Color Row = new(1, 1, 1, 0.055f);
    public static readonly Color Line = new(1, 1, 1, 0.16f);

    /// <summary>For the map of a match, which is a drawing on paper.</summary>
    public static readonly Color Ink = new("171a16");
    public static readonly Color FaintInk = new("4d5049");
    public static readonly Color Paper = new("eee9de");
    /// <summary>For warnings on paper. The enemy has a colour of its own in <see cref="SideColors"/>.</summary>
    public static readonly Color AlarmInk = new("a5342c");

    private static readonly FontFile _fallback = GD.Load<FontFile>("res://ui/fonts/SofiaSans.ttf");
    public static readonly Font Regular = Barlow("Medium");
    public static readonly Font Bold = Barlow("Bold");

    /// <summary>For words in capitals, which need a little more air between the letters.</summary>
    public static readonly Font Caps = Barlow("SemiBold", spacing: 1);
    public static readonly Font Display = new FontVariation
    {
        BaseFont = GD.Load<FontFile>("res://ui/fonts/SofiaSansExtraCondensed.ttf"),
        VariationOpentype = new Godot.Collections.Dictionary { [TextServerManager.GetPrimaryInterface().NameToTag("wght")] = 800 },
    };

    private const int Dashes = 8;

    /// <summary>Two teams that advance by turns: dashes that alternate between two rows.</summary>
    public static void DrawDashes(CanvasItem canvas, Vector2 position, float width, float drop, float thickness, Color color, int dashes = Dashes)
    {
        var step = width / dashes;
        for (var i = 0; i < dashes; i++)
        {
            var corner = position + new Vector2(i * step, i % 2 == 0 ? 0 : drop);
            canvas.DrawRect(new Rect2(corner, step - Mathf.Max(2, step * 0.06f), thickness), color);
        }
    }

    public static Label Text(string text, int size, Color color) => new()
    {
        Text = text,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        LabelSettings = new LabelSettings { Font = Regular, FontSize = size, FontColor = color },
    };

    /// <summary>A small heading in capitals above what belongs together.</summary>
    public static Label Caption(string text, int size = 14, Color? color = null)
    {
        var label = Text(text, size, color ?? FaintLight);
        label.LabelSettings.Font = Caps;
        label.Uppercase = true;
        return label;
    }

    /// <summary>Light text with a soft dark edge, readable on top of the battlefield.</summary>
    public static Label BattleText(string text, int size, Color color, bool bold = false)
    {
        var label = Text(text, size, color);
        label.LabelSettings.Font = bold ? Bold : Regular;
        label.LabelSettings.OutlineSize = 4;
        label.LabelSettings.OutlineColor = new Color(Night, 0.4f);
        return label;
    }

    /// <summary>A line of text that shows a place when it is clicked.</summary>
    public static void OnClick(this Label label, Action act)
    {
        label.MouseFilter = Control.MouseFilterEnum.Stop;
        label.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        label.TooltipText = Hints.Compose("Klicken zeigt dir die Stelle.");
        label.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            label.AcceptEvent();
            act();
        };
    }

    /// <summary>
    /// A colour that fades away and keeps text readable without a box. The direction runs
    /// between two corners of the rectangle, given as 0 to 1.
    /// </summary>
    public static TextureRect Fade(Color color, float[] offsets, float[] alphas, Vector2 from, Vector2 to, bool radial = false) => new()
    {
        Texture = new GradientTexture2D
        {
            Gradient = new Gradient { Offsets = offsets, Colors = Array.ConvertAll(alphas, alpha => new Color(color, alpha)) },
            Width = 256,
            Height = 256,
            Fill = radial ? GradientTexture2D.FillEnum.Radial : GradientTexture2D.FillEnum.Linear,
            FillFrom = from,
            FillTo = to,
        },
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>A flat rectangle, with a border if there is a colour for it.</summary>
    public static StyleBoxFlat Plate(Color ground, Color? border = null, float across = 0, float down = 0)
    {
        var plate = new StyleBoxFlat
        {
            BgColor = ground, ContentMarginLeft = across, ContentMarginRight = across, ContentMarginTop = down, ContentMarginBottom = down,
        };
        if (border is not { } line) return plate;
        plate.BorderColor = line;
        plate.SetBorderWidthAll(1);
        return plate;
    }

    /// <summary>A thin line between two things.</summary>
    public static ColorRect Rule() => new() { Color = Line, CustomMinimumSize = new Vector2(1, 1), MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>Gives a button its plate and the colours of its text.</summary>
    /// <param name="isChosen">Whether it is the open one or the one that applies.</param>
    public static void Dress(Button button, int size, ButtonLook look, bool isChosen = false, float? across = null, float? down = null)
    {
        var (sides, ends) = (across ?? Mathf.Round(size * 0.8f), down ?? Mathf.Round(size * 0.32f));
        var isAmber = look == ButtonLook.Main || (look != ButtonLook.Line && isChosen);
        var ground = isAmber ? Amber : look switch
        {
            ButtonLook.Plate => Panel,
            ButtonLook.Segment => new Color(Night, 0.6f),
            _ => isChosen ? new Color(Amber, 0.15f) : Colors.Transparent,
        };
        Color? border = look == ButtonLook.Plate && !isAmber ? Line : null;
        var bright = isAmber ? Amber.Lightened(0.2f) : isChosen ? new Color(Amber, 0.22f) : look == ButtonLook.Plate ? new Color(0.17f, 0.19f, 0.2f, 0.92f) : new Color(1, 1, 1, 0.12f);
        foreach (var (state, color) in new[] { ("normal", ground), ("hover", bright), ("pressed", bright), ("hover_pressed", bright), ("disabled", new Color(ground, ground.A * 0.5f)) })
        {
            var plate = Plate(color, border, sides, ends);
            if (look == ButtonLook.Line && isChosen) (plate.BorderColor, plate.BorderWidthLeft) = (Amber, 3);
            button.AddThemeStyleboxOverride(state, plate);
        }
        var focus = Plate(Colors.Transparent, isAmber ? Light : Amber);
        focus.DrawCenter = false;
        button.AddThemeStyleboxOverride("focus", focus);
        var text = isAmber ? OnAmber : Light;
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(state, text);
        button.AddThemeColorOverride("font_disabled_color", new Color(text, 0.45f));
        button.AddThemeFontOverride("font", isAmber || isChosen ? Bold : Regular);
        button.AddThemeFontSizeOverride("font_size", size);
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
    }

    /// <summary>A line to write in.</summary>
    public static void Dress(LineEdit field, int size)
    {
        foreach (var state in new[] { "normal", "focus", "read_only" })
            field.AddThemeStyleboxOverride(state, Plate(new Color(Night, 0.6f), state == "focus" ? Amber : new Color(Light, 0.35f), size * 0.6f, size * 0.3f));
        foreach (var part in new[] { "font_color", "caret_color", "font_selected_color" }) field.AddThemeColorOverride(part, Light);
        field.AddThemeColorOverride("selection_color", new Color(Amber, 0.35f));
        field.AddThemeColorOverride("font_placeholder_color", new Color(Light, 0.5f));
        field.AddThemeFontOverride("font", Regular);
        field.AddThemeFontSizeOverride("font_size", size);
    }

    /// <summary>A scroll bar that is only a thin grip.</summary>
    public static void MakePlain(ScrollBar bar)
    {
        bar.AddThemeStyleboxOverride("scroll", new StyleBoxEmpty { ContentMarginLeft = 2, ContentMarginRight = 2 });
        bar.AddThemeStyleboxOverride("scroll_focus", new StyleBoxEmpty());
        foreach (var (state, alpha) in new[] { ("grabber", 0.35f), ("grabber_highlight", 0.6f), ("grabber_pressed", 0.8f) })
            bar.AddThemeStyleboxOverride(state, new StyleBoxFlat { BgColor = new Color(Light, alpha) });
    }

    private static FontVariation Barlow(string weight, int spacing = 0) => new()
    {
        BaseFont = GD.Load<FontFile>($"res://ui/fonts/BarlowSemiCondensed-{weight}.ttf"),
        SpacingGlyph = spacing,
        // For the few signs that Barlow does not have.
        Fallbacks = [_fallback],
    };
}
