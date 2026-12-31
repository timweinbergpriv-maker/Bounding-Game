using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>An armoured vehicle. Its front looks along +X, its origin is on the ground under the middle of its hull.</summary>
public partial class VehicleModel : Node3D
{
    /// <summary>How long the tube takes to come back after a shot.</summary>
    private const float RecoilSeconds = 0.7f;
    private const float RadarTurnsPerSecond = 0.8f;
    private const float RampSeconds = 1.6f;
    private const float RampOpen = 117;

    /// <summary>From this damage on it smokes.</summary>
    private const float SmokesFrom = 0.35f;
    /// <summary>For so long a wreck stands in flames.</summary>
    public const float BurnSeconds = 45;
    private const float PuffsPerSecond = 9;

    private static readonly Material[] _uniforms = [WorldMaterials.Uniform(new Color("54553f")), WorldMaterials.Uniform(new Color("5f5142"))];

    private readonly VehicleKind _kind;
    private readonly bool _isOwn;
    private readonly Node3D _body = new();
    private readonly Node3D _turret = new();
    private readonly Node3D _gun = new();
    private readonly MeshInstance3D _hullMesh = new(), _turretMesh = new(), _mantlet = new(), _tube = new(), _ramp = new(), _radar = new();
    private readonly VehicleSmoke _smoke = new();
    private readonly List<SoldierRig> _riders = [];
    private readonly List<MeshInstance3D> _wheels = [];
    private readonly MultiMesh?[] _tracks = new MultiMesh?[2];
    private readonly float[] _driven = new float[2];
    private VehicleShape _shape;
    private float _sinceShot = 100;
    private float _open;
    private float _burning;
    private float _untilPuff;
    private float _undusted;
    private float _steering;

    public VehicleModel(VehicleKind kind, bool isOwn)
    {
        (_kind, _isOwn) = (kind, isOwn);
        _shape = VehicleShape.Of(kind, isOwn ? VehiclePaint.Own : VehiclePaint.Enemy);
        AddChild(_body);
        AddChild(_smoke);
        _body.AddChild(_hullMesh);
        _body.AddChild(_turret);
        _turret.AddChild(_turretMesh);
        _turret.AddChild(_gun);
        _gun.AddChild(_mantlet);
        if (_shape.Radar is not null) _turret.AddChild(_radar);
        _gun.AddChild(_tube);
        _tube.AddChild(Muzzle);
        if (_shape.Ramp is not null) _body.AddChild(_ramp);
        for (var i = 0; i < _shape.Wheels.Length * 2; i++)
        {
            _wheels.Add(new MeshInstance3D());
            _body.AddChild(_wheels[i]);
        }
        for (var i = 0; i < 2 && _shape.Link is not null; i++)
        {
            _tracks[i] = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = _shape.Link, InstanceCount = _shape.TrackLine.Length };
            _body.AddChild(new MultiMeshInstance3D { Multimesh = _tracks[i] });
        }
        Dress();
        Drive(0, 0);
    }

    public bool IsWreck { get; private set; }

    /// <summary>From 0, unharmed, to 1.</summary>
    public float Damage { get; set; }

    /// <summary>Where shots leave the gun, looking along its +X.</summary>
    public Node3D Muzzle { get; } = new();

    /// <summary>Whether the ramp at the back is down, or on its way there.</summary>
    public bool IsOpen { get; set; }

    public bool HasRamp => _shape.Ramp is not null && _shape.Seats.Length > 0;

    /// <summary>The ramp lies on the ground, so that one can walk over it.</summary>
    public bool IsRampDown => _open > 0.9f;

    /// <summary>So many men sit in the back. They can only be seen while the ramp is open.</summary>
    public int Seated { get; set; }

    /// <summary>The way into the back: from the ground behind the ramp to its upper end and on between the benches.</summary>
    public Vector3[] WayIn
    {
        get
        {
            var angle = Mathf.DegToRad(RampOpen);
            var hinge = _shape.RampAt;
            var foot = hinge + new Vector3(-Mathf.Sin(angle), Mathf.Cos(angle), 0) * _shape.RampLength;
            return [_body.ToGlobal(foot + Vector3.Left * 0.25f), _body.ToGlobal(hinge), _body.ToGlobal(hinge + Vector3.Right * 1.3f)];
        }
    }

    /// <summary>Turns the turret, as seen from the hull, to the left and raises the gun, both in radians.</summary>
    public void Aim(float turn, float rise)
    {
        if (IsWreck) return;
        _turret.Rotation = new Vector3(0, turn, 0);
        _gun.Rotation = new Vector3(0, 0, rise);
    }

    /// <summary>Lets the wheels and tracks of both sides run on for so many metres.</summary>
    public void Drive(float left, float right, float steering = 0)
    {
        _steering = steering;
        _undusted += (Mathf.Abs(left) + Mathf.Abs(right)) / 2;
        for (var side = 0; side < 2; side++)
        {
            _driven[side] += (side == 0 ? left : right) / _shape.Scale;
            for (var i = 0; i < _shape.Wheels.Length; i++)
            {
                var turn = i < _shape.Steered ? new Basis(Vector3.Up, _steering) : Basis.Identity;
                var place = _shape.Wheels[i];
                if (side == 0) place.Z = -place.Z;
                var facing = side == 0 ? new Basis(Vector3.Up, Mathf.Pi) : Basis.Identity;
                _wheels[side * _shape.Wheels.Length + i].Transform = new Transform3D(turn * new Basis(Vector3.Back, -_driven[side] / _shape.WheelRadius) * facing, place);
            }
            if (_tracks[side] is { } track) LayTrack(track, side == 0 ? -_shape.TrackAt : _shape.TrackAt, _driven[side]);
        }
    }

    public void Fire()
    {
        _sinceShot = 0;
        Muzzle.Position = Muzzle.Position with { Z = -Muzzle.Position.Z };
        if (_kind == VehicleKind.Tank) _smoke.Blow(Muzzle.GlobalPosition, Muzzle.GlobalBasis.X.Normalized());
    }

    /// <summary>What is left after it has burnt out: rusty metal, the turret torn from its ring.</summary>
    /// <param name="longAgo">It no longer burns when it comes into view.</param>
    public void BurnOut(bool longAgo = false)
    {
        if (IsWreck) return;
        _burning = longAgo ? 0 : BurnSeconds;
        IsWreck = true;
        _shape = VehicleShape.Of(_kind, VehiclePaint.Burnt);
        Dress();
        var turn = _turret.Rotation.Y;
        if (_kind is VehicleKind.Tank or VehicleKind.FightingVehicle)
        {
            _turret.Position += new Vector3(-0.25f, 0.16f, 0.3f);
            _turret.Rotation = new Vector3(Mathf.DegToRad(9), turn + 0.5f, Mathf.DegToRad(-5));
            _gun.Rotation = new Vector3(0, 0, Mathf.DegToRad(-6));
        }
        else
        {
            _turret.Rotation = new Vector3(Mathf.DegToRad(-6), turn + 0.7f, Mathf.DegToRad(4));
            _gun.Rotation = new Vector3(0, 0, Mathf.DegToRad(-14));
            // The tyres have burnt down, so it lies lower, and more on one side.
            _body.Position = new Vector3(0, -0.17f, 0);
            _body.Rotation = new Vector3(Mathf.DegToRad(1.5f), 0, Mathf.DegToRad(-1));
        }
        Drive(0, 0, 0.35f);
    }

    public override void _Process(double delta)
    {
        _sinceShot += (float)delta;
        FillTheAir((float)delta);
        var back = _sinceShot < RecoilSeconds ? Mathf.SmoothStep(0, 0.05f, _sinceShot) * (1 - Mathf.SmoothStep(0.08f, RecoilSeconds, _sinceShot)) : 0;
        _tube.Position = new Vector3(-_shape.Recoil * back, 0, 0);
        if (!IsWreck && _shape.Radar is not null) _radar.RotateY(Mathf.Tau * RadarTurnsPerSecond * (float)delta);
        if (!IsWreck && _kind == VehicleKind.Tank)
        {
            // The whole hull gives way to a shot of the large gun and swings back.
            var swing = _sinceShot < 1.5f ? Mathf.Sin(_sinceShot * 9) * Mathf.Exp(-_sinceShot * 4) * 0.028f : 0;
            var turn = _turret.Rotation.Y;
            _body.Rotation = new Vector3(Mathf.Sin(turn) * swing, 0, Mathf.Cos(turn) * swing);
        }
        // The ramp of a wreck falls down: that is where the survivors have got out.
        _open = Mathf.MoveToward(_open, IsOpen || IsWreck ? 1 : 0, (float)delta / (IsWreck ? 0.4f : RampSeconds));
        ShowRiders();
        _ramp.RotationDegrees = new Vector3(0, 0, RampOpen * Mathf.SmoothStep(0, 1, _open));
    }

    private void FillTheAir(float seconds)
    {
        if (_undusted > 0.5f && seconds > 0)
        {
            var rear = _shape.Wheels[^1];
            var speed = _undusted / Mathf.Max(seconds, 0.05f);
            foreach (var side in new[] { -1, 1 }) _smoke.RaiseDust(ToGlobal(new Vector3(-3, 0.6f, side * rear.Z)), Mathf.Min(speed, 14));
            _undusted = 0;
        }
        _burning = Mathf.Max(0, _burning - seconds);
        _untilPuff -= seconds;
        if (_untilPuff > 0 || (IsWreck ? _burning <= 0 : Damage < SmokesFrom)) return;
        _untilPuff = 1 / PuffsPerSecond;
        if (IsWreck)
        {
            var heat = _burning / BurnSeconds;
            var ring = _turret.GlobalPosition;
            _smoke.Smoke(ring, 0.35f + 0.65f * heat);
            for (var i = 0; heat > 0.3f && i < 3; i++) _smoke.Burn(i == 0 ? ring : ToGlobal(new Vector3(-2.2f, _shape.TurretAt.Y - 0.1f, 0)));
        }
        else
        {
            // The engine of those with a room at the back sits in front, that of the tank at the back.
            var engine = _kind switch
            {
                VehicleKind.Tank => new Vector3(-2.7f, 1.5f, 0),
                VehicleKind.FightingVehicle => new Vector3(1.6f, 2, 0.6f),
                _ => new Vector3(1.25f, 2.1f, 0.55f),
            };
            _smoke.Smoke(ToGlobal(engine), (Damage - SmokesFrom) * 0.8f);
        }
    }

    private void ShowRiders()
    {
        var shown = _open > 0 && !IsWreck ? Mathf.Min(Seated, _shape.Seats.Length) : 0;
        while (_riders.Count < shown)
        {
            // The first take the seats at the front.
            var seat = _shape.Seats[_shape.Seats.Length - 1 - _riders.Count];
            var rider = new SoldierRig(WeaponModel.Rifle, _uniforms[_isOwn ? 0 : 1]) { HasPack = false };
            AddChild(rider);
            rider.Transform = new Transform3D(new Basis(Vector3.Up, seat.Z > 0 ? Mathf.Pi : 0), seat * _shape.Scale);
            rider.Take(BodyPose.Sitting(_riders.Count));
            _riders.Add(rider);
        }
        for (var i = 0; i < _riders.Count; i++) _riders[i].Visible = i < shown;
    }

    private void Dress()
    {
        _body.Scale = Vector3.One * _shape.Scale;
        (_hullMesh.Mesh, _turretMesh.Mesh, _mantlet.Mesh, _tube.Mesh, _ramp.Mesh, _radar.Mesh) = (_shape.Hull, _shape.Turret, _shape.Mantlet, _shape.Tube, _shape.Ramp, _shape.Radar);
        (_turret.Position, _gun.Position, _ramp.Position, _radar.Position) = (_shape.TurretAt, _shape.GunAt, _shape.RampAt, _shape.RadarAt);
        Muzzle.Position = new Vector3(_shape.Muzzle, 0, _shape.MuzzleSide);
        foreach (var wheel in _wheels) wheel.Mesh = _shape.Wheel;
        foreach (var track in _tracks) if (track is not null) track.Mesh = _shape.Link;
    }

    private void LayTrack(MultiMesh track, float z, float driven)
    {
        var line = _shape.TrackLine;
        var step = line[0].DistanceTo(line[1]);
        var passed = Mathf.PosMod(driven / step, 1);
        for (var i = 0; i < line.Length; i++)
        {
            Vector2 before = line[(i + line.Length - 1) % line.Length], from = line[i], to = line[(i + 1) % line.Length], after = line[(i + 2) % line.Length];
            var at = from.Lerp(to, passed);
            var along = (to - before).Lerp(after - from, passed).Normalized();
            track.SetInstanceTransform(i, new Transform3D(new Basis(new Vector3(along.X, along.Y, 0), new Vector3(-along.Y, along.X, 0), Vector3.Back), new Vector3(at.X, at.Y, z)));
        }
    }
}