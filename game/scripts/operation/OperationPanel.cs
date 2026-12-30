using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The upper right corner of the overlay in an operation: supply and strength, and
/// what is on its way. The squads to send for, the buildings to put up and the artillery fold out below when they are needed.
/// </summary>
public partial class OperationPanel : HudPlate
{
    public const float Width = 320;
    private const int TextSize = 13;
    private const int SmallText = 12;

    private static readonly OperationValues Rules = Balance.Default.Operation;
    private static readonly StructureKind[] Buildings = [StructureKind.Barracks, StructureKind.Armoury, StructureKind.AidStation, StructureKind.Outpost];

    private readonly IGameSession _session;
    private readonly Label _supply = MenuStyle.Text("", 19, MenuStyle.Amber);
    private readonly Label _inflow = MenuStyle.Text("", TextSize, MenuStyle.Light);
    private readonly Label _men = MenuStyle.Text("", 19, MenuStyle.Light);
    private readonly Label _limit = MenuStyle.Text("", TextSize, MenuStyle.FaintLight);
    private readonly Label _warning = MenuStyle.Text("", TextSize, MenuStyle.Alarm);
    private readonly Label _cut = MenuStyle.Text("", TextSize, MenuStyle.Alarm);
    private readonly Label _onTheWay = MenuStyle.Text("", SmallText, MenuStyle.FaintLight);
    private readonly Label _builders = MenuStyle.Text("Zum Bauen brauchst du Pioniere. Hol welche unter „Trupps“.", SmallText, MenuStyle.Alarm);
    private readonly KeyButton _recruitButton = Tool(Controls.Recruit, "Trupps");
    private readonly KeyButton _buildButton = Tool(Controls.Build, "Gebäude");
    private readonly KeyButton _fireButton = Tool(Controls.Artillery, "Artillerie");
    private readonly Label _wave = MenuStyle.Text("", TextSize, MenuStyle.Light);
    private readonly KeyButton _waveButton = Tool(Controls.CallWave, "Welle rufen");
    private readonly VBoxContainer _tools = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly MarginContainer _notes;
    private readonly VBoxContainer _recruitList = List();
    private readonly VBoxContainer _buildList = List();
    private readonly VBoxContainer _fireList = List();
    private readonly Dictionary<SquadType, PanelRow> _recruits = [];
    private readonly Dictionary<StructureKind, PanelRow> _buildings = [];
    private readonly Dictionary<FireKind, PanelRow> _calls = [];
    private readonly PanelRow _ceaseFire;

    private SiteState[] _cutOff = [];
    private int _shownCut;

    /// <param name="showSite">Takes the player to where the way to a site is closed.</param>
    public OperationPanel(IGameSession session, Action<System.Numerics.Vector2> showSite)
    {
        _session = session;
        CustomMinimumSize = new Vector2(Width, 0);
        var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 0);
        AddChild(rows);

        var supply = Pair("Nachschub", _supply, _inflow).Explain("Nachschub bezahlt Gebäude und neue Trupps. Dahinter steht, wie viel jede Minute dazukommt: über die Straße von deinem Kartenrand und aus jedem Ort, den du hältst.");
        var men = Pair("Soldaten", _men, _limit).Explain("So viele Soldaten hast du im Feld, und so viele kannst du haben. Jeder Ort, den du hältst und der mit deinem Stützpunkt verbunden ist, erhöht die Grenze.");
        rows.AddChild(Inset(Line(14, supply, men, new FoldButton(Fold.Supply, isLow: false, Refresh)), 8, 3));

        _recruitButton.Pressed += () => Toggle(_recruitList);
        _buildButton.Pressed += () => Toggle(_buildList);
        _fireButton.Pressed += () => Toggle(_fireList);
        _waveButton.Pressed += CallWave;
        if (session.CanCommand)
        {
            _tools.AddThemeConstantOverride("separation", 0);
            _tools.AddChild(MenuStyle.Rule());
            _tools.AddChild(Line(0, _recruitButton, MenuStyle.Rule(), _buildButton, MenuStyle.Rule(), _fireButton));
            rows.AddChild(_tools);
        }

        var notes = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        notes.AddThemeConstantOverride("separation", 2);
        _warning.LabelSettings.Font = _cut.LabelSettings.Font = MenuStyle.Bold;
        // With several of them every click shows the next.
        _cut.OnClick(() =>
        {
            if (_cutOff.Length > 0) showSite(_cutOff[_shownCut++ % _cutOff.Length].Position);
        });
        foreach (var label in new[] { _wave, _warning, _cut, _onTheWay, _builders }) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        foreach (var label in new[] { _wave, _warning, _cut, _onTheWay }) notes.AddChild(label);
        if (session.CanCommand) notes.AddChild(_waveButton);
        _notes = Inset(notes, 10, 6);
        rows.AddChild(_notes);
        foreach (var list in new[] { _recruitList, _buildList, _fireList }) rows.AddChild(list);

        foreach (var (type, values) in Rules.Squads)
        {
            var row = new PanelRow(ArmyView.TypeName(type), () => Recruit(type)).Explain(
                Words.Of($"{OperationText.HelpOf(type)} Fordert {Balance.Default.Squads[type].Size} Soldaten an. Sie kommen nach {values.Seconds:0} Sekunden aus dem Gebäude „{OperationText.NameOf(values.From)}“."));
            _recruits[type] = row;
            _recruitList.AddChild(row);
        }
        foreach (var kind in Buildings)
        {
            var values = Rules.Structures[kind];
            var row = new PanelRow(OperationText.NameOf(kind), () => Build(kind)).Explain(
                kind == StructureKind.Outpost
                    ? Words.Of($"{OperationText.HelpOf(kind)} Deine Pioniere brauchen dafür etwa {values.Seconds:0} Sekunden. Er steht an einer Straße, mindestens {Rules.Outpost.Spacing:0} Meter vom Stützpunkt und vom nächsten Vorposten entfernt. Mehr als {Rules.Outpost.Most} versorgst du nicht.")
                    : Words.Of($"{OperationText.HelpOf(kind)} Deine Pioniere brauchen dafür etwa {values.Seconds:0} Sekunden. Gebaut wird nur in der Nähe des Stützpunkts."));
            _buildings[kind] = row;
            _buildList.AddChild(row);
        }
        _buildList.AddChild(_builders);
        foreach (var kind in Balance.Default.Artillery.Calls.Keys)
        {
            if (kind == FireKind.Flare && session.Map.Conditions.Daylight == Daylight.Day) continue;
            var row = new PanelRow(OperationText.NameOf(kind), () => Fire(kind)).Explain(OperationText.HelpOf(kind));
            _calls[kind] = row;
            _fireList.AddChild(row);
        }
        _ceaseFire = new PanelRow("Feuer einstellen", () =>
        {
            Send(new CeaseFireCommand());
            Toggle(_fireList);
        }).Explain("Die Artillerie hört auf zu schießen. Granaten, die schon in der Luft sind, schlagen noch ein. Für den Rest bekommst du den Nachschub zurück.");
        _fireList.AddChild(_ceaseFire);
    }

    /// <summary>True while one of the lists is folded out.</summary>
    public bool IsOpen => _recruitList.Visible || _buildList.Visible || _fireList.Visible;

    /// <summary>Raised when the player wants to choose a place for a building.</summary>
    public event Action<StructureKind>? BuildWanted;

    /// <summary>Raised when the player wants to choose a target for the artillery.</summary>
    public event Action<FireKind>? FireWanted;

    /// <summary>Where commands go. During a pause they wait there.</summary>
    public Action<Command> Send { get; set; } = _ => { };

    public override void _UnhandledInput(InputEvent input)
    {
        if (!_session.CanCommand) return;
        if (Controls.Recruit.IsPressed(input)) Toggle(_recruitList);
        else if (Controls.Build.IsPressed(input)) Toggle(_buildList);
        else if (Controls.Artillery.IsPressed(input)) Toggle(_fireList);
        else if (_waveButton.Visible && Controls.CallWave.IsPressed(input)) CallWave();
        else return;
        GetViewport().SetInputAsHandled();
    }

    private static string BaseWarning(OperationState operation) => operation.Victory.Goal switch
    {
        VictoryGoal.Endless => "Gegner im Stützpunkt!",
        VictoryGoal.LastMan when operation.BaseFall >= 1 => "Stützpunkt verloren! Ohne ihn kommt kein Nachschub. Hol ihn zurück.",
        _ => Words.Of($"Gegner im Stützpunkt! Er fällt in {(1 - operation.BaseFall) * operation.Victory.BaseSeconds:0} Sekunden."),
    };

    public void Refresh()
    {
        if (_session.Current.Operation is not { } operation) return;
        _tools.Visible = !Fold.Supply.IsShut;
        (_supply.Text, _inflow.Text) = ($"{Mathf.FloorToInt(operation.Supply)}", $"+{operation.Inflow:0}");
        (_men.Text, _limit.Text) = ($"{operation.Men}", $"/ {operation.MenLimit}");
        ShowWave(operation);
        _warning.Text = operation.Winner >= 0 ? "" : operation.BaseFall > 0 ? BaseWarning(operation)
            : !operation.IsBaseLinked ? "Abgeschnitten! Mach die Straße zum Kartenrand frei."
            : "";
        _warning.Visible = _warning.Text.Length > 0;
        // Without the road to the edge of the map nothing comes from anywhere, and that is said already.
        _cutOff = operation.Winner >= 0 || !operation.IsBaseLinked ? [] : OperationText.CutOff(operation, _session.Player);
        _cut.Text = OperationText.Of(_cutOff, operation);
        _cut.Visible = _cutOff.Length > 0;

        var onTheWay = new List<string>();
        var isAnyWaiting = false;
        var own = operation.Structures.Where(structure => structure.Player == _session.Player).ToList();
        foreach (var (type, row) in _recruits)
        {
            var values = Rules.Squads[type];
            var from = own.Where(structure => structure.Kind == values.From && Serves(structure)).ToList();
            if (from.Count == 0)
            {
                row.Show(values.Cost, Words.Of($"{OperationText.NameOf(values.From)} fehlt"), isEnabled: false);
                continue;
            }
            var ordered = from.Sum(structure => structure.Queue.CountOf(type));
            var next = from.Where(structure => structure.Queue.First == type).OrderByDescending(structure => structure.Trained).FirstOrDefault();
            // In a building that gets several kinds ready, others may be in front.
            var isNext = next.Queue.Count > 0;
            var isWaiting = ordered > 0 && (!operation.IsBaseLinked || isNext && next.Trained >= 1);
            var state = ordered == 0 ? ""
                : !operation.IsBaseLinked ? "Straße gesperrt"
                : !isNext ? Words.Of("wartet")
                : next.Trained >= 1 ? "Höchstzahl erreicht"
                : Words.Of($"noch {Mathf.CeilToInt((1 - next.Trained) * values.Seconds)} s");
            row.Show(values.Cost, ordered > 1 ? Words.Of($"{ordered} bestellt, {state}") : state,
                operation.Supply >= values.Cost && from.Any(structure => structure.Queue.Count < Rules.QueueLength), isWaiting);
            if (ordered > 0) onTheWay.Add(Words.Of($"{ArmyView.TypeName(type)}: {state}"));
            isAnyWaiting |= isWaiting;
        }

        var hasEngineers = HasEngineers();
        foreach (var (kind, row) in _buildings)
        {
            var values = Rules.Structures[kind];
            var same = own.Where(structure => structure.Kind == kind).ToList();
            var growing = same.Where(structure => structure.Built < 1).ToList();
            var state = growing.Count == 0 ? same.Count > 0 ? Words.Of("steht") : ""
                : growing.All(structure => structure.IsWaiting) ? Words.Of("wartet auf Pioniere")
                : Words.Of($"{(growing.Any(structure => structure.IsDamaged) ? "beschädigt" : "im Bau")}, {growing.Max(structure => structure.Built) * 100:0} %");
            row.Show(values.Cost, state, hasEngineers && operation.Supply >= values.Cost);
            if (growing.Count > 0) onTheWay.Add(Words.Of($"{OperationText.NameOf(kind)}: {state}"));
        }
        _builders.Visible = !hasEngineers;
        ShowArtillery(operation, onTheWay);
        _onTheWay.Text = string.Join("\n", onTheWay);
        _onTheWay.LabelSettings.FontColor = isAnyWaiting ? MenuStyle.Alarm : MenuStyle.FaintLight;
        // An open list says the same beside its lines.
        _onTheWay.Visible = onTheWay.Count > 0 && !IsOpen && !Fold.Supply.IsShut;
        _notes.Visible = _wave.Visible || _warning.Visible || _cut.Visible || _onTheWay.Visible || _waveButton.Visible;
    }

    private void ShowArtillery(OperationState operation, List<string> onTheWay)
    {
        var (readyIn, call) = operation.Artillery;
        var state = call is { } running ? OperationText.Of(running) : readyIn > 0 ? Words.Of($"bereit in {Mathf.CeilToInt(readyIn)} s") : "";
        foreach (var (kind, row) in _calls)
        {
            var cost = Balance.Default.Artillery.Calls[kind].Cost;
            row.Show(cost, call is null || call.Value.Kind == kind ? state : "", call is null && readyIn <= 0 && operation.Supply >= cost, call is { IsHeld: true });
        }
        _ceaseFire.Visible = call is { Left: > 0 };
        _ceaseFire.Show(null, "", isEnabled: true);
        if (call is not null) onTheWay.Add(Words.Of($"Artillerie: {state}"));
    }

    private void ShowWave(OperationState operation)
    {
        _wave.Visible = operation.Defence is not null;
        _waveButton.Visible = operation.Defence is { Phase: WavePhase.Lull, SecondsLeft: > 1 };
        if (operation.Defence is not { } defence) return;
        var seconds = Mathf.CeilToInt(defence.SecondsLeft);
        _wave.Text = defence.Phase == WavePhase.Assault ? "Der Gegner greift an."
            : Words.Of($"Nächste Welle in {seconds / 60}:{seconds % 60:00}, vermutlich aus {OperationText.Origin(defence, operation)}.");
        _wave.LabelSettings.FontColor = defence.Phase == WavePhase.Assault || seconds <= 15 ? MenuStyle.Alarm : MenuStyle.Light;
    }

    private void CallWave() => Send(new CallWaveCommand());

    private bool HasEngineers()
    {
        var engineers = _session.Current.Squads.Where(squad => squad.Player == _session.Player && squad.Type == SquadType.Engineer)
            .Select(squad => squad.Id).ToHashSet();
        return _session.Current.Soldiers.Any(man => man.IsFit && engineers.Contains(man.SquadId));
    }

    private void Toggle(VBoxContainer list)
    {
        var opens = !list.Visible;
        _recruitList.Visible = _buildList.Visible = _fireList.Visible = false;
        list.Visible = opens;
        (_recruitButton.IsMarked, _buildButton.IsMarked, _fireButton.IsMarked) = (_recruitList.Visible, _buildList.Visible, _fireList.Visible);
        Refresh();
    }

    private void Build(StructureKind kind)
    {
        Toggle(_buildList);
        BuildWanted?.Invoke(kind);
    }

    private void Fire(FireKind kind)
    {
        Toggle(_fireList);
        FireWanted?.Invoke(kind);
    }

    /// <summary>A damaged building sends for nobody until it is mended. Only the base always does.</summary>
    private static bool Serves(in StructureState structure) => structure.Built >= 1 || structure.Kind == StructureKind.Base;

    private void Recruit(SquadType type)
    {
        if (_session.Current.Operation is not { } operation) return;
        var from = operation.Structures
            .Where(structure => structure.Player == _session.Player && structure.Kind == Rules.Squads[type].From && Serves(structure))
            .OrderBy(structure => structure.Queue.Count).ThenBy(structure => structure.Id).ToList();
        if (from.Count > 0) Send(new RecruitCommand(from[0].Id, type));
        if (!Input.IsKeyPressed(Key.Shift)) Toggle(_recruitList);
    }

    /// <summary>What a number is about, the number, and what belongs behind it.</summary>
    private static HBoxContainer Pair(string text, Label figure, Label rest)
    {
        figure.LabelSettings.Font = MenuStyle.Bold;
        var pair = Line(6, MenuStyle.Text(text, TextSize, MenuStyle.FaintLight), figure, rest);
        pair.MouseFilter = MouseFilterEnum.Stop;
        foreach (var part in pair.GetChildren()) ((Control)part).SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return pair;
    }

    private static KeyButton Tool(Shortcut shortcut, string text) => new(shortcut, [text]) { SizeFlagsHorizontal = SizeFlags.ExpandFill, IsCentred = true };

    private static HBoxContainer Line(int gap, params Control[] parts)
    {
        var line = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", gap);
        foreach (var part in parts) line.AddChild(part);
        return line;
    }

    private static VBoxContainer List()
    {
        var list = new VBoxContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        list.AddThemeConstantOverride("separation", 0);
        return list;
    }
}
