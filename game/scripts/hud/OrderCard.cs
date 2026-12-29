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

    /// <summary>What every squad can build.</summary>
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

    /// <summary>Only for its name on the button. The key itself is fixed.</summary>
    private static readonly Shortcut MoveKey = new("", "Hierhin vorrücken", "", Key.Enter);
    private static readonly Shortcut NoKey = new("", "", "", Key.None);

    private readonly VBoxContainer _rows = new();
    private readonly Label _title = MenuStyle.Text("", 20, MenuStyle.Light);
    private readonly Label _distance = MenuStyle.Text("", 15, MenuStyle.FaintLight);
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
        AddThemeStyleboxOverride("panel", MenuStyle.Plate(new Color(MenuStyle.Night, 0.93f), MenuStyle.Line));
        _title.LabelSettings.Font = MenuStyle.Bold;
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 24);
        head.AddChild(_title);
        head.AddChild(_distance);
        head.AddChild(new KeyButton(Controls.OpenCard, ["Schließen"]) { TextSize = 14, Air = 2 }.Pressing(Close));
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 0);
        content.AddChild(HudPlate.Inset(head, 16, 8));
        content.AddChild(MenuStyle.Rule());
        _rows.AddThemeConstantOverride("separation", 6);
        content.AddChild(HudPlate.Inset(_rows, 16, 12));
        AddChild(content);
    }

    public bool IsOpen => Visible;

    /// <summary>Picks the drone teams out of the selected squads.</summary>
    public Func<int[], int[]> FliersAmong { get; set; } = _ => [];

    /// <summary>Picks the engineers out of the selected squads.</summary>
    public Func<int[], int[]> EngineersAmong { get; set; } = _ => [];

    /// <summary>What a squad is called on the radio.</summary>
    public Func<int, string> CallSignOf { get; set; } = _ => "";

    /// <summary>The place of the planned piece that is meant by a point on the ground, or null where nothing is planned.</summary>
    public Func<System.Numerics.Vector2, OrderTarget?> SiteAt { get; set; } = _ => null;

    /// <summary>Metres from the selected squads to a place.</summary>
    public Func<int[], System.Numerics.Vector2, float> DistanceTo { get; set; } = (_, _) => 0;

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
        _engineers = EngineersAmong(squads);
        var whom = squads.Length == 1 ? CallSignOf(squads[0]) : Words.Of($"{squads.Length} Trupps");
        _distance.Text = target is { } place ? Words.Of($"{DistanceTo(squads, place):0} m") : "";
        _title.Text = target is null ? Words.Of($"Einstellungen für {whom}") : Words.Of($"Befehl für {whom}");
        foreach (var row in _rows.GetChildren())
        {
            _rows.RemoveChild(row);
            row.QueueFree();
        }
        AddDeeds();
        foreach (var (setting, change) in Conducts.Choices(squads, conducts)) AddRow(setting, change);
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
        else if (Array.FindIndex(Works, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var work) Build(_squads, Works[work].Kind);
        else if (_engineers.Length > 0 && Array.FindIndex(Shelters, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var shelter) Build(_engineers, Shelters[shelter].Kind);
        else if (_engineers.Length > 0 && Array.FindIndex(Obstacles, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var obstacle) Build(_engineers, Obstacles[obstacle].Kind);
        else if (_engineers.Length > 0 && _target is not null && Controls.ClearObstacles.IsPressed(input)) Clear();
        else if (_engineers.Length > 0 && Controls.Entrench.IsPressed(input)) Entrench();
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

    /// <summary>Called when squads are to build something. Where and how long the player draws on the ground.</summary>
    public event Action<WorkWish>? WorkWanted;

    private void Build(int[] squads, WorkKind kind, bool isPosition = false)
    {
        Close();
        WorkWanted?.Invoke(new WorkWish(squads, kind, isPosition));
    }

    private void Clear() => Send(new ActCommand(_engineers, Deed.Clear, _target ?? default));

    /// <summary>A whole position at the place: the trench and the roofed way behind it.</summary>
    private void Entrench() => Build(_engineers, WorkKind.Trench, isPosition: true);

    private void Send(Command command)
    {
        var send = _send;
        Close();
        send?.Invoke(command);
    }

    private void AddDeeds()
    {
        if (_target is not null)
        {
            var move = new KeyButton(MoveKey, ["Hierhin vorrücken"]) { TextSize = 19, Air = 8, IsMarked = true }
                .Pressing(Move).Explain("Der Trupp geht zu dieser Stelle, so wie es unten eingestellt ist. Eingabetaste geht auch.");
            _rows.AddChild(move);
        }
        AddGrid("", [.. Deeds.Where(entry => IsPossible(entry.Deed)).Select(entry => Entry(entry.Shortcut, () => Send(entry.Deed)))]);
        if (_fliers.Length > 0) AddGrid("Drohnen", [.. Flights.Select(entry => Entry(entry.Shortcut, () => Fly(entry.Deed)))]);
        if (_target is { } at && SiteAt(at) is { } site)
        {
            AddGrid("Baustelle",
            [
                new KeyButton(NoKey, ["Mitbauen"]) { Air = 5, IsFramed = true }
                    .Pressing(() => Send(new FortifyCommand(_squads, default, site.Place, site.Place, Joins: true)))
                    .Explain("Die ausgewählten Trupps helfen hier mit. Ein Rechtsklick auf die Baustelle geht auch."),
                new KeyButton(NoKey, ["Plan aufgeben"]) { Air = 5, IsFramed = true }
                    .Pressing(() => Send(new DropWorkCommand(site.Place)))
                    .Explain("Hier wird nicht weitergebaut, und die Markierung verschwindet. Was schon steht, bleibt."),
            ]);
        }
        // The place for these is drawn afterwards, so they need no target.
        AddGrid("Stellung bauen", [.. Works.Select(entry => Entry(entry.Shortcut, () => Build(_squads, entry.Kind))),
            .. Shelters.Where(_ => _engineers.Length > 0).Select(entry => Entry(entry.Shortcut, () => Build(_engineers, entry.Kind))),
            .. _engineers.Length > 0 ? new[] { Entry(Controls.Entrench, Entrench) } : []]);
        if (_engineers.Length > 0)
            AddGrid("Hindernisse", [.. Obstacles.Select(entry => Entry(entry.Shortcut, () => Build(_engineers, entry.Kind))),
                .. _target is null ? Array.Empty<Control>() : [Entry(Controls.ClearObstacles, Clear)]]);
        AddTitle("Verhalten");
    }

    /// <summary>What can be done, three side by side.</summary>
    private void AddGrid(string title, IReadOnlyList<Control> entries)
    {
        if (title.Length > 0) AddTitle(title);
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        foreach (var entry in entries)
        {
            entry.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            grid.AddChild(entry);
        }
        _rows.AddChild(grid);
    }

    private void AddTitle(string title)
    {
        var caption = MenuStyle.Caption(title, 13);
        caption.VerticalAlignment = VerticalAlignment.Bottom;
        caption.CustomMinimumSize = new Vector2(0, 24);
        _rows.AddChild(caption);
    }

    private static Control Entry(Shortcut shortcut, Action press) => new KeyButton(shortcut, [shortcut.Label]) { Air = 5, IsFramed = true }.Pressing(press);

    private void AddRow(Setting setting, Func<int, ConductCommand> change)
    {
        var row = new HBoxContainer().Explain(setting.Help);
        var name = MenuStyle.Text(setting.Label, 15, MenuStyle.FaintLight);
        name.CustomMinimumSize = new Vector2(118, 0);
        row.AddChild(name);
        // The arrow keys belong to the camera during a battle.
        var choices = new ChoiceRow(setting, 15, choice =>
        {
            setting.Choice = choice;
            _send?.Invoke(change(choice));
        }).WithoutFocus();
        choices.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(choices);
        _rows.AddChild(row);
    }
}
