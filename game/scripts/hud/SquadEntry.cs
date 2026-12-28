using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>One line of the squad list: key, map symbol, name and what is wrong or, if all is well, what it is up to. A click selects the squad.</summary>
public partial class SquadEntry : Control
{
    private static readonly Vector2 SymbolSize = new(24, 17);

    private readonly SquadType _type;
    private readonly Label _key = MenuStyle.BattleText("", 14, MenuStyle.FaintLight);
    private readonly Label _name = MenuStyle.BattleText("", 15, MenuStyle.Light);
    private readonly Label _state = MenuStyle.BattleText("", 13, MenuStyle.Alarm);
    private readonly Label _callSign = MenuStyle.BattleText("", 15, MenuStyle.Light);
    private readonly Action<bool> _pick;
    private bool _selected;

    public SquadEntry(SquadType type, string callSign, Action<bool> pick)
    {
        (_type, _pick) = (type, pick);
        CustomMinimumSize = new Vector2(450, 30);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddChild(_key);
        AddChild(_callSign);
        AddChild(_name);
        _callSign.Text = callSign;
        AddChild(_state);
        _key.Position = new Vector2(12, 6);
        _callSign.Position = new Vector2(66, 5);
        _name.Position = new Vector2(138, 5);
        _state.Position = new Vector2(222, 7);
    }

    /// <param name="shortcut">The key that selects the squad, if there is one.</param>
    public void Show(Shortcut? shortcut, int men, string? trouble, Drill drill, bool selected)
    {
        _key.Text = shortcut is null || shortcut.Key == Key.None ? "" : shortcut.KeyName;
        TooltipText = (TacticsView.DrillHelp(drill) is { } doing && trouble is null ? $"{Hints.Compose(doing)}\n\n" : "")
            + Hints.Compose("Klicken wählt den Trupp aus. Mit Umschalt kommt er zur Auswahl dazu.", shortcut);
        _name.Text = men == 0 ? ArmyView.TypeName(_type) : $"{ArmyView.TypeName(_type)} {men}";
        _callSign.LabelSettings.Font = _name.LabelSettings.Font = selected ? MenuStyle.Bold : MenuStyle.Regular;
        _state.Text = trouble ?? TacticsView.DrillName(drill) ?? "";
        _state.LabelSettings.FontColor = trouble is null ? MenuStyle.FaintLight : MenuStyle.Alarm;
        Modulate = new Color(1, 1, 1, men == 0 ? 0.5f : 1);
        if (selected == _selected) return;
        _selected = selected;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
        AcceptEvent();
        _pick(click.ShiftPressed);
    }

    public override void _Draw()
    {
        if (_selected) DrawRect(new Rect2(0, 4, 3, Size.Y - 8), MenuStyle.Light);
        var box = new Rect2(new Vector2(32, (Size.Y - SymbolSize.Y) / 2), SymbolSize);
        DrawRect(box, MenuStyle.Light, false, 1.6f);
        var centre = box.GetCenter();
        switch (_type)
        {
            case SquadType.Medic:
                Line(new(centre.X, box.Position.Y), new(centre.X, box.End.Y));
                Line(new(box.Position.X, centre.Y), new(box.End.X, centre.Y));
                break;
            case SquadType.Engineer:
                DrawPolyline([centre + new Vector2(-7, 4), centre + new Vector2(-7, -4), centre + new Vector2(7, -4), centre + new Vector2(7, 4)], MenuStyle.Light, 1.6f, true);
                Line(centre + new Vector2(0, -4), centre + new Vector2(0, 2));
                break;
            default:
                Line(box.Position, box.End);
                Line(new(box.Position.X, box.End.Y), new(box.End.X, box.Position.Y));
                if (_type == SquadType.MachineGun) Line(centre, new(centre.X, box.End.Y));
                break;
        }

        void Line(Vector2 from, Vector2 to) => DrawLine(from, to, MenuStyle.Light, 1.6f, true);
    }
}
