using System;
using System.Globalization;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Sets up a match: which map, what the land is like, and a drawing of what comes out.</summary>
public partial class MatchScreen(Action close) : Control
{
    private const float RowsWidth = 660;
    private const float SheetTop = 96;

    private readonly VBoxContainer _rows = new();
    private readonly VBoxContainer _landscape = new();
    private readonly MapSheet _sheet = new();
    private LineEdit _number = null!;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var haze = new ColorRect { Color = new Color(MenuStyle.Paper, 0.96f) };
        AddChild(haze);
        haze.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new Heading("Gefecht", 108, MenuStyle.Ink) { Position = new Vector2(80, 64) });

        foreach (var box in new[] { _rows, _landscape }) box.AddThemeConstantOverride("separation", 0);
        AddChild(_rows);
        _rows.Position = new Vector2(83, 236);
        _rows.CustomMinimumSize = new Vector2(RowsWidth, 0);
        var kind = new ChoiceRow(GameSettings.MapKind, 18, choice => Change(GameSettings.MapKind, choice));
        AddRow(_rows, GameSettings.MapKind.Label, GameSettings.MapKind.Help, kind);
        _rows.AddChild(_landscape);
        ShowLandscape();

        AddChild(_sheet);
        _sheet.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _sheet.OffsetLeft = 83 + RowsWidth + 80;
        _sheet.OffsetTop = SheetTop;
        _sheet.OffsetRight = -80;
        _sheet.OffsetBottom = -96;

        var back = new ChoiceEntry("Zurück", 20, close).Explain("Zurück zum Hauptmenü. Deine Auswahl bleibt gespeichert.");
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        back.OffsetLeft += 23;
        back.OffsetRight += 23;
        var start = new MenuEntry("Gefecht beginnen", MenuStyle.Ink, MenuStyle.FaintInk, Start).Explain("Startet das Gefecht auf der gezeigten Karte.");
        AddChild(start);
        start.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        start.OffsetLeft += 220;
        start.OffsetRight += 220;
        start.GrabFocus();
        Refresh();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        close();
    }

    private static string Code => GameSettings.MapKind.Pick(GameSettings.Map.ToCode(), MatchSetup.Village);

    private void ShowLandscape()
    {
        foreach (var row in _landscape.GetChildren()) row.QueueFree();
        foreach (var setting in GameSettings.Landscape)
            AddRow(_landscape, setting.Label, setting.Help, new ChoiceRow(setting, 18, choice => Change(setting, choice)));

        _number = new LineEdit
        {
            Text = Number(GameSettings.MapNumber),
            MaxLength = 10,
            Alignment = HorizontalAlignment.Right,
            CustomMinimumSize = new Vector2(150, 0),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            ContextMenuEnabled = false,
        };
        var line = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = MenuStyle.Ink, BorderWidthBottom = 1, ContentMarginBottom = 4 };
        foreach (var state in new[] { "normal", "focus", "read_only" }) _number.AddThemeStyleboxOverride(state, line);
        foreach (var color in new[] { "font_color", "caret_color", "font_selected_color" }) _number.AddThemeColorOverride(color, MenuStyle.Ink);
        _number.AddThemeColorOverride("selection_color", new Color(MenuStyle.Ink, 0.18f));
        _number.AddThemeFontOverride("font", MenuStyle.Regular);
        _number.AddThemeFontSizeOverride("font_size", 18);
        _number.TextSubmitted += _ => _number.ReleaseFocus();
        _number.FocusExited += TakeNumber;
        AddRow(_landscape, "Kartennummer", "Dieselbe Nummer ergibt mit denselben Einstellungen immer dieselbe Karte.", _number);

        var actions = new HBoxContainer { CustomMinimumSize = new Vector2(0, 62) };
        actions.AddThemeConstantOverride("separation", 34);
        actions.AddChild(new ChoiceEntry("Andere Karte", 18, () => Renumber((uint)Random.Shared.NextInt64(1, 1_000_000)), isAction: true) { SizeFlagsVertical = SizeFlags.ShrinkEnd }
            .Explain("Erzeugt mit denselben Einstellungen eine neue Karte."));
        actions.AddChild(new ChoiceEntry("Alles auslosen", 18, DrawLots, isAction: true) { SizeFlagsVertical = SizeFlags.ShrinkEnd }
            .Explain("Wählt alles außer der Größe zufällig aus."));
        _landscape.AddChild(actions);
    }

    private static string Number(uint number) => number.ToString(CultureInfo.InvariantCulture);

    private void TakeNumber()
    {
        if (uint.TryParse(_number.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number != GameSettings.MapNumber) Renumber(number);
        _number.Text = Number(GameSettings.MapNumber);
    }

    private void Renumber(uint number)
    {
        GameSettings.ChangeMap(number);
        _number.Text = Number(number);
        Refresh();
    }

    private void DrawLots()
    {
        // The size decides how long a match takes, so it stays the player's choice.
        foreach (var setting in GameSettings.Landscape.Where(setting => setting != GameSettings.MapLength))
            GameSettings.Change(GetWindow(), setting, Random.Shared.Next(setting.Options.Count));
        GameSettings.ChangeMap((uint)Random.Shared.NextInt64(1, 1_000_000));
        ShowLandscape();
        Refresh();
    }

    private void Change(Setting setting, int choice)
    {
        GameSettings.Change(GetWindow(), setting, choice);
        Refresh();
    }

    private void Refresh()
    {
        _landscape.Visible = GameSettings.MapKind.Pick(true, false);
        _sheet.Show(Code);
    }

    private void Start()
    {
        TakeNumber();
        MatchLaunch.Next = MatchLaunch.Next with { Map = Code };
        GetTree().ChangeSceneToFile(Main.Scene);
    }

    private static void AddRow(VBoxContainer rows, string label, string help, Control content)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 58) }.Explain(help);
        var name = MenuStyle.Text(label, 18, MenuStyle.Ink);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(content);
        rows.AddChild(row);
        rows.AddChild(new ColorRect { Color = new Color(MenuStyle.Ink, 0.2f), CustomMinimumSize = new Vector2(0, 1) });
    }
}
