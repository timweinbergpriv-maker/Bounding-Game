using System;
using Godot;

namespace Bounding.Game;

/// <summary>One line of the operation panel that can be clicked: a name, what it costs and a note about its state.</summary>
public partial class PanelRow : Control
{
    private readonly Label _name = MenuStyle.BattleText("", 16, MenuStyle.Light);
    private readonly Label _cost = MenuStyle.BattleText("", 16, MenuStyle.Light);
    private readonly Label _note = MenuStyle.BattleText("", 13, MenuStyle.FaintLight);
    private readonly Action _pick;
    private bool _isEnabled = true;

    public PanelRow(string name, Action pick)
    {
        _pick = pick;
        CustomMinimumSize = new Vector2(330, 28);
        _name.Text = name;
        _cost.HorizontalAlignment = HorizontalAlignment.Right;
        _cost.Size = new Vector2(44, 0);
        AddChild(_name);
        AddChild(_cost);
        AddChild(_note);
        _name.Position = new Vector2(0, 3);
        _cost.Position = new Vector2(118, 3);
        _note.Position = new Vector2(176, 6);
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    /// <param name="isEnabled">Whether a click does something just now. Otherwise the line stands back.</param>
    public void Show(float cost, string note, bool isEnabled, bool isAlarm = false)
    {
        _cost.Text = $"{cost:0}";
        _note.Text = note;
        _note.LabelSettings.FontColor = isAlarm ? MenuStyle.Alarm : MenuStyle.FaintLight;
        _name.Modulate = _cost.Modulate = new Color(1, 1, 1, isEnabled ? 1 : 0.5f);
        MouseDefaultCursorShape = isEnabled ? CursorShape.PointingHand : CursorShape.Arrow;
        if (isEnabled == _isEnabled) return;
        _isEnabled = isEnabled;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
        AcceptEvent();
        if (_isEnabled) _pick();
    }

    public override void _Draw()
    {
        if (_isEnabled && GetGlobalRect().HasPoint(GetGlobalMousePosition())) DrawRect(new Rect2(0, Size.Y - 3, 162, 1.5f), MenuStyle.Light);
    }
}
