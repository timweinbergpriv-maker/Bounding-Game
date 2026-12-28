using System;
using Godot;

namespace Bounding.Game;

/// <summary>One line of a main menu. The focused line is bold and carries the dashes.</summary>
public partial class MenuEntry : Button
{
    private const int DashSpace = 10;
    private readonly Color _color;

    public MenuEntry(string text, Color color, Color faint, Action? pressed)
    {
        _color = color;
        Text = text;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        MenuStyle.MakePlain(this, 28, color, faint, DashSpace);
        if (pressed is null)
        {
            Disabled = true;
            FocusMode = FocusModeEnum.None;
            MouseDefaultCursorShape = CursorShape.Arrow;
            return;
        }
        Pressed += pressed;
        MouseEntered += () => GrabFocus();
        FocusEntered += () => AddThemeFontOverride("font", MenuStyle.Bold);
        FocusExited += () => AddThemeFontOverride("font", MenuStyle.Regular);
    }

    public int TextSize
    {
        set => AddThemeFontSizeOverride("font_size", value);
    }

    public static float HeightWith(int textSize) => Mathf.Ceil(MenuStyle.Regular.GetHeight(textSize)) + DashSpace;

    public override void _Draw()
    {
        if (HasFocus()) MenuStyle.DrawDashes(this, new Vector2(0, Size.Y - 7), 110, drop: 5, thickness: 2.5f, _color);
    }
}
