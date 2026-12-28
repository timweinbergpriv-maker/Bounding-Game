using Godot;

namespace Bounding.Game;

/// <summary>A slider between the 3D view and the map. It can be dragged; a click switches over.</summary>
public partial class ViewSlider(BattleViews views) : Control
{
    public const float Width = 196;

    private const float TrackLeft = 38;
    private const float TrackLength = 78;
    private const float Knob = 8;

    private bool _isPressed;
    private bool _wasDragged;
    private float _pressedAt;
    private float _shown = -1;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 34);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        this.Explain(Controls.ToggleMap);
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    public override void _Process(double delta)
    {
        if (Mathf.IsEqualApprox(_shown, views.Share)) return;
        _shown = views.Share;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                AcceptEvent();
                if (button.Pressed) (_isPressed, _wasDragged, _pressedAt) = (true, false, button.Position.X);
                else if (_isPressed) Release(button.Position.X);
                break;
            case InputEventMouseMotion motion when _isPressed:
                AcceptEvent();
                _wasDragged |= Mathf.Abs(motion.Position.X - _pressedAt) > 4;
                if (_wasDragged) views.Hold(Mathf.Clamp((motion.Position.X - TrackLeft) / TrackLength, 0, 1));
                break;
        }
    }

    public override void _Draw()
    {
        var middle = Size.Y / 2;
        var line = new Color(MenuStyle.Light, IsHovered() ? 1 : 0.75f);
        Word("3D", 6, isChosen: !views.IsMap);
        Word("Karte", TrackLeft + TrackLength + 16, isChosen: views.IsMap);
        DrawString(MenuStyle.Regular, new Vector2(TrackLeft + TrackLength + 60, middle + 5), Controls.ToggleMap.Key == Key.None ? "" : Controls.ToggleMap.KeyName, fontSize: 13, modulate: new Color(MenuStyle.FaintLight, 0.7f));
        DrawLine(new Vector2(TrackLeft, middle), new Vector2(TrackLeft + TrackLength, middle), new Color(MenuStyle.Night, 0.5f), 5, true);
        DrawLine(new Vector2(TrackLeft, middle), new Vector2(TrackLeft + TrackLength, middle), line, 2, true);
        var knob = new Vector2(TrackLeft + TrackLength * views.Share, middle);
        DrawCircle(knob, Knob + 1.5f, new Color(MenuStyle.Night, 0.5f), true, -1, true);
        DrawCircle(knob, Knob, MenuStyle.Light, true, -1, true);

        void Word(string text, float x, bool isChosen)
        {
            var (font, color) = isChosen ? (MenuStyle.Bold, MenuStyle.Light) : (MenuStyle.Regular, MenuStyle.FaintLight);
            DrawStringOutline(font, new Vector2(x, middle + 6), text, fontSize: 16, size: 5, modulate: new Color(MenuStyle.Night, 0.45f));
            DrawString(font, new Vector2(x, middle + 6), text, fontSize: 16, modulate: color);
        }
    }

    private bool IsHovered() => _isPressed || new Rect2(Vector2.Zero, Size).HasPoint(GetLocalMousePosition());

    private void Release(float x)
    {
        _isPressed = false;
        // A click on a word goes there, a click on the line to the other side.
        views.Switch(_wasDragged ? views.IsMap : x < TrackLeft - Knob ? false : x > TrackLeft + TrackLength + Knob || !views.IsMap);
        QueueRedraw();
    }
}
