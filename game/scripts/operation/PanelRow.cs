using System;
using Godot;

namespace Bounding.Game;

/// <summary>One line of the operation panel that can be clicked: a note about its state, a name and what it costs.</summary>
public partial class PanelRow : Control
{
    private const float Width = 390;
    private const float NameAt = 224;
    private const float Gap = 14;

    private readonly Label _name = MenuStyle.BattleText("", 15, MenuStyle.Light);
    private readonly Label _cost = MenuStyle.BattleText("", 15, MenuStyle.Light);
    private readonly Label _note = MenuStyle.BattleText("", 14, MenuStyle.FaintLight);
    private readonly Action _pick;
    private bool _isEnabled = true;
    private bool _isMarked;

    public PanelRow(string name, Action pick)
    {
        _pick = pick;
        CustomMinimumSize = new Vector2(Width, 25);
        _name.Text = name;
        _cost.HorizontalAlignment = HorizontalAlignment.Right;
        _cost.Size = new Vector2(Width - NameAt, 0);
        _note.HorizontalAlignment = HorizontalAlignment.Right;
        _note.Size = new Vector2(NameAt - Gap, 0);
        AddChild(_name);
        AddChild(_cost);
        AddChild(_note);
        _name.Position = new Vector2(NameAt, 1);
        _cost.Position = new Vector2(NameAt, 1);
        _note.Position = new Vector2(0, 2);
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    /// <summary>Underlined, for a line that has been chosen and stays so.</summary>
    public bool IsMarked
    {
        set
        {
            if (_isMarked == value) return;
            _isMarked = value;
            QueueRedraw();
        }
    }

    /// <param name="isEnabled">Whether a click does something just now. Otherwise the line stands back.</param>
    public void Show(float? cost, string note, bool isEnabled, bool isAlarm = false)
    {
        _cost.Text = cost is { } supply ? $"{supply:0}" : "";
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
        if (_isMarked || _isEnabled && GetGlobalRect().HasPoint(GetGlobalMousePosition())) DrawRect(new Rect2(NameAt, Size.Y - 2, Width - NameAt, 1.5f), MenuStyle.Light);
    }
}
