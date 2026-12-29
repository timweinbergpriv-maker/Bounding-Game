using Godot;

namespace Bounding.Game;

/// <summary>Large condensed title with the alternating dashes below, exactly as wide as the word.</summary>
public partial class Heading(string text, int size, Color color) : Control
{
    private const float CapHeight = 0.7f;

    /// <summary>In the language of the player, which may change while the title stands there.</summary>
    private string Title => Words.Of(text);

    // The dashes stay clear of letters that reach below the line.
    private float DashGap => Title.IndexOfAny(['g', 'j', 'p', 'q', 'y']) >= 0 ? 0.24f : 0.13f;
    private float TextWidth => MenuStyle.Display.GetStringSize(Title, HorizontalAlignment.Left, -1, size).X;

    private float _outline;

    /// <summary>How strong the dark rim is that keeps a light title readable on paper, from 0 to 1.</summary>
    public float Outline
    {
        get => _outline;
        set
        {
            if (_outline == value) return;
            _outline = value;
            QueueRedraw();
        }
    }

    public override Vector2 _GetMinimumSize() => new(TextWidth, size * (CapHeight + DashGap + 0.09f));

    public override void _Draw()
    {
        var baseline = size * CapHeight;
        var dashes = new Vector2(0, baseline + size * DashGap);
        var (drop, thickness) = (Mathf.Max(5, size * 0.064f), Mathf.Max(2.5f, size * 0.024f));
        if (_outline > 0)
        {
            var rim = new Color(MenuStyle.Night, _outline);
            DrawStringOutline(MenuStyle.Display, new Vector2(0, baseline), Title, HorizontalAlignment.Left, -1, size, 10, rim);
            MenuStyle.DrawDashes(this, dashes - new Vector2(2.5f, 2.5f), TextWidth + 5, drop, thickness + 5, rim);
        }
        DrawString(MenuStyle.Display, new Vector2(0, baseline), Title, HorizontalAlignment.Left, -1, size, color);
        MenuStyle.DrawDashes(this, dashes, TextWidth, drop, thickness, color);
    }
}
