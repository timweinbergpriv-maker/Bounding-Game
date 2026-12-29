using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Menu over a running match. While it is open the whole match stands still, unless others
/// play in it: then the match goes on and is seen to go on behind the menu, and only this
/// player's orders wait (see <see cref="Controls.IsInMenu"/>).
/// </summary>
/// <param name="canRestart">Whether it is known how the match began.</param>
/// <param name="save">Saves the match under a name, in place of an older one if given. Without it there is no saving.</param>
/// <param name="keep">Saves the match by itself before it is left. False if it does not, and then the player is asked first.</param>
/// <param name="report">Creates the page to report an error, which closes itself with the given action.</param>
/// <param name="session">The running match, of which the menu shows how it stands.</param>
public partial class PauseMenu(bool matchGoesOn = false, bool canRestart = true, Action<string, SavedGame?>? save = null, Func<bool>? keep = null, Func<Action, Control>? report = null, IGameSession? session = null) : CanvasLayer
{
    private const float ListWidth = 420;
    private const int Side = 28;

    private readonly Control _front = new();
    private readonly VBoxContainer _standing = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private int _shownSecond;
    private MenuEntry _continue = null!;
    private MenuEntry _save = null!;
    private MenuEntry _load = null!;
    private MenuEntry _settings = null!;
    private MenuEntry _manual = null!;
    private MenuEntry _report = null!;

    /// <summary>True from saving until the match goes on: then nothing is lost by leaving it.</summary>
    private bool _isSaved;

    private Control? _screen;
    private MenuEntry? _openedFrom;

    public override void _Ready()
    {
        Layer = 10;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        AddChild(_front);
        _front.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var shade = MenuStyle.Fade(MenuStyle.Night, [0, 0.35f, 1], [0.88f, 0.76f, 0.45f], Vector2.Zero, Vector2.Right);
        _front.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _front.AddChild(new Heading(matchGoesOn ? "Menü" : "Pause", 112, MenuStyle.Light) { Position = new Vector2(60, 60) });
        _standing.Position = new Vector2(60, 226);
        _standing.CustomMinimumSize = new Vector2(400, 0);
        _standing.AddThemeConstantOverride("separation", 0);
        _front.AddChild(_standing);

        var plate = new PanelContainer();
        var ground = MenuStyle.Plate(new Color(MenuStyle.Night, 0.92f), across: Side, down: Side);
        (ground.BorderColor, ground.BorderWidthLeft) = (MenuStyle.Line, 1);
        plate.AddThemeStyleboxOverride("panel", ground);
        _front.AddChild(plate);
        plate.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.RightWide);
        plate.OffsetLeft = -ListWidth;
        plate.GrowHorizontal = Control.GrowDirection.Begin;
        var menu = new MenuList();
        plate.AddChild(menu);
        _continue = menu.Add("Weiter", "Schließt das Menü.", Close, isMain: true);
        if (save is not null)
        {
            _save = menu.Add("Speichern", "Speichert das Spiel unter einem Namen.", OpenSaving);
            _load = menu.Add("Laden", "Öffnet ein gespeichertes Spiel.", OpenLoading);
        }
        _settings = menu.Add("Einstellungen", "Grafik, Ton, Befehle und Tasten.", OpenSettings);
        _manual = menu.Add("Nachschlagewerk", "Alles über Trupps, Waffen, Fahrzeuge, Gebäude, Befehle und Regeln, mit Zahlen.", () => Open(new ManualScreen(CloseScreen), _manual));
        if (report is not null)
            _report = menu.Add("Fehler melden", "Erstellt eine Datei mit allem, was beim Suchen eines Fehlers hilft. Verschickt wird nichts.", () => Open(report(CloseScreen), _report));
        menu.AddSpace();
        if (canRestart) AddEnd(menu, "Neu beginnen", "Beginnt noch einmal von vorn.", () => GetTree().ReloadCurrentScene());
        AddEnd(menu, "Zum Hauptmenü", "Verlässt die Partie und geht zurück zum Hauptmenü.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene));
        AddEnd(menu, "Spiel beenden", "Verlässt die Partie und schließt das Spiel.", () => GetTree().Quit());
    }

    public override void _Notification(int what)
    {
        // Leaving the window would stop nothing in a match with others, so the menu stays away.
        if (what == NotificationApplicationFocusOut && IsNodeReady() && !Visible && !matchGoesOn && GameSettings.PauseInBackground.Pick(true, false)) Open();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        if (Visible) Close();
        else Open();
    }

    public override void _ExitTree() => Controls.IsInMenu = false;

    private void Open()
    {
        Visible = true;
        GetTree().Paused = true;
        ShowStanding();
        Controls.IsInMenu = matchGoesOn;
        _continue.GrabFocus();
    }

    private int Second => session is { Current: var now } ? (int)(now.Tick * Simulation.TickSeconds) : 0;

    public override void _Process(double delta)
    {
        if (Visible && matchGoesOn && Second != _shownSecond) ShowStanding();
    }

    /// <summary>How the match stands, as far as the player can know it.</summary>
    private void ShowStanding()
    {
        foreach (var child in _standing.GetChildren())
        {
            _standing.RemoveChild(child);
            child.QueueFree();
        }
        _shownSecond = Second;
        // Behind this menu the fight is seen to go on, and nobody should take that for a mistake.
        if (matchGoesOn)
        {
            _standing.AddChild(MenuStyle.Text("Die Partie läuft weiter.", 18, MenuStyle.Amber));
            _standing.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14), MouseFilter = Control.MouseFilterEnum.Ignore });
        }
        if (session is not { Current: var now }) return;
        var own = now.Soldiers.Where(man => man.Player == session.Player).ToList();
        var seconds = Second;
        AddLine("Spielzeit", $"{seconds / 60}:{seconds % 60:00}", "");
        if (own.Count > 0) AddLine("Einsatzfähige Soldaten", Words.Of($"{own.Count(man => man.IsFit)} von {own.Count}"), "");
        if (now.Operation is not { } operation) return;
        if (operation.Defence is { } defence)
        {
            AddLine("Welle", defence.Waves == 0 ? $"{defence.Wave}" : Words.Of($"{defence.Wave} von {defence.Waves}"), "");
            return;
        }
        _standing.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26), MouseFilter = Control.MouseFilterEnum.Ignore });
        AddLine("Stand", "Du", "Gegner", isHead: true);
        AddLine("Orte", $"{operation.Sites.Count(site => site.Owner == session.Player)}", $"{operation.Sites.Count(site => site.Owner == 1 - session.Player)}");
        AddLine("Rückhalt", $"{Mathf.CeilToInt(operation.Support)}", $"{Mathf.CeilToInt(operation.EnemySupport)}");
    }

    private void AddLine(string what, string mine, string theirs, bool isHead = false)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, isHead ? 30 : 40), MouseFilter = Control.MouseFilterEnum.Ignore };
        var name = isHead ? MenuStyle.Caption(what) : MenuStyle.Text(what, 18, MenuStyle.Light);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(name);
        // Without a figure for the other side the own one takes its place.
        foreach (var (text, color) in theirs.Length == 0 ? [(mine, MenuStyle.Light)] : new[] { (mine, TacticalSign.Own), (theirs, TacticalSign.Enemy) })
        {
            var figure = isHead ? MenuStyle.Caption(text) : MenuStyle.Text(text, 20, color);
            if (!isHead) figure.LabelSettings.Font = MenuStyle.Bold;
            figure.HorizontalAlignment = HorizontalAlignment.Right;
            figure.CustomMinimumSize = new Vector2(80, 0);
            row.AddChild(figure);
        }
        foreach (var label in row.GetChildren()) ((Label)label).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _standing.AddChild(row);
        _standing.AddChild(MenuStyle.Rule());
    }

    private void Close()
    {
        Visible = false;
        GetTree().Paused = false;
        Controls.IsInMenu = false;
        _isSaved = false;
        if (save is not null) _save.Text = "Speichern";
    }

    /// <summary>Takes a second click, unless the match has just been saved.</summary>
    private void AddEnd(MenuList menu, string text, string help, Action end)
    {
        MenuEntry entry = null!;
        var ask = new SecondClick(() => entry, () => IsKept() ? null : save is null
            ? Words.Of($"{text}? Der Stand geht verloren.")
            : Words.Of($"{text}? Was nicht gespeichert ist, geht verloren."));
        entry = menu.Add(text, help, () => ask.Press(() =>
        {
            GetTree().Paused = false;
            end();
        }));
        ask.Watch();
    }

    private void OpenSaving() => Open(SavesScreen.ToSave((name, replaced) =>
    {
        save!(name, replaced);
        _isSaved = true;
        _save.Text = "Gespeichert";
    }, CloseScreen), _save);

    private void OpenLoading() => Open(SavesScreen.ToLoad(CloseScreen, () => !IsKept()), _load);

    /// <summary>Whether nothing is lost by leaving the match now.</summary>
    private bool IsKept() => _isSaved || (_isSaved = keep?.Invoke() == true);

    private void OpenSettings() => Open(new SettingsScreen(CloseScreen), _settings);

    private void Open(Control screen, MenuEntry from)
    {
        (_screen, _openedFrom) = (screen, from);
        _front.Hide();
        AddChild(screen);
    }

    private void CloseScreen()
    {
        _screen?.QueueFree();
        _screen = null;
        _front.Show();
        _openedFrom?.GrabFocus();
    }
}
