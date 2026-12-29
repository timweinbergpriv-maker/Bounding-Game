using System;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Small battles that play themselves behind the menu. Every start shows another land, and every
/// battle on it another place, seen from another side.
/// </summary>
public partial class Backdrop : Node
{
    private const double FadeSeconds = 1.6;

    private readonly CanvasLayer _front = new() { Layer = -1 };
    private readonly ColorRect _curtain = new() { Color = MenuStyle.Night, MouseFilter = Control.MouseFilterEnum.Ignore };
    private Task<Skirmish> _next = Prepare(null);
    private Land? _land;
    private Stage? _stage;
    private bool _isLeaving;

    public override void _Ready()
    {
        // Between the battle and the menu, to go from one battle to the next.
        AddChild(_front);
        _front.AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        if (_stage is null)
        {
            if (_next.IsCompleted) Enter(_next.Result);
        }
        else if (_stage.IsOver && !_isLeaving)
        {
            _isLeaving = true;
            var fade = CreateTween();
            fade.TweenProperty(_curtain, "color:a", 1, FadeSeconds);
            fade.TweenCallback(Callable.From(() =>
            {
                _stage.QueueFree();
                _stage = null;
                _isLeaving = false;
            }));
        }
    }

    private void Enter(Skirmish skirmish)
    {
        // Drawing a land takes a moment, so all battles until the menu is left take place on the same one.
        if (_land is null) AddChild(_land = new Land(skirmish.Simulation.Map));
        _next = Prepare(_land.Map);
        AddChild(_stage = new Stage(skirmish));
        // The first picture of a new land takes long. The curtain opens after it.
        var fade = CreateTween();
        fade.TweenInterval(0.1);
        fade.TweenProperty(_curtain, "color:a", 0, FadeSeconds);
    }

    /// <summary>Setting up a battle takes a moment, so it happens beside the menu.</summary>
    private static Task<Skirmish> Prepare(GameMap? ground)
    {
        var seed = (uint)Random.Shared.Next();
        return Task.Run(() =>
        {
            var skirmish = new Skirmish(seed, ground);
            // Low light goes with a dark menu and lets the muzzle flashes show.
            if (ground is null) skirmish.Simulation.Map.Conditions = new Conditions(Daylight.Dusk);
            return skirmish;
        });
    }

    private partial class Land(GameMap map) : Node3D
    {
        public GameMap Map => map;

        public override void _Ready() => AddChild(new BattlefieldView(map, hasFlags: false));
    }

    /// <summary>One battle and the camera that circles it slowly.</summary>
    private partial class Stage(Skirmish skirmish) : Node3D
    {
        private const float Distance = 58;
        private const float Turn = 0.012f;

        /// <summary>How far above the ground the camera stays, whatever hill it passes.</summary>
        private const float LeastHeight = 9;

        private static readonly float _pitch = Mathf.DegToRad(27);

        /// <summary>Moves the battle to the right, beside the menu.</summary>
        private readonly Camera3D _camera = new() { Fov = 40, Far = 600, HOffset = -13, Current = true };
        private readonly SkirmishSession _session = new(skirmish);
        private float _yaw = Random.Shared.NextSingle() * Mathf.Tau;

        public bool IsOver => skirmish.IsOver;

        public override void _Ready()
        {
            var earthworks = new Earthworks(_session);
            var army = new ArmyView(_session, earthworks) { ShowsSigns = false };
            foreach (var part in new Node[] { earthworks, army, new FireEffects(_session, army), new GrenadeEffects(_session), new TacticsView(_session) { ShowsCalls = false }, _camera }) AddChild(part);
            Place();
        }

        public override void _Process(double delta)
        {
            _session.Advance(delta);
            _yaw += Turn * (float)delta;
            Place();
        }

        private void Place()
        {
            var middle = _session.Map.ToWorld(skirmish.Centre) + Vector3.Up;
            var place = middle + new Vector3(Mathf.Cos(_yaw) * Mathf.Cos(_pitch), Mathf.Sin(_pitch), Mathf.Sin(_yaw) * Mathf.Cos(_pitch)) * Distance;
            var ground = _session.Map.ToWorld(new System.Numerics.Vector2(Mathf.Clamp(place.X, 1, _session.Map.Width - 1), Mathf.Clamp(place.Z, 1, _session.Map.Depth - 1))).Y;
            place.Y = Mathf.Max(place.Y, ground + LeastHeight);
            _camera.LookAtFromPosition(place, middle);
        }
    }
}
