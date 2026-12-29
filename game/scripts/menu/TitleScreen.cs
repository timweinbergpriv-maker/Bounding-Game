using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>First screen of the game: map, name and main menu.</summary>
public partial class TitleScreen : Control
{
    public const string Scene = "res://scenes/Title.tscn";

    private readonly Control _front = new() { MouseFilter = MouseFilterEnum.Ignore };
    private MenuEntry _operation = null!;
    private MenuEntry _defence = null!;
    private MenuEntry _practice = null!;
    private MenuEntry _multiplayer = null!;
    private MenuEntry _tutorial = null!;
    private MenuEntry _manual = null!;
    private MenuEntry _campaign = null!;
    private MenuEntry _load = null!;
    private MenuEntry _replays = null!;
    private MenuEntry _settings = null!;
    private MenuEntry _report = null!;
    private MenuEntry _licences = null!;
    private Label? _cutOff;

    public override void _Ready()
    {
        GameSettings.Load(GetWindow());
        RunLog.Start(GetTree());
        MenuSound.Start(GetTree());

        var backdrop = new MapBackdrop();
        AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        AddChild(_front);
        _front.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _front.AddChild(new Heading("BOUNDING", 208, MenuStyle.Ink) { Position = new Vector2(80, 54) });

        var menu = new MenuList(new Vector2(83, 350), MenuStyle.Ink);
        _front.AddChild(menu);
        _operation = Entry("Operation", "Karte aussuchen und gegen den Computer spielen. Du beginnst mit einem Stützpunkt und den ersten Trupps, baust auf, forderst Trupps an, nimmst Orte ein und sicherst deinen Nachschub.", () => OpenMatch(GameMode.Operation, _operation));
        _defence = Entry("Verteidigung", "Halte eine Stellung gegen den Computer. Er greift in Wellen an, jede stärker als die vorige. Dazwischen hast du Zeit, dich einzugraben und Verstärkung zu holen.", () => OpenMatch(GameMode.Defence, _defence));
        _practice = Entry("Übungsplatz", "Stelle beide Seiten selbst auf, so groß und gemischt, wie du willst, und sieh zu, wie das Gefecht ausgeht. Du kannst jederzeit eingreifen.", () => OpenMatch(GameMode.Sandbox, _practice));
        _multiplayer = Entry("Mehrspieler", "Spiele gegen andere, zwei gegen zwei oder gemeinsam gegen den Computer, über das Internet oder im selben Netzwerk.", OpenMultiplayer);
        _tutorial = Entry("Tutorial", "Der kurze Einstieg für Neue und alle Abschnitte zum Nachholen.", OpenTutorial);
        _manual = Entry("Nachschlagewerk", "Alles über Trupps, Waffen, Fahrzeuge, Gebäude, Befehle und Regeln, mit Zahlen.", OpenManual);
        _campaign = Entry("Kampagne", "Führe einen Zug durch ein Jahr Krieg. Der erste Einsatz ist spielbar.", OpenCampaign);
        _load = Entry("Spiel laden", "Setzt ein gespeichertes Spiel fort.", OpenSaves);
        _settings = Entry("Einstellungen", "Grafik, Ton, Befehle und Tasten.", OpenSettings);
        // Whoever has never played finds the way in here, until he has been through it.
        var isBeginner = !LessonProgress.HasPlayedOperation && (LessonProgress.IsNew ? !ReplayFiles.Any : Tutorial.Path.Any(LessonProgress.IsDone));
        MenuEntry? wayIn = null;
        if (isBeginner)
        {
            wayIn = LessonProgress.NextOnPath == Tutorial.Path[0]
                ? Entry("Erste Schritte", "Zeigt dir in wenigen Minuten, wie du deine Trupps führst und angreifst. Danach führst du dein erstes kleines Gefecht.", ContinueWayIn)
                : Entry("Einstieg fortsetzen", "Macht weiter, wo du im Einstieg aufgehört hast.", ContinueWayIn);
            menu.Add(wayIn);
        }
        menu.Add(_operation);
        menu.Add(_defence);
        menu.Add(_practice);
        menu.Add(_multiplayer);
        menu.Add(_tutorial);
        menu.Add(_manual);
        menu.Add(_campaign);
        menu.Add(_load);
        _replays = Entry("Wiederholungen", "Zeigt eine frühere Partie noch einmal, auf Wunsch mit beiden Seiten.", OpenReplays);
        if (ReplayFiles.Any) menu.Add(_replays);
        menu.Add(_settings);
        _report = Entry("Fehler melden", "Erstellt eine Datei mit allem, was beim Suchen eines Fehlers hilft. Verschickt wird nichts.", OpenReport);
        menu.Add(_report);
        _licences = Entry("Lizenzen", "Wessen Klänge, Schrift und Programme im Spiel stecken.", OpenLicences);
        menu.Add(_licences);
        menu.AddLast(Entry("Spiel beenden", "Schließt das Spiel.", () => GetTree().Quit()));
        if (RunLog.WasCutOff)
        {
            _cutOff = MenuStyle.Text("Das Spiel wurde beim letzten Mal unerwartet beendet. Was automatisch gesichert wurde, steht unter „Spiel laden“.\nMit „Fehler melden“ kannst du eine Datei darüber erstellen.", 18, MenuStyle.Ink);
            _front.AddChild(_cutOff);
            _cutOff.Position = new Vector2(83, 270);
        }
        else if (isBeginner && LessonProgress.IsNew)
        {
            var welcome = MenuStyle.Text("Zum ersten Mal hier? „Erste Schritte“ bringt dich in wenigen Minuten zu deinem ersten Angriff.", 18, MenuStyle.Ink);
            _front.AddChild(welcome);
            welcome.Position = new Vector2(83, 290);
        }
        (wayIn ?? _operation).GrabFocus();
        if (CampaignFile.Latest is not { } latest) return;
        CampaignFile.Latest = null;
        Show(close => new EndingScreen(latest.Mission, latest.Before, latest.Ending, close), OpenCampaign);
    }

    private static MenuEntry Entry(string text, string help, System.Action pressed) =>
        new MenuEntry(text, MenuStyle.Ink, new Color(MenuStyle.Ink, 0.5f), pressed).Explain(help);

    private void ContinueWayIn()
    {
        if (LessonProgress.NextOnPath is { } lesson) TutorialScreen.Play(this, lesson);
        else FirstOperation.Start(GetTree());
    }

    private void OpenMatch(GameMode mode, MenuEntry entry)
    {
        _front.Hide();
        MatchScreen screen = null!;
        screen = new MatchScreen(() =>
        {
            screen.QueueFree();
            _front.Show();
            entry.GrabFocus();
        }, mode);
        AddChild(screen);
    }

    private void OpenTutorial()
    {
        _front.Hide();
        TutorialScreen screen = null!;
        screen = new TutorialScreen(() =>
        {
            screen.QueueFree();
            _front.Show();
            _tutorial.GrabFocus();
        });
        AddChild(screen);
    }

    private void OpenMultiplayer() => Show(close => new MultiplayerScreen(close), () =>
    {
        _front.Show();
        _multiplayer.GrabFocus();
    });

    private void OpenReport() => Show(close => new ReportScreen(close), () =>
    {
        _front.Show();
        if (_cutOff is not null) _cutOff.Visible = RunLog.WasCutOff;
        _report.GrabFocus();
    });

    private void OpenReplays() => Show(close => new ReplayScreen(close), () =>
    {
        _front.Show();
        _replays.GrabFocus();
    });

    private void OpenLicences() => Show(close => new LicenceScreen(close), () =>
    {
        _front.Show();
        _licences.GrabFocus();
    });

    private void OpenManual() => Show(close => new ManualScreen(close), () =>
    {
        _front.Show();
        _manual.GrabFocus();
    });

    private void OpenCampaign() => Show(close => new CampaignScreen(close), () =>
    {
        _front.Show();
        _campaign.GrabFocus();
    });

    /// <summary>Shows a page in place of the menu.</summary>
    private void Show(System.Func<System.Action, MenuPage> create, System.Action then)
    {
        _front.Hide();
        MenuPage page = null!;
        page = create(() =>
        {
            page.QueueFree();
            then();
        });
        AddChild(page);
    }

    private void OpenSaves()
    {
        _front.Hide();
        SavesScreen screen = null!;
        screen = SavesScreen.ToLoad(() =>
        {
            screen.QueueFree();
            _front.Show();
            _load.GrabFocus();
        });
        AddChild(screen);
    }

    private void OpenSettings()
    {
        _front.Hide();
        SettingsScreen screen = null!;
        screen = new SettingsScreen(() =>
        {
            screen.QueueFree();
            _front.Show();
            _settings.GrabFocus();
        });
        AddChild(screen);
    }
}
