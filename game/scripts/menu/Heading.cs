using Godot;

namespace Bounding.Game;

/// <summary>Large condensed title with the alternating dashes below, exactly as wide as the word.</summary>
public partial class Heading(string text, int size, Color color) : Control
{
    private const float CapHeight = 0.7f;

    // The dashes stay clear of letters that reach below the line.
    private float DashGap => text.IndexOfAny(['g', 'j', 'p', 'q', 'y']) >= 0 ? 0.24f : 0.13f;
    private float TextWidth => MenuStyle.Display.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;

    public override Vector2 _GetMinimumSize() => new(TextWidth, size * (CapHeight + DashGap + 0.09f));

    public override void _Draw()
    {
        var baseline = size * CapHeight;
        DrawString(MenuStyle.Display, new Vector2(0, baseline), text, HorizontalAlignment.Left, -1, size, color);
        MenuStyle.DrawDashes(this, new Vector2(0, baseline + size * DashGap), TextWidth,
            drop: Mathf.Max(5, size * 0.064f), thickness: Mathf.Max(2.5f, size * 0.024f), color);
    }
}
