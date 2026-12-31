using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>All settings, opened from the title screen or from the pause menu. Changes apply at once, and over a match the picture beside them shows it.</summary>
/// <param name="isInMatch">Opened over a match, whose own menu offers the way to report an error.</param>
public partial class SettingsScreen(Action close, bool isInMatch = false) : MenuPage("Einstellungen", close)
{
    private const float RowsWidth = 690;
    private const float HelpHeight = 210;

    private readonly RowList _rows = new();
    private readonly HelpPane _help = new();
    private readonly Control _window = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<Action> _refresh = [];
    /// <summary>For the pages that are no plain list of settings.</summary>
    private VBoxContainer _wide = null!;
    private MenuEntry _resetEntry = null!;
    private Action _reset = () => { };

    /// <summary>The battlefield stays in sight there, so that one sees at once what a setting does. Behind the main menu there is only a map.</summary>
    protected override Control? Window => isInMatch ? _window : null;

    protected override void Fill()
    {
        AddChild(_rows);
        _rows.SetAnchorsPreset(LayoutPreset.LeftWide);
        (_rows.OffsetLeft, _rows.OffsetRight, _rows.OffsetTop, _rows.OffsetBottom) = (Left, Left + RowsWidth, Top, -40);
        AddChild(_window);
        _window.SetAnchorsPreset(LayoutPreset.FullRect);
        (_window.OffsetLeft, _window.OffsetRight, _window.OffsetTop, _window.OffsetBottom) = (Left + RowsWidth + 50, -Right, Top, -Bottom - HelpHeight - 24);
        AddChild(_help);
        _help.SetAnchorsPreset(isInMatch ? LayoutPreset.BottomWide : LayoutPreset.FullRect);
        (_help.OffsetLeft, _help.OffsetRight, _help.OffsetTop, _help.OffsetBottom) = (Left + RowsWidth + 50, -Right, isInMatch ? -Bottom - HelpHeight : Top, -Bottom);
        _wide = AddColumn(0, 1);

        AddTab("Spiel", "Sprache, Schrift, Speichern und womit neue Trupps anfangen.",
            ("Allgemein", [GameSettings.Language, GameSettings.TextSize]),
            ("Speichern und Pause", [GameSettings.AutoSave, GameSettings.PauseInBackground]),
            ("Hinweise und Intro", [GameSettings.LessonHints, GameSettings.ShowIntro]),
            ("Womit neue Trupps anfangen", GameSettings.Orders));
        AddTab("Bild", "Anzeige, Farben der Seiten und Bildqualität.",
            ("Anzeige", [GameSettings.Display, .. DisplayServer.GetScreenCount() > 1 ? new[] { GameSettings.Screen } : [], GameSettings.VSync, GameSettings.FrameLimit, GameSettings.ShowFrameRate]),
            ("Farben der Seiten", [GameSettings.OwnColor, GameSettings.EnemyColor]),
            ("Qualität", [GameSettings.Quality, GameSettings.Resolution, GameSettings.Smoothing, GameSettings.Shadows, GameSettings.CornerShade]));
        AddTab("Ton", "Alle Lautstärken und der Funk.", ("Lautstärke", GameSettings.Sound), ("Funk", GameSettings.Radio));
        Bar.AddTab("Steuerung", "Kamera und alle Tasten.", ShowControls);
        Bar.AddTab("Über", isInMatch ? "Lizenzen und Fassung des Spiels." : "Lizenzen, Fassung des Spiels und Fehler melden.", ShowAbout);
        Bar.AddRight(MenuStyle.Text("Änderungen gelten sofort", 15, MenuStyle.FaintLight));
        _resetEntry = AddAction("Seite zurücksetzen", "Stellt alles auf dieser Seite wieder so ein wie am Anfang.", () => _reset());
        Bar.Open(0);
    }

    private void AddTab(string name, string help, params (string Name, IReadOnlyList<Setting> Settings)[] groups) => Bar.AddTab(name, help, () =>
    {
        ShowPage(isWide: false);
        _reset = () =>
        {
            GameSettings.Reset(GetWindow(), groups.SelectMany(group => group.Settings));
            Refresh();
        };
        foreach (var (group, members) in groups)
            foreach (var setting in members) AddRow(group, setting);
        _help.Show(groups[0].Settings[0]);
    });

    private void ShowControls()
    {
        ShowPage(isWide: true);
        var keys = new KeyList(text => Message.Text = text);
        _refresh.Add(keys.ShowKeys);
        _wide.AddChild(keys);
        _reset = () =>
        {
            Controls.Reset();
            GameSettings.Reset(GetWindow(), GameSettings.Camera);
            Refresh();
        };
    }

    private void ShowAbout()
    {
        ShowPage(isWide: true);
        _resetEntry.Hide();
        AddRow("Lizenzen", "Wessen Klänge, Schrift und Programme im Spiel stecken.", close => new LicenceScreen(close));
        if (!isInMatch) AddRow("Fehler melden", "Erstellt eine Datei mit allem, was beim Suchen eines Fehlers hilft. Verschickt wird nichts.", close => new ReportScreen(close));
        _wide.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });
        _wide.AddChild(MenuStyle.Text(Words.Of($"Fassung {ErrorReport.Version.Split('+')[0]}"), 16, MenuStyle.FaintLight));

        void AddRow(string title, string summary, Func<Action, MenuPage> create)
        {
            _wide.AddChild(new RowEntry(title, () => Open(create), titleWidth: 240).With(summary));
            _wide.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        }
    }

    private void ShowPage(bool isWide)
    {
        _rows.Clear();
        foreach (var part in _wide.GetChildren()) part.QueueFree();
        ToTop(_wide);
        _refresh.Clear();
        Message.Text = "";
        _rows.Visible = _help.Visible = _window.Visible = !isWide;
        // It lies on top of the rows and would take their clicks, even when it is empty.
        _wide.GetParent().GetParent<Control>().Visible = isWide;
        _resetEntry.Show();
    }

    private void AddRow(string group, Setting setting)
    {
        Control content = GameSettings.Sound.Append(GameSettings.RadioVolume).Contains(setting) ? new DashRow(setting, Change) : new Stepper(setting, Change);
        _refresh.Add(content.QueueRedraw);
        _rows.Add(group, setting.Label, content, () => _help.Show(setting));

        void Change(int choice)
        {
            GameSettings.Change(GetWindow(), setting, choice);
            // One choice can stand for several others.
            foreach (var refresh in _refresh) refresh();
            _help.Show(setting);
        }
    }

    private void Refresh()
    {
        Message.Text = "";
        foreach (var refresh in _refresh) refresh();
        _help.Refresh();
    }
}
