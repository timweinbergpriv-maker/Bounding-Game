using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The right edge of the overlay in an operation: supply, strength and support, the squads that can
/// be sent for and the buildings that engineers can put up.
/// </summary>
public partial class OperationPanel : VBoxContainer
{
    private static readonly OperationValues Rules = Balance.Default.Operation;
    private static readonly SquadType[] Recruits = [SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer, SquadType.Medic];
    private static readonly StructureKind[] Buildings = [StructureKind.Barracks, StructureKind.Armoury, StructureKind.AidStation];

    private readonly IGameSession _session;
    private readonly Label _supply = MenuStyle.BattleText("", 20, MenuStyle.Light, bold: true);
    private readonly Label _inflow = MenuStyle.BattleText("", 14, MenuStyle.FaintLight);
    private readonly Label _men = MenuStyle.BattleText("", 16, MenuStyle.Light);
    private readonly Label _support = MenuStyle.BattleText("", 16, MenuStyle.Light);
    private readonly Label _warning = MenuStyle.BattleText("", 14, MenuStyle.Alarm, bold: true);
    private readonly Label _builders = MenuStyle.BattleText("", 13, MenuStyle.FaintLight);
    private readonly Dictionary<SquadType, PanelRow> _recruits = [];
    private readonly Dictionary<StructureKind, PanelRow> _buildings = [];

    public OperationPanel(IGameSession session)
    {
        _session = session;
        AddThemeConstantOverride("separation", 0);
        _supply.Explain("Nachschub bezahlt Gebäude und neue Trupps. Er kommt über die Straße von deinem Kartenrand und aus jedem Ort, den du hältst.");
        _men.Explain("So viele Soldaten kannst du im Feld haben. Jeder Ort, den du hältst und der mit deinem Stützpunkt verbunden ist, erhöht die Grenze.");
        _support.Explain("Wer weniger Orte hält, verliert Rückhalt. Fällt er auf null, bricht die Führung die Operation ab.");
        foreach (var label in new[] { _supply, _inflow, _men, _support, _warning }) label.MouseFilter = MouseFilterEnum.Stop;
        var first = new HBoxContainer();
        first.AddThemeConstantOverride("separation", 12);
        first.AddChild(_supply);
        first.AddChild(_inflow);
        _inflow.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        AddChild(first);
        AddChild(_men);
        AddChild(_support);
        _warning.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _warning.CustomMinimumSize = new Vector2(330, 0);
        AddChild(_warning);

        AddChild(Title("Trupps anfordern"));
        foreach (var type in Recruits)
        {
            var values = Rules.Squads[type];
            var row = new PanelRow(ArmyView.TypeName(type), () => Recruit(type)).Explain(
                $"Fordert {Balance.Default.Squads[type].Size} Soldaten an. Sie kommen nach {values.Seconds:0} Sekunden aus dem Gebäude „{OperationText.NameOf(values.From)}“.");
            _recruits[type] = row;
            AddChild(row);
        }

        AddChild(Title("Bauen"));
        foreach (var kind in Buildings)
        {
            var values = Rules.Structures[kind];
            var row = new PanelRow(OperationText.NameOf(kind), () => BuildWanted?.Invoke(kind)).Explain(
                $"{OperationText.HelpOf(kind)} Deine Pioniere brauchen dafür etwa {values.Seconds:0} Sekunden. Gebaut wird nur in der Nähe des Stützpunkts.");
            _buildings[kind] = row;
            AddChild(row);
        }
        _builders.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _builders.CustomMinimumSize = new Vector2(330, 0);
        AddChild(_builders);
    }

    /// <summary>Raised when the player wants to choose a place for a building.</summary>
    public event Action<StructureKind>? BuildWanted;

    /// <summary>Where commands go. During a pause they wait there.</summary>
    public Action<Command> Send { get; set; } = _ => { };

    public void Refresh()
    {
        if (_session.Current.Operation is not { } operation) return;
        _supply.Text = $"Nachschub {Mathf.FloorToInt(operation.Supply)}";
        _inflow.Text = $"+{operation.Inflow:0} je Minute";
        _men.Text = $"Mannstärke {operation.Men} von {operation.MenLimit}";
        _support.Text = $"Rückhalt {Mathf.CeilToInt(operation.Support)}, Gegner {Mathf.CeilToInt(operation.EnemySupport)}";
        _warning.Text = operation.BaseFall > 0 ? $"Gegner im Stützpunkt! Er fällt in {(1 - operation.BaseFall) * Rules.BaseFallSeconds:0} Sekunden."
            : !operation.IsBaseLinked ? "Dein Stützpunkt ist abgeschnitten. Mach die Straße zum Kartenrand frei."
            : "";
        _warning.Visible = _warning.Text.Length > 0;

        var own = operation.Structures.Where(structure => structure.Player == _session.Player).ToList();
        foreach (var (type, row) in _recruits)
        {
            var values = Rules.Squads[type];
            var from = own.Where(structure => structure.Kind == values.From && structure.Built >= 1).ToList();
            if (from.Count == 0)
            {
                row.Show(values.Cost, $"{OperationText.NameOf(values.From)} fehlt", isEnabled: false);
                continue;
            }
            var ordered = from.Sum(Ordered);
            var next = from.Where(structure => structure.Training == type).OrderByDescending(structure => structure.Trained).FirstOrDefault();
            var isWaiting = ordered > 0 && (!operation.IsBaseLinked || next.Trained >= 1);
            var note = ordered == 0 ? ""
                : !operation.IsBaseLinked ? "wartet auf freien Weg"
                : next.Trained >= 1 ? "wartet auf Mannstärke"
                : $"{(ordered > 1 ? $"{ordered} bestellt, " : "")}kommt in {Mathf.CeilToInt((1 - next.Trained) * values.Seconds)} s";
            row.Show(values.Cost, note, operation.Supply >= values.Cost && from.Any(structure => Ordered(structure) < Rules.QueueLength), isWaiting);
        }

        var hasEngineers = HasEngineers();
        foreach (var (kind, row) in _buildings)
        {
            var values = Rules.Structures[kind];
            var same = own.Where(structure => structure.Kind == kind).ToList();
            var growing = same.Where(structure => structure.Built < 1).ToList();
            var note = growing.Count > 0 ? $"im Bau, {growing.Max(structure => structure.Built) * 100:0} %" : same.Count > 0 ? "steht" : "";
            row.Show(values.Cost, note, hasEngineers && operation.Supply >= values.Cost);
        }
        _builders.Text = hasEngineers ? "" : "Zum Bauen brauchst du Pioniere. Fordere welche an.";
        _builders.Visible = !hasEngineers;
    }

    private static int Ordered(StructureState structure) => structure.Training is null ? 0 : 1 + structure.Waiting;

    private bool HasEngineers()
    {
        var engineers = _session.Current.Squads.Where(squad => squad.Player == _session.Player && squad.Type == SquadType.Engineer)
            .Select(squad => squad.Id).ToHashSet();
        return _session.Current.Soldiers.Any(man => man.Wound < Wound.Critical && engineers.Contains(man.SquadId));
    }

    private void Recruit(SquadType type)
    {
        if (_session.Current.Operation is not { } operation) return;
        var from = operation.Structures
            .Where(structure => structure.Player == _session.Player && structure.Kind == Rules.Squads[type].From && structure.Built >= 1)
            .OrderBy(Ordered).ThenBy(structure => structure.Id).ToList();
        if (from.Count > 0) Send(new RecruitCommand(from[0].Id, type));
        // The answer comes with the next snapshot; until then the line would look as if nothing had happened.
        Refresh();
    }

    private static Control Title(string text)
    {
        var title = MenuStyle.BattleText(text, 14, MenuStyle.Light, bold: true);
        var room = new MarginContainer();
        room.AddThemeConstantOverride("margin_top", 18);
        room.AddThemeConstantOverride("margin_bottom", 2);
        room.AddChild(title);
        return room;
    }
}
