using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>One line of the squad list: key, map symbol, name, men and what is wrong or, if all is well, what it is up to. A click selects the squad.</summary>
public partial class SquadEntry : Control
{
    private const float SignHeight = 12;
    private const float NameAt = 55;
    private const float NameWidth = 64;
    private const float CountWidth = 18;
    private const float StateAt = NameAt + NameWidth + CountWidth + 9;
    private const float LeastWidth = 220;
    private const float MostWidth = 290;

    private readonly SquadType _type;
    private readonly Label _key = MenuStyle.Text("", 12, MenuStyle.FaintLight);
    private readonly Label _callSign = MenuStyle.Text("", 14, MenuStyle.Light);
    private readonly Label _count = MenuStyle.Text("", 14, MenuStyle.Light);
    private readonly Label _state = MenuStyle.Text("", 13, MenuStyle.Alarm);
    private readonly Action<bool> _pick;
    private bool _selected;
    private bool _isPointedAt;
    private float _share = 1;

    public SquadEntry(SquadType type, string callSign, Action<bool> pick)
    {
        (_type, _pick) = (type, pick);
        MouseDefaultCursorShape = CursorShape.PointingHand;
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
    public const float ShutWidth = 58;

    /// <summary>How much room the entry needs to say all it has to.</summary>
    public float WantedWidth => Mathf.Clamp(StateAt + MenuStyle.Regular.GetStringSize(Tr(_state.Text), fontSize: _state.LabelSettings.FontSize).X + 12, LeastWidth, MostWidth);

    /// <summary>All entries are as wide as the longest and equally high.</summary>
    public void Align(float width, float height)
    {
        CustomMinimumSize = new Vector2(width, height);
        Put(_key, 9, 16);
        _callSign.Visible = _count.Visible = _state.Visible = width > ShutWidth;
        Put(_callSign, NameAt, NameWidth);
        Put(_count, NameAt + NameWidth, CountWidth);
        Put(_state, StateAt, width - StateAt - 6);

        void Put(Label label, float x, float room) => (label.Position, label.Size) = (new Vector2(x, 0), new Vector2(room, height - 2));
    }

    /// <param name="shortcut">The key that selects the squad, if there is one.</param>
    /// <param name="stock">What a drone team has left, said while nothing else is to be told.</param>
    /// <param name="isLed">False for a squad that the other player leads, where two share a side. It shows paler and cannot be selected.</param>
    public void Show(Shortcut? shortcut, int men, string? trouble, Drill drill, bool selected, string? stock = null, bool isLed = true)
    {
        _key.Text = shortcut is null || shortcut.Key == Key.None ? "" : shortcut.KeyName;
        var size = Balance.Default.Squads[_type].Size;
        TooltipText = Hints.Compose(Words.Of($"{ArmyView.TypeName(_type)}, {men} von {size} einsatzfähig.")) + "\n\n"
            + (TacticsView.DrillHelp(drill) is { } doing && trouble is null ? $"{Hints.Compose(doing)}\n\n" : "")
            + (isLed ? Hints.Compose("Klicken wählt den Trupp aus. Mit Umschalt kommt er zur Auswahl dazu.", shortcut)
                : Hints.Compose("Diesen Trupp führt dein Mitspieler. Er kann ihn dir übergeben."));
        MouseDefaultCursorShape = isLed ? CursorShape.PointingHand : CursorShape.Arrow;
        _count.Text = $"{men}";
        _state.Text = trouble ?? TacticsView.DrillName(drill) ?? stock ?? "";
        _state.LabelSettings.FontColor = trouble is null ? MenuStyle.FaintLight : MenuStyle.Alarm;
        Modulate = new Color(1, 1, 1, men == 0 ? 0.5f : isLed ? 1 : 0.6f);
        var share = Mathf.Clamp((float)men / size, 0, 1);
        if (selected == _selected && share == _share) return;
        (_selected, _share) = (selected, share);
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
        DrawRect(new Rect2(Vector2.Zero, Size), MenuStyle.Panel);
        if (_selected) DrawRect(new Rect2(Vector2.Zero, Size), new Color(MenuStyle.Amber, 0.18f));
        else if (_isPointedAt) DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.08f));
        if (_selected) DrawRect(new Rect2(0, 0, 3, Size.Y), MenuStyle.Amber);
        (TacticalSign.OfSquad(_type) with { Size = SignSize.None }).Draw(this, new Vector2(37, Size.Y / 2), SignHeight);
        if (!_callSign.Visible) return;
        // How many are left of those it should have.
        const float width = NameWidth + CountWidth;
        DrawRect(new Rect2(NameAt, Size.Y - 4, width, 2), new Color(1, 1, 1, 0.14f));
        DrawRect(new Rect2(NameAt, Size.Y - 4, width * _share, 2), TacticalSign.Own);
    }

    private void Point(bool isAt)
    {
        _isPointedAt = isAt;
        QueueRedraw();
    }
}
