using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Sets up an operation, a defence or the practice ground: which map, what the land is like, and a drawing of what comes out.</summary>
/// <param name="mode">What is played, unless who hosts chooses that here as well.</param>
/// <param name="hosts">The match is opened for a second player, against him or with him against the computer.</param>
public partial class MatchScreen(Action close, GameMode mode = GameMode.Operation, bool hosts = false) : Control
{
    private const float RowsWidth = 660;
    private const float RowHeight = 58;
    private const float LowestRow = 36;
    private const float SheetTop = 96;

    private readonly RowList _rows = new();
    private readonly HBoxContainer _actions = new();
    private readonly MapSheet _sheet = new();
    private readonly List<Action> _refresh = [];
    private LineEdit? _number;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var haze = new ColorRect { Color = new Color(MenuStyle.Paper, GetParent() is MenuPage ? 1 : 0.96f) };
        AddChild(haze);
        haze.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new Heading(hosts ? "Spiel eröffnen" : IsDefence ? "Verteidigung" : IsPractice ? "Übungsplatz" : "Operation", 108, MenuStyle.Ink) { Position = new Vector2(80, 64) });

        AddChild(_rows);
        _rows.SetAnchorsPreset(LayoutPreset.LeftWide);
        _rows.OffsetLeft = 83;
        _rows.OffsetRight = 83 + RowsWidth;
        _rows.OffsetTop = 220;
        _rows.OffsetBottom = -120;
        ShowChoices();

        AddChild(_sheet);
        _sheet.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _sheet.OffsetLeft = 83 + RowsWidth + 80;
        _sheet.OffsetTop = SheetTop;
        _sheet.OffsetRight = -80;
        _sheet.OffsetBottom = -110;

        // Below the drawing, because they change what it shows.
        _actions.AddThemeConstantOverride("separation", 34);
        _actions.AddChild(new ChoiceEntry("Andere Karte", 20, () => Renumber((uint)Random.Shared.NextInt64(1, 1_000_000)), isAction: true)
            .Explain("Erzeugt mit denselben Einstellungen eine neue Karte."));
        _actions.AddChild(new ChoiceEntry("Alles auslosen", 20, DrawLots, isAction: true).Explain("Wählt alles außer der Größe zufällig aus."));
        AddChild(_actions);
        _actions.GrowHorizontal = GrowDirection.Begin;
        _actions.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, margin: 60);
        _actions.OffsetLeft -= 20;
        _actions.OffsetRight -= 20;

        var back = new ChoiceEntry("Zurück", 20, close).Explain(hosts ? "Zurück. Deine Auswahl bleibt gespeichert." : "Zurück zum Hauptmenü. Deine Auswahl bleibt gespeichert.");
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        back.OffsetLeft += 23;
        back.OffsetRight += 23;
        var start = new MenuEntry(hosts ? "Spiel eröffnen" : IsDefence ? "Verteidigung beginnen" : IsPractice ? "Trupps aufstellen" : "Operation beginnen", MenuStyle.Ink, MenuStyle.FaintInk, Start).Explain(hosts
            ? "Eröffnet das Spiel auf dieser Karte und wartet auf deinen Mitspieler. Danach siehst du die Einladung, die du ihm schickst."
            : IsDefence ? "Du beginnst mit einem Stützpunkt in einem Ort und fünf Trupps. Die erste Welle kommt nach drei Minuten. Fällt der Stützpunkt, hast du verloren."
            : IsPractice ? "Öffnet diese Karte. Dort stellst du beide Seiten auf. Was du zuletzt auf dieser Karte aufgestellt hast, steht schon da."
            : "Du beginnst mit einem Stützpunkt, Schützen und Pionieren. Baue auf, nimm Orte ein und halte deine Straßen frei.");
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

    /// <summary>Who hosts may lead one side together with the other player, against the computer.</summary>
    private bool IsTogether => hosts && GameSettings.Rival.Pick(false, true, false);

    /// <summary>Two against two. Places that stay free are no obstacle, so the computer may have to stand in.</summary>
    private bool IsPairs => hosts && GameSettings.Rival.Pick(false, false, true);

    private GameMode Mode => IsTogether ? GameSettings.SharedMode.Pick(GameMode.Operation, GameMode.Defence) : mode;

    private bool IsDefence => Mode == GameMode.Defence;

    /// <param name="after">The choice that was changed. It and those above it stay as they are, so that it keeps the focus.</param>
    private void ShowChoices(Setting? after = null)
    {
        var head = Choices.ToList();
        var kept = after is null ? 0 : head.IndexOf(after) + 1;
        _rows.KeepFirst(kept);
        foreach (var setting in head.Skip(kept)) AddChoice(setting);
        ShowLandscape();
    }

    private bool IsPractice => mode == GameMode.Sandbox;

    /// <summary>What there is to choose above the landscape. Some of these choices decide which others there are.</summary>
    private Setting[] Choices =>
    [
        .. hosts ? [GameSettings.Rival] : Array.Empty<Setting>(),
        .. IsTogether ? [GameSettings.SharedMode] : Array.Empty<Setting>(),
        // Against each other there is no computer to set.
        .. IsPractice ? Array.Empty<Setting>() : IsDefence ? [GameSettings.Waves, GameSettings.Attackers] : hosts && !IsTogether && !IsPairs ? [GameSettings.Force] : [GameSettings.Opponent, GameSettings.Force],
        .. IsPractice || IsDefence ? Array.Empty<Setting>() : GameSettings.VictoryChoices,
        GameSettings.TimeOfDay, GameSettings.Weather, GameSettings.MapKind,
        .. GameSettings.MapKind.Pick(Array.Empty<Setting>(), [GameSettings.MadeMap]),
    ];

    private void ShowLandscape()
    {
        _rows.KeepFirst(Choices.Length);
        _refresh.Clear();
        var isGenerated = GameSettings.MapKind.Pick(true, false);
        _actions.Visible = isGenerated;
        if (!isGenerated) return;
        foreach (var setting in GameSettings.Landscape) AddLandscape(setting);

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
        _rows.Add("Kartennummer", "Dieselbe Nummer ergibt mit denselben Einstellungen immer dieselbe Karte.", _number, RowHeight, LowestRow);
    }

    private void AddLandscape(Setting setting)
    {
        if (GameSettings.MostOf(setting) is null)
        {
            var row = new ChoiceRow(setting, 18, choice => ChangeLandscape(setting, choice));
            _refresh.Add(row.MarkChoice);
            _rows.Add(setting.Label, setting.Help, row, RowHeight, LowestRow);
            return;
        }
        var number = new DashRow(setting, choice => ChangeLandscape(setting, choice), most: () => GameSettings.MostOf(setting) ?? 0, nothing: "Keine");
        _refresh.Add(number.QueueRedraw);
        _rows.Add(setting.Label, setting.Help, number, RowHeight, LowestRow);
    }

    private void ChangeLandscape(Setting setting, int choice)
    {
        GameSettings.ChangeLandscape(GetWindow(), setting, choice);
        // One number may have changed another, because both share the room on the map.
        foreach (var refresh in _refresh) refresh();
        Refresh();
    }

    private void AddChoice(Setting setting) =>
        _rows.Add(setting.Label, setting.Help, new ChoiceRow(setting, 18, choice => Change(setting, choice)), RowHeight, LowestRow);

    private static string Number(uint number) => number.ToString(CultureInfo.InvariantCulture);

    private void TakeNumber()
    {
        // A list that is being rebuilt drops the focus of a field that no longer counts.
        if (_number is null || !_number.IsInsideTree()) return;
        if (uint.TryParse(_number.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number != GameSettings.MapNumber) Renumber(number);
        _number.Text = Number(GameSettings.MapNumber);
    }

    private void Renumber(uint number)
    {
        GameSettings.ChangeMap(number);
        _number!.Text = Number(number);
        Refresh();
    }

    private void DrawLots()
    {
        // The size decides how long a match takes, so it stays the player's choice.
        foreach (var setting in GameSettings.Landscape.Where(setting => setting != GameSettings.MapLength))
        {
            // Fewer towns and rivers are more likely than many, or every map would be full of them.
            var choice = GameSettings.MostOf(setting) is { } most
                ? Math.Min(Random.Shared.Next(most + 1), Random.Shared.Next(most + 1))
                : Random.Shared.Next(setting.Options.Count);
            GameSettings.ChangeLandscape(GetWindow(), setting, choice);
        }
        GameSettings.ChangeMap((uint)Random.Shared.NextInt64(1, 1_000_000));
        ShowLandscape();
        Refresh();
    }

    private void Change(Setting setting, int choice)
    {
        GameSettings.Change(GetWindow(), setting, choice);
        if (setting == GameSettings.Rival || setting == GameSettings.SharedMode || setting == GameSettings.Victory || setting == GameSettings.MapKind) ShowChoices(after: setting);
        Refresh();
    }

    private void Refresh()
    {
        _sheet.Show(GameSettings.MapCode, IsDefence, IsTogether || IsPairs);
    }

    private void Start()
    {
        TakeNumber();
        MatchLaunch.Next = MatchLaunch.Next with
        {
            Kind = hosts ? MatchKind.Host : MatchKind.Local, Port = Protocol.DefaultPort,
            Map = GameSettings.MapCode, Conditions = GameSettings.Conditions, Mode = Mode, IsTogether = IsTogether, IsPairs = IsPairs, Level = GameSettings.Opponent.Pick(BotLevel.Easy, BotLevel.Normal, BotLevel.Hard), Defence = IsDefence ? GameSettings.Defence : null,
            Force = (ForceSize)GameSettings.Force.Choice, Victory = GameSettings.VictoryRules, Scenario = null, Platoon = null, Loaded = null, Sandbox = null,
        };
        GetTree().ChangeSceneToFile(Main.Scene);
    }
}
