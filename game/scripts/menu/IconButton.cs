using System;
using Godot;

namespace Bounding.Game;

public enum Glyph
{
    Back,
    Settings,
    Leave,
}

/// <summary>A small button with a drawn sign on it and, if there is one, a word beside it.</summary>
public partial class IconButton : Button
{
    private const float Side = 12;
    private const float Sign = 22;

    private readonly Glyph _glyph;
    private readonly string _word;
    private readonly Color _color;

    /// <param name="isBare">Without a plate, for a sign that goes with a line of text.</param>
    public IconButton(Glyph glyph, Action pressed, string word = "", bool isBare = true)
    {
        (_glyph, _word, _color) = (glyph, word, isBare && glyph != Glyph.Back ? MenuStyle.FaintLight : MenuStyle.Light);
        MenuStyle.Dress(this, 16, isBare ? ButtonLook.Line : ButtonLook.Plate);
        Text = "";
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        CustomMinimumSize = new Vector2(0, 40);
        Pressed += pressed;
    }

    private float WordWidth => _word.Length == 0 ? 0 : 9 + MenuStyle.Regular.GetStringSize(Words.Of(_word), fontSize: 16).X;

    public override void _Notification(int what)
    {
        // The word is as long as the language makes it.
        if (what == NotificationReady || what == NotificationTranslationChanged)
            CustomMinimumSize = CustomMinimumSize with { X = Sign + WordWidth + 2 * Side };
    }

    public override void _Draw()
    {
        var color = IsHovered() ? MenuStyle.Light : _color;
        var corner = new Vector2((Size.X - Sign - WordWidth) / 2, (Size.Y - Sign) / 2);
        DrawIcon(this, _glyph, corner, Sign, color);
        if (_word.Length > 0) DrawString(MenuStyle.Regular, new Vector2(corner.X + Sign + 9, Size.Y / 2 + 5.5f), Words.Of(_word), fontSize: 16, modulate: color);
    }

    /// <summary>All signs are strokes of the same width in a square of 24 units.</summary>
    private static void DrawIcon(CanvasItem canvas, Glyph glyph, Vector2 corner, float size, Color color)
    {
        canvas.DrawSetTransform(corner, 0, Vector2.One * size / 24);
        switch (glyph)
        {
            case Glyph.Back:
                Stroke(new(15, 4.5f), new(7.5f, 12), new(15, 19.5f));
                break;
            case Glyph.Settings:
                canvas.DrawArc(new(12, 12), 6.2f, 0, Mathf.Tau, 32, color, 1.9f, true);
                canvas.DrawArc(new(12, 12), 2.4f, 0, Mathf.Tau, 24, color, 1.9f, true);
                for (var i = 0; i < 8; i++)
                {
                    var way = Vector2.Right.Rotated(Mathf.Tau * i / 8);
                    canvas.DrawLine(new Vector2(12, 12) + way * 6.5f, new Vector2(12, 12) + way * 9.8f, color, 2.6f, true);
                }
                break;
            case Glyph.Leave:
                Stroke(new(10, 4), new(4.5f, 4), new(4.5f, 20), new(10, 20));
                Stroke(new(10, 12), new(20, 12));
                Stroke(new(16, 7.5f), new(20.5f, 12), new(16, 16.5f));
                break;
        }
        canvas.DrawSetTransform(Vector2.Zero);

        void Stroke(params Vector2[] points) => canvas.DrawPolyline(points, color, 1.9f, true);
    }
}
