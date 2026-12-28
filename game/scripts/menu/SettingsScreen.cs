using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>All settings, opened from the title screen or from the pause menu. Changes apply at once.</summary>
public partial class SettingsScreen(Action close) : Control
{
    private static readonly (string Action, string Keys)[] Controls =
    [
        ("Trupps auswählen", "Linksklick oder Rahmen"),
        ("Dazunehmen", "Umschalt + Linksklick"),
        ("Befehl mit Voreinstellungen", "Rechtsklick"),
        ("Karte am Ziel öffnen", "Rechte Maustaste halten"),
        ("Direkter Befehl auf der Karte", "1 bis 5"),
        ("Laufen", "Rechts-Doppelklick"),
        ("Geduckt schleichen", "Alt + Rechtsklick"),
        ("Blickrichtung am Ziel", "Rechts klicken und ziehen"),
        ("Formation wechseln", "F"),
        ("Halt", "X"),
        ("Trupp abrufen, Gruppe speichern", "1 bis 9, Strg + 1 bis 9"),
        ("Kamera verschieben", "WASD oder Mausrad gedrückt halten"),
        ("Kamera um 90 Grad drehen, frei mit Umschalt", "Q und E"),
        ("Zwischen 3D und Lagekarte wechseln", "M oder Schieberegler"),
        ("Anhalten und Befehle planen", "Leertaste"),
        ("Menü, Speichern und Laden", "Esc"),
    ];

    private readonly VBoxContainer _tabs = new();
    private readonly VBoxContainer _rows = new();
    private readonly List<Action> _refresh = [];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var haze = new ColorRect { Color = new Color(MenuStyle.Paper, 0.94f) };
        AddChild(haze);
        haze.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        AddChild(new Heading("Einstellungen", 108, MenuStyle.Ink) { Position = new Vector2(80, 64) });

        _tabs.Position = new Vector2(83, 256);
        _tabs.AddThemeConstantOverride("separation", 8);
        AddChild(_tabs);
        AddTab("Spiel", () => ShowSettings(GameSettings.Play));
        AddTab("Befehle", () => ShowSettings(GameSettings.Orders));
        AddTab("Grafik", () => ShowSettings(GameSettings.Graphics));
        AddTab("Ton", ShowVolumes);
        AddTab("Steuerung", ShowControls);

        _rows.AddThemeConstantOverride("separation", 0);
        AddChild(_rows);
        _rows.SetAnchorsPreset(LayoutPreset.TopWide);
        _rows.OffsetLeft = 480;
        _rows.OffsetRight = -80;
        _rows.OffsetTop = 252;

        AddFooter(new ChoiceEntry("Zurück", 20, close), LayoutPreset.BottomLeft);
        AddFooter(new ChoiceEntry("Zurücksetzen", 18, ResetAll), LayoutPreset.BottomRight);

        var first = _tabs.GetChild<ChoiceEntry>(0);
        first.EmitSignal(BaseButton.SignalName.Pressed);
        first.GrabFocus();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        close();
    }

    private void AddTab(string name, Action show)
    {
        ChoiceEntry tab = null!;
        tab = new ChoiceEntry(name, 25, () =>
        {
            foreach (var other in _tabs.GetChildren()) ((ChoiceEntry)other).Chosen = other == tab;
            foreach (var row in _rows.GetChildren()) row.QueueFree();
            _refresh.Clear();
            show();
        });
        _tabs.AddChild(tab);
    }

    private void AddFooter(ChoiceEntry entry, LayoutPreset place)
    {
        AddChild(entry);
        entry.SetAnchorsAndOffsetsPreset(place, margin: 60);
        var side = place == LayoutPreset.BottomLeft ? 23 : -20;
        entry.OffsetLeft += side;
        entry.OffsetRight += side;
    }

    private void ShowSettings(IReadOnlyList<Setting> settings)
    {
        foreach (var setting in settings)
        {
            var options = new ChoiceRow(setting, 18, choice => GameSettings.Change(GetWindow(), setting, choice));
            _refresh.Add(options.MarkChoice);
            AddRow(setting.Label, options, height: 68);
        }
    }

    private void ShowVolumes()
    {
        foreach (var setting in GameSettings.Sound)
        {
            var volume = new VolumeRow(setting, choice => GameSettings.Change(GetWindow(), setting, choice));
            _refresh.Add(volume.QueueRedraw);
            AddRow(setting.Label, volume, height: 68);
        }
        ShowSettings(GameSettings.Radio);
    }

    private void ShowControls()
    {
        foreach (var (action, keys) in Controls) AddRow(action, MenuStyle.Text(keys, 18, MenuStyle.FaintInk), height: 29);
    }

    private void AddRow(string label, Control content, int height)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, height) };
        var name = MenuStyle.Text(label, 18, MenuStyle.Ink);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(content);
        _rows.AddChild(row);
        _rows.AddChild(new ColorRect { Color = new Color(MenuStyle.Ink, 0.2f), CustomMinimumSize = new Vector2(0, 1) });
    }

    private void ResetAll()
    {
        GameSettings.Reset(GetWindow());
        foreach (var refresh in _refresh) refresh();
    }
}
