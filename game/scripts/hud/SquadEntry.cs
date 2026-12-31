using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>One line of the squad list: key, map symbol, name, men and what is wrong or, if all is well, what it is up to. It takes no more room than that needs. A click selects the squad.</summary>
public partial class SquadEntry : Control
{
    private const float SignHeight = 10;
    private const float NameAt = 41;
    private const float NameWidth = 58;
    private const float CountWidth = 14;
    private const float StateAt = NameAt + NameWidth + CountWidth + 9;
    private const float MostWidth = 250;

    private readonly SquadType _type;
    private readonly Label _key = MenuStyle.Text("", 11, MenuStyle.FaintLight);
    private readonly Label _callSign = MenuStyle.Text("", 13, MenuStyle.Light);
    private readonly Label _count = MenuStyle.Text("", 13, MenuStyle.Light);
    private readonly Label _state = MenuStyle.Text("", 12, MenuStyle.Alarm);
    private readonly Action<bool> _pick;
    private (Key Key, int Men, string? Trouble, Drill Drill, bool Selected, string? Stock, bool IsLed, Experience? Experience)? _shown;
    private Shortcut? _shortcut;
    private int _men;
    private string? _trouble;
    private Drill _drill;
    private bool _isLed = true;
    private Experience? _experience;
    private bool _selected;
    private bool _isPointedAt;
    private float _share = 1;

    public SquadEntry(SquadType type, string callSign, Action<bool> pick)
    {
        (_type, _pick) = (type, pick);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        foreach (var label in new[] { _key, _callSign, _count, _state })
        {
            label.VerticalAlignment = VerticalAlignment.Center;
            AddChild(label);
        }
        _callSign.LabelSettings.Font = _count.LabelSettings.Font = MenuStyle.Bold;
        _callSign.Text = callSign;
        _callSign.ClipText = _state.ClipText = true;
        _state.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _count.HorizontalAlignment = HorizontalAlignment.Right;
        MouseEntered += () => Point(true);
        MouseExited += () => Point(false);
    }

    /// <summary>Only the key and the sign, for a folded list.</summary>
    public const float ShutWidth = 42;

    /// <summary>For the key, the sign, the name and the number. A line is longer only while there is something to say about the squad.</summary>
    public const float PlainWidth = StateAt - 3;

    public void Arrange(float height, bool isShut)
    {
        var width = isShut ? ShutWidth : _state.Text.Length == 0 ? PlainWidth
            : Mathf.Min(MostWidth, StateAt + MenuStyle.Regular.GetStringSize(_state.Text, fontSize: _state.LabelSettings.FontSize).X + 10);
        CustomMinimumSize = new Vector2(width, height);
        Put(_key, 7, 12);
        _callSign.Visible = _count.Visible = _state.Visible = width > ShutWidth;
        Put(_callSign, NameAt, NameWidth);
        Put(_count, NameAt + NameWidth, CountWidth);
        Put(_state, StateAt, width - StateAt - 6);

        void Put(Label label, float x, float room) => (label.Position, label.Size) = (new Vector2(x, 0), new Vector2(room, height));
    }

    /// <param name="shortcut">The key that selects the squad, if there is one.</param>
    /// <param name="stock">What a drone team has left, said while nothing else is to be told.</param>
    /// <param name="isLed">False for a squad that the other player leads, where two share a side. It shows paler, with its sign the other way round, and cannot be selected.</param>
    /// <param name="experience">What its men count as together, or null where that is not known. It shows as chevrons behind the number.</param>
    public void Show(Shortcut? shortcut, int men, string? trouble, Drill drill, bool selected, string? stock = null, bool isLed = true, Experience? experience = null)
    {
        // Many lines are asked several times a second and most of them stay as they are.
        var shown = (shortcut?.Key ?? Key.None, men, trouble, drill, selected, stock, isLed, experience);
        if (_shown == shown) return;
        _shown = shown;
        if (experience != _experience || isLed != _isLed) QueueRedraw();
        _experience = experience;
        _key.Text = shortcut is null || shortcut.Key == Key.None ? "" : shortcut.KeyName;
        var size = Balance.Default.Squads[_type].Size;
        (_shortcut, _men, _trouble, _drill, _isLed) = (shortcut, men, trouble, drill, isLed);
        MouseDefaultCursorShape = isLed ? CursorShape.PointingHand : CursorShape.Arrow;
        _count.Text = $"{men}";
        _state.Text = trouble is not null ? ShortReasons.Of(trouble) : Tr(TacticsView.DrillName(drill) ?? stock ?? "");
        _state.LabelSettings.FontColor = trouble is null ? MenuStyle.FaintLight : MenuStyle.Alarm;
        Modulate = new Color(1, 1, 1, men == 0 ? 0.5f : isLed ? 1 : 0.6f);
        var share = Mathf.Clamp((float)men / size, 0, 1);
        if (selected == _selected && share == _share) return;
        (_selected, _share) = (selected, share);
        QueueRedraw();
    }

    public override void _EnterTree() => GameSettings.Changed += QueueRedraw;

    public override void _ExitTree() => GameSettings.Changed -= QueueRedraw;

    public override void _Notification(int what)
    {
        // In another language all of it has to be said anew.
        if (what == NotificationTranslationChanged) _shown = null;
    }

    /// <summary>Only composed when somebody wants to read it: with many squads it takes too long to do it for all of them again and again.</summary>
    public override string _GetTooltip(Vector2 atPosition) => Hints.Compose(Words.Of($"{ArmyView.TypeName(_type)}, {_men} von {Balance.Default.Squads[_type].Size} einsatzfähig.")) + "\n\n"
            + (_experience is { } experience ? $"{Hints.Compose(Words.Of($"Erfahrung: im Schnitt {ManText.ExperienceName(experience)}. Jeder Winkel hinter der Zahl ist eine Stufe."))}\n\n" : "")
            + (_trouble is null ? "" : $"{Hints.Compose(_trouble)}\n\n")
            + (TacticsView.DrillHelp(_drill) is { } doing && _trouble is null ? $"{Hints.Compose(doing)}\n\n" : "")
            + (_isLed ? Hints.Compose("Klicken wählt den Trupp aus. Mit Umschalt kommt er zur Auswahl dazu.", _shortcut)
                : Hints.Compose("Diesen Trupp führt dein Mitspieler. Er kann ihn dir übergeben."));

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
        AcceptEvent();
        _pick(click.ShiftPressed);
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), MenuStyle.Panel);
        if (_selected) DrawRect(new Rect2(Vector2.Zero, Size), new Color(MenuStyle.Amber, 0.18f));
        else if (_isPointedAt) DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.08f));
        if (_selected) DrawRect(new Rect2(0, 0, 3, Size.Y), MenuStyle.Amber);
        (TacticalSign.OfSquad(_type) with { Size = SignSize.None, IsLed = _isLed }).Draw(this, new Vector2(28, Size.Y / 2), SignHeight);
        if (!_callSign.Visible) return;
        DrawChevrons();
        // How many are left of those it should have. A squad at full strength needs no bar.
        if (_share >= 1) return;
        const float width = NameWidth + CountWidth;
        DrawRect(new Rect2(NameAt, Size.Y - 3, width, 2), new Color(1, 1, 1, 0.14f));
        DrawRect(new Rect2(NameAt, Size.Y - 3, width * _share, 2), SideColors.Own);
    }

    /// <summary>One chevron for every step above new, like on a sleeve. They stand in the gap behind the number, so the line gets no wider.</summary>
    private void DrawChevrons()
    {
        const float left = NameAt + NameWidth + CountWidth + 2, width = 4, rise = 2, step = 4;
        var count = (int)(_experience ?? Experience.New);
        var top = Mathf.Round((Size.Y - (count - 1) * step - rise) / 2);
        for (var i = 0; i < count; i++)
        {
            var y = top + i * step;
            DrawPolyline([new(left, y + rise), new(left + width / 2, y), new(left + width, y + rise)], MenuStyle.FaintLight, 1.2f, antialiased: true);
        }
    }

    private void Point(bool isAt)
    {
        _isPointedAt = isAt;
        QueueRedraw();
    }
}
