using System;
using Godot;

namespace Bounding.Game;

/// <summary>A line for the length of a recording with a mark for the present moment. A click or letting go of the mark jumps.</summary>
public partial class TimeLine(Action<float> jump) : Control
{
    private const float Reach = 6;
    private const int TextSize = 15;

    private float _place;
    private float _ready;
    private float? _dragged;

    /// <summary>What a place on the line is called, from 0 to 1.</summary>
    public Func<float, string> NameOf { get; init; } = _ => "";

    /// <summary>The present moment, and up to where a jump is quick.</summary>
    public void Show(float place, float ready)
    {
        if (Mathf.IsEqualApprox(place, _place) && Mathf.IsEqualApprox(ready, _ready)) return;
        (_place, _ready) = (place, ready);
        QueueRedraw();
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(560, 24);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    public override void _GuiInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button:
                _dragged = At(button.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } when _dragged is { } place:
                _dragged = null;
                jump(place);
                break;
            case InputEventMouseMotion motion:
                if (_dragged is not null) _dragged = At(motion.Position);
                break;
            default:
                return;
        }
        AcceptEvent();
        QueueRedraw();
    }

    public override void _Draw()
    {
        var middle = Size.Y / 2;
        Line(1, 0.3f, 3);
        Line(_ready, 0.45f, 3);
        Line(_place, 1, 3);
        DrawCircle(new Vector2((_dragged ?? _place) * Size.X, middle), Reach, MenuStyle.Light, antialiased: true);
        if (_dragged is null && !new Rect2(Vector2.Zero, Size).HasPoint(GetLocalMousePosition())) return;
        var pointed = _dragged ?? At(GetLocalMousePosition());
        var text = Words.Of(NameOf(pointed));
        var width = MenuStyle.Bold.GetStringSize(text, fontSize: TextSize).X;
        var place = new Vector2(Mathf.Clamp(pointed * Size.X - width / 2, 0, Size.X - width), Size.Y + 8);
        DrawStringOutline(MenuStyle.Bold, place, text, fontSize: TextSize, size: 8, modulate: MenuStyle.Night);
        DrawString(MenuStyle.Bold, place, text, fontSize: TextSize, modulate: MenuStyle.Light);

        void Line(float to, float strength, float thickness) => DrawLine(new Vector2(0, middle), new Vector2(to * Size.X, middle), new Color(MenuStyle.Light, strength), thickness);
    }

    private float At(Vector2 place) => Mathf.Clamp(place.X / Mathf.Max(1, Size.X), 0, 1);
}
