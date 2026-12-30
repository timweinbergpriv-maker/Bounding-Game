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
    private readonly ClickHint _hint = new();
    private FireKind? _kind;

    /// <summary>What is being aimed at right now, for the map and the overlay to draw.</summary>
    public FireSketch? Sketch { get; private set; }

    public bool IsActive => _kind is not null;

    public override void _Ready() => AddChild(_hint);

    public void Start(FireKind kind) => _kind = kind;

    public void Cancel()
    {
        _kind = null;
        Sketch = null;
        _hint.Visible = false;
    }

    public override void _Process(double delta)
    {
        if (_kind is not { } kind || session.Current.Operation is not { } operation) return;
        var hint = Words.Of($"{OperationText.NameOf(kind)}: Ein Klick fordert das Feuer an. Rechtsklick bricht ab.");
        if (views.GroundAt(GetViewport().GetMousePosition()) is not { } ground)
        {
            Sketch = null;
            _hint.Say(hint);
            return;
        }
        var target = ground.ToSim();
        var cost = Balance.Default.Artillery.Calls[kind].Cost;
        var problem = FireRules.Check(session.Map, session.Current, session.Player, kind, target);
        var isAllowed = problem == FireProblem.None && operation.Supply >= cost;
        Sketch = new FireSketch(kind, target, isAllowed);
        _hint.Say(hint, problem != FireProblem.None ? OperationText.Explain(problem)
            : !isAllowed ? Words.Of($"Dafür fehlt Nachschub. Du brauchst {cost:0}.")
            : kind == FireKind.Flare || FireRules.IsWatched(session.Map, session.Current, session.Player, target) ? ""
            : "Von deinen Leuten sieht niemand diese Stelle. Das Feuer kann weit danebenliegen.");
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
