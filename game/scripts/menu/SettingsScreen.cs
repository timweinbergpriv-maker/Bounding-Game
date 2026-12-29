using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>All settings, opened from the title screen or from the pause menu. Changes apply at once.</summary>
public partial class SettingsScreen(Action close) : Control
{
    private const int ScrollMargin = 24;

    private readonly VBoxContainer _tabs = new();
    private readonly VBoxContainer _rows = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly ScrollContainer _page = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
    private readonly Label _message = MenuStyle.Text("", 18, MenuStyle.Ink);
    private readonly List<Action> _refresh = [];
    private Action _reset = () => { };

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
        AddTab("Spiel", "Sprache, Kamera, Pause und Schriftgröße.", () => ShowSettings(GameSettings.Play), GameSettings.Play);
        AddTab("Befehle", "Damit gehen deine Trupps ins Gefecht. Dort kannst du es für jeden Trupp auf der Befehlskarte ändern.", () => ShowSettings(GameSettings.Orders), GameSettings.Orders);
        AddTab("Grafik", "Anzeige und Bildqualität.", () => ShowSettings(GameSettings.Graphics), GameSettings.Graphics);
        AddTab("Ton", "Lautstärken und Funk.", ShowVolumes, [.. GameSettings.Sound, .. GameSettings.Radio]);
        AddTab("Steuerung", "Alle Tasten ansehen und ändern.", ShowControls, null);

        _rows.AddThemeConstantOverride("separation", 0);
        AddChild(_page);
        // The bar for scrolling stands beside the rows, not on them.
        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_right", ScrollMargin);
        margin.AddChild(_rows);
        _page.AddChild(margin);
        _page.SetAnchorsPreset(LayoutPreset.FullRect);
        _page.OffsetLeft = 480;
        _page.OffsetRight = ScrollMargin - 80;
        _page.OffsetTop = 252;
        _page.OffsetBottom = -130;

        AddChild(_message);
        _message.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        _message.OffsetLeft = _message.OffsetRight = 240;
        _message.GrowVertical = GrowDirection.Begin;
        _message.OffsetBottom -= 6;

        AddFooter(new ChoiceEntry("Zurück", 20, close).Explain("Schließt die Einstellungen. Alles ist schon gespeichert."), LayoutPreset.BottomLeft);
        AddFooter(new ChoiceEntry("Seite zurücksetzen", 18, () => _reset()).Explain("Stellt alles auf dieser Seite wieder so ein wie am Anfang."), LayoutPreset.BottomRight);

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

    /// <param name="settings">What the page can reset. Null stands for the keys.</param>
    private void AddTab(string name, string help, Action show, IReadOnlyList<Setting>? settings)
    {
        ChoiceEntry tab = null!;
        tab = new ChoiceEntry(name, 25, () =>
        {
            foreach (var other in _tabs.GetChildren()) ((ChoiceEntry)other).Chosen = other == tab;
            foreach (var row in _rows.GetChildren()) row.QueueFree();
            _refresh.Clear();
            _message.Text = "";
            _page.ScrollVertical = 0;
            _reset = () => Reset(settings);
            show();
        }).Explain(help);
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
            AddRow(setting, options);
        }
    }

    private void ShowVolumes()
    {
        foreach (var setting in GameSettings.Sound)
        {
            var volume = new DashRow(setting, choice => GameSettings.Change(GetWindow(), setting, choice));
            _refresh.Add(volume.QueueRedraw);
            AddRow(setting, volume);
        }
        ShowSettings(GameSettings.Radio);
    }

    private void ShowControls()
    {
        var keys = new KeyList(text => _message.Text = text);
        _refresh.Add(keys.ShowKeys);
        _rows.AddChild(keys);
    }

    private void AddRow(Setting setting, Control content)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 68) }.Explain(setting.Help);
        var name = MenuStyle.Text(setting.Label, 18, MenuStyle.Ink);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(content);
        _rows.AddChild(row);
        _rows.AddChild(new ColorRect { Color = new Color(MenuStyle.Ink, 0.2f), CustomMinimumSize = new Vector2(0, 1) });
    }

    private void Reset(IReadOnlyList<Setting>? settings)
    {
        _message.Text = "";
        if (settings is not null)
        {
            GameSettings.Reset(GetWindow(), settings);
        }
        else
        {
            Controls.Reset();
            GameSettings.KeysChanged();
        }
        foreach (var refresh in _refresh) refresh();
    }
}
