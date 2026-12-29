using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>All settings, opened from the title screen or from the pause menu. Changes apply at once, and the picture beside them shows it.</summary>
public partial class SettingsScreen(Action close) : MenuPage("Einstellungen", close)
{
    private const float RowsWidth = 690;
    private const float HelpHeight = 210;

    private readonly RowList _rows = new();
    private readonly HelpPane _help = new();
    private readonly Control _window = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<Action> _refresh = [];
    private VBoxContainer _keys = null!;
    private Action _reset = () => { };

    /// <summary>What is behind the menu stays in sight there, so that one sees at once what a setting does.</summary>
    protected override Control Window => _window;

    protected override void Fill()
    {
        AddChild(_rows);
        _rows.SetAnchorsPreset(LayoutPreset.LeftWide);
        (_rows.OffsetLeft, _rows.OffsetRight, _rows.OffsetTop, _rows.OffsetBottom) = (Left, Left + RowsWidth, Top, -40);
        AddChild(_window);
        _window.SetAnchorsPreset(LayoutPreset.FullRect);
        (_window.OffsetLeft, _window.OffsetRight, _window.OffsetTop, _window.OffsetBottom) = (Left + RowsWidth + 50, -Right, Top, -Bottom - HelpHeight - 24);
        AddChild(_help);
        _help.SetAnchorsPreset(LayoutPreset.BottomWide);
        (_help.OffsetLeft, _help.OffsetRight, _help.OffsetTop, _help.OffsetBottom) = (Left + RowsWidth + 50, -Right, -Bottom - HelpHeight, -Bottom);
        _keys = AddColumn(0, 1);

        AddTab("Spiel", "Sprache, Kamera, Pause und Schriftgröße.", GameSettings.Play,
            ("Allgemein", [GameSettings.Language, GameSettings.TextSize, GameSettings.AutoSave, GameSettings.PauseInBackground]),
            ("Kamera", [GameSettings.CameraSpeed, GameSettings.TurnSpeed, GameSettings.ZoomSpeed, GameSettings.EdgeScroll]));
        AddTab("Grafik", "Anzeige und Bildqualität.", GameSettings.Graphics,
            ("Bild", [GameSettings.Display, GameSettings.VSync, GameSettings.FrameLimit, GameSettings.ShowFrameRate]),
            ("Qualität", [GameSettings.Resolution, GameSettings.Smoothing, GameSettings.Shadows]));
        AddTab("Ton", "Lautstärken und Funk.", [.. GameSettings.Sound, .. GameSettings.Radio], ("Lautstärke", GameSettings.Sound), ("Funk", GameSettings.Radio));
        AddTab("Befehle", "Damit gehen deine Trupps ins Gefecht. Dort kannst du es für jeden Trupp auf der Befehlskarte ändern.", GameSettings.Orders, ("Neue Trupps", GameSettings.Orders));
        Bar.AddTab("Tasten", "Alle Tasten ansehen und ändern.", ShowControls);
        Bar.AddRight(MenuStyle.Text("Änderungen gelten sofort", 15, MenuStyle.FaintLight));
        AddAction("Seite zurücksetzen", "Stellt alles auf dieser Seite wieder so ein wie am Anfang.", () => _reset());
        Bar.Open(0);
    }

    /// <param name="settings">What the tab can reset.</param>
    private void AddTab(string name, string help, IReadOnlyList<Setting> settings, params (string Name, IReadOnlyList<Setting> Settings)[] groups) => Bar.AddTab(name, help, () =>
    {
        ShowPage(isKeys: false);
        _reset = () =>
        {
            GameSettings.Reset(GetWindow(), settings);
            Refresh();
        };
        // Whatever belongs to no group must not go missing.
        var rest = settings.Except(groups.SelectMany(group => group.Settings)).ToArray();
        foreach (var (group, members) in groups.Append(("Weiteres", rest)))
            foreach (var setting in members) AddRow(group, setting);
        _help.Show(settings[0]);
    });

    private void ShowControls()
    {
        ShowPage(isKeys: true);
        var keys = new KeyList(text => Message.Text = text);
        _refresh.Add(keys.ShowKeys);
        _keys.AddChild(keys);
        _reset = () =>
        {
            Controls.Reset();
            GameSettings.KeysChanged();
            Refresh();
        };
    }

    private void ShowPage(bool isKeys)
    {
        _rows.Clear();
        foreach (var part in _keys.GetChildren()) part.QueueFree();
        ToTop(_keys);
        _refresh.Clear();
        Message.Text = "";
        _rows.Visible = _help.Visible = !isKeys;
        _window.Visible = !isKeys;
    }

    private void AddRow(string group, Setting setting)
    {
        Control content = GameSettings.Sound.Contains(setting) ? new DashRow(setting, Change) : new Stepper(setting, Change);
        _refresh.Add(content.QueueRedraw);
        _rows.Add(group, setting.Label, content, () => _help.Show(setting));

        void Change(int choice)
        {
            GameSettings.Change(GetWindow(), setting, choice);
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
