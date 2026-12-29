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
public partial class MatchScreen(Action close, GameMode mode = GameMode.Operation, bool hosts = false)
    : MenuPage(hosts ? "Spiel eröffnen" : mode switch { GameMode.Defence => "Verteidigung", GameMode.Sandbox => "Übungsplatz", _ => "Operation" }, close)
{
    private const float RowsWidth = 620;
    private const float HelpWidth = 290;
    private const float Gap = 40;

    private readonly RowList _rows = new();
    private readonly HBoxContainer _draws = new();
    private readonly MapSheet _sheet = new();
    private readonly HelpPane _help = new();
    private readonly List<Action> _refresh = [];
    private LineEdit? _number;

    protected override void Fill()
    {
        AddChild(_rows);
        _rows.SetAnchorsPreset(LayoutPreset.LeftWide);
        (_rows.OffsetLeft, _rows.OffsetRight, _rows.OffsetTop, _rows.OffsetBottom) = (Left, Left + RowsWidth, Top, -36);

        AddChild(_sheet);
        _sheet.SetAnchorsPreset(LayoutPreset.FullRect);
        (_sheet.OffsetLeft, _sheet.OffsetRight, _sheet.OffsetTop, _sheet.OffsetBottom) = (Left + RowsWidth + Gap, -Right - HelpWidth - Gap, Top, -Bottom);

        AddChild(_help);
        _help.SetAnchorsPreset(LayoutPreset.RightWide);
        (_help.OffsetLeft, _help.OffsetRight, _help.OffsetTop, _help.OffsetBottom) = (-Right - HelpWidth, -Right, Top, -Bottom);
        ShowChoices();
        _help.Show(Choices[0].Setting);

        // Below the drawing, because they change what it shows.
        _draws.AddThemeConstantOverride("separation", 10);
        _draws.AddChild(new MenuEntry("Andere Karte", () => Renumber((uint)Random.Shared.NextInt64(1, 1_000_000))).Fitted()
            .Explain("Erzeugt mit denselben Einstellungen eine neue Karte."));
        _draws.AddChild(new MenuEntry("Alles auslosen", DrawLots).Fitted().Explain("Wählt alles außer der Größe zufällig aus."));
        AddChild(_draws);
        _draws.SetAnchorsPreset(LayoutPreset.BottomLeft);
        _draws.GrowVertical = GrowDirection.Begin;
        (_draws.OffsetLeft, _draws.OffsetTop, _draws.OffsetBottom) = (Left + RowsWidth + Gap, -36, -36);

        AddMain(hosts ? "Eröffnen" : IsPractice ? "Aufstellen" : "Beginnen", hosts
            ? "Eröffnet das Spiel auf dieser Karte und wartet auf deinen Mitspieler. Danach siehst du die Einladung, die du ihm schickst."
            : IsDefence ? "Du beginnst mit einem Stützpunkt in einem Ort und fünf Trupps. Die erste Welle kommt nach drei Minuten. Fällt der Stützpunkt, hast du verloren."
            : IsPractice ? "Öffnet diese Karte. Dort stellst du beide Seiten auf. Was du zuletzt auf dieser Karte aufgestellt hast, steht schon da."
            : "Du beginnst mit einem Stützpunkt, Schützen und Pionieren. Baue auf, nimm Orte ein und halte deine Straßen frei.", Start);
        Refresh();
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
        var kept = after is null ? 0 : head.FindIndex(choice => choice.Setting == after) + 1;
        _rows.KeepFirst(kept);
        foreach (var (group, setting) in head.Skip(kept)) AddRow(group, setting, new Stepper(setting, choice => Change(setting, choice)));
        ShowLandscape();
    }

    private bool IsPractice => mode == GameMode.Sandbox;

    /// <summary>What there is to choose above the landscape, by group. Some of these choices decide which others there are.</summary>
    private (string Group, Setting Setting)[] Choices =>
    [
        .. In(IsPractice ? "Partie" : hosts ? "Mitspieler und Gegner" : "Gegner",
        [
            .. hosts ? [GameSettings.Rival] : Array.Empty<Setting>(),
            .. IsTogether ? [GameSettings.SharedMode] : Array.Empty<Setting>(),
            // Against each other there is no computer to set.
            .. IsPractice ? Array.Empty<Setting>() : IsDefence ? [GameSettings.Waves, GameSettings.Attackers] : hosts && !IsTogether && !IsPairs ? [GameSettings.Force] : [GameSettings.Opponent, GameSettings.Force],
        ]),
        .. In("Entscheidung", IsPractice || IsDefence ? [] : GameSettings.VictoryChoices),
        .. In("Bedingungen", [GameSettings.TimeOfDay, GameSettings.Weather]),
        .. In(MapGroup, [GameSettings.MapKind, .. GameSettings.MapKind.Pick(Array.Empty<Setting>(), [GameSettings.MadeMap])]),
    ];

    private const string MapGroup = "Karte";

    private static IEnumerable<(string Group, Setting Setting)> In(string group, IEnumerable<Setting> settings) => settings.Select(setting => (group, setting));

    private void ShowLandscape()
    {
        _rows.KeepFirst(Choices.Length);
        _refresh.Clear();
        var isGenerated = GameSettings.MapKind.Pick(true, false);
        _draws.Visible = isGenerated;
        if (!isGenerated) return;
        foreach (var setting in GameSettings.Landscape) AddLandscape(setting);

        _number = new LineEdit
        {
            Text = Number(GameSettings.MapNumber),
            MaxLength = 10,
            Alignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(200, 0),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            ContextMenuEnabled = false,
        };
        MenuStyle.Dress(_number, 16);
        _number.TextSubmitted += _ => _number.ReleaseFocus();
        _number.FocusExited += TakeNumber;
        const string Name = "Kartennummer", Help = "Dieselbe Nummer ergibt mit denselben Einstellungen immer dieselbe Karte.";
        _rows.Add(MapGroup, Name, _number, () => _help.Show(Name, Help));
    }

    private void AddLandscape(Setting setting) => AddRow(MapGroup, setting, GameSettings.MostOf(setting) is null
        ? new Stepper(setting, choice => ChangeLandscape(setting, choice))
        : new DashRow(setting, choice => ChangeLandscape(setting, choice), most: () => GameSettings.MostOf(setting) ?? 0, nothing: "Keine"));

    private void AddRow(string group, Setting setting, Control content)
    {
        _refresh.Add(content.QueueRedraw);
        _rows.Add(group, setting.Label, content, () => _help.Show(setting));
    }

    private void ChangeLandscape(Setting setting, int choice)
    {
        GameSettings.ChangeLandscape(GetWindow(), setting, choice);
        // One number may have changed another, because both share the room on the map.
        foreach (var refresh in _refresh) refresh();
        Refresh();
    }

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
        _help.Refresh();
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
