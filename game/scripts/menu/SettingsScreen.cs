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
        ("Gehen", "Rechtsklick"),
        ("Laufen", "Rechts-Doppelklick"),
        ("Geduckt schleichen", "Alt + Rechtsklick"),
        ("Blickrichtung am Ziel", "Rechts klicken und ziehen"),
        ("Formation wechseln", "F"),
        ("Halt", "X"),
        ("Gruppe speichern und abrufen", "Strg + 1 bis 9, dann 1 bis 9"),
        ("Kamera verschieben und drehen", "WASD, Q und E"),
        ("Anhalten und weiter befehlen", "P"),
        ("Menü", "Esc"),
    ];

    private readonly VBoxContainer _tabs = new();
    private readonly VBoxContainer _rows = new();
    private readonly List<(Setting Setting, ChoiceEntry[] Entries)> _shown = [];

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
        AddTab("Grafik", () => ShowSettings(GameSettings.Graphics));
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
            _shown.Clear();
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
            var options = new HBoxContainer();
            options.AddThemeConstantOverride("separation", 28);
            var entries = new ChoiceEntry[setting.Options.Count];
            for (var i = 0; i < entries.Length; i++)
            {
                var choice = i;
                entries[i] = new ChoiceEntry(setting.Options[i], 18, () => Choose(setting, choice))
                {
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                };
                options.AddChild(entries[i]);
            }
            _shown.Add((setting, entries));
            AddRow(setting.Label, options, height: 68);
        }
        MarkChoices();
    }

    private void ShowControls()
    {
        foreach (var (action, keys) in Controls) AddRow(action, MenuStyle.Text(keys, 18, MenuStyle.FaintInk), height: 34);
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

    private void Choose(Setting setting, int choice)
    {
        GameSettings.Change(GetWindow(), setting, choice);
        MarkChoices();
    }

    private void ResetAll()
    {
        GameSettings.Reset(GetWindow());
        MarkChoices();
    }

    private void MarkChoices()
    {
        foreach (var (setting, entries) in _shown)
            for (var i = 0; i < entries.Length; i++) entries[i].Chosen = i == setting.Choice;
    }
}
