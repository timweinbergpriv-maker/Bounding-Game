using System;
using Godot;

namespace Bounding.Game;

/// <summary>One message on the radio: time, call sign and text.</summary>
public partial class RadioLine : HBoxContainer
{
    private readonly Action _pick;

    public RadioLine(string time, string sender, string text, Action pick)
    {
        _pick = pick;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeConstantOverride("separation", 10);
        this.Explain("Klicken wählt den Trupp aus, der sich gemeldet hat.");
        Add(time, 14, MenuStyle.FaintLight, width: 34);
        Add(sender, 15, MenuStyle.Light, width: 74, bold: true);
        Add(text, 15, MenuStyle.Light);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
        AcceptEvent();
        _pick();
    }

    private void Add(string text, int size, Color color, float width = 0, bool bold = false)
    {
        var label = MenuStyle.BattleText(text, size, color, bold);
        label.CustomMinimumSize = new Vector2(width, 0);
        AddChild(label);
    }
}
