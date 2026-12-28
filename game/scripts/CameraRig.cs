using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Camera looking at a point on the ground: pan, turn and zoom.</summary>
public partial class CameraRig(GameMap map, Vector3 focus) : Node3D
{
    private const float MinDistance = 8;
    private const float MaxDistance = 130;

    private readonly Camera3D _camera = new() { Fov = 45, Far = 600 };
    private Vector3 _focus = focus;
    private float _yaw = -Mathf.Pi / 2;
    private float _distance = 60;
    private float _wantedDistance = 60;

    public override void _Ready()
    {
        AddChild(_camera);
        Place();
    }

    public override void _Process(double delta)
    {
        var step = (float)delta;
        var pan = new Vector2(
            Axis(Key.A, Key.Left, Key.D, Key.Right),
            Axis(Key.W, Key.Up, Key.S, Key.Down));
        pan = (pan + EdgePush()).LimitLength() * GameSettings.CameraSpeed.Pick(0.6f, 1f, 1.6f);
        var move = new Vector3(pan.X, 0, pan.Y).Rotated(Vector3.Up, _yaw) * _distance * 0.9f * step;
        _focus = (_focus + move).Clamp(Vector3.Zero, new Vector3(map.Width, 0, map.Depth));
        _yaw += Axis(Key.Q, Key.None, Key.E, Key.None) * GameSettings.TurnSpeed.Pick(1.1f, 1.8f, 2.8f) * step;
        _distance = Mathf.Lerp(_distance, _wantedDistance, 1 - Mathf.Exp(-12 * step));
        Place();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Zoom(1 / ZoomStep);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Zoom(ZoomStep);
                break;
            case InputEventMouseMotion motion when motion.ButtonMask.HasFlag(MouseButtonMask.Middle):
                _yaw -= motion.Relative.X * 0.006f;
                break;
        }
    }

    public bool IsBehind(Vector3 point) => _camera.IsPositionBehind(point);
    public Vector2 ToScreen(Vector3 point) => _camera.UnprojectPosition(point);

    /// <summary>The ground under a screen position, or null when it points at the sky.</summary>
    public Vector3? GroundAt(Vector2 screen)
    {
        var origin = _camera.ProjectRayOrigin(screen);
        var direction = _camera.ProjectRayNormal(screen);
        for (var travelled = 0f; travelled < 400; travelled += 0.5f)
        {
            var point = origin + direction * travelled;
            var ground = map.HeightAt(point.ToSim());
            if (point.Y <= ground) return new Vector3(point.X, ground, point.Z);
        }
        return null;
    }

    private static float ZoomStep => GameSettings.ZoomSpeed.Pick(1.08f, 1.15f, 1.28f);

    private void Zoom(float factor) =>
        _wantedDistance = Mathf.Clamp(_wantedDistance * factor, MinDistance, MaxDistance);

    private void Place()
    {
        // Close up the camera looks flatter, from afar almost like a map.
        var closeness = Mathf.InverseLerp(MinDistance, MaxDistance, _distance);
        var pitch = Mathf.DegToRad(Mathf.Lerp(28, 68, Mathf.Sqrt(closeness)));
        var target = map.ToWorld(_focus.ToSim()) + Vector3.Up;
        var back = new Vector3(0, Mathf.Sin(pitch), Mathf.Cos(pitch)).Rotated(Vector3.Up, _yaw);
        var position = target + back * _distance;
        position.Y = Mathf.Max(position.Y, map.HeightAt(position.ToSim()) + 2);
        _camera.LookAtFromPosition(position, target);
    }

    /// <summary>Direction in which a mouse at the edge of the picture pushes the camera.</summary>
    private Vector2 EdgePush()
    {
        const float border = 6;
        if (GameSettings.EdgeScroll.Pick(false, true) || !GetWindow().HasFocus()) return Vector2.Zero;
        var mouse = GetViewport().GetMousePosition();
        var size = GetViewport().GetVisibleRect().Size;
        return new Vector2(
            mouse.X < border ? -1 : mouse.X > size.X - border ? 1 : 0,
            mouse.Y < border ? -1 : mouse.Y > size.Y - border ? 1 : 0);
    }

    private static float Axis(Key negative, Key negativeAlternative, Key positive, Key positiveAlternative)
    {
        return Held(positive, positiveAlternative) - Held(negative, negativeAlternative);

        // Ctrl+number and similar shortcuts must not move the camera.
        static float Held(Key key, Key alternative) =>
            !Input.IsKeyPressed(Key.Ctrl)
            && (Input.IsPhysicalKeyPressed(key) || (alternative != Key.None && Input.IsPhysicalKeyPressed(alternative)))
                ? 1 : 0;
    }
}
