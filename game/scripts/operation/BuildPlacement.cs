using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Where the player is about to put a building, in cells, and whether it may stand there.</summary>
public sealed record BuildSketch(StructureKind Kind, int X, int Z, int Width, int Depth, bool IsAllowed);

/// <summary>
/// Lets the player choose the place for a building: it follows the mouse, a click orders it and
/// sends engineers there. It comes after the other input in the scene, so that it hears clicks first.
/// </summary>
public partial class BuildPlacement(IGameSession session, BattleViews views, ArmyView army, Planning planning) : Node3D
{
    private readonly FootprintGhost _ghost = new() { Visible = false };
    private readonly CanvasLayer _layer = new() { Layer = 1 };
    private readonly Label _hint = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private readonly Label _problem = MenuStyle.BattleText("", 15, MenuStyle.Alarm, bold: true);
    private StructureKind? _kind;
    private bool _isTurned;

    /// <summary>What is being placed right now, for the map and the overlay to draw.</summary>
    public BuildSketch? Sketch { get; private set; }

    public bool IsActive => _kind is not null;

    public override void _Ready()
    {
        AddChild(_ghost);
        AddChild(_layer);
        var lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        lines.AddThemeConstantOverride("separation", 4);
        _hint.HorizontalAlignment = _problem.HorizontalAlignment = HorizontalAlignment.Center;
        lines.AddChild(_problem);
        lines.AddChild(_hint);
        _layer.AddChild(lines);
        lines.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, margin: 20);
        lines.GrowHorizontal = Control.GrowDirection.Both;
        lines.GrowVertical = Control.GrowDirection.Begin;
        lines.OffsetBottom = lines.OffsetTop = -150;
        _layer.Visible = false;
    }

    /// <summary>Begins to place a building of that kind. Another one that was being placed is dropped.</summary>
    public void Start(StructureKind kind)
    {
        (_kind, _isTurned) = (kind, false);
        _layer.Visible = true;
    }

    public void Cancel()
    {
        _kind = null;
        Sketch = null;
        _ghost.Visible = _layer.Visible = false;
    }

    public override void _Process(double delta)
    {
        if (_kind is not { } kind || session.Current.Operation is not { } operation) return;
        var values = Balance.Default.Operation.Structures[kind];
        var turn = Controls.TurnBuilding.Key == Key.None ? "" : Words.Of($" {Controls.TurnBuilding.KeyName} dreht es.");
        _hint.Text = Words.Of($"{OperationText.NameOf(kind)}: Ein Klick setzt das Gebäude.{turn} Rechtsklick bricht ab.");
        if (views.GroundAt(GetViewport().GetMousePosition()) is not { } ground)
        {
            Sketch = null;
            _ghost.Visible = false;
            _problem.Text = "";
            return;
        }
        var (x, z, width, depth) = BuildRules.Footprint(kind, ground.ToSim(), _isTurned);
        var problem = BuildRules.Check(session.Map, session.Current, session.Player, kind, ground.ToSim(), _isTurned);
        var isAllowed = problem == BuildProblem.None && operation.Supply >= values.Cost;
        Sketch = new BuildSketch(kind, x, z, width, depth, isAllowed);
        _problem.Text = problem != BuildProblem.None ? OperationText.Explain(problem)
            : isAllowed ? "" : Words.Of($"Dafür fehlt Nachschub. Du brauchst {values.Cost:0}.");
        _ghost.Visible = !views.IsMap;
        _ghost.Show(session.Map, x, z, width, depth, values.Height, isAllowed);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (_kind is not { } kind) return;
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } click:
                GetViewport().SetInputAsHandled();
                if (!click.Pressed || Sketch is not { IsAllowed: true } sketch) break;
                var middle = new SimVector(sketch.X + sketch.Width / 2f, sketch.Z + sketch.Depth / 2f);
                planning.Send(new BuildCommand(Builders(middle), kind, middle, _isTurned));
                // With Shift the same building can be placed once more.
                if (!click.ShiftPressed) Cancel();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }:
                GetViewport().SetInputAsHandled();
                Cancel();
                break;
            case InputEventKey { Pressed: true, Echo: false } key when Controls.TurnBuilding.IsPressed(key):
                GetViewport().SetInputAsHandled();
                _isTurned = !_isTurned;
                break;
            case InputEventKey { Pressed: true } when input.IsActionPressed("ui_cancel"):
                GetViewport().SetInputAsHandled();
                Cancel();
                break;
        }
    }

    /// <summary>The selected engineers, or else the engineers who are nearest to the place.</summary>
    private int[] Builders(SimVector place)
    {
        var fit = session.Current.Soldiers.Where(man => man.Player == session.Player && man.Wound < Wound.Critical).ToLookup(man => man.SquadId);
        var engineers = session.Current.Squads
            .Where(squad => squad.Player == session.Player && squad.Type == SquadType.Engineer && fit.Contains(squad.Id)).Select(squad => squad.Id).ToList();
        var selected = engineers.Where(army.Selected.Contains).ToArray();
        if (selected.Length > 0 || engineers.Count == 0) return selected;
        return [engineers.MinBy(squad => fit[squad].Min(man => SimVector.Distance(man.Position, place)))];
    }
}
