using System;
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
public partial class PauseMenu(bool matchGoesOn = false, bool canRestart = true, Action<string, SavedGame?>? save = null, Func<bool>? keep = null, Func<Action, Control>? report = null) : CanvasLayer
{
    private readonly Control _front = new();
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
        var shade = new ColorRect { Color = new Color(MenuStyle.Night, 0.72f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _front.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _front.AddChild(new Heading(matchGoesOn ? "Menü" : "Pause", 150, MenuStyle.Light) { Position = new Vector2(80, 120) });
        // Behind this menu the fight is seen to go on, and nobody should take that for a mistake.
        if (matchGoesOn) _front.AddChild(new Label { Text = "Die Partie läuft weiter.", Position = new Vector2(84, 292), LabelSettings = new LabelSettings { Font = MenuStyle.Regular, FontSize = 20, FontColor = MenuStyle.FaintLight } });
        var menu = new MenuList(new Vector2(83, 350), MenuStyle.Light);
        _front.AddChild(menu);
        _continue = Entry("Weiter", "Schließt das Menü.", Close);
        _settings = Entry("Einstellungen", "Grafik, Ton, Befehle und Tasten.", OpenSettings);
        menu.Add(_continue);
        if (save is not null)
        {
            _save = Entry("Speichern", "Speichert das Spiel unter einem Namen.", OpenSaving);
            _load = Entry("Laden", "Öffnet ein gespeichertes Spiel.", OpenLoading);
            menu.Add(_save);
            menu.Add(_load);
        }
        _manual = Entry("Nachschlagewerk", "Alles über Trupps, Waffen, Fahrzeuge, Gebäude, Befehle und Regeln, mit Zahlen.", () => Open(new ManualScreen(CloseScreen), _manual));
        menu.Add(_manual);
        menu.Add(_settings);
        if (report is not null)
        {
            _report = Entry("Fehler melden", "Erstellt eine Datei mit allem, was beim Suchen eines Fehlers hilft. Verschickt wird nichts.", () => Open(report(CloseScreen), _report));
            menu.Add(_report);
        }
        if (canRestart) menu.Add(EndsMatch("Neu beginnen", "Beginnt noch einmal von vorn.", () => GetTree().ReloadCurrentScene()));
        menu.Add(EndsMatch("Zum Hauptmenü", "Verlässt die Partie und geht zurück zum Hauptmenü.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene)));
        menu.AddLast(EndsMatch("Spiel beenden", "Verlässt die Partie und schließt das Spiel.", () => GetTree().Quit()));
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
        Controls.IsInMenu = matchGoesOn;
        _continue.GrabFocus();
    }

    private void Close()
    {
        Visible = false;
        GetTree().Paused = false;
        Controls.IsInMenu = false;
        _isSaved = false;
        if (save is not null) _save.Text = "Speichern";
    }

    private static MenuEntry Entry(string text, string help, Action pressed) =>
        new MenuEntry(text, MenuStyle.Light, MenuStyle.FaintLight, pressed).Explain(help);

    /// <summary>Takes a second click, unless the match has just been saved.</summary>
    private MenuEntry EndsMatch(string text, string help, Action end)
    {
        MenuEntry entry = null!;
        var ask = new SecondClick(() => entry, () => IsKept() ? null : save is null
            ? Words.Of($"{text}? Der Stand geht verloren.")
            : Words.Of($"{text}? Was nicht gespeichert ist, geht verloren."));
        entry = Entry(text, help, () => ask.Press(() =>
        {
            GetTree().Paused = false;
            end();
        }));
        ask.Watch();
        return entry;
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
