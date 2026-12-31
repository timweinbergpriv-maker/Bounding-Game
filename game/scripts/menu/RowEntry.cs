using System;
using Godot;

namespace Bounding.Game;

/// <summary>A whole row that can be clicked: a title and, beside it, whatever else there is to say or do about it.</summary>
public partial class RowEntry : Button
{
    private const float Side = 18;

    // Translated even when the title is a name that must stay as it is.
    private readonly HBoxContainer _content = new() { MouseFilter = MouseFilterEnum.Ignore, AutoTranslateMode = AutoTranslateModeEnum.Always };

    /// <param name="pressed">Null for a row that is only there to be seen.</param>
    /// <param name="titleWidth">How far to the right the rest of the row begins.</param>
    public RowEntry(string title, Action? pressed, float titleWidth, float height = 54, int size = 20)
    {
        Text = title;
        Alignment = HorizontalAlignment.Left;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        CustomMinimumSize = new Vector2(0, height);
        MenuStyle.Dress(this, size, ButtonLook.Line, across: Side);
        AddThemeFontOverride("font", MenuStyle.Bold);
        AddThemeStyleboxOverride("normal", MenuStyle.Plate(MenuStyle.Row, across: Side));
        AddThemeStyleboxOverride("disabled", MenuStyle.Plate(new Color(MenuStyle.Row, 0.03f), across: Side));
        AddChild(_content);
        _content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        (_content.OffsetLeft, _content.OffsetRight) = (Side + titleWidth, -Side);
        _content.AddThemeConstantOverride("separation", 20);
        if (pressed is null)
        {
            Disabled = true;
            FocusMode = FocusModeEnum.None;
            MouseDefaultCursorShape = CursorShape.Arrow;
            return;
        }
        Pressed += pressed;
    }

    /// <summary>Adds a text. Without a width it takes the room that is left.</summary>
    public RowEntry With(string text, float width = 0, Color? color = null)
    {
        var label = MenuStyle.Text(text, 17, color ?? MenuStyle.FaintLight);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (width > 0) label.CustomMinimumSize = new Vector2(width, 0);
        else
        {
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.ClipText = true;
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }
        _content.AddChild(label);
        return this;
    }

    /// <summary>Adds something of its own at the end, such as a button.</summary>
    public RowEntry With(Control control)
    {
        control.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _content.AddChild(control);
        return this;
    }
}
