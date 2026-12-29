using System;
using Godot;

namespace Bounding.Game;

/// <summary>How the selected squads go about their orders, in two lines, and the way to the card that changes it.</summary>
public partial class ConductButton : Button
{
    private const int TextSize = 14;
    private const float Inset = 10;

    private string _first = "";
    private string _second = "";

    public ConductButton(Action open)
    {
        FocusMode = FocusModeEnum.None;
        CustomMinimumSize = new Vector2(270, 46);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MenuStyle.Dress(this, TextSize, ButtonLook.Plate);
        this.Explain(Controls.OpenCard);
        Pressed += open;
        GameSettings.Changed += QueueRedraw;
        TreeExited += () => GameSettings.Changed -= QueueRedraw;
    }

    public void Show(string first, string second)
    {
        if ((first, second) == (_first, _second)) return;
        (_first, _second) = (first, second);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var key = Controls.OpenCard.Key == Key.None ? "" : Words.Of(Controls.OpenCard.KeyName);
        var width = key.Length == 0 ? 0 : MenuStyle.Regular.GetStringSize(key, fontSize: 13).X + 10;
        var room = Size.X - width - 3 * Inset;
        DrawString(MenuStyle.Regular, new Vector2(Inset, 19), _first, HorizontalAlignment.Left, room, TextSize + 1, MenuStyle.Light);
        DrawString(MenuStyle.Regular, new Vector2(Inset, 37), _second, HorizontalAlignment.Left, room, TextSize, MenuStyle.FaintLight);
        if (width == 0) return;
        var frame = new Rect2(Size.X - Inset - width, (Size.Y - 20) / 2, width, 20);
        DrawRect(frame, new Color(MenuStyle.FaintLight, 0.6f), false, 1);
        DrawString(MenuStyle.Regular, new Vector2(frame.Position.X, Size.Y / 2 + 5), key, HorizontalAlignment.Center, width, 13, MenuStyle.FaintLight);
    }
}
