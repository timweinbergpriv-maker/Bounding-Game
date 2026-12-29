using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>One line of the squad list: key, map symbol, name and what is wrong or, if all is well, what it is up to. A click selects the squad.</summary>
public partial class SquadEntry : Control
{
    private const float SignHeight = 13;
    private const float NameAt = 134;
    private const float Gap = 14;
    private const float FullHeight = 25;

    private readonly SquadType _type;
    private readonly Label _key = MenuStyle.BattleText("", 13, MenuStyle.FaintLight);
    private readonly Label _name = MenuStyle.BattleText("", 15, MenuStyle.Light);
    private readonly Label _state = MenuStyle.BattleText("", 14, MenuStyle.Alarm);
    private readonly Label _callSign = MenuStyle.BattleText("", 15, MenuStyle.Light);
    private readonly Action<bool> _pick;
    private bool _selected;

    public SquadEntry(SquadType type, string callSign, Action<bool> pick)
    {
        (_type, _pick) = (type, pick);
        CustomMinimumSize = new Vector2(NameAt, FullHeight);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddChild(_key);
        AddChild(_callSign);
        AddChild(_name);
        _callSign.Text = callSign;
        AddChild(_state);
    }

    /// <summary>How much room the kind of squad and the number of its men take, in bold as when it is selected.</summary>
    public float NameWidth => MenuStyle.Bold.GetStringSize(Tr(_name.Text), fontSize: _name.LabelSettings.FontSize).X;

    /// <summary>Puts the state behind the names, below that of the other squads. The entry is as wide as its text, so that a click beside it reaches the ground.</summary>
    public void Align(float nameWidth, float height)
    {
        var down = (height - FullHeight) / 2;
        _key.Position = new Vector2(10, 3 + down);
        _callSign.Position = new Vector2(57, 1 + down);
        _name.Position = new Vector2(NameAt, 1 + down);
        var stateAt = NameAt + nameWidth + Gap;
        _state.Position = new Vector2(stateAt, 2 + down);
        CustomMinimumSize = new Vector2(stateAt + MenuStyle.Regular.GetStringSize(Tr(_state.Text), fontSize: _state.LabelSettings.FontSize).X, height);
    }

    /// <param name="shortcut">The key that selects the squad, if there is one.</param>
    /// <param name="stock">What a drone team has left, said while nothing else is to be told.</param>
    /// <param name="isLed">False for a squad that the other player leads, where two share a side. It shows paler and cannot be selected.</param>
    public void Show(Shortcut? shortcut, int men, string? trouble, Drill drill, bool selected, string? stock = null, bool isLed = true)
    {
        _key.Text = shortcut is null || shortcut.Key == Key.None ? "" : shortcut.KeyName;
        TooltipText = (TacticsView.DrillHelp(drill) is { } doing && trouble is null ? $"{Hints.Compose(doing)}\n\n" : "")
            + (isLed ? Hints.Compose("Klicken wählt den Trupp aus. Mit Umschalt kommt er zur Auswahl dazu.", shortcut)
                : Hints.Compose("Diesen Trupp führt dein Mitspieler. Er kann ihn dir übergeben."));
        MouseDefaultCursorShape = isLed ? CursorShape.PointingHand : CursorShape.Arrow;
        _name.Text = men == 0 ? ArmyView.TypeName(_type) : Words.Of($"{ArmyView.TypeName(_type)} {men}");
        _callSign.LabelSettings.Font = _name.LabelSettings.Font = selected ? MenuStyle.Bold : MenuStyle.Regular;
        _state.Text = trouble ?? TacticsView.DrillName(drill) ?? stock ?? "";
        _state.LabelSettings.FontColor = trouble is null ? MenuStyle.FaintLight : MenuStyle.Alarm;
        Modulate = new Color(1, 1, 1, men == 0 ? 0.5f : isLed ? 1 : 0.6f);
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
        if (_selected) DrawRect(new Rect2(0, 3, 3, Size.Y - 6), MenuStyle.Light);
        (TacticalSign.OfSquad(_type) with { Size = SignSize.None }).Draw(this, new Vector2(37, Size.Y / 2), SignHeight);
    }
}
