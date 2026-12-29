using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// The battlefield as a flat map with north at the top. While it opens it turns out of the view of
/// the camera; <see cref="Share"/> says how far.
/// </summary>
public partial class TacticalMap(IGameSession session, ArmyView army, Situation situation) : Control, IGroundView
{
    /// <summary>Pixels for one metre at the closest.</summary>
    private const float ClosestScale = 24;

    /// <summary>Room around the whole map for the overlay: the squads on the left, the men and the buttons below.</summary>
    private static readonly Vector2 RoomBefore = new(290, 80);
    private static readonly Vector2 RoomAfter = new(44, 104);

    /// <summary>In an operation supply and news stand below the clock.</summary>
    private static readonly Vector2 RoomBeforeInOperation = new(290, 108);

    private static readonly Color Table = new("2c3029");

    private readonly MapLand _land = new(session.Map, showsFields: true);
    private readonly MapMarks _marks = new(session, army, situation);
    private WreckState[] _wrecks = [];
    private Vector2 _centre = new(session.Map.Width / 2f, session.Map.Depth / 2f);
    private float _zoom = 1;
    private float _wantedZoom = 1;
    private Vector2 _zoomAt;
    private Vector2? _grabbed;
    private (Vector2 Focus, float Scale, float Yaw) _camera;
    private Transform2D _view = Transform2D.Identity;

    /// <summary>From 0, the view of the camera, to 1, the map.</summary>
    public float Share { get; private set; }

    /// <summary>True while the player's mouse and keys move the map.</summary>
    public bool IsActive { get; set; }

    /// <summary>Set once the player has looked for a place on the map himself.</summary>
    public bool WasMoved { get; private set; }

    /// <summary>The width at the right that a text over the map needs in addition.</summary>
    public float RoomForText { get; set; }

    public Vector2 Centre => _centre;

    public MapMarks Marks => _marks;

    private Vector2 Land => new(session.Map.Width, session.Map.Depth);

    /// <summary>Pixels for one metre when the whole map fits in.</summary>
    private float FitScale => Mathf.Max(0.1f, Mathf.Min(FreePart.Size.X / Land.X, FreePart.Size.Y / Land.Y));

    /// <summary>The part of the window that the overlay leaves free.</summary>
    private Rect2 FreePart
    {
        get
        {
            var before = session.Current.Operation is null ? RoomBefore : RoomBeforeInOperation;
            return new(before, Size - before - RoomAfter - new Vector2(RoomForText, 0));
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ClipContents = true;
        AddChild(_land);
        AddChild(_marks);
        _marks.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Resized += Place;
        Open(0);
    }

    /// <summary>Remembers what the camera shows, to turn from there into the map and back.</summary>
    public void StartFrom(Camera3D camera, Vector3 focus)
    {
        var distance = Mathf.Max(1, camera.GlobalPosition.DistanceTo(focus));
        var scale = Size.Y / (2 * distance * Mathf.Tan(Mathf.DegToRad(camera.Fov) / 2));
        _camera = (new Vector2(focus.X, focus.Z), scale, camera.GlobalRotation.Y);
        WasMoved = false;
    }

    public void Open(float share)
    {
        Share = share;
        Visible = share > 0;
        // The land shows through only shortly, or two pictures would lie on top of each other for long.
        Modulate = new Color(1, 1, 1, Mathf.SmoothStep(0, 0.55f, share));
        Place();
    }

    public void LookAt(Vector2 centre, float zoom)
    {
        _zoom = _wantedZoom = zoom;
        MoveTo(centre);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (!session.Current.Wrecks.AsSpan().SequenceEqual(_wrecks))
        {
            _wrecks = session.Current.Wrecks;
            _land.Know(_wrecks);
        }
        var step = BattleSpeed.Real(delta);
        if (IsActive)
        {
            var pan = PanInput.Direction(this);
            if (pan != Vector2.Zero) MoveTo(_centre + pan * step * 0.7f * Size.Y / (FitScale * _zoom));
        }
        if (!Mathf.IsEqualApprox(_zoom, _wantedZoom))
        {
            // The place under the mouse stays where it is.
            var before = _view.AffineInverse() * _zoomAt;
            _zoom = Mathf.Lerp(_zoom, _wantedZoom, 1 - Mathf.Exp(-14 * step));
            if (Mathf.Abs(_zoom - _wantedZoom) < 0.002f) _zoom = _wantedZoom;
            Place();
            MoveTo(_centre + before - _view.AffineInverse() * _zoomAt);
        }
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!IsActive) return;
        switch (input)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                var factor = wheel.ButtonIndex == MouseButton.WheelUp ? PanInput.ZoomStep : 1 / PanInput.ZoomStep;
                _wantedZoom = Mathf.Clamp(_wantedZoom * factor, 1, Mathf.Max(1, ClosestScale / FitScale));
                _zoomAt = wheel.Position;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } button:
                _grabbed = button.Pressed ? _view.AffineInverse() * button.Position : null;
                break;
            case InputEventMouseMotion motion when _grabbed is { } grabbed:
                if (!motion.ButtonMask.HasFlag(MouseButtonMask.Middle)) _grabbed = null;
                else MoveTo(_centre + grabbed - _view.AffineInverse() * motion.Position);
                break;
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Table);
        Vector2[] sheet = [_view * Vector2.Zero, _view * new Vector2(Land.X, 0), _view * Land, _view * new Vector2(0, Land.Y)];
        DrawColoredPolygon(sheet, MenuStyle.Paper);
    }

    public bool IsBehind(Vector3 point) => false;

    public Vector2 ToScreen(Vector3 point) => _view * new Vector2(point.X, point.Z);

    public Vector3? GroundAt(Vector2 screen)
    {
        var place = _view.AffineInverse() * screen;
        return new Rect2(Vector2.Zero, Land).HasPoint(place) ? session.Map.ToWorld(new SimVector(place.X, place.Y)) : null;
    }

    /// <summary>The corners of what the window shows, in metres and on the land.</summary>
    public IEnumerable<Vector2> Corners()
    {
        foreach (var corner in new[] { Vector2.Zero, new Vector2(Size.X, 0), Size, new Vector2(0, Size.Y) })
            yield return (_view.AffineInverse() * corner).Clamp(Vector2.Zero, Land);
    }

    private void MoveTo(Vector2 centre)
    {
        // As long as the land is smaller than the free part of the window it stays in the middle.
        var half = FreePart.Size / (2 * FitScale * _zoom);
        for (var axis = 0; axis < 2; axis++)
        {
            var reach = Mathf.Max(0, Land[axis] / 2 - half[axis]);
            centre[axis] = Mathf.Clamp(centre[axis], Land[axis] / 2 - reach, Land[axis] / 2 + reach);
        }
        if (IsActive && !centre.IsEqualApprox(_centre)) WasMoved = true;
        _centre = centre;
        Place();
    }

    private void Place()
    {
        if (Size.X <= 0 || Size.Y <= 0) return;
        var turned = Mathf.SmoothStep(0, 1, Share);
        var scale = FitScale * _zoom;
        if (turned < 1 && _camera.Scale > 0) scale = _camera.Scale * Mathf.Pow(scale / _camera.Scale, turned);
        _view = new Transform2D(Mathf.LerpAngle(_camera.Yaw, 0, turned), Vector2.One * scale, 0, Vector2.Zero);
        _view.Origin = (Size / 2).Lerp(FreePart.GetCenter(), turned) - _view * _camera.Focus.Lerp(_centre, turned);
        _land.Show(_view);
        _marks.Show(_view);
        QueueRedraw();
    }
}
