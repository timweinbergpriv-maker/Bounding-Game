using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The two pictures of the battle, 3D and map, and the way between them. A button in the overlay
/// or a key switches; whoever wants to know where the mouse points asks here.
/// </summary>
public partial class BattleViews(CameraRig camera, SignLayer signs, TacticalMap map) : CanvasLayer, IGroundView
{
    private const float SwitchSeconds = 0.6f;

    private float _share;
    private float _wanted;

    /// <summary>From 0, the 3D view, to 1, the map.</summary>
    public float Share => _share;

    public bool IsMap => _wanted > 0.5f;

    public MapMarks Marks => map.Marks;

    /// <summary>The width at the right that the whole map leaves free for a text.</summary>
    public float RoomForText { set => map.RoomForText = value; }

    private IGroundView Active => IsMap ? map : camera;

    public override void _Ready()
    {
        Layer = 0;
        AddChild(signs);
        signs.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(map);
    }

    public override void _ExitTree() => GetViewport().Disable3D = false;

    public override void _Process(double delta)
    {
        if (!Mathf.IsEqualApprox(_share, _wanted)) Move(Mathf.MoveToward(_share, _wanted, BattleSpeed.Real(delta) / SwitchSeconds));
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!Controls.ToggleMap.IsPressed(input)) return;
        GetViewport().SetInputAsHandled();
        Switch(!IsMap);
    }

    /// <summary>Goes to the map or back to the 3D view.</summary>
    public void Switch(bool toMap) => Aim(toMap ? 1 : 0);

    /// <summary>Opens the map at once at a place, one being the zoom that shows the whole land.</summary>
    public void OpenMap(Vector2 centre, float zoom)
    {
        Aim(1);
        map.LookAt(centre, zoom);
        Move(1);
    }

    /// <summary>Looks at a place in whichever view is open, from as near as before.</summary>
    public void LookAt(System.Numerics.Vector2 place)
    {
        var centre = new Vector2(place.X, place.Y);
        if (IsMap) map.MoveTo(centre);
        else camera.MoveTo(centre);
    }

    public bool IsBehind(Vector3 point) => Active.IsBehind(point);
    public Vector2 ToScreen(Vector3 point) => Active.ToScreen(point);
    public Vector3? GroundAt(Vector2 screen) => Active.GroundAt(screen);

    /// <summary>The own squad whose sign is at that place on the screen.</summary>
    public int? SquadAt(Vector2 screen) => IsMap ? map.Marks.SquadAt(screen) : signs.SquadAt(screen);

    /// <summary>Where the enemies are whose sign is at that place on the screen.</summary>
    public System.Numerics.Vector2? EnemyAt(Vector2 screen) => (IsMap ? map.Marks.EnemyAt(screen) : signs.EnemyAt(screen))?.ToSim();

    /// <summary>The look through a place on the screen into the 3D view, or null on the map.</summary>
    public (Vector3 From, Vector3 Direction)? RayAt(Vector2 screen) => IsMap ? null : camera.RayAt(screen);

    /// <summary>The corners of what the map shows, in metres; empty in the 3D view.</summary>
    public IEnumerable<Vector2> MapCorners() => IsMap ? map.Corners() : [];

    private void Aim(float wanted)
    {
        var wasMap = IsMap;
        _wanted = wanted;
        // Without the 3D picture there is nothing to start from. The map then goes back to the last one.
        if (_share <= 0 && wanted > 0 && GetViewport().GetCamera3D() is { } eye)
            map.StartFrom(eye, camera.GroundAt(GetViewport().GetVisibleRect().Size / 2) ?? eye.GlobalPosition);
        if (wasMap == IsMap) return;
        map.IsActive = IsMap;
        // The camera hears neither keys nor the mouse while the map is open.
        camera.ProcessMode = IsMap ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        // Whoever has looked for a place on the map wants to see that place.
        if (!IsMap && map.WasMoved && GetViewport().GetCamera3D() is { } last)
        {
            camera.MoveTo(map.Centre);
            map.StartFrom(last, camera.GroundAt(GetViewport().GetVisibleRect().Size / 2) ?? last.GlobalPosition);
        }
    }

    private void Move(float share)
    {
        _share = share;
        map.Open(share);
        signs.Visible = share < 0.5f;
        // Under the closed map nobody sees the battlefield, so the graphics card can rest.
        GetViewport().Disable3D = share >= 1;
    }
}
