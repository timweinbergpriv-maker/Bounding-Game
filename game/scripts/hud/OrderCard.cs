using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The card for the selected squads: deeds that they do at once, and how they go about their orders.
/// It opens at a target or, only to set the squads up, without one. What is set there stays with the squads.
/// </summary>
public partial class OrderCard : PanelContainer
{
    private const float DistanceToTarget = 28;

    /// <summary>In the order in which the card shows them. Name, key and explanation are those of the shortcut.</summary>
    private static readonly (Shortcut Shortcut, Deed Deed)[] Deeds =
    [
        (Controls.Suppress, Deed.Suppress),
        (Controls.Smoke, Deed.Smoke),
        (Controls.Storm, Deed.Storm),
        (Controls.Recover, Deed.Recover),
        (Controls.BreakAway, Deed.BreakAway),
        (Controls.Grenade, Deed.Grenade),
        (Controls.Bombard, Deed.Bombard),
        (Controls.Dismount, Deed.Dismount),
    ];

    /// <summary>What only a drone team can do, always at a target.</summary>
    private static readonly (Shortcut Shortcut, Deed Deed)[] Flights =
    [
        (Controls.Scout, Deed.Scout),
        (Controls.DroneStrike, Deed.DroneStrike),
    ];

    /// <summary>What a squad can build at the target.</summary>
    private static readonly (Shortcut Shortcut, WorkKind Kind)[] Works =
    [
        (Controls.DigHoles, WorkKind.Foxhole),
        (Controls.DigTrench, WorkKind.Trench),
        (Controls.StackSandbags, WorkKind.Sandbags),
    ];

    /// <summary>What engineers can add to a position.</summary>
    private static readonly (Shortcut Shortcut, WorkKind Kind)[] Shelters =
    [
        (Controls.BuildNest, WorkKind.GunNest),
        (Controls.BuildDugout, WorkKind.Dugout),
        (Controls.StretchNets, WorkKind.DroneNet),
    ];

    /// <summary>What only engineers can put in the way of the enemy.</summary>
    private static readonly (Shortcut Shortcut, WorkKind Kind)[] Obstacles =
    [
        (Controls.PullWire, WorkKind.Wire),
        (Controls.SetTankTraps, WorkKind.TankTrap),
        (Controls.LayMines, WorkKind.Mine),
        (Controls.LayTankMines, WorkKind.TankMine),
    ];

    private readonly VBoxContainer _rows = new();
    private readonly Label _title = MenuStyle.Text("", 16, MenuStyle.FaintLight);
    private Action<Command>? _send;
    private int[] _squads = [];
    private int[] _fliers = [];
    private int[] _engineers = [];
    private System.Numerics.Vector2? _target;
    private bool _canBombard;
    private bool _canDismount;

    public OrderCard()
    {
        Visible = false;
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(MenuStyle.Night, 0.86f),
            ContentMarginLeft = 22,
            ContentMarginRight = 22,
            ContentMarginTop = 14,
            ContentMarginBottom = 16,
        });
        var content = new VBoxContainer();
        content.AddChild(_title);
        content.AddChild(_rows);
        AddChild(content);
    }

    public bool IsOpen => Visible;

    /// <summary>Picks the drone teams out of the selected squads.</summary>
    public Func<int[], int[]> FliersAmong { get; set; } = _ => [];

    /// <summary>Picks the engineers out of the selected squads.</summary>
    public Func<int[], int[]> EngineersAmong { get; set; } = _ => [];

    /// <summary>True while the card stands open for a place on the ground.</summary>
    public bool HasTarget => Visible && _target is not null;

    public static string NameOf(Deed deed) => deed switch
    {
        Deed.Clear => Controls.ClearObstacles.Label,
        Deed.Entrench => Controls.Entrench.Label,
        // A right click on the vehicle, so it is not on the card.
        Deed.Board => TargetHint.NameOf(new OrderTarget(TargetKind.Vehicle, default), 0),
        _ => Deeds.Concat(Flights).First(entry => entry.Deed == deed).Shortcut.Label,
    };

    public static string NameOf(WorkKind kind) => ShortcutOf(kind).Label;

    public static Shortcut ShortcutOf(WorkKind kind) => Works.Concat(Shelters).Concat(Obstacles).First(entry => entry.Kind == kind).Shortcut;

    /// <summary>Opens the card beside a target, which stands at this point of the screen. Only squads with a heavy weapon can bombard it, and only passengers can get out.</summary>
    public void OpenAt(Vector2 screen, System.Numerics.Vector2 target, int[] squads, IReadOnlyList<Conduct> conducts, bool canBombard, bool canDismount, Action<Command> send)
    {
        (_canBombard, _canDismount) = (canBombard, canDismount);
        Fill(target, squads, conducts, send);
        // Beside the target, not on it: to the left when there is no room on the right.
        var x = screen.X + DistanceToTarget > Room.X ? screen.X - DistanceToTarget - Size.X : screen.X + DistanceToTarget;
        Place(new Vector2(x, screen.Y - 40));
    }

    /// <summary>Opens the card without a target, with its lower left corner here.</summary>
    public void OpenAbove(Vector2 corner, int[] squads, IReadOnlyList<Conduct> conducts, bool canDismount, Action<Command> send)
    {
        _canDismount = canDismount;
        Fill(null, squads, conducts, send);
        Place(corner - new Vector2(0, Size.Y));
    }

    private Vector2 Room => GetViewportRect().Size - Size - new Vector2(16, 16);

    private void Place(Vector2 corner) => Position = corner.Clamp(new Vector2(16, 16), Room);

    private void Fill(System.Numerics.Vector2? target, int[] squads, IReadOnlyList<Conduct> conducts, Action<Command> send)
    {
        (_target, _squads, _send) = (target, squads, send);
        _fliers = target is null ? [] : FliersAmong(squads);
        _engineers = target is null ? [] : EngineersAmong(squads);
        var whom = squads.Length == 1 ? "einen Trupp" : Words.Of($"{squads.Length} Trupps");
        _title.Text = target is null ? Words.Of($"Einstellungen für {whom}") : Words.Of($"Befehl für {whom}");
        foreach (var row in _rows.GetChildren())
        {
            _rows.RemoveChild(row);
            row.QueueFree();
        }
        AddDeeds();
        foreach (var (setting, change) in Conducts.Choices(squads, conducts)) AddRow(setting, change);
        AddButtons();
        Visible = true;
        ResetSize();
    }

    public void Close()
    {
        Visible = false;
        _send = null;
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible || Controls.AreTaken) return;
        if (input.IsActionPressed("ui_cancel")) Close();
        else if (Controls.OpenCard.IsPressed(input)) Close();
        else if (_target is not null && input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter }) Move();
        else if (Array.FindIndex(Deeds, entry => IsPossible(entry.Deed) && entry.Shortcut.IsPressed(input)) is >= 0 and var index) Send(Deeds[index].Deed);
        else if (_fliers.Length > 0 && Array.FindIndex(Flights, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var flight) Fly(Flights[flight].Deed);
        else if (_target is not null && Array.FindIndex(Works, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var work) Build(_squads, Works[work].Kind);
        else if (_engineers.Length > 0 && Array.FindIndex(Shelters, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var shelter) Build(_engineers, Shelters[shelter].Kind);
        else if (_engineers.Length > 0 && Array.FindIndex(Obstacles, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var obstacle) Build(_engineers, Obstacles[obstacle].Kind);
        else if (_engineers.Length > 0 && Controls.ClearObstacles.IsPressed(input)) Clear();
        else if (_engineers.Length > 0 && _target is not null && Controls.Entrench.IsPressed(input)) Entrench();
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Without a target only what a squad does where it is.</summary>
    private bool IsPossible(Deed deed) => deed switch
    {
        Deed.Dismount => _canDismount,
        Deed.Recover or Deed.BreakAway => true,
        Deed.Bombard => _target is not null && _canBombard,
        _ => _target is not null,
    };

    private void Send(Deed deed) => Send(new ActCommand(_squads, deed, _target ?? default));

    private void Fly(Deed deed) => Send(new ActCommand(_fliers, deed, _target ?? default));

    private void Move()
    {
        if (_target is { } target) Send(new MoveCommand(_squads, new Order(target, null, null, null, null, null)));
    }

    /// <summary>A single point: the squad lays the line through it, as long as it needs.</summary>
    private void Build(int[] squads, WorkKind kind)
    {
        if (_target is { } target) Send(new FortifyCommand(squads, kind, target, target));
    }

    private void Clear() => Send(new ActCommand(_engineers, Deed.Clear, _target ?? default));

    /// <summary>A whole position at the place: the trench and the roofed way behind it.</summary>
    private void Entrench() => Send(new ActCommand(_engineers, Deed.Entrench, _target ?? default));

    private void Send(Command command)
    {
        var send = _send;
        Close();
        send?.Invoke(command);
    }

    private void AddDeeds()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 20);
        foreach (var (shortcut, deed) in Deeds)
        {
            if (IsPossible(deed)) row.AddChild(Entry(shortcut, () => Send(deed)));
        }
        _rows.AddChild(WithoutFocus(row));

        // A position is built at a place, so this row needs a target.
        if (_target is not null) AddNamed("Stellung bauen", [.. Works.Select(entry => Entry(entry.Shortcut, () => Build(_squads, entry.Kind))),
            .. Shelters.Where(_ => _engineers.Length > 0).Select(entry => Entry(entry.Shortcut, () => Build(_engineers, entry.Kind))),
            .. _engineers.Length > 0 ? new[] { Entry(Controls.Entrench, Entrench) } : []]);
        if (_engineers.Length > 0)
            AddNamed("Hindernisse", [.. Obstacles.Select(entry => Entry(entry.Shortcut, () => Build(_engineers, entry.Kind))), Entry(Controls.ClearObstacles, Clear)]);
        if (_fliers.Length > 0) AddNamed("Drohnen", Flights.Select(entry => Entry(entry.Shortcut, () => Fly(entry.Deed))));
        _rows.AddChild(new ColorRect { Color = new Color(MenuStyle.Light, 0.2f), CustomMinimumSize = new Vector2(0, 1) });
    }

    private void AddNamed(string title, IEnumerable<Control> entries)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 20);
        var name = MenuStyle.Text(title, 16, MenuStyle.FaintLight);
        name.CustomMinimumSize = new Vector2(150, 0);
        row.AddChild(name);
        foreach (var entry in entries) row.AddChild(entry);
        _rows.AddChild(WithoutFocus(row));
    }

    private static Control Entry(Shortcut shortcut, Action press)
    {
        var text = shortcut.Key == Key.None ? shortcut.Label : Words.Of($"{shortcut.KeyName} {shortcut.Label}");
        return new ChoiceEntry(text, 16, press, isLight: true, isAction: true).Explain(shortcut);
    }

    private void AddRow(Setting setting, Func<int, ConductCommand> change)
    {
        var row = new HBoxContainer().Explain(setting.Help);
        var name = MenuStyle.Text(setting.Label, 16, MenuStyle.FaintLight);
        name.CustomMinimumSize = new Vector2(150, 0);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(WithoutFocus(new ChoiceRow(setting, 16, choice =>
        {
            setting.Choice = choice;
            _send?.Invoke(change(choice));
        }, isLight: true)));
        _rows.AddChild(row);
    }

    private void AddButtons()
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 30);
        row.AddChild(new ChoiceEntry("Schließen", 16, Close, isLight: true).Explain("Schließt die Karte. Was du eingestellt hast, gilt weiter."));
        _rows.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        _rows.AddChild(WithoutFocus(row));
        if (_target is null) return;
        var move = new Button { Text = "Vorrücken", FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand }
            .Explain("Der Trupp geht zu dieser Stelle, so wie es oben eingestellt ist. Eingabetaste geht auch.");
        foreach (var (state, color) in new[] { ("normal", MenuStyle.Light), ("hover", MenuStyle.Paper), ("pressed", MenuStyle.FaintLight) })
        {
            move.AddThemeStyleboxOverride(state, new StyleBoxFlat
            {
                BgColor = color, ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 6, ContentMarginBottom = 6,
            });
        }
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color" }) move.AddThemeColorOverride(state, MenuStyle.Ink);
        move.AddThemeFontOverride("font", MenuStyle.Bold);
        move.AddThemeFontSizeOverride("font_size", 16);
        move.Pressed += Move;
        row.AddChild(move);
    }

    /// <summary>The arrow keys belong to the camera during a battle.</summary>
    private static Control WithoutFocus(Control row)
    {
        foreach (var child in row.GetChildren())
            if (child is Button button) button.FocusMode = FocusModeEnum.None;
        return row;
    }
}
