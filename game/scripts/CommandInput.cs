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

    private readonly Dictionary<Key, int[]> _groups = [];
    private readonly MultiMesh _preview = new()
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
        Mesh = new PrismMesh { Size = new Vector3(1f, 1.4f, 0.08f), Material = WorldSpace.Marker(new Color("ffffff", 0.9f)) },
        InstanceCount = 256,
        VisibleInstanceCount = 0,
    };
    private Formation _formation = Formation.Wedge;
    private Vector2? _selectFrom;
    private Vector2 _orderFrom;
    private Vector3? _orderTarget;
    private Approach _orderApproach;

    public override void _Ready()
    {
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _preview,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(Vector3.Zero, new Vector3(session.Map.Width, 20, session.Map.Depth)),
        });
        UpdateHud();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed) _selectFrom = button.Position;
                else FinishSelection(button);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                if (button.Pressed) StartOrder(button);
                else FinishOrder(button.Position);
                break;
            case InputEventMouseMotion motion:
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
        _selectFrom = null;
        hud.ShowBox(null);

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

    private void StartOrder(InputEventMouseButton button)
    {
        if (army.Selected.Count == 0) return;
        _orderFrom = button.Position;
        _orderTarget = camera.GroundAt(button.Position);
        _orderApproach = button.DoubleClick ? Approach.Fast : button.AltPressed ? Approach.Stealthy : Approach.Careful;
    }

    private void FinishOrder(Vector2 position)
    {
        if (_orderTarget is not { } target) return;
        _orderTarget = null;
        _preview.VisibleInstanceCount = 0;
        session.Send(new MoveCommand([.. army.Selected],
            new Order(target.ToSim(), DraggedFacing(target, position), _formation, _orderApproach)));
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
            var sizes = session.Current.Soldiers.Where(soldier => army.Selected.Contains(soldier.SquadId))
                .GroupBy(soldier => soldier.SquadId).Select(squad => squad.Count()).ToList();
            var centres = Formations.SquadCentres(_formation, sizes, target.ToSim(), angle);
            var basis = new Basis(Vector3.Up, WorldSpace.ToYaw(angle)) * new Basis(Vector3.Right, -Mathf.Pi / 2);
            foreach (var slot in centres.Zip(sizes).SelectMany(s => Formations.Slots(_formation, s.Second, s.First, angle)))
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
                _formation = (Formation)(((int)_formation + 1) % 3);
                UpdateHud();
                break;
            case Key.X when army.Selected.Count > 0:
                session.Send(new StopCommand([.. army.Selected]));
                break;
            case >= Key.Key1 and <= Key.Key9 when key.CtrlPressed:
                _groups[key.PhysicalKeycode] = [.. army.Selected];
                break;
            case >= Key.Key1 and <= Key.Key9 when _groups.TryGetValue(key.PhysicalKeycode, out var group):
                Select(group);
                break;
        }
    }

    private void Select(IEnumerable<int> squads)
    {
        army.Select(squads.ToArray());
        UpdateHud();
    }

    private void UpdateHud()
    {
        var types = session.Current.Squads.Where(squad => army.Selected.Contains(squad.Id)).Select(squad => squad.Type);
        hud.ShowSelection([.. types], _formation);
    }
}
