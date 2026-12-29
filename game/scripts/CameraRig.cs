using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Camera looking at a point on the ground: pan, turn and zoom.</summary>
public partial class CameraRig(GameMap map, Vector3 focus, float yaw = -Mathf.Pi / 2) : Node3D, IGroundView
{
    /// <summary>Straight ahead is 1, exactly beside the camera is 0.</summary>
    private const float LeastAhead = 0.15f;
    private const float MinDistance = 8;
    private const float SteepFrom = 130;
    private const float SightFactor = 3;
    private const float QuarterTurn = Mathf.Pi / 2;

    private readonly Camera3D _camera = new() { Fov = 45, Far = 600 };

    /// <summary>From this far one sees nearly the whole map, however large it is.</summary>
    private readonly float _maxDistance = Mathf.Max(SteepFrom, Mathf.Max(map.Width, map.Depth));

    private readonly float _highestGround = HighestGround(map);
    private Vector3 _focus = focus;
    private float _yaw = yaw;
    private float _wantedYaw = yaw;
    private Vector3? _grabbed;
    private float _distance = 60;
    private float _wantedDistance = 60;

    /// <summary>Metres from the camera to the ground that it looks at.</summary>
    public float Distance => _distance;

    /// <summary>Where the camera looks, to save it with a match.</summary>
    public CameraPlace Looks
    {
        get => new(_focus.X, _focus.Z, _wantedYaw, _wantedDistance);
        set
        {
            _focus = new Vector3(value.X, 0, value.Z).Clamp(Vector3.Zero, new Vector3(map.Width, 0, map.Depth));
            _yaw = _wantedYaw = value.Yaw;
            _distance = _wantedDistance = Mathf.Clamp(value.Distance, MinDistance, _maxDistance);
        }
    }

    public override void _Ready()
    {
        AddChild(_camera);
        Place();
    }

    public override void _Process(double delta)
    {
        var step = BattleSpeed.Real(delta);
        var pan = PanInput.Direction(this);
        var move = new Vector3(pan.X, 0, pan.Y).Rotated(Vector3.Up, _yaw) * _distance * 0.9f * step;
        _focus = (_focus + move).Clamp(Vector3.Zero, new Vector3(map.Width, 0, map.Depth));
        // With Shift the keys turn freely, without it they turn by quarters (see TurnByQuarter).
        var turnSpeed = GameSettings.TurnSpeed.Pick(1.1f, 1.8f, 2.8f);
        if (Input.IsKeyPressed(Key.Shift)) _wantedYaw += PanInput.Axis(Controls.TurnLeft, Controls.TurnRight) * turnSpeed * step;
        _yaw = Mathf.Lerp(_yaw, _wantedYaw, 1 - Mathf.Exp(-5.5f * turnSpeed * step));
        _distance = Mathf.Lerp(_distance, _wantedDistance, 1 - Mathf.Exp(-12 * step));
        Place();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Zoom(1 / PanInput.ZoomStep);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Zoom(PanInput.ZoomStep);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } button:
                _grabbed = button.Pressed ? PlaneAt(button.Position, map.HeightAt(_focus.ToSim())) : null;
                break;
            case InputEventMouseMotion motion when _grabbed is { } grabbed:
                Drag(grabbed, motion.Position);
                break;
            case InputEventKey { ShiftPressed: false, CtrlPressed: false }:
                if (Controls.TurnLeft.IsPressed(input)) TurnByQuarter(-1);
                if (Controls.TurnRight.IsPressed(input)) TurnByQuarter(1);
                break;
        }
    }

    /// <summary>Jumps to another view.</summary>
    public void Show(Vector3 focus, float distance, float yaw)
    {
        _focus = focus;
        _distance = _wantedDistance = distance;
        _yaw = _wantedYaw = yaw;
        Place();
    }

    /// <summary>Looks at another place from the same side and distance.</summary>
    public void MoveTo(Vector2 place)
    {
        _focus = new Vector3(place.X, 0, place.Y).Clamp(Vector3.Zero, new Vector3(map.Width, 0, map.Depth));
        Place();
    }

    /// <summary>
    /// Also true for what lies beside the camera and hardly in front of it. On the screen that would be tens of
    /// thousands of pixels away, where a small shape has no corners left and cannot be drawn.
    /// </summary>
    public bool IsBehind(Vector3 point) => _camera.GlobalPosition.DirectionTo(point).Dot(-_camera.GlobalBasis.Z) < LeastAhead;
    public Vector2 ToScreen(Vector3 point) => _camera.UnprojectPosition(point);

    public (Vector3 From, Vector3 Direction) RayAt(Vector2 screen) => (_camera.ProjectRayOrigin(screen), _camera.ProjectRayNormal(screen));

    /// <summary>The ground under a screen position, or null when it points at the sky.</summary>
    public Vector3? GroundAt(Vector2 screen)
    {
        var origin = _camera.ProjectRayOrigin(screen);
        var direction = _camera.ProjectRayNormal(screen);
        // High above the land there is nothing to hit, so the search begins where the hills do.
        var above = origin.Y - _highestGround;
        if (above > 0 && direction.Y >= -0.001f) return null;
        var start = above > 0 ? above / -direction.Y : 0;
        for (var travelled = start; travelled < start + 400; travelled += 0.5f)
        {
            var point = origin + direction * travelled;
            var ground = map.HeightAt(point.ToSim());
            if (point.Y <= ground) return new Vector3(point.X, ground, point.Z);
        }
        return null;
    }

    /// <summary>Turns on to the next of the four main directions, also from an angle in between.</summary>
    private void TurnByQuarter(int direction)
    {
        var quarters = _wantedYaw / QuarterTurn;
        _wantedYaw = (direction > 0 ? Mathf.Floor(quarters + 0.01f) + 1 : Mathf.Ceil(quarters - 0.01f) - 1) * QuarterTurn;
    }

    /// <summary>Moves the camera so that the grabbed point of the ground stays under the mouse.</summary>
    private void Drag(Vector3 grabbed, Vector2 screen)
    {
        if (!Input.IsMouseButtonPressed(MouseButton.Middle))
        {
            _grabbed = null;
            return;
        }
        if (PlaneAt(screen, grabbed.Y) is not { } now) return;
        var move = (grabbed - now).LimitLength(_distance);
        _focus = (_focus + new Vector3(move.X, 0, move.Z)).Clamp(Vector3.Zero, new Vector3(map.Width, 0, map.Depth));
        Place();
    }

    /// <summary>Where the ray through a screen position meets a level plane, or null near the horizon.</summary>
    private Vector3? PlaneAt(Vector2 screen, float height)
    {
        var origin = _camera.ProjectRayOrigin(screen);
        var direction = _camera.ProjectRayNormal(screen);
        if (direction.Y > -0.05f) return null;
        return origin + direction * ((height - origin.Y) / direction.Y);
    }

    private void Zoom(float factor) =>
        _wantedDistance = Mathf.Clamp(_wantedDistance * factor, MinDistance, _maxDistance);

    private static float HighestGround(GameMap map)
    {
        var highest = float.MinValue;
        for (var z = 0; z <= map.Depth; z++)
            for (var x = 0; x <= map.Width; x++)
                highest = Mathf.Max(highest, map.HeightAt(new(x, z)));
        return highest;
    }

    private void Place()
    {
        // Close up the camera looks flatter, from afar almost like a map.
        var closeness = Mathf.Clamp(Mathf.InverseLerp(MinDistance, SteepFrom, _distance), 0, 1);
        var overview = Mathf.Clamp((_distance - SteepFrom) / 400, 0, 1);
        var pitch = Mathf.DegToRad(Mathf.Lerp(28, 68, Mathf.Sqrt(closeness)) + 10 * overview);
        _camera.Far = Mathf.Max(600, _distance * SightFactor);
        var target = map.ToWorld(_focus.ToSim()) + Vector3.Up;
        var back = new Vector3(0, Mathf.Sin(pitch), Mathf.Cos(pitch)).Rotated(Vector3.Up, _yaw);
        var position = target + back * _distance;
        position.Y = Mathf.Max(position.Y, map.HeightAt(position.ToSim()) + 2);
        _camera.LookAtFromPosition(position, target);
    }
}
