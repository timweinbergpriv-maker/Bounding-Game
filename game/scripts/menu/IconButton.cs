using System;
using Godot;

namespace Bounding.Game;

public enum Glyph
{
    Back,
    Settings,
    Leave,
    Report,
    Text,
    Sound,
    Muted,
}

/// <summary>A small button with a drawn sign on it and, if there is one, a word beside it.</summary>
public partial class IconButton : Button
{
    private const float Side = 12;
    private const float Sign = 22;

    private Glyph _glyph;
    private readonly string _word;
    private readonly Color _color;

    /// <param name="isBare">Without a plate, for a sign that goes with a line of text.</param>
    public IconButton(Glyph glyph, Action pressed, string word = "", bool isBare = true, float height = 40)
    {
        (_glyph, _word, _color) = (glyph, word, isBare && glyph != Glyph.Back ? MenuStyle.FaintLight : MenuStyle.Light);
        MenuStyle.Dress(this, 16, isBare ? ButtonLook.Line : ButtonLook.Plate);
        Text = "";
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        CustomMinimumSize = new Vector2(0, height);
        Pressed += pressed;
    }

    /// <summary>The sign, which may change with what the button does.</summary>
    public Glyph Glyph
    {
        get => _glyph;
        set
        {
            _glyph = value;
            QueueRedraw();
        }
    }

    private float WordWidth => _word.Length == 0 ? 0 : 9 + MenuStyle.Regular.GetStringSize(Words.Of(_word), fontSize: 16).X;

    public override void _Notification(int what)
    {
        // The word is as long as the language makes it.
        if (what == NotificationReady || what == NotificationTranslationChanged)
            CustomMinimumSize = CustomMinimumSize with { X = Sign + WordWidth + (CustomMinimumSize.Y < 30 ? 8 : 2 * Side) };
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
            case Glyph.Report:
                Stroke(new(19, 8.5f), new(14, 3.5f), new(5, 3.5f), new(5, 20.5f), new(19, 20.5f), new(19, 8.5f));
                Stroke(new(12, 10), new(12, 14.5f));
                Stroke(new(12, 16.6f), new(12, 18));
                break;
            case Glyph.Text:
                Stroke(new(6, 3.5f), new(18, 3.5f), new(18, 20.5f), new(6, 20.5f), new(6, 2.6f));
                foreach (var y in new[] { 8, 12 }) Stroke(new(9, y), new(15, y));
                Stroke(new(9, 16), new(13, 16));
                break;
            default:
                Stroke(new(4, 9.5f), new(4, 14.5f), new(7.5f, 14.5f), new(12, 18.5f), new(12, 5.5f), new(7.5f, 9.5f), new(3.1f, 9.5f));
                if (glyph == Glyph.Muted)
                {
                    Stroke(new(15.5f, 9), new(21, 15));
                    Stroke(new(21, 9), new(15.5f, 15));
                    break;
                }
                canvas.DrawArc(new(13.5f, 12), 4, -0.9f, 0.9f, 12, color, 1.9f, true);
                canvas.DrawArc(new(13.5f, 12), 7.5f, -0.9f, 0.9f, 16, color, 1.9f, true);
                break;
        }
        canvas.DrawSetTransform(Vector2.Zero);

        void Stroke(params Vector2[] points) => canvas.DrawPolyline(points, color, 1.9f, true);
    }
}
