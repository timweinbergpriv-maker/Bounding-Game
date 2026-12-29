using System;
using Godot;

namespace Bounding.Game;

/// <summary>One line of a panel that can be clicked: a name, a note about its state and what it costs.</summary>
public partial class PanelRow : Control
{
    private const float Width = OperationPanel.Width;
    private const float Height = 26;
    private const float Inset = 9;
    private const float CostWidth = 38;
    private const float NoteWidth = 172;

    private readonly Label _name = MenuStyle.Text("", 14, MenuStyle.Light);
    private readonly Label _cost = MenuStyle.Text("", 14, MenuStyle.Amber);
    private readonly Label _note = MenuStyle.Text("", 12, MenuStyle.FaintLight);
    private readonly Action _pick;
    private bool _isEnabled = true;
    private bool _isMarked;

    public PanelRow(string name, Action pick)
    {
        _pick = pick;
        CustomMinimumSize = new Vector2(Width, Height);
        _name.Text = name;
        _cost.LabelSettings.Font = MenuStyle.Bold;
        _cost.HorizontalAlignment = _note.HorizontalAlignment = HorizontalAlignment.Right;
        Put(_name, Inset, Width - CostWidth);
        Put(_note, Width - Inset - CostWidth - NoteWidth, NoteWidth);
        Put(_cost, Width - Inset - CostWidth, CostWidth);
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;

        void Put(Label label, float x, float width)
        {
            label.VerticalAlignment = VerticalAlignment.Center;
            (label.Position, label.Size) = (new Vector2(x, 0), new Vector2(width, Height));
            AddChild(label);
        }
    }

    /// <summary>For a line that has been chosen and stays so.</summary>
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
        _name.Modulate = _cost.Modulate = new Color(1, 1, 1, isEnabled ? 1 : 0.55f);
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
        var place = new Rect2(0, 1, Size.X, Size.Y - 2);
        DrawRect(place, _isMarked ? new Color(MenuStyle.Amber, 0.18f) : MenuStyle.Row);
        if (_isMarked) DrawRect(place with { Size = new Vector2(3, place.Size.Y) }, MenuStyle.Amber);
        if (_isEnabled && GetGlobalRect().HasPoint(GetGlobalMousePosition())) DrawRect(place, new Color(1, 1, 1, 0.09f));
    }
}
