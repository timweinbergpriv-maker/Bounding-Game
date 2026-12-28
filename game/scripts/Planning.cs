using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Holds the match with the space bar. Orders can still be given: they wait in the session until
/// the match goes on, and until then this shows them on the ground.
/// </summary>
public partial class Planning(IGameSession session, Hud hud, bool canHold, bool startsHeld = false) : Node3D
{
    /// <summary>What one squad is to do. The target is missing when the deed has no place.</summary>
    private sealed record Plan(int SquadId, Command Command, SimVector From, SimVector? Target, float Facing, SimVector[] Places);

    private readonly List<Label3D> _labels = [];
    private readonly DashedLines _lines = new(session.Map);
    private readonly PlaceMarks _places = new(session.Map);

    /// <summary>The waiting orders as they are shown on the ground, for the map.</summary>
    public IReadOnlyList<SimVector[]> Lines { get; private set; } = [];
    public IReadOnlyList<(SimVector Place, float Facing)> Places { get; private set; } = [];
    public IReadOnlyList<(string Text, SimVector Place)> Signs { get; private set; } = [];

    /// <summary>What stands still together with the match, such as sounds and bullets in flight.</summary>
    public IReadOnlyList<Node> Held { get; init; } = [];

    public bool IsHolding { get; private set; }

    public override void _Ready()
    {
        AddChild(_lines);
        AddChild(_places);
        if (startsHeld) Hold(true);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!canHold || input is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Space or Key.P }) return;
        GetViewport().SetInputAsHandled();
        Hold(!IsHolding);
    }

    /// <summary>Passes a command on and shows it while the match is held.</summary>
    public void Send(Command command)
    {
        session.Send(command);
        if (IsHolding) ShowPlans();
    }

    private void Hold(bool isHolding)
    {
        IsHolding = isHolding;
        hud.ShowPaused(isHolding);
        foreach (var node in Held) node.ProcessMode = isHolding ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        ShowPlans();
    }

    /// <summary>Firing, smoke and rescue go along with a movement; everything else starts anew.</summary>
    private static bool Replaces(Command next, Command earlier) => next is not ActCommand { Deed: Deed.Suppress or Deed.Smoke or Deed.Recover } act
        || (act.Deed != Deed.Smoke && earlier is ActCommand other && other.Deed == act.Deed);

    private IEnumerable<Plan> PlansOf(Command command)
    {
        var squads = session.Current.Soldiers
            .Where(man => command.SquadIds.Contains(man.SquadId) && man.Player == session.Player && man.Wound < Wound.Critical)
            .GroupBy(man => man.SquadId)
            .Select(men => new SquadPlace(men.Key, men.Aggregate(SimVector.Zero, (sum, man) => sum + man.Position) / men.Count(), men.Count()))
            .ToList();
        if (squads.Count == 0) return [];
        if (command is MoveCommand { Order: var order })
        {
            var facing = order.Facing ?? Formations.TravelFacing(squads, order.Target, session.Current.Soldiers.First(man => man.SquadId == squads[0].Id).Facing);
            return Formations.Spread(order.Formation, squads, order.Target, facing)
                .Select(squad => new Plan(squad.Id, command, squads.First(other => other.Id == squad.Id).Centre, squad.Centre, facing,
                    [.. Formations.Slots(order.Formation, squad.Size, squad.Centre, facing)]));
        }
        SimVector? target = command is ActCommand { Deed: Deed.Suppress or Deed.Smoke or Deed.Storm } act ? act.Target : null;
        return squads.Select(squad => new Plan(squad.Id, command, squad.Centre, target, 0, []));
    }

    private void ShowPlans()
    {
        var plans = new List<Plan>();
        foreach (var command in IsHolding ? session.Waiting : [])
        {
            plans.RemoveAll(plan => command.SquadIds.Contains(plan.SquadId) && Replaces(command, plan.Command));
            plans.AddRange(PlansOf(command));
        }
        Lines = [.. plans.Where(plan => plan.Target is not null).Select(plan => new[] { plan.From, plan.Target!.Value })];
        Places = [.. plans.SelectMany(plan => plan.Places.Select(place => (place, plan.Facing)))];
        _lines.Show(Lines);
        _places.Show(Places);

        // Squads that do the same at the same place share one label, and labels at one place stand above each other.
        var signs = plans.GroupBy(plan => (plan.Command, Place: plan.Target ?? plan.From))
            .Select(group => (Text: NameOf(group.Key.Command), group.Key.Place)).ToList();
        Signs = signs;
        while (_labels.Count < signs.Count)
        {
            var label = WorldSpace.Sign(20);
            label.Modulate = WorldSpace.Bright(MenuStyle.Light);
            label.OutlineModulate = new Color(MenuStyle.Night, 0.9f);
            _labels.Add(label);
            AddChild(label);
        }
        for (var i = 0; i < _labels.Count; i++)
        {
            _labels[i].Visible = i < signs.Count;
            if (i >= signs.Count) continue;
            var below = signs.Take(i).Count(other => SimVector.Distance(other.Place, signs[i].Place) < 2);
            _labels[i].Text = signs[i].Text;
            _labels[i].Position = session.Map.ToWorld(signs[i].Place) + Vector3.Up;
            _labels[i].Offset = new Vector2(0, below * 26);
        }
    }

    private static string NameOf(Command command) => command switch
    {
        MoveCommand { Order.Approach: Approach.Fast } => "Laufen",
        MoveCommand { Order.Approach: Approach.Stealthy } => "Schleichen",
        MoveCommand => "Vorrücken",
        ActCommand act => OrderCard.NameOf(act.Deed),
        _ => "Halt",
    };
}
