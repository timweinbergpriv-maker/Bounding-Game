using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The card at the target: deeds that a squad does there at once, and how it moves there.</summary>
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
    ];

    /// <summary>What a squad can build at the target.</summary>
    private static readonly (Shortcut Shortcut, WorkKind Kind)[] Works =
    [
        (Controls.DigHoles, WorkKind.Foxhole),
        (Controls.DigTrench, WorkKind.Trench),
        (Controls.StackSandbags, WorkKind.Sandbags),
    ];

    private readonly VBoxContainer _rows = new();
    private readonly Label _title = MenuStyle.Text("", 16, MenuStyle.FaintLight);
    private Setting _approach = null!;
    private Setting _freedom = null!;
    private Setting _fireRule = null!;
    private Setting _formation = null!;
    private Action<Command>? _send;
    private int[] _squads = [];
    private System.Numerics.Vector2 _target;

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

    public static string NameOf(Deed deed) => Array.Find(Deeds, entry => entry.Deed == deed).Shortcut.Label;

    public static string NameOf(WorkKind kind) => Array.Find(Works, entry => entry.Kind == kind).Shortcut.Label;

    /// <summary>Opens the card next to a point of the screen, filled with the player's defaults.</summary>
    public void Open(Vector2 screen, System.Numerics.Vector2 target, int[] squads, Formation formation, Action<Command> send)
    {
        (_target, _squads, _send) = (target, squads, send);
        _title.Text = squads.Length == 1 ? "Befehl für einen Trupp" : $"Befehl für {squads.Length} Trupps";
        _approach = GameSettings.OrderApproach.Copy();
        _freedom = GameSettings.OrderFreedom.Copy();
        _fireRule = GameSettings.OrderFireRule.Copy();
        _formation = new Setting("formation", "Formation", ["Keil", "Linie", "Reihe"], (int)formation, "Wie sich der Trupp am Ziel aufstellt.",
        [
            "Vorn einer, die anderen seitlich dahinter. Gut nach allen Seiten.",
            "Alle nebeneinander. Nach vorn kann jeder schießen.",
            "Alle hintereinander. Gut auf engen Wegen, nach vorn aber schwach.",
        ]);

        foreach (var row in _rows.GetChildren())
        {
            _rows.RemoveChild(row);
            row.QueueFree();
        }
        AddDeeds();
        foreach (var setting in new[] { _approach, _freedom, _fireRule, _formation }) AddRow(setting);
        AddButtons();

        Visible = true;
        ResetSize();
        var room = GetViewportRect().Size - Size - new Vector2(16, 16);
        // Beside the target, not on it: to the left when there is no room on the right.
        var x = screen.X + DistanceToTarget > room.X ? screen.X - DistanceToTarget - Size.X : screen.X + DistanceToTarget;
        Position = new Vector2(x, screen.Y - 40).Clamp(new Vector2(16, 16), room);
    }

    public void Close()
    {
        Visible = false;
        _send = null;
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible) return;
        if (input.IsActionPressed("ui_cancel")) Close();
        else if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter }) Move();
        else if (Array.FindIndex(Deeds, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var index) Send(Deeds[index].Deed);
        else if (Array.FindIndex(Works, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var work) Build(Works[work].Kind);
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void Send(Deed deed) => Send(new ActCommand(_squads, deed, _target));

    /// <summary>A single point: the squad lays the line through it, as long as it needs.</summary>
    private void Build(WorkKind kind) => Send(new FortifyCommand(_squads, kind, _target, _target));

    private void Move() => Send(new MoveCommand(_squads, new Order(_target, null,
        _formation.Pick(Formation.Wedge, Formation.Line, Formation.Column),
        ApproachOf(_approach), FreedomOf(_freedom), FireRuleOf(_fireRule))));

    private void Send(Command command)
    {
        var send = _send;
        Close();
        send?.Invoke(command);
    }

    public static Approach ApproachOf(Setting setting) => setting.Pick(Approach.Fast, Approach.Careful, Approach.Stealthy);
    public static Freedom FreedomOf(Setting setting) => setting.Pick(Freedom.Tight, Freedom.Normal, Freedom.Free);
    public static FireRule FireRuleOf(Setting setting) =>
        setting.Pick(FireRule.Free, FireRule.OnSight, FireRule.ReturnFire, FireRule.Hold);

    private void AddDeeds()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 20);
        foreach (var (shortcut, deed) in Deeds) row.AddChild(Entry(shortcut, () => Send(deed)));
        _rows.AddChild(WithoutFocus(row));

        var building = new HBoxContainer();
        building.AddThemeConstantOverride("separation", 20);
        var name = MenuStyle.Text("Stellung bauen", 16, MenuStyle.FaintLight);
        name.CustomMinimumSize = new Vector2(150, 0);
        building.AddChild(name);
        foreach (var (shortcut, kind) in Works) building.AddChild(Entry(shortcut, () => Build(kind)));
        _rows.AddChild(WithoutFocus(building));
        _rows.AddChild(new ColorRect { Color = new Color(MenuStyle.Light, 0.2f), CustomMinimumSize = new Vector2(0, 1) });
    }

    private static Control Entry(Shortcut shortcut, Action press)
    {
        var text = shortcut.Key == Key.None ? shortcut.Label : $"{shortcut.KeyName} {shortcut.Label}";
        return new ChoiceEntry(text, 16, press, isLight: true, isAction: true).Explain(shortcut);
    }

    private void AddRow(Setting setting)
    {
        var row = new HBoxContainer().Explain(setting.Help);
        var name = MenuStyle.Text(setting.Label, 16, MenuStyle.FaintLight);
        name.CustomMinimumSize = new Vector2(150, 0);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(WithoutFocus(new ChoiceRow(setting, 16, choice => setting.Choice = choice, isLight: true)));
        _rows.AddChild(row);
    }

    private void AddButtons()
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 30);
        row.AddChild(new ChoiceEntry("Abbrechen", 16, Close, isLight: true).Explain("Schließt die Karte, ohne etwas zu befehlen."));
        var move = new Button { Text = "Vorrücken", MouseDefaultCursorShape = CursorShape.PointingHand }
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
        _rows.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        _rows.AddChild(WithoutFocus(row));
    }

    /// <summary>The arrow keys belong to the camera during a battle.</summary>
    private static Control WithoutFocus(Control row)
    {
        foreach (var child in row.GetChildren())
            if (child is Button button) button.FocusMode = FocusModeEnum.None;
        return row;
    }
}
