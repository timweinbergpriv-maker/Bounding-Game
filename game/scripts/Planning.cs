using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Holds the match at the press of a key. Orders can still be given: they wait in the session until
/// the match goes on, and until then <see cref="SquadPlans"/> shows them.
/// </summary>
public partial class Planning(IGameSession session, Hud hud, bool canHold, bool startsHeld = false) : Node
{
    /// <summary>What stands still together with the match, such as sounds and bullets in flight.</summary>
    public IReadOnlyList<Node> Held { get; init; } = [];

    public bool IsHolding { get; private set; }

    public static string NameOf(Approach? approach) => approach switch
    {
        Approach.Fast => "Schnell vorrücken",
        Approach.Stealthy => "Schleichen",
        _ => "Vorrücken",
    };

    /// <summary>True while the player holds Shift: then what he orders comes after what the squads are doing already.</summary>
    public static bool IsQueueing => Input.IsKeyPressed(Key.Shift) && !Controls.AreTaken;

    public static string NameOf(in QueuedStep step) => step.Kind switch
    {
        StepKind.Move => NameOf((Approach)step.Detail),
        StepKind.Attack => NameOf((AttackWay)step.Detail),
        StepKind.Act => OrderCard.NameOf((Deed)step.Detail),
        StepKind.Fortify => OrderCard.NameOf((WorkKind)step.Detail),
        _ => Words.Of($"{OperationText.NameOf((StructureKind)step.Detail)} bauen"),
    };

    /// <summary>An attack as the leaders see fit is simply an attack. The other ways are named.</summary>
    private static string NameOf(AttackWay way) =>
        way == AttackWay.Bounds ? TargetHint.NameOf(new OrderTarget(TargetKind.Enemy, default), 0) : OrderCard.NameOf(way);

    public static string NameOf(Command command) => command switch
    {
        MoveCommand move => NameOf(move.Order.Approach),
        AttackCommand attack => NameOf(attack.Way),
        ActCommand act => OrderCard.NameOf(act.Deed),
        FortifyCommand { Joins: true } => TargetHint.NameOf(new OrderTarget(TargetKind.WorkSite, default), 0),
        FortifyCommand build => OrderCard.NameOf(build.Kind),
        SetMissionCommand set => MissionPlans.NameOf(set.Kind),
        JoinMissionCommand => "Schließt sich dem Auftrag an",
        BuildCommand build => Words.Of($"{OperationText.NameOf(build.Kind)} bauen"),
        FireSupportCommand => "Artillerie anfordern",
        CeaseFireCommand => "Feuer einstellen",
        _ => "Anhalten",
    };

    public override void _Ready()
    {
        if (startsHeld) Hold(true);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!canHold || !Controls.Pause.IsPressed(input)) return;
        GetViewport().SetInputAsHandled();
        Toggle();
    }

    public void Toggle() => Hold(!IsHolding);

    public void Send(Command command) => Send(command, IsQueueing);

    /// <summary>Raised with every order the player gives, at once and also when it says nothing new, so that he sees that it was taken.</summary>
    public event Action<Command>? Ordered;

    /// <param name="isLater">The squads are to do it after everything they have been told before.</param>
    public void Send(Command command, bool isLater)
    {
        if (isLater) command = QueueCommand.Of(command);
        if (!_repeats.IsRepeat(command, Time.GetTicksMsec() / 1000.0)) session.Send(command);
        Ordered?.Invoke(command);
    }

    private readonly RepeatGuard _repeats = new();

    private void Hold(bool isHolding)
    {
        IsHolding = isHolding;
        hud.ShowPaused(isHolding);
        foreach (var node in Held) node.ProcessMode = isHolding ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
    }
}
