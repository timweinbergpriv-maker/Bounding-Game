using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Turns mouse and keyboard into a selection and into commands for the session.</summary>
public partial class CommandInput(IGameSession session, CameraRig camera, ArmyView army, Hud hud) : Node3D
{
    private const float ClickRadius = 32;
    private const float DragThreshold = 8;
    private const float MinFacingDrag = 2;
    private const double HoldForCard = 0.3;

    private readonly Dictionary<int, int[]> _groups = [];
    private readonly MultiMesh _preview = new()
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
        Mesh = new PrismMesh { Size = new Vector3(1f, 1.4f, 0.08f), Material = WorldSpace.Marker(new Color("ffffff", 0.9f)) },
        InstanceCount = 256,
        VisibleInstanceCount = 0,
    };
    private Vector2? _selectFrom;
    private Vector2 _orderFrom;
    private Vector3? _orderTarget;
    private Approach _orderApproach;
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
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _preview,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(Vector3.Zero, new Vector3(session.Map.Width, 20, session.Map.Depth)),
        });
        AddChild(_target);

        // Until the player saves groups of his own, the keys select the squads in order.
        var own = session.Current.Squads.Where(squad => squad.Player == session.Player);
        foreach (var (squad, index) in own.Take(9).Select((squad, index) => (squad, index))) _groups[index + 1] = [squad.Id];
        hud.Groups = _groups;
        hud.SquadPicked += (squad, add) => Select(add ? army.Selected.Append(squad).Distinct() : [squad]);
    }

    /// <summary>The number keys and the squads they select.</summary>
    public IReadOnlyDictionary<int, int[]> Groups => _groups;

    /// <summary>Takes up the groups and the selection of a saved match.</summary>
    public void Restore(IReadOnlyDictionary<int, int[]> groups, IEnumerable<int> selected)
    {
        _groups.Clear();
        foreach (var (key, squads) in groups) _groups[key] = squads;
        Select(selected);
    }

    public override void _Process(double delta)
    {
        _target.Visible = hud.OrderCard.IsOpen;
        if (_orderTarget is not { } target || IsDrag(_orderFrom, GetViewport().GetMousePosition())) return;
        _orderHeld += delta;
        if (_orderHeld < HoldForCard) return;
        _orderTarget = null;
        _target.Position = target + Vector3.Up * 0.1f;
        hud.OrderCard.Open(_orderFrom, target.ToSim(), [.. army.Selected], hud.Formation, session.Send);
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

        var visible = army.OwnSoldiers().Where(soldier => !camera.IsBehind(soldier.Chest))
            .Select(soldier => (soldier.SquadId, Screen: camera.ToScreen(soldier.Chest)));
        IEnumerable<int> hit;
        if (IsDrag(from, button.Position))
        {
            var box = new Rect2(from, button.Position - from).Abs();
            hit = visible.Where(soldier => box.HasPoint(soldier.Screen)).Select(soldier => soldier.SquadId);
        }
        else
        {
            hit = visible.Where(soldier => soldier.Screen.DistanceTo(button.Position) < ClickRadius)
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
        _preview.VisibleInstanceCount = 0;
    }

    private void StartOrder(InputEventMouseButton button)
    {
        if (army.Selected.Count == 0) return;
        hud.OrderCard.Close();
        _orderHeld = 0;
        _orderFrom = button.Position;
        _orderTarget = camera.GroundAt(button.Position);
        _orderApproach = button.DoubleClick ? Approach.Fast : button.AltPressed ? Approach.Stealthy : OrderCard.ApproachOf(GameSettings.OrderApproach);
    }

    private void FinishOrder(Vector2 position)
    {
        if (_orderTarget is not { } target) return;
        CancelOrder();
        session.Send(new MoveCommand([.. army.Selected],
            new Order(target.ToSim(), DraggedFacing(target, position), hud.Formation, _orderApproach,
                OrderCard.FreedomOf(GameSettings.OrderFreedom), OrderCard.FireRuleOf(GameSettings.OrderFireRule))));
    }

    private float? DraggedFacing(Vector3 target, Vector2 position)
    {
        if (!IsDrag(_orderFrom, position) || camera.GroundAt(position) is not { } ground) return null;
        var direction = (ground - target).ToSim();
        return direction.Length() < MinFacingDrag ? null : Formations.Facing(direction);
    }

    private void Preview(Vector3 target, float? facing)
    {
        var shown = 0;
        if (facing is { } angle)
        {
            var sizes = session.Current.Soldiers.Where(soldier => army.Selected.Contains(soldier.SquadId) && soldier.Wound < Wound.Critical)
                .GroupBy(soldier => soldier.SquadId).Select(squad => squad.Count()).ToList();
            var centres = Formations.SquadCentres(hud.Formation, sizes, target.ToSim(), angle);
            var basis = new Basis(Vector3.Up, WorldSpace.ToYaw(angle)) * new Basis(Vector3.Right, -Mathf.Pi / 2);
            foreach (var slot in centres.Zip(sizes).SelectMany(s => Formations.Slots(hud.Formation, s.Second, s.First, angle)))
            {
                if (shown == _preview.InstanceCount) break;
                _preview.SetInstanceTransform(shown++, new Transform3D(basis, session.Map.ToWorld(slot) + Vector3.Up * 0.12f));
            }
        }
        _preview.VisibleInstanceCount = shown;
    }

    private void Press(InputEventKey key)
    {
        switch (key.PhysicalKeycode)
        {
            case Key.F:
                hud.Formation = (Formation)(((int)hud.Formation + 1) % 3);
                hud.Refresh();
                break;
            case Key.X when army.Selected.Count > 0:
                session.Send(new StopCommand([.. army.Selected]));
                break;
            case >= Key.Key1 and <= Key.Key9 when key.CtrlPressed:
                _groups[(int)(key.PhysicalKeycode - Key.Key0)] = [.. army.Selected];
                break;
            case >= Key.Key1 and <= Key.Key9 when _groups.TryGetValue((int)(key.PhysicalKeycode - Key.Key0), out var group):
                Select(group);
                break;
        }
    }

    private void Select(IEnumerable<int> squads)
    {
        army.Select(squads.ToArray());
        hud.Refresh();
    }}
