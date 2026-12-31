using System;
using Godot;

namespace Bounding.Game;

/// <summary>One setting with the chosen alternative between two arrows. Small dashes below show how many there are and which one it is.</summary>
public partial class Stepper : Control
{
    private const int TextSize = 16;
    private const float ArrowSpace = 40;
    private const float ArrowSize = 6;
    private const float DashWidth = 11;
    private const float DashGap = 3;

    private readonly Setting _setting;
    private readonly Action<int> _pick;

    public Stepper(Setting setting, Action<int> pick)
    {
        (_setting, _pick) = (setting, pick);
        CustomMinimumSize = new Vector2(280, 30);
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseMotion) QueueRedraw();
        var step = input switch
        {
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click => click.Position.X < ArrowSpace ? -1 : 1,
            _ when input.IsActionPressed("ui_right", allowEcho: true) || input.IsActionPressed("ui_accept") => 1,
            _ when input.IsActionPressed("ui_left", allowEcho: true) => -1,
            _ => 0,
        };
        if (step == 0) return;
        AcceptEvent();
        // Beyond the last one it begins anew, so that every alternative can be reached with one arrow.
        // From a state that cannot be picked itself both arrows lead back to one that can.
        var from = _setting.Choice < _setting.Offered ? _setting.Choice : step > 0 ? -1 : _setting.Offered;
        _pick(Mathf.PosMod(from + step, _setting.Offered));
        QueueRedraw();
    }

    public override void _Draw()
    {
        var middle = Size.Y / 2;
        var pointer = GetLocalMousePosition();
        var isUnder = new Rect2(Vector2.Zero, Size).HasPoint(pointer);
        DrawArrow(ArrowSpace / 2, -1, isUnder && pointer.X < ArrowSpace);
        DrawArrow(Size.X - ArrowSpace / 2, 1, isUnder && pointer.X >= ArrowSpace);

        var text = Words.Of(_setting.Options[_setting.Choice]);
        DrawString(MenuStyle.Bold, new Vector2(ArrowSpace, middle + TextSize * 0.18f), text, HorizontalAlignment.Center, Size.X - 2 * ArrowSpace, TextSize, MenuStyle.Light);
        var count = _setting.Offered;
        var left = (Size.X - count * (DashWidth + DashGap) + DashGap) / 2;
        for (var i = 0; i < count; i++)
            DrawRect(new Rect2(left + i * (DashWidth + DashGap), middle + 9, DashWidth, 2.5f), i == _setting.Choice ? MenuStyle.Amber : new Color(MenuStyle.Light, 0.26f));
    }

    private void DrawArrow(float x, float direction, bool isUnder)
    {
        var tip = new Vector2(x + direction * ArrowSize, Size.Y / 2);
        var back = new Vector2(-direction * 2 * ArrowSize, 0);
        DrawColoredPolygon([tip, tip + back + new Vector2(0, ArrowSize), tip + back - new Vector2(0, ArrowSize)], isUnder ? MenuStyle.Amber : MenuStyle.Light);
    }
}
