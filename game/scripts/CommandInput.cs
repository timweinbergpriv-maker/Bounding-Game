using System.Collections.Generic;
using System.Linq;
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
    private Approach? _orderApproach;
    private double _orderHeld;
    private readonly MeshInstance3D _target = new()
    {
        Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1.05f, Rings = 40, RingSegments = 4 },
        MaterialOverride = WorldSpace.OutlinedMarker(Colors.White),
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        Visible = false,
    };

    public override void _Ready()
    {
        AddChild(_preview);
        AddChild(_target);

        // Until the player saves groups of his own, the keys select the squads in order.
        var own = session.Current.Squads.Where(squad => squad.Player == session.Player);
        foreach (var (squad, index) in own.Take(9).Select((squad, index) => (squad, index))) _groups[index + 1] = [squad.Id];
        hud.Groups = _groups;
        hud.CardWanted += ToggleCard;
        hud.SquadPicked += (squad, add) => Select(add ? army.Selected.Append(squad).Distinct() : [squad]);
    }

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
        _target.Visible = hud.OrderCard.HasTarget;
        views.Marks.Target = _target.Visible ? _target.Position.ToSim() : null;
        if (_orderTarget is not { } target || IsDrag(_orderFrom, GetViewport().GetMousePosition())) return;
        _orderHeld += delta;
        if (_orderHeld < HoldForCard) return;
        _orderTarget = null;
        _target.Position = target + Vector3.Up * 0.1f;
        hud.OrderCard.OpenAt(_orderFrom, target.ToSim(), [.. army.Selected], ConductsOfSelected(), planning.Send);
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
                if (_orderTarget is { } target) Preview(target, DraggedFacing(target, motion.Position));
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
        if (army.Selected.Count == 0) return;
        hud.OrderCard.Close();
        _orderHeld = 0;
        _orderFrom = button.Position;
        _orderTarget = views.GroundAt(button.Position);
        _orderApproach = button.DoubleClick ? Approach.Fast : button.AltPressed ? Approach.Stealthy : null;
    }

    private void FinishOrder(Vector2 position)
    {
        if (_orderTarget is not { } target) return;
        CancelOrder();
        planning.Send(new MoveCommand([.. army.Selected],
            // What is left open each squad does in its own way.
            new Order(target.ToSim(), DraggedFacing(target, position), null, _orderApproach, null, null)));
    }

    private float? DraggedFacing(Vector3 target, Vector2 position)
    {
        if (!IsDrag(_orderFrom, position) || views.GroundAt(position) is not { } ground) return null;
        var direction = (ground - target).ToSim();
        return direction.Length() < MinFacingDrag ? null : Formations.Facing(direction);
    }

    private void Preview(Vector3 target, float? facing)
    {
        if (facing is not { } angle)
        {
            ShowPreview([]);
            return;
        }
        var squads = session.Current.Soldiers.Where(soldier => army.Selected.Contains(soldier.SquadId) && soldier.Wound < Wound.Critical)
            .GroupBy(soldier => soldier.SquadId).Select(squad => new SquadPlace(squad.Key,
                squad.Aggregate(System.Numerics.Vector2.Zero, (sum, soldier) => sum + soldier.Position) / squad.Count(),
                squad.Count(), session.ConductOf(squad.Key).Formation));
        ShowPreview([.. Formations.Spread(null, squads, target.ToSim(), angle)
            .SelectMany(squad => Formations.Slots(squad.Formation, squad.Size, squad.Centre, angle)).Select(slot => (slot, angle))]);
    }

    private void ShowPreview(IReadOnlyList<(System.Numerics.Vector2 Place, float Facing)> places)
    {
        _preview.Show(places);
        views.Marks.Preview = places;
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
        else if (Controls.TrialShell.IsPressed(key) && views.GroundAt(GetViewport().GetMousePosition()) is { } place)
        {
            planning.Send(new TrialShellCommand(place.ToSim()));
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
            if (squad.Player != session.Player || !_knownSquads.Add(squad.Id)) continue;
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
        else if (army.Selected.Count > 0) OpenCard();
    }

    private void OpenCard() => hud.OrderCard.OpenAbove(hud.CardCorner, [.. army.Selected], ConductsOfSelected(), planning.Send);

    /// <summary>The card without a target always shows the squads that are selected now.</summary>
    private void ShowSelectionOnCard()
    {
        if (!hud.OrderCard.IsOpen || hud.OrderCard.HasTarget) return;
        if (army.Selected.Count > 0) OpenCard();
        else hud.OrderCard.Close();
    }
}
