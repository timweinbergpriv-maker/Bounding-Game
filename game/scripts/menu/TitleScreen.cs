using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>First screen of the game: a small battle, the name and the main menu.</summary>
public partial class TitleScreen : Control
{
    public const string Scene = "res://scenes/Title.tscn";

    private const float MenuWidth = 400;
    private const int Side = 60;

    private readonly Control _front = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly VBoxContainer _corner = new() { MouseFilter = MouseFilterEnum.Ignore };
    private Label? _cutOff;

    public override void _Ready()
    {
        GameSettings.Load(GetWindow());
        RunLog.Start(GetTree());
        MenuSound.Start(GetTree());

        AddChild(new Backdrop());
        AddChild(_front);
        _front.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // Darker on the side of the menu and below, so that the picture stays clear where something happens.
        var side = MenuStyle.Fade(MenuStyle.Night, [0, 0.5f, 1], [0.85f, 0.45f, 0], Vector2.Zero, Vector2.Right);
        _front.AddChild(side);
        side.SetAnchorsPreset(LayoutPreset.FullRect);
        side.AnchorRight = 0.64f;
        var foot = MenuStyle.Fade(MenuStyle.Night, [0, 1], [0, 0.7f], Vector2.Zero, Vector2.Down);
        _front.AddChild(foot);
        foot.SetAnchorsPreset(LayoutPreset.FullRect);
        foot.AnchorTop = 0.62f;

        _front.AddChild(new Heading("BOUNDING", 158, MenuStyle.Light) { Position = new Vector2(Side, 122) });

        _corner.AddThemeConstantOverride("separation", 16);
        _front.AddChild(_corner);
        _corner.SetAnchorsPreset(LayoutPreset.BottomLeft);
        _corner.GrowVertical = GrowDirection.Begin;
        (_corner.OffsetLeft, _corner.OffsetRight, _corner.OffsetTop, _corner.OffsetBottom) = (Side, Side + MenuWidth, -96, -96);

        // Whoever has never played finds the way in here, until he has been through it.
        var isBeginner = !LessonProgress.HasPlayedOperation && (LessonProgress.IsNew ? !ReplayFiles.Any : Tutorial.Path.Any(LessonProgress.IsDone));
        AddNotice();
        var play = NewList();
        if (isBeginner)
        {
            if (LessonProgress.NextOnPath == Tutorial.Path[0])
                play.Add("Erste Schritte", "Zeigt dir in wenigen Minuten, wie du deine Trupps führst und angreifst. Danach führst du dein erstes kleines Gefecht.", ContinueWayIn, "In wenigen Minuten zum ersten Angriff", isMain: true);
            else play.Add("Weiterlernen", "Macht weiter, wo du im Einstieg aufgehört hast.", ContinueWayIn, "Den Einstieg fortsetzen", isMain: true);
        }
        play.Add("Operation", "Karte aussuchen und gegen den Computer spielen. Du beginnst mit einem Stützpunkt und den ersten Trupps, baust auf, forderst Trupps an, nimmst Orte ein und sicherst deinen Nachschub.",
            () => Open(close => new MatchScreen(close)), isBeginner ? "Stützpunkt und Orte" : "Stützpunkt aufbauen und Orte einnehmen", isMain: !isBeginner);
        play.Add("Verteidigung", "Halte eine Stellung gegen den Computer. Er greift in Wellen an, jede stärker als die vorige. Dazwischen hast du Zeit, dich einzugraben und Verstärkung zu holen.",
            () => Open(close => new MatchScreen(close, GameMode.Defence)), "Angriffswellen abwehren");
        play.Add("Mehrspieler", "Spiele gegen andere, zwei gegen zwei oder gemeinsam gegen den Computer, über das Internet oder im selben Netzwerk.",
            () => Open(close => new MultiplayerScreen(close)), "Gegeneinander oder gemeinsam");
        play.Add("Übungsplatz", "Stelle beide Seiten selbst auf, so groß und gemischt, wie du willst, und sieh zu, wie das Gefecht ausgeht. Du kannst jederzeit eingreifen.",
            () => Open(close => new MatchScreen(close, GameMode.Sandbox)), "Beide Seiten selbst aufstellen");
        var campaign = NewList();
        campaign.Add("Zwölf Kilometer", "Führe einen Zug durch ein Jahr Krieg. Der erste Einsatz ist spielbar.", OpenCampaign, "Ein Zug, ein Tal, ein Jahr Krieg", isMain: true);
        var learn = NewList();
        learn.Add("Tutorial", "Der kurze Einstieg für Neue und alle Abschnitte zum Nachholen.", () => Open(close => new TutorialScreen(close)), "Einstieg und alle Abschnitte", isMain: true);
        learn.Add("Nachschlagewerk", "Alles über Trupps, Waffen, Fahrzeuge, Gebäude, Befehle und Regeln, mit Zahlen.", () => Open(close => new ManualScreen(close)), "Trupps, Waffen, Regeln");
        var archive = NewList();
        archive.Add("Spiel laden", "Setzt ein gespeichertes Spiel fort.", () => Open(close => SavesScreen.ToLoad(close)), "Gespeicherte Spiele fortsetzen", isMain: true);
        if (ReplayFiles.Any) archive.Add("Wiederholungen", "Zeigt eine frühere Partie noch einmal, auf Wunsch mit beiden Seiten.", () => Open(close => new ReplayScreen(close)), "Frühere Partien ansehen");

        var bar = new TopBar();
        _front.AddChild(bar);
        MenuList[] lists = [play, campaign, learn, archive];
        AddTab("Spielen", "Operation, Verteidigung, Mehrspieler und Übungsplatz.", play);
        AddTab("Kampagne", "Einsätze mit einer Geschichte.", campaign);
        AddTab("Lernen", "Tutorial und Nachschlagewerk.", learn);
        AddTab("Archiv", "Gespeicherte Spiele und Wiederholungen.", archive);
        bar.AddRight(new IconButton(Glyph.Settings, () => Open(close => new SettingsScreen(close)), "Einstellungen", isBare: false).Explain("Grafik, Ton, Befehle und Tasten."));
        bar.AddRight(new IconButton(Glyph.Leave, () => GetTree().Quit(), "Beenden", isBare: false).Explain("Schließt das Spiel."));

        var foothold = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        foothold.AddThemeConstantOverride("separation", 8);
        foothold.AddChild(new IconButton(Glyph.Report, () => Open(close => new ReportScreen(close)), "Fehler melden").Explain("Erstellt eine Datei mit allem, was beim Suchen eines Fehlers hilft. Verschickt wird nichts."));
        foothold.AddChild(new IconButton(Glyph.Text, () => Open(close => new LicenceScreen(close)), "Lizenzen").Explain("Wessen Klänge, Schrift und Programme im Spiel stecken."));
        _front.AddChild(foothold);
        foothold.SetAnchorsPreset(LayoutPreset.BottomLeft);
        foothold.GrowVertical = GrowDirection.Begin;
        (foothold.OffsetLeft, foothold.OffsetTop, foothold.OffsetBottom) = (Side - 12, -26, -26);
        if (SaveFiles.List().FirstOrDefault(game => game.Info is { IsLoadable: true }) is { } last) AddLast(last);

        bar.Open(0);
        if (CampaignFile.Latest is not { } latest) return;
        CampaignFile.Latest = null;
        Open(close => new EndingScreen(latest.Mission, latest.Before, latest.Ending, close), then: OpenCampaign);

        void AddTab(string name, string help, MenuList list) => bar.AddTab(name, help, () =>
        {
            foreach (var other in lists) other.Visible = other == list;
            list.GetChild<MenuEntry>(0).GrabFocus();
        });
    }

    private MenuList NewList()
    {
        var list = new MenuList { Visible = false };
        _corner.AddChild(list);
        return list;
    }

    /// <summary>Something to say before the menu, if there is.</summary>
    private void AddNotice()
    {
        if (!RunLog.WasCutOff) return;
        _cutOff = MenuStyle.Text("Das Spiel wurde beim letzten Mal unerwartet beendet. Was automatisch gesichert wurde, findest du im Archiv. Mit „Fehler melden“ kannst du eine Datei darüber erstellen.", 16, MenuStyle.Light);
        _cutOff.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _corner.AddChild(_cutOff);
    }

    /// <summary>The match saved last, to go on with it at once.</summary>
    private void AddLast(SavedGame game)
    {
        var plate = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", MenuStyle.Plate(MenuStyle.Panel, MenuStyle.Line, 18, 14));
        var lines = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("separation", 4);
        plate.AddChild(lines);
        lines.AddChild(MenuStyle.Caption("Zuletzt gespielt", 14, MenuStyle.Amber));
        var name = MenuStyle.Text(game.Name, 24, MenuStyle.Light);
        name.LabelSettings.Font = MenuStyle.Bold;
        name.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        name.ClipText = true;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        lines.AddChild(name);
        lines.AddChild(MenuStyle.Text(SavesScreen.Describe(game.Info), 15, MenuStyle.FaintLight));
        lines.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore });
        lines.AddChild(new MenuEntry("Weiterspielen", () => GoOn(game), SavesScreen.When(game.Info?.SavedAt ?? game.ChangedAt), height: 46).Explain("Lädt diesen Spielstand. Das Spiel beginnt in der Pause."));
        _front.AddChild(plate);
        plate.SetAnchorsPreset(LayoutPreset.BottomRight);
        (plate.GrowVertical, plate.GrowHorizontal) = (GrowDirection.Begin, GrowDirection.Begin);
        (plate.OffsetLeft, plate.OffsetRight, plate.OffsetTop, plate.OffsetBottom) = (-Side - 344, -Side, -96, -96);
    }

    private void GoOn(SavedGame game)
    {
        try
        {
            SaveFiles.GoOn(GetTree(), game);
        }
        catch (System.Exception problem)
        {
            // The list of all of them says what is wrong with it.
            GD.PushWarning($"Laden: {problem}");
            Open(close => SavesScreen.ToLoad(close));
        }
    }

    private void ContinueWayIn()
    {
        if (LessonProgress.NextOnPath is { } lesson) TutorialScreen.Play(this, lesson);
        else FirstOperation.Start(GetTree());
    }

    private void OpenCampaign() => Open(close => new CampaignScreen(close));

    private void Open(System.Func<System.Action, MenuPage> create) => Open(create, null);

    /// <summary>Shows a page in place of the menu.</summary>
    private void Open(System.Func<System.Action, MenuPage> create, System.Action? then)
    {
        var focus = GetViewport().GuiGetFocusOwner();
        _front.Hide();
        MenuPage page = null!;
        page = create(() =>
        {
            page.QueueFree();
            if (then is not null)
            {
                then();
                return;
            }
            _front.Show();
            if (_cutOff is not null) _cutOff.Visible = RunLog.WasCutOff;
            if (IsInstanceValid(focus)) focus?.GrabFocus();
        });
        AddChild(page);
    }
}
