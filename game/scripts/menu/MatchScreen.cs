using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Sets up a new match: what is played, on which map, against whom, and a drawing of the map that comes out.</summary>
/// <param name="hosts">The match is opened for a second player, against him or with him against the computer.</param>
public partial class MatchScreen(Action close, bool hosts = false) : MenuPage("Spiel eröffnen", close)
{
    private const float RowsWidth = 620;
    private const float HelpWidth = 290;
    private const float Gap = 40;

    /// <summary>One line of the list. The key says which it is when the list is built anew.</summary>
    private sealed record Line(string Group, string Label, object Key, Func<Control> Create, Action Point);

    private readonly RowList _rows = new();
    private readonly HBoxContainer _draws = new();
    private readonly MapSheet _sheet = new();
    private readonly VBoxContainer _side = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly HelpPane _help = new();
    private readonly VBoxContainer _facts = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<ModeCard> _modes = [];

    /// <summary>What stands in the list now, from top to bottom.</summary>
    private readonly List<(object Key, Control Content)> _shown = [];

    private MenuEntry _lots = null!;
    private MenuEntry _start = null!;
    private LineEdit? _number;

    /// <summary>The finer choices about a random map stand below only when they are asked for.</summary>
    private bool _isAdjusting;

    protected override void Fill()
    {
        var top = Top;
        if (!hosts)
        {
            var modes = new HBoxContainer();
            modes.AddThemeConstantOverride("separation", 8);
            for (var i = 0; i < GameSettings.Mode.Options.Count; i++)
            {
                var choice = i;
                var card = new ModeCard(GameSettings.Mode.Options[i], GameSettings.Mode.HelpFor(i), () => ChooseMode(choice));
                _modes.Add(card);
                modes.AddChild(card);
            }
            AddChild(modes);
            modes.SetAnchorsPreset(LayoutPreset.TopWide);
            (modes.OffsetLeft, modes.OffsetRight, modes.OffsetTop) = (Left, -Right, TopBar.Height + 24);
            top = TopBar.Height + 24 + ModeCard.Height + 22;
        }

        AddChild(_rows);
        _rows.SetAnchorsPreset(LayoutPreset.LeftWide);
        (_rows.OffsetLeft, _rows.OffsetRight, _rows.OffsetTop, _rows.OffsetBottom) = (Left, Left + RowsWidth, top, -36);

        AddChild(_sheet);
        _sheet.SetAnchorsPreset(LayoutPreset.FullRect);
        (_sheet.OffsetLeft, _sheet.OffsetRight, _sheet.OffsetTop, _sheet.OffsetBottom) = (Left + RowsWidth + Gap, -Right - HelpWidth - Gap, top, -36);
        _sheet.Drawn += ShowFacts;

        _side.AddThemeConstantOverride("separation", 26);
        _facts.AddThemeConstantOverride("separation", 10);
        _side.AddChild(_help);
        _side.AddChild(_facts);
        AddChild(_side);
        _side.SetAnchorsPreset(LayoutPreset.RightWide);
        (_side.OffsetLeft, _side.OffsetRight, _side.OffsetTop, _side.OffsetBottom) = (-Right - HelpWidth, -Right, top, -Bottom);

        // Below the drawing, because they change what it shows.
        _draws.AddThemeConstantOverride("separation", 10);
        _draws.AddChild(new MenuEntry("Andere Karte", () => Renumber((uint)Random.Shared.NextInt64(1, 1_000_000))).Fitted()
            .Explain("Erzeugt mit denselben Einstellungen eine neue Karte."));
        _draws.AddChild(_lots = new MenuEntry("Alles auslosen", DrawLots).Fitted().Explain("Wählt alles außer der Größe zufällig aus."));
        _sheet.AddChild(_draws);
        _sheet.Foot = _draws;

        _start = AddMain(hosts ? "Eröffnen" : "Beginnen", "", Start);
        ShowMode();
        _help.Show(GameSettings.MapChoice);
    }

    /// <summary>Who hosts may lead one side together with the other player, against the computer.</summary>
    private bool IsTogether => hosts && GameSettings.Rival.Pick(false, true, false);

    /// <summary>Two against two. Places that stay free are no obstacle, so the computer may have to stand in.</summary>
    private bool IsPairs => hosts && GameSettings.Rival.Pick(false, false, true);

    private GameMode Mode => IsTogether ? GameSettings.SharedMode.Pick(GameMode.Operation, GameMode.Defence)
        : hosts ? GameMode.Operation : GameSettings.Mode.Pick(GameMode.Operation, GameMode.Defence, GameMode.Sandbox);

    private bool IsDefence => Mode == GameMode.Defence;

    private bool IsSandbox => Mode == GameMode.Sandbox;

    private void ChooseMode(int choice)
    {
        GameSettings.Change(GetWindow(), GameSettings.Mode, choice);
        ShowMode();
    }

    private void ShowMode()
    {
        for (var i = 0; i < _modes.Count; i++) _modes[i].IsChosen = i == GameSettings.Mode.Choice;
        _start.TooltipText = Hints.Compose(hosts
            ? "Eröffnet das Spiel auf dieser Karte und wartet auf deinen Mitspieler. Danach siehst du die Einladung, die du ihm schickst."
            : IsDefence ? "Du beginnst mit einem Stützpunkt in einem Ort und fünf Trupps. Die erste Welle kommt nach drei Minuten. Fällt der Stützpunkt, hast du verloren."
            : IsSandbox ? "Öffnet diese Karte. Dort stellst du beide Seiten auf. Was du zuletzt auf dieser Karte aufgestellt hast, steht schon da."
            : "Du beginnst mit einem Stützpunkt, Schützen und Pionieren. Baue auf, nimm Orte ein und halte deine Straßen frei.");
        ShowLines();
        Refresh();
    }

    /// <param name="after">The line that was changed. It and those above it stay as they are, so that it keeps the focus.</param>
    private void ShowLines(object? after = null)
    {
        var lines = Lines().ToList();
        var kept = after is null ? 0 : _shown.FindIndex(line => line.Key == after) + 1;
        _rows.KeepFirst(kept);
        _shown.RemoveRange(kept, _shown.Count - kept);
        foreach (var line in lines.Skip(kept))
        {
            var content = line.Create();
            _shown.Add((line.Key, content));
            _rows.Add(line.Group, line.Label, content, line.Point);
        }
        (_draws.Visible, _lots.Visible) = (GameSettings.IsMapRandom, _isAdjusting);
    }

    /// <summary>What there is to choose, by group. Some of these choices decide which others there are.</summary>
    private IEnumerable<Line> Lines()
    {
        const string Land = "Karte", Win = "Sieg", Sky = "Licht und Wetter";
        if (hosts)
        {
            yield return Of("Mitspieler", GameSettings.Rival);
            if (IsTogether) yield return Of("Mitspieler", GameSettings.SharedMode);
        }
        yield return Of(Land, GameSettings.MapChoice);
        if (GameSettings.IsMapRandom)
        {
            yield return OfLand(Land, GameSettings.MapLength);
            yield return OfLand(Land, GameSettings.MapRelief);
            const string Adjust = "Karte anpassen", Help = "Bestimme selbst, wie viele Orte, Flüsse, Wälder und Felder die Karte hat, oder gib eine Kartennummer ein.";
            yield return new(Land, Adjust, Adjust, () => new ChoiceEntry(_isAdjusting ? "Weniger zeigen" : "Orte, Flüsse, Wald, Felder, Nummer", 15, () => SetAdjusting(!_isAdjusting)), () => _help.Show(Adjust, Help));
            if (_isAdjusting)
            {
                foreach (var setting in GameSettings.Landscape.Skip(2)) yield return OfLand(Land, setting);
                const string Name = "Kartennummer", About = "Dieselbe Nummer ergibt mit denselben Einstellungen immer dieselbe Karte.";
                yield return new(Land, Name, Name, CreateNumber, () => _help.Show(Name, About));
            }
        }
        if (!IsSandbox)
        {
            // Against each other there is no computer to set.
            var isAlone = hosts && !IsTogether && !IsPairs;
            foreach (var setting in IsDefence ? [GameSettings.Waves, GameSettings.Attackers] : isAlone ? new[] { GameSettings.Force } : IsPairs ? [GameSettings.Opponent, GameSettings.Force] : [GameSettings.Opponent, GameSettings.OpponentSupply, GameSettings.Force])
                yield return Of(isAlone ? "Armeen" : "Gegner", setting);
            if (!IsDefence)
                foreach (var setting in GameSettings.VictoryChoices) yield return Of(Win, setting);
        }
        yield return Of(Sky, GameSettings.TimeOfDay);
        yield return Of(Sky, GameSettings.Weather);
    }

    private Line Of(string group, Setting setting) =>
        new(group, setting.Label, setting, () => new Stepper(setting, choice => Change(setting, choice)), () => _help.Show(setting));

    private Line OfLand(string group, Setting setting) => new(group, setting.Label, setting, () => GameSettings.MostOf(setting) is null
        ? new Stepper(setting, choice => ChangeLandscape(setting, choice))
        : new DashRow(setting, choice => ChangeLandscape(setting, choice), most: () => GameSettings.MostOf(setting) ?? 0, nothing: "Keine"), () => _help.Show(setting));

    private Control CreateNumber()
    {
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
        return _number;
    }

    private void SetAdjusting(bool isAdjusting)
    {
        _isAdjusting = isAdjusting;
        // The line itself says something else now, so it is built anew as well.
        ShowLines(after: GameSettings.MapRelief);
        _shown.First(line => line.Key is "Karte anpassen").Content.GrabFocus();
    }

    private void ChangeLandscape(Setting setting, int choice)
    {
        GameSettings.ChangeLandscape(GetWindow(), setting, choice);
        // One number may have changed another, because both share the room on the map.
        foreach (var (_, content) in _shown) content.QueueRedraw();
        Refresh();
    }

    private static string Number(uint number) => number.ToString(CultureInfo.InvariantCulture);

    private void TakeNumber()
    {
        // A list that is being rebuilt drops the focus of a field that no longer counts.
        if (!IsInstanceValid(_number) || !_number!.IsInsideTree()) return;
        if (uint.TryParse(_number.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number != GameSettings.MapNumber) Renumber(number);
        _number.Text = Number(GameSettings.MapNumber);
    }

    private void Renumber(uint number)
    {
        GameSettings.ChangeMap(number);
        if (IsInstanceValid(_number)) _number!.Text = Number(number);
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
        Renumber((uint)Random.Shared.NextInt64(1, 1_000_000));
        foreach (var (_, content) in _shown) content.QueueRedraw();
    }

    private void Change(Setting setting, int choice)
    {
        GameSettings.Change(GetWindow(), setting, choice);
        if (setting == GameSettings.Rival || setting == GameSettings.SharedMode || setting == GameSettings.Victory || setting == GameSettings.MapChoice) ShowLines(after: setting);
        Refresh();
    }

    private void Refresh()
    {
        _help.Refresh();
        _sheet.Show(GameSettings.MapCode, IsDefence, IsTogether || IsPairs);
        if (_sheet.Map is { } map) ShowFacts(map);
    }

    /// <summary>What the drawing cannot say: what the places are worth.</summary>
    private void ShowFacts(GameMap map)
    {
        foreach (var child in _facts.GetChildren())
        {
            _facts.RemoveChild(child);
            child.QueueFree();
        }
        _facts.AddChild(MenuStyle.Rule());
        _facts.AddChild(MenuStyle.Caption("Auf dieser Karte"));
        foreach (var places in map.CapturePoints.GroupBy(point => SiteKinds.Of(map, point)).OrderByDescending(places => places.Key))
        {
            var (count, inflow) = (places.Count(), SiteKinds.InflowOf(places.Key, (ForceSize)GameSettings.Force.Choice));
            var name = OperationText.Count(places.Key, count);
            Say(IsSandbox ? name : count == 1 ? Words.Of($"{name}, +{inflow:0} Nachschub") : Words.Of($"{name}, je +{inflow:0} Nachschub"));
        }
        if (map.Bridges.Count > 0) Say(map.Bridges.Count == 1 ? "1 Brücke" : Words.Of($"{map.Bridges.Count} Brücken"));
        Say(Words.Of($"{map.Buildings.Count} Häuser"));

        void Say(string text) => _facts.AddChild(MenuStyle.Text(text, 17, MenuStyle.Light));
    }

    private void Start()
    {
        TakeNumber();
        MatchLaunch.Next = MatchLaunch.Next with
        {
            Kind = hosts ? MatchKind.Host : MatchKind.Local, Port = Protocol.DefaultPort,
            Map = GameSettings.MapCode, Conditions = GameSettings.Conditions, Mode = Mode, IsTogether = IsTogether, IsPairs = IsPairs, Level = GameSettings.Opponent.Pick(BotLevel.Easy, BotLevel.Normal, BotLevel.Hard), Defence = IsDefence ? GameSettings.Defence : null,
            Force = (ForceSize)GameSettings.Force.Choice, Victory = GameSettings.VictoryRules, EnemySupply = Mode == GameMode.Operation && (!hosts || IsTogether) ? GameSettings.EnemySupply : 100, Scenario = null, Platoon = null, Loaded = null, Sandbox = null,
        };
        GetTree().ChangeSceneToFile(Main.Scene);
    }
}
