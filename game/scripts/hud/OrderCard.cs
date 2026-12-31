using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The card at a target: all that the selected squads can do there. What needs no target stands on the
/// <see cref="SquadPlate"/>, and only there.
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
        (Controls.Grenade, Deed.Grenade),
        (Controls.Bombard, Deed.Bombard),
    ];

    /// <summary>The ways to attack the enemy at the target, the leaders' own way first: that is what a right click on him means.</summary>
    private static readonly (Shortcut Shortcut, AttackWay Way)[] Attacks =
    [
        (Controls.AttackInBounds, AttackWay.Bounds),
        (Controls.AttackByStorm, AttackWay.Storm),
        (Controls.AttackByFire, AttackWay.Fire),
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
    private readonly Label _title = MenuStyle.Text("", 17, MenuStyle.Light);
    private readonly Label _distance = MenuStyle.Text("", 13, MenuStyle.FaintLight);
    private Action<Command>? _send;
    private int[] _squads = [];
    private int[] _fliers = [];
    private int[] _engineers = [];
    private System.Numerics.Vector2? _target;
    private bool _canBombard;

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
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 0);
        content.AddChild(HudPlate.Inset(head, 14, 8));
        content.AddChild(MenuStyle.Rule());
        _rows.AddThemeConstantOverride("separation", 5);
        content.AddChild(HudPlate.Inset(_rows, 14, 11));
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

    /// <summary>Whether the bridge at a point on the ground has been blown up, or null where there is none.</summary>
    public Func<System.Numerics.Vector2, bool?> IsBridgeDown { get; set; } = _ => null;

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
        Deed.Demolish => "Brücke sprengen",
        Deed.Mend => "Brücke reparieren",
        _ when SquadPlate.ShortcutOf(deed) is { } shortcut => shortcut.Label,
        _ => Deeds.Concat(Flights).First(entry => entry.Deed == deed).Shortcut.Label,
    };

    public static string NameOf(AttackWay way) => Attacks.First(entry => entry.Way == way).Shortcut.Label;

    public static string NameOf(WorkKind kind) => ShortcutOf(kind).Label;

    public static Shortcut ShortcutOf(WorkKind kind) => Works.Concat(Shelters).Concat(Obstacles).First(entry => entry.Kind == kind).Shortcut;

    /// <summary>Opens the card beside a target, which stands at this point of the screen. Only squads with a heavy weapon can bombard it.</summary>
    public void OpenAt(Vector2 screen, System.Numerics.Vector2 target, int[] squads, bool canBombard, Action<Command> send)
    {
        _canBombard = canBombard;
        Fill(target, squads, send);
        // Beside the target, not on it: to the left when there is no room on the right.
        var x = screen.X + DistanceToTarget > Room.X ? screen.X - DistanceToTarget - Size.X : screen.X + DistanceToTarget;
        Place(new Vector2(x, screen.Y - 40));
    }

    private Vector2 Room => GetViewportRect().Size - Size - new Vector2(16, 16);

    private void Place(Vector2 corner) => Position = corner.Clamp(new Vector2(16, 16), Room);

    private void Fill(System.Numerics.Vector2 target, int[] squads, Action<Command> send)
    {
        (_target, _squads, _send) = (target, squads, send);
        _fliers = FliersAmong(squads);
        _engineers = EngineersAmong(squads);
        var whom = squads.Length == 1 ? CallSignOf(squads[0]) : Words.Of($"{squads.Length} Trupps");
        _distance.Text = Words.Of($"{DistanceTo(squads, target):0} m");
        _title.Text = Words.Of($"Befehl für {whom}");
        foreach (var row in _rows.GetChildren())
        {
            _rows.RemoveChild(row);
            row.QueueFree();
        }
        AddDeeds();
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
        else if (_target is not null && input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter }) Move();
        else if (_target is not null && Array.FindIndex(Attacks, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var attack) Attack(Attacks[attack].Way);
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

    private bool IsPossible(Deed deed) => deed != Deed.Bombard || _canBombard;

    private void Send(Deed deed) => Send(new ActCommand(_squads, deed, _target ?? default));

    private void Fly(Deed deed) => Send(new ActCommand(_fliers, deed, _target ?? default));

    private void Move()
    {
        if (_target is { } target) Send(new MoveCommand(_squads, new Order(target, null, null, null, null, null)));
    }

    /// <summary>How they go is left to what is set for each squad, as with a right click on the enemy.</summary>
    private void Attack(AttackWay way)
    {
        if (_target is { } target) Send(new AttackCommand(_squads, new Order(target, null, null, null, null, null), way));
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
        _rows.AddChild(new KeyButton(MoveKey, ["Hierhin vorrücken"]) { TextSize = 16, Air = 8, IsMarked = true }
            .Pressing(Move).Explain("Der Trupp geht zu dieser Stelle, so wie es auf seiner Tafel unter „Verhalten“ eingestellt ist. Eingabetaste geht auch."));
        if (_target is not null) AddGrid("Angreifen", [.. Attacks.Select(entry => Entry(entry.Shortcut, () => Attack(entry.Way)))]);
        AddGrid("Auf diese Stelle", [.. Deeds.Where(entry => IsPossible(entry.Deed)).Select(entry => Entry(entry.Shortcut, () => Send(entry.Deed)))]);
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
        if (_engineers.Length > 0 && _target is { } bridge && IsBridgeDown(bridge) is { } isDown)
        {
            var rules = Balance.Default.Bridges;
            AddGrid("Brücke",
            [
                isDown ? BridgeEntry(Deed.Mend, "Reparieren", Words.Of($"Die Pioniere legen eine Behelfsbrücke über die Lücke. Vier Mann brauchen dafür {rules.MendSeconds:0} Sekunden. Kostet in einer Operation {rules.MendCost:0} Nachschub. Ein Rechtsklick auf die Trümmer geht auch."))
                    : BridgeEntry(Deed.Demolish, "Sprengen", Words.Of($"Die Pioniere bringen Ladungen an und gehen in Deckung. Dann fliegt die Brücke in die Luft, sobald alle deine Leute mindestens {rules.ClearMetres:0} m weg sind. Vier Mann brauchen dafür {rules.ChargeSeconds:0} Sekunden. Kostet in einer Operation {rules.ChargeCost:0} Nachschub.")),
            ]);
        }
        // Where these go is drawn afterwards.
        AddGrid(_engineers.Length > 0 ? "Stellung bauen" : "Eingraben", [.. Works.Select(entry => Entry(entry.Shortcut, () => Build(_squads, entry.Kind))),
            .. Shelters.Where(_ => _engineers.Length > 0).Select(entry => Entry(entry.Shortcut, () => Build(_engineers, entry.Kind))),
            .. _engineers.Length > 0 ? new[] { Entry(Controls.Entrench, Entrench) } : []]);
        if (_engineers.Length > 0)
            AddGrid("Hindernisse", [.. Obstacles.Select(entry => Entry(entry.Shortcut, () => Build(_engineers, entry.Kind))), Entry(Controls.ClearObstacles, Clear)]);
    }

    private Control BridgeEntry(Deed deed, string label, string help) =>
        new KeyButton(NoKey, [label]) { Air = 5, IsFramed = true }.Pressing(() => Send(new ActCommand(_engineers, deed, _target ?? default))).Explain(help);

    /// <summary>What can be done, two side by side, or three with all that engineers can do.</summary>
    private void AddGrid(string title, IReadOnlyList<Control> entries)
    {
        AddTitle(title);
        var grid = new GridContainer { Columns = _engineers.Length > 0 ? 3 : 2 };
        grid.AddThemeConstantOverride("h_separation", 5);
        grid.AddThemeConstantOverride("v_separation", 5);
        foreach (var entry in entries)
        {
            entry.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            grid.AddChild(entry);
        }
        _rows.AddChild(grid);
    }

    private void AddTitle(string title)
    {
        var caption = MenuStyle.Caption(title, 12);
        caption.VerticalAlignment = VerticalAlignment.Bottom;
        caption.CustomMinimumSize = new Vector2(0, 21);
        _rows.AddChild(caption);
    }

    private static Control Entry(Shortcut shortcut, Action press) => new KeyButton(shortcut, [shortcut.Label]) { Air = 5, IsFramed = true }.Pressing(press);
}
