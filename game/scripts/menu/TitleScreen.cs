using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>First screen of the game: map, name and main menu.</summary>
public partial class TitleScreen : Control
{
    public const string Scene = "res://scenes/Title.tscn";

    private readonly Control _front = new() { MouseFilter = MouseFilterEnum.Ignore };
    private MenuEntry _battle = null!;
    private MenuEntry _operation = null!;
    private MenuEntry _tutorial = null!;
    private MenuEntry _campaign = null!;
    private MenuEntry _load = null!;
    private MenuEntry _settings = null!;

    public override void _Ready()
    {
        GameSettings.Load(GetWindow());
        MenuSound.Start(GetTree());

        var backdrop = new MapBackdrop();
        AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        AddChild(_front);
        _front.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _front.AddChild(new Heading("BOUNDING", 208, MenuStyle.Ink) { Position = new Vector2(80, 54) });

        var menu = new MenuList(new Vector2(83, 350), MenuStyle.Ink);
        _front.AddChild(menu);
        _battle = Entry("Gefecht", "Karte aussuchen und ein neues Gefecht gegen den Computer beginnen. Beide Seiten haben von Anfang an alle Trupps.", () => OpenMatch(GameMode.Battle));
        _operation = Entry("Operation", "Mit einem Stützpunkt und zwei Trupps beginnen, Gebäude bauen, Trupps anfordern, Orte einnehmen und den Nachschub sichern.", () => OpenMatch(GameMode.Operation));
        _tutorial = Entry("Tutorial", "Lerne in kurzen Abschnitten, wie du deine Trupps führst.", OpenTutorial);
        _campaign = Entry("Kampagne", "Führe einen Zug durch ein Jahr Krieg. Der erste Einsatz ist spielbar.", OpenCampaign);
        _load = Entry("Spiel laden", "Setzt ein gespeichertes Gefecht fort.", OpenSaves);
        _settings = Entry("Einstellungen", "Grafik, Ton, Befehle und Tasten.", OpenSettings);
        menu.Add(_battle);
        menu.Add(_operation);
        menu.Add(_tutorial);
        menu.Add(_campaign);
        menu.Add(_load);
        menu.Add(_settings);
        menu.Add(Entry("Beenden", "Schließt das Spiel.", () => GetTree().Quit()));
        // Whoever has never played finds the way in here.
        (LessonProgress.IsNew ? _tutorial : _battle).GrabFocus();
        if (CampaignFile.Latest is not { } latest) return;
        CampaignFile.Latest = null;
        Show(close => new EndingScreen(latest.Mission, latest.Before, latest.Ending, close), OpenCampaign);
    }

    private static MenuEntry Entry(string text, string help, System.Action pressed) =>
        new MenuEntry(text, MenuStyle.Ink, new Color(MenuStyle.Ink, 0.5f), pressed).Explain(help);

    private void OpenMatch(GameMode mode)
    {
        _front.Hide();
        MatchScreen screen = null!;
        screen = new MatchScreen(() =>
        {
            screen.QueueFree();
            _front.Show();
            (mode == GameMode.Operation ? _operation : _battle).GrabFocus();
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
