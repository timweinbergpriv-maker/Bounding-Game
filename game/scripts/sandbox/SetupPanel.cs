using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The upper right corner while the practice ground is set up: the side, what it does, and the squads to choose from.</summary>
public partial class SetupPanel : VBoxContainer
{
    private readonly SandboxSetup _setup;
    private readonly SetupTool _tool;
    private readonly PanelChoice[] _sides;
    private readonly PanelChoice[] _stances;
    private readonly Label _men = MenuStyle.BattleText("", 15, MenuStyle.FaintLight);
    private readonly Dictionary<SquadType, PanelRow> _rows = [];
    private readonly PanelChoice _platoon;
    private readonly PanelChoice _clear;
    private readonly PanelChoice _undo;
    private readonly PanelChoice _remove;
    private readonly PanelChoice _start;
    private readonly Label _missing = MenuStyle.BattleText("Auf beiden Seiten muss jemand stehen.", 14, MenuStyle.FaintLight);

    public SetupPanel(SandboxSetup setup, SetupTool tool, Action start)
    {
        (_setup, _tool) = (setup, tool);
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 8);

        _sides =
        [
            new PanelChoice("Deine Seite", () => tool.ChooseSide(0), size: 17).Explain("Du stellst jetzt deine eigenen Trupps auf."),
            new PanelChoice("Gegner", () => tool.ChooseSide(1), size: 17).Explain("Du stellst jetzt die Trupps des Gegners auf."),
        ];
        AddChild(PanelChoice.Line("", _sides));
        _stances =
        [
            new PanelChoice("Greift an", () => Take(SandboxStance.Attack)).Explain("Die Trupps dieser Seite suchen den Gegner und greifen ihn an. Deinen eigenen kannst du trotzdem jederzeit Befehle geben."),
            new PanelChoice("Hält", () => Take(SandboxStance.Hold)).Explain("Die Trupps dieser Seite bleiben, wo du sie hinstellst, und verteidigen sich dort."),
        ];
        AddChild(PanelChoice.Line("Aufgabe", _stances));
        _men.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_men);

        var list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        list.AddThemeConstantOverride("separation", 0);
        AddChild(list);
        foreach (var type in Enum.GetValues<SquadType>().Where(Balance.Default.Squads.ContainsKey))
        {
            var row = new PanelRow(ArmyView.TypeName(type), () => tool.Pick(type)).Explain(
                Words.Of($"{OperationText.HelpOf(type)} Rechts steht, wie viele Soldaten dazugehören. Klicke danach auf das Gelände."));
            _rows[type] = row;
            list.AddChild(row);
        }

        _platoon = new PanelChoice("Zug dazustellen", () => setup.Change(setup.Plan.AddPlatoon(setup.Map, tool.Side)))
            .Explain("Stellt einen ganzen Zug auf: drei Schützentrupps mit MG, Panzerabwehr, Sanitätern, Mörser und Drohnen. Er steht am Kartenrand dieser Seite. Danach kannst du ihn verschieben.");
        _clear = new PanelChoice("Seite leeren", () => setup.Change(setup.Plan.Clear(tool.Side))).Explain("Nimmt alle Trupps dieser Seite vom Gelände.");
        AddChild(PanelChoice.Line("", _platoon, _clear));
        _remove = new PanelChoice("Trupp wegnehmen", tool.Remove, Controls.RemoveSquad).Explain(Controls.RemoveSquad);
        _undo = new PanelChoice("Zurücknehmen", tool.Undo, Controls.UndoSetup).Explain(Controls.UndoSetup);
        AddChild(PanelChoice.Line("", _remove, _undo));
        _start = new PanelChoice("Übung beginnen", start, size: 22).Explain("Beide Seiten legen los. Du kannst zusehen oder deine Trupps selbst führen.");
        _start.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(PanelChoice.Line("", _start));
        _missing.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_missing);
    }

    public override void _Process(double delta)
    {
        var plan = _setup.Plan;
        for (var side = 0; side < 2; side++) _sides[side].IsMarked = _tool.Side == side;
        for (var stance = 0; stance < _stances.Length; stance++) _stances[stance].IsMarked = (int)plan.StanceOf(_tool.Side) == stance;
        _men.Text = Words.Of($"{plan.MenOf(_tool.Side)} von höchstens {SandboxPlan.MostMen} Soldaten");
        var counts = plan.Squads.Where(squad => squad.Player == _tool.Side).CountBy(squad => squad.Type).ToDictionary();
        foreach (var (type, row) in _rows)
        {
            row.Show(Balance.Default.Squads[type].Size, counts.TryGetValue(type, out var count) ? Words.Of($"{count} aufgestellt") : "", plan.HasRoomFor(_tool.Side, type));
            row.IsMarked = _tool.Type == type;
        }
        _platoon.IsEnabled = plan.HasRoomFor(_tool.Side, SquadType.Rifle);
        _clear.IsEnabled = counts.Count > 0;
        _remove.IsEnabled = _tool.Chosen is not null;
        _undo.IsEnabled = _setup.CanUndo;
        _start.IsMarked = plan.IsReady;
        _start.IsEnabled = plan.IsReady;
        _missing.Visible = !plan.IsReady;
    }

    private void Take(SandboxStance stance)
    {
        if (_setup.Plan.StanceOf(_tool.Side) != stance) _setup.Change(_setup.Plan.With(_tool.Side, stance));
    }
}
