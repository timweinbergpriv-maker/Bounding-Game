using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Where the player is about to have the artillery fire, and whether it may.</summary>
public sealed record FireSketch(FireKind Kind, SimVector Target, bool IsAllowed);

/// <summary>
/// Lets the player choose the target for the artillery: rings follow the mouse, a click calls for
/// the fire. Like <see cref="BuildPlacement"/> it hears clicks before the selection does.
/// </summary>
public partial class FirePlacement(IGameSession session, BattleViews views, Planning planning) : Node
{
    private readonly CanvasLayer _layer = new() { Layer = 1 };
    private readonly Label _hint = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private readonly Label _problem = MenuStyle.BattleText("", 15, MenuStyle.Alarm, bold: true);
    private FireKind? _kind;

    /// <summary>What is being aimed at right now, for the map and the overlay to draw.</summary>
    public FireSketch? Sketch { get; private set; }

    public bool IsActive => _kind is not null;

    public override void _Ready()
    {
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

    public void Start(FireKind kind)
    {
        _kind = kind;
        _layer.Visible = true;
    }

    public void Cancel()
    {
        _kind = null;
        Sketch = null;
        _layer.Visible = false;
    }

    public override void _Process(double delta)
    {
        if (_kind is not { } kind || session.Current.Operation is not { } operation) return;
        _hint.Text = Words.Of($"{OperationText.NameOf(kind)}: Ein Klick fordert das Feuer an. Rechtsklick bricht ab.");
        if (views.GroundAt(GetViewport().GetMousePosition()) is not { } ground)
        {
            Sketch = null;
            _problem.Text = "";
            return;
        }
        var target = ground.ToSim();
        var cost = Balance.Default.Artillery.Calls[kind].Cost;
        var problem = FireRules.Check(session.Map, session.Current, session.Player, kind, target);
        var isAllowed = problem == FireProblem.None && operation.Supply >= cost;
        Sketch = new FireSketch(kind, target, isAllowed);
        _problem.Text = problem != FireProblem.None ? OperationText.Explain(problem)
            : !isAllowed ? Words.Of($"Dafür fehlt Nachschub. Du brauchst {cost:0}.")
            : FireRules.IsWatched(session.Map, session.Current, session.Player, target) ? ""
            : "Von deinen Leuten sieht niemand diese Stelle. Das Feuer kann weit danebenliegen.";
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (_kind is null) return;
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } click:
                GetViewport().SetInputAsHandled();
                if (!click.Pressed || Sketch is not { IsAllowed: true } sketch) break;
                planning.Send(new FireSupportCommand(sketch.Kind, sketch.Target));
                Cancel();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }:
            case InputEventKey { Pressed: true } when input.IsActionPressed("ui_cancel"):
                GetViewport().SetInputAsHandled();
                Cancel();
                break;
        }
    }
}
