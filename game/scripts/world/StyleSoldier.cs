using System;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A soldier of the style scene. He holds a pose, or runs back and forth on a straight line and
/// changes his stance at its ends.
/// </summary>
public partial class StyleSoldier(
    Func<Vector3, float> ground, Vector3 from, float facing, WeaponModel weapon, BodyPose rest)
    : Node3D
{
    private static readonly Material Cloth = WorldMaterials.Uniform(new Color("54553f"));

    private readonly SoldierRig _rig = new(weapon, Cloth);
    private float _travelled;
    private float _moving;
    private float _clock = (from.X * 7.3f + from.Z * 3.1f) % 5;

    /// <summary>Where he goes to and back, or null when he stays.</summary>
    public Vector3? Goal { get; init; }

    public bool Runs { get; init; }
    public float Crouch { get; init; }
    public float RestSeconds { get; init; } = 3;

    /// <summary>Starts somewhere on his way, so that not all of them step together.</summary>
    public float Start { init => _clock = value; }

    private float Speed => Runs ? 4 : 1.6f;

    public override void _Ready()
    {
        AddChild(_rig);
        if (Goal is not null)
        {
            var steps = _clock;
            _clock = 0;
            for (var time = 0f; time < steps; time += 0.05f) Advance(0.05f);
        }
        Advance(0);
    }

    public override void _Process(double delta) => Advance((float)delta);

    private void Advance(float seconds)
    {
        _clock += seconds;
        var place = from;
        var yaw = facing;
        var isMoving = false;
        if (Goal is { } goal)
        {
            var way = goal - from;
            var trip = way.Length() / Speed;
            var time = Mathf.PosMod(_clock, 2 * (trip + RestSeconds));
            var isBack = time > trip + RestSeconds;
            if (isBack) time -= trip + RestSeconds;
            isMoving = time < trip;
            var share = Mathf.Min(time / trip, 1);
            place = from + way * (isBack ? 1 - share : share);
            var direction = Mathf.RadToDeg(Mathf.Atan2(-way.X, -way.Z)) + (isBack ? 180 : 0);
            yaw = isMoving ? direction : facing;
            if (isMoving) _travelled += Speed * seconds;
        }
        _moving = seconds == 0 ? (isMoving ? 1 : 0) : Mathf.MoveToward(_moving, isMoving ? 1 : 0, seconds * 3.5f);

        Position = place with { Y = ground(place) };
        var turn = seconds == 0 ? 1 : 1 - Mathf.Exp(-9 * seconds);
        Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, Mathf.DegToRad(yaw), turn), 0);
        var breath = Mathf.Sin(_clock * 1.7f);
        var still = rest with { Chest = rest.Chest * BodyPose.Turned(breath * 0.7f), HipsAt = rest.HipsAt + Vector3.Up * breath * 0.002f };
        if (_moving == 0)
        {
            _rig.Take(still);
            return;
        }
        var moving = BodyPose.Moving(_travelled / BodyPose.Stride(Runs), Runs, Crouch);
        _rig.Take(BodyPose.Blend(still, moving, Mathf.SmoothStep(0, 1, _moving)));
    }
}
