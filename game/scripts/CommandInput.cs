using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Turns mouse and keyboard into a selection and into commands for the session.</summary>
public partial class CommandInput(IGameSession session, BattleViews views, ArmyView army, Hud hud, Planning planning) : Node3D
{
    private const float ClickRadius = 32;
    private const float DragThreshold = 8;
    private const float MinFacingDrag = 2;
    private const double HoldForCard = 0.3;

    private readonly Dictionary<int, int[]> _groups = [];
    private readonly PlaceMarks _preview = new(session.Map);
    private readonly HashSet<int> _knownSquads = [];
    private Vector2? _selectFrom;
    private Vector2 _orderFrom;
    private Vector3? _orderTarget;
    private Vector3? _orderGround;
    private OrderTarget? _orderThing;
    private Approach? _orderApproach;
    private double _orderHeld;
    private readonly TargetPicker _picker = new(session, views, army);
    private readonly MeshInstance3D _target = new()
    {
        Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1.05f, Rings = 40, RingSegments = 4 },
        MaterialOverride = WorldSpace.OutlinedMarker(Colors.White),
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        Visible = false,
    };

    /// <summary>
    /// Goes into the tree beside the views, after them: layers with the same number are ordered by
    /// their place under their parent, so as a child of this node it would lie behind the map.
    /// </summary>
    public TargetHint Hint { get; } = new(session, views);

    public override void _Ready()
    {
        AddChild(_preview);
        AddChild(_target);

        // Until the player saves groups of his own, the keys select the squads in order.
        var own = session.Current.Squads.Where(squad => squad.Player == session.Player && Allies.NameOf(session, squad.Id) is null);
        foreach (var (squad, index) in own.Take(9).Select((squad, index) => (squad, index))) _groups[index + 1] = [squad.Id];
        hud.Groups = _groups;
        hud.CardWanted += ToggleCard;
        hud.HandOverWanted += HandOver;
        hud.OrderCard.EngineersAmong = squads => [.. session.Current.Squads.Where(squad => squad.Type == SquadType.Engineer && squads.Contains(squad.Id)).Select(squad => squad.Id)];
        hud.OrderCard.FliersAmong = squads => [.. session.Current.Squads.Where(squad => squad.Type == SquadType.Drone && squads.Contains(squad.Id)).Select(squad => squad.Id)];
        var names = new SquadNames(session);
        hud.OrderCard.CallSignOf = squad => names.TryGetValue(squad, out var name) ? name : "";
        hud.OrderCard.DistanceTo = (squads, place) => squads.Min(squad => System.Numerics.Vector2.Distance(army.PlaceOf(squad), place));
        hud.SquadPicked += (squad, add) => Select(add ? army.Selected.Append(squad).Distinct() : [squad]);
    }

    /// <summary>True while a click belongs to something else, such as the choice of a place for a building.</summary>
    public Func<bool> IsClickTaken { get; set; } = () => false;

    /// <summary>The place of the mission whose sign is at a point of the screen. A right click there is not heard here.</summary>
    public Func<Vector2, System.Numerics.Vector2?> MissionAt { get; set; } = _ => null;

    /// <summary>The number keys and the squads they select.</summary>
    public IReadOnlyDictionary<int, int[]> Groups => _groups;

    /// <summary>Takes up the groups and the selection of a saved match.</summary>
    public void Restore(IReadOnlyDictionary<int, int[]> groups, IEnumerable<int> selected)
    {
        // They go on with what the player has set for them.
        _knownSquads.UnionWith(session.Current.Squads.Select(squad => squad.Id));
        _groups.Clear();
        foreach (var (key, squads) in groups) _groups[key] = squads;
        Select(selected);
    }

    public override void _Process(double delta)
    {
        Welcome();
        // What is said about the field of fire stands in the same place.
        Hint.Target = hud.ShowsReach ? null : Announced();
        Hint.Help = Hint.Target is { Kind: TargetKind.Wounded } wounded ? _picker.HelpAt(wounded.Place) : Help.None;
        _target.Visible = hud.OrderCard.HasTarget;
        views.Marks.Target = _target.Visible ? _target.Position.ToSim() : null;
        if (_orderTarget is not { } target || IsDrag(_orderFrom, GetViewport().GetMousePosition())) return;
        _orderHeld += BattleSpeed.Real(delta);
        if (_orderHeld < HoldForCard) return;
        _orderTarget = null;
        _target.Position = target + Vector3.Up * 0.1f;
        hud.OrderCard.OpenAt(_orderFrom, target.ToSim(), [.. army.Selected], ConductsOfSelected(), army.HasHeavyWeapon, army.CanDismount, planning.Send);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } when hud.OrderCard.IsOpen:
                hud.OrderCard.Close();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed) _selectFrom = button.Position;
                else FinishSelection(button);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                if (button.Pressed) StartOrder(button);
                else FinishOrder(button.Position);
                break;
            case InputEventMouseMotion motion:
                // A button that was released over the overlay does not report here.
                if (!motion.ButtonMask.HasFlag(MouseButtonMask.Left)) CancelSelection();
                if (!motion.ButtonMask.HasFlag(MouseButtonMask.Right)) CancelOrder();
                if (_selectFrom is { } from && IsDrag(from, motion.Position)) hud.ShowBox(new Rect2(from, motion.Position - from).Abs());
                if (_orderTarget is not null) Preview(CommandsFor(motion.Position));
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                Press(key);
                break;
        }
    }

    private static bool IsDrag(Vector2 from, Vector2 to) => from.DistanceTo(to) > DragThreshold;

    private void FinishSelection(InputEventMouseButton button)
    {
        if (_selectFrom is not { } from) return;
        CancelSelection();

        var visible = army.OwnSoldiers().Where(soldier => !views.IsBehind(soldier.Chest))
            .Select(soldier => (soldier.SquadId, Screen: views.ToScreen(soldier.Chest)));
        IEnumerable<int> hit;
        if (IsDrag(from, button.Position))
        {
            var box = new Rect2(from, button.Position - from).Abs();
            hit = visible.Where(soldier => box.HasPoint(soldier.Screen)).Select(soldier => soldier.SquadId);
        }
        else
        {
            // The sign of a squad stands for all of its men.
            hit = views.SquadAt(button.Position) is { } squad ? [squad] : visible.Where(soldier => soldier.Screen.DistanceTo(button.Position) < ClickRadius)
                .OrderBy(soldier => soldier.Screen.DistanceTo(button.Position)).Select(soldier => soldier.SquadId).Take(1);
        }
        Select(button.ShiftPressed ? hit.Union(army.Selected) : hit);
    }

    private void CancelSelection()
    {
        _selectFrom = null;
        hud.ShowBox(null);
    }

    private void CancelOrder()
    {
        _orderTarget = null;
        ShowPreview([]);
    }

    private void StartOrder(InputEventMouseButton button)
    {
        if (army.Selected.Count == 0 || !session.CanCommand) return;
        hud.OrderCard.Close();
        _orderHeld = 0;
        _orderFrom = button.Position;
        _orderGround = views.GroundAt(button.Position);
        _orderThing = _picker.At(button.Position) is { } thing && Meaning(thing).Length > 0 ? thing : null;
        _orderTarget = _orderThing is { } meant ? session.Map.ToWorld(meant.Place) : _orderGround;
        _orderApproach = button.DoubleClick ? Approach.Fast : button.AltPressed ? Approach.Stealthy : null;
    }

    private void FinishOrder(Vector2 position)
    {
        if (_orderTarget is null) return;
        var commands = CommandsFor(position);
        CancelOrder();
        foreach (var command in commands) planning.Send(command);
    }

    /// <summary>What the order comes to when the button is let go there.</summary>
    private Command[] CommandsFor(Vector2 position)
    {
        if (_orderTarget is not { } target) return [];
        var facing = DraggedFacing(target, position);
        // Whoever draws a direction beside an enemy or a wounded man wants a place on the ground.
        var isPlace = facing is not null && _orderThing is { Kind: TargetKind.Enemy or TargetKind.Wounded };
        if (!isPlace && _orderThing is { } thing && Meaning(thing, facing) is { Length: > 0 } meant) return meant;
        var place = isPlace ? _orderGround ?? target : target;
        return [new MoveCommand([.. army.Selected], NewOrder(isPlace ? DraggedFacing(place, position) : facing) with { Target = place.ToSim() })];
    }

    private Command[] Meaning(OrderTarget thing, float? facing = null) =>
        TargetOrders.For(session.Map, session.Current, session.Player, army.Selected, thing, NewOrder(facing));

    /// <summary>What is left open each squad does in its own way.</summary>
    private Order NewOrder(float? facing) => new(default, facing, null, _orderApproach, null, null);

    /// <summary>The thing under the mouse that a right click would be meant for, or the one it was pressed on.</summary>
    private OrderTarget? Announced()
    {
        if (!session.CanCommand || army.Selected.Count == 0 || hud.OrderCard.HasTarget || _selectFrom is not null || IsClickTaken()) return null;
        var mouse = GetViewport().GetMousePosition();
        if (_orderTarget is not null) return IsDrag(_orderFrom, mouse) && _orderThing is { Kind: TargetKind.Enemy or TargetKind.Wounded } ? null : _orderThing;
        if (GetViewport().GuiGetHoveredControl() is not null) return null;
        if (MissionAt(mouse) is { } mission) return new OrderTarget(TargetKind.Mission, mission);
        return _picker.At(mouse) is { } thing && Meaning(thing).Length > 0 ? thing : null;
    }

    private float? DraggedFacing(Vector3 target, Vector2 position)
    {
        if (!IsDrag(_orderFrom, position) || views.GroundAt(position) is not { } ground) return null;
        var direction = (ground - target).ToSim();
        return direction.Length() < MinFacingDrag ? null : Formations.Facing(direction);
    }

    /// <summary>In a house the men find their own places at the windows, so there is nothing to show.</summary>
    private void Preview(Command[] commands)
    {
        if (commands is not [MoveCommand { Order: { Facing: { } angle } order }] || !IsDrag(_orderFrom, GetViewport().GetMousePosition())
            || session.Map.HouseAt(order.Target) is not null)
        {
            ShowPreview([]);
            return;
        }
        var squads = session.Current.Soldiers.Where(soldier => army.Selected.Contains(soldier.SquadId) && soldier.IsFit)
            .GroupBy(soldier => soldier.SquadId).Select(squad => new SquadPlace(squad.Key,
                squad.Aggregate(System.Numerics.Vector2.Zero, (sum, soldier) => sum + soldier.Position) / squad.Count(),
                squad.Count(), session.ConductOf(squad.Key).Formation));
        ShowPreview([.. Formations.Spread(order.Formation, squads, order.Target, angle)
            .SelectMany(squad => Formations.Slots(squad.Formation, squad.Size, squad.Centre, angle)).Select(slot => (slot, angle))]);
    }

    private void ShowPreview(IReadOnlyList<(System.Numerics.Vector2 Place, float Facing)> places)
    {
        _preview.Show(places);
        views.Marks.Preview = places;
    }

    /// <summary>Gives the selected squads to the other player on the own side. They leave the selection once he has them.</summary>
    private void HandOver()
    {
        if (session is ISharedLead { IsShared: true } lead && army.Selected.Count > 0 && session.CanCommand) lead.HandOver([.. army.Selected]);
    }

    private void Press(InputEventKey key)
    {
        if (Controls.NextFormation.IsPressed(key) && army.Selected.Count > 0)
        {
            var next = (Formation)(((int)ConductsOfSelected()[0].Formation + 1) % 3);
            planning.Send(new ConductCommand([.. army.Selected], Formation: next));
            hud.Refresh();
            ShowSelectionOnCard();
        }
        else if (Controls.OpenCard.IsPressed(key))
        {
            ToggleCard();
        }
        else if (Controls.Stop.IsPressed(key) && army.Selected.Count > 0)
        {
            planning.Send(new StopCommand([.. army.Selected]));
        }
        else if (Controls.HandOver.IsPressed(key))
        {
            HandOver();
        }
        for (var i = 0; i < Controls.Squads.Count; i++)
        {
            if (!Controls.Squads[i].IsPressed(key)) continue;
            if (key.CtrlPressed) _groups[i + 1] = [.. army.Selected];
            else if (_groups.TryGetValue(i + 1, out var group)) Select(group);
        }
    }

    /// <summary>
    /// A squad that joins gets the lowest number key that selects nothing yet, and goes by what the player has chosen in the settings.
    /// </summary>
    private void Welcome()
    {
        foreach (var squad in session.Current.Squads)
        {
            if (squad.Player != session.Player || Allies.NameOf(session, squad.Id) is not null || !_knownSquads.Add(squad.Id)) continue;
            var preset = Conducts.Preset;
            if (preset != Conduct.Standard) planning.Send(new ConductCommand([squad.Id], null, preset.Approach, preset.Freedom, preset.FireRule));
            if (_groups.Values.Any(group => group.Contains(squad.Id))) continue;
            var free = Enumerable.Range(1, Controls.Squads.Count).FirstOrDefault(key => !_groups.ContainsKey(key));
            if (free > 0) _groups[free] = [squad.Id];
        }
    }

    private void Select(IEnumerable<int> squads)
    {
        army.Select(squads.ToArray());
        hud.Refresh();
        ShowSelectionOnCard();
    }

    private Conduct[] ConductsOfSelected() => [.. army.Selected.Select(session.ConductOf)];

    private void ToggleCard()
    {
        if (hud.OrderCard.IsOpen) hud.OrderCard.Close();
        else if (army.Selected.Count > 0 && session.CanCommand) OpenCard();
    }

    private void OpenCard() => hud.OrderCard.OpenAbove(hud.CardCorner, [.. army.Selected], ConductsOfSelected(), army.CanDismount, planning.Send);

    /// <summary>The card without a target always shows the squads that are selected now.</summary>
    private void ShowSelectionOnCard()
    {
        if (!hud.OrderCard.IsOpen || hud.OrderCard.HasTarget) return;
        if (army.Selected.Count > 0) OpenCard();
        else hud.OrderCard.Close();
    }
}
