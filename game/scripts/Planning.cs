using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Holds the match with the space bar. Orders can still be given: they wait in the session until
/// the match goes on, and until then <see cref="SquadPlans"/> shows them.
/// </summary>
public partial class Planning(IGameSession session, Hud hud, bool canHold, bool startsHeld = false) : Node
{
    /// <summary>What stands still together with the match, such as sounds and bullets in flight.</summary>
    public IReadOnlyList<Node> Held { get; init; } = [];

    public bool IsHolding { get; private set; }

    public static string NameOf(Approach approach) => approach switch
    {
        Approach.Fast => "Laufen",
        Approach.Stealthy => "Schleichen",
        _ => "Vorrücken",
    };

    public static string NameOf(Command command) => command switch
    {
        MoveCommand move => NameOf(move.Order.Approach),
        ActCommand act => OrderCard.NameOf(act.Deed),
        _ => "Halt",
    };

    public override void _Ready()
    {
        if (startsHeld) Hold(true);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!canHold || input is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Space or Key.P }) return;
        GetViewport().SetInputAsHandled();
        Hold(!IsHolding);
    }

    public void Send(Command command) => session.Send(command);

    private void Hold(bool isHolding)
    {
        IsHolding = isHolding;
        hud.ShowPaused(isHolding);
        foreach (var node in Held) node.ProcessMode = isHolding ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
    }
}
