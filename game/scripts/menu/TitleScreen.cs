using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>First screen of the game: the main menu above a small battle. Every tab is a page, and the first one offers the next thing to do.</summary>
public partial class TitleScreen : Control
{
    public const string Scene = "res://scenes/Title.tscn";

    private const float StartWidth = 440;
    private const int Side = 60;

    /// <summary>The name and the button, which only the first tab shows.</summary>
    private readonly Control _start = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly TopBar _bar = new();
    private Label? _cutOff;
    private MenuEntry _next = null!;
    private MenuPage? _page;

    /// <summary>In the order of the bar.</summary>
    private enum Tab
    {
        Start,
        NewGame,
        Campaign,
        Multiplayer,
        Learn,
        Saves,
    }

    public override void _Ready()
    {
        GameSettings.Load(GetWindow());
        RunLog.Start(GetTree());
        MenuSound.Start(GetTree());

        AddChild(new Backdrop());
        AddChild(_start);
        _start.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // Darker on the side of the button and below, so that the picture stays clear where something happens.
        var side = MenuStyle.Fade(MenuStyle.Night, [0, 0.5f, 1], [0.85f, 0.45f, 0], Vector2.Zero, Vector2.Right);
        _start.AddChild(side);
        side.SetAnchorsPreset(LayoutPreset.FullRect);
        side.AnchorRight = 0.64f;
        var foot = MenuStyle.Fade(MenuStyle.Night, [0, 1], [0, 0.7f], Vector2.Zero, Vector2.Down);
        _start.AddChild(foot);
        foot.SetAnchorsPreset(LayoutPreset.FullRect);
        foot.AnchorTop = 0.62f;
        _start.AddChild(new Heading("BOUNDING", 158, MenuStyle.Light) { Position = new Vector2(Side, 122) });

        var corner = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        corner.AddThemeConstantOverride("separation", 16);
        _start.AddChild(corner);
        corner.SetAnchorsPreset(LayoutPreset.BottomLeft);
        corner.GrowVertical = GrowDirection.Begin;
        (corner.OffsetLeft, corner.OffsetRight, corner.OffsetTop, corner.OffsetBottom) = (Side, Side + StartWidth, -96, -96);
        if (RunLog.WasCutOff)
        {
            _cutOff = MenuStyle.Text("Das Spiel wurde beim letzten Mal unerwartet beendet. Was automatisch gesichert wurde, findest du unter „Spielstände“. "
                + "Einen Fehlerbericht erstellst du unter „Einstellungen“ auf der Seite „Über“.", 16, MenuStyle.Light);
            _cutOff.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            corner.AddChild(_cutOff);
        }
        corner.AddChild(_next = NextStep());

        AddChild(_bar);
        AddTab("Start", "Zurück zum Anfang.", null);
        AddTab("Neues Spiel", "Spielart, Karte und Gegner aussuchen und losspielen.", close => new MatchScreen(close) { IsTab = true });
        AddTab("Kampagne", "Führe einen Zug durch ein Jahr Krieg. Der erste Einsatz ist spielbar.", close => new CampaignScreen(close, () => Open(Tab.Campaign)) { IsTab = true });
        AddTab("Mehrspieler", "Spiele gegen andere, zwei gegen zwei oder gemeinsam gegen den Computer, über das Internet oder im selben Netzwerk.", close => new MultiplayerScreen(close) { IsTab = true });
        AddTab("Lernen", "Der Einstieg für Neue, Übungen zu allen Themen und das Nachschlagewerk.", close => new LearnScreen(close) { IsTab = true });
        AddTab("Spielstände", "Gespeicherte Spiele fortsetzen und frühere Partien noch einmal ansehen.", close => SavesScreen.ForTitle(close));
        _bar.AddRight(new IconButton(Glyph.Settings, () => OpenAbove(close => new SettingsScreen(close)), "Einstellungen", isBare: false).Explain("Spiel, Bild, Ton und Steuerung."));
        _bar.AddRight(new IconButton(Glyph.Leave, () => GetTree().Quit(), "Beenden", isBare: false).Explain("Schließt das Spiel."));

        Open(Tab.Start);
        if (CampaignFile.Latest is not { } latest) return;
        CampaignFile.Latest = null;
        OpenAbove(close => new EndingScreen(latest.Mission, latest.Before, latest.Ending, close), then: () => Open(Tab.Campaign));
    }

    /// <summary>The one thing that most players will want now: to learn the game, to go on with the last match or to begin one.</summary>
    private MenuEntry NextStep()
    {
        if (SaveFiles.List().FirstOrDefault(game => game.Info is { IsLoadable: true }) is { } last)
            return Entry("Weiterspielen", "Lädt deinen letzten Spielstand. Das Spiel beginnt in der Pause.", () => GoOn(last), Words.Of($"Stand von {SavesScreen.When(last.Info?.SavedAt ?? last.ChangedAt)}"));
        // Whoever has never played finds the way in here, until he has been through it.
        var isBeginner = !LessonProgress.HasPlayedOperation && (LessonProgress.IsNew ? !ReplayFiles.Any : Tutorial.Path.Any(LessonProgress.IsDone));
        if (!isBeginner) return Entry("Neues Spiel", "Spielart, Karte und Gegner aussuchen und losspielen.", () => Open(Tab.NewGame), "Karte und Gegner aussuchen");
        return LessonProgress.NextOnPath == Tutorial.Path[0]
            ? Entry("Erste Schritte", "Zeigt dir in wenigen Minuten, wie du deine Trupps führst und angreifst. Danach führst du dein erstes kleines Gefecht.", ContinueWayIn, "In wenigen Minuten zum ersten Angriff")
            : Entry("Weiterlernen", "Macht weiter, wo du im Einstieg aufgehört hast.", ContinueWayIn, "Den Einstieg fortsetzen");

        static MenuEntry Entry(string text, string help, Action pressed, string note) => new MenuEntry(text, pressed, note, isMain: true).Explain(help);
    }

    private void GoOn(SavedGame game)
    {
        try
        {
            SaveFiles.GoOn(GetTree(), game);
        }
        catch (Exception problem)
        {
            // The list of all of them says what is wrong with it.
            GD.PushWarning($"Laden: {problem}");
            Open(Tab.Saves);
        }
    }

    private void ContinueWayIn()
    {
        if (LessonProgress.NextOnPath is { } lesson) LearnScreen.Play(this, lesson);
        else FirstOperation.Start(GetTree());
    }

    private void Open(Tab tab) => _bar.Open((int)tab);

    /// <param name="create">Creates the page below the bar. Without it the tab shows the name of the game.</param>
    private void AddTab(string name, string help, Func<Action, MenuPage>? create) => _bar.AddTab(name, help, () =>
    {
        _page?.QueueFree();
        _page = create?.Invoke(() => Open(Tab.Start));
        _start.Visible = _page is null;
        if (_page is not null) AddChild(_page);
        else ShowStart();
    });

    private void ShowStart()
    {
        if (_cutOff is not null) _cutOff.Visible = RunLog.WasCutOff;
        _next.GrabFocus();
    }

    /// <summary>Shows a page in place of the whole menu until it is closed.</summary>
    private void OpenAbove(Func<Action, MenuPage> create, Action? then = null)
    {
        var focus = GetViewport().GuiGetFocusOwner();
        List<Control> hidden = [_bar, _page is null ? _start : _page];
        foreach (var part in hidden) part.Hide();
        // A page that cannot be seen must not take Escape for itself.
        _page?.SetProcessUnhandledInput(false);
        MenuPage page = null!;
        page = create(() =>
        {
            page.QueueFree();
            foreach (var part in hidden) part.Show();
            _page?.SetProcessUnhandledInput(true);
            if (then is not null) then();
            else if (_page is null) ShowStart();
            else if (IsInstanceValid(focus)) focus?.GrabFocus();
        });
        AddChild(page);
    }
}
