using Godot;

namespace Bounding.Game;

/// <summary>
/// Makes a posture live, for a man who is seen from close by: he breathes, shifts his weight, sways after a movement, is shaken by
/// his own shots and keeps his feet where they stand. It remembers what was before, so every man needs one of his own.
/// </summary>
public sealed class LivingBody(int number)
{
    /// <summary>A foot this near to the ground stands on it.</summary>
    private const float StandsBelow = 0.14f;

    /// <summary>Farther than this from where he wants it he sets a foot anew, which takes him so long.</summary>
    private const float LongestReach = 0.12f;
    private const float StepSeconds = 0.3f;
    private const float StepHeight = 0.07f;

    private readonly Foot _left = new(), _right = new();
    private readonly Spring _chest = new(13, 0.55f), _head = new(9, 0.5f), _hips = new(11, 0.7f), _weapon = new(10, 0.45f);
    private float _clock = number * 3.1f;
    private float _breath = number * 1.3f;
    private Quaternion? _lastChest;

    /// <summary>How hard he has been working, from 0 for rested to 1 for out of breath.</summary>
    public float Effort { get; set; } = 0.3f;

    /// <summary>He has fired. A burst adds up.</summary>
    public void Shoot(float force = 1)
    {
        var side = Mathf.Sin(_clock * 37 + number);
        _chest.Push(new Vector3(-1.9f, 0.9f + 0.5f * side, 0.4f * side) * force);
        _head.Push(new Vector3(1.1f, -0.4f * side, 0.6f * side) * force);
        _hips.Push(new Vector3(0, -0.05f, -0.26f) * force);
        _weapon.Push(new Vector3(-0.9f, 0.7f * side, 0) * force);
    }

    /// <summary>The posture as it is seen after so many seconds more.</summary>
    /// <param name="place">Where the man is and which way he looks: Z is ahead.</param>
    /// <param name="holdsFeet">False while he slides or is in the air.</param>
    public BodyPose Live(in BodyPose pose, in Transform3D place, float seconds, bool holdsFeet = true)
    {
        _clock += seconds;
        _breath += seconds * Mathf.Lerp(1.5f, 3.6f, Effort);
        // Whatever turns his chest drags behind in his head and in what he holds.
        if (_lastChest is { } last && seconds > 0)
        {
            var turn = (pose.Chest * last.Inverse()).Normalized();
            if (turn.W < 0) turn = -turn;
            var way = new Vector3(turn.X, turn.Y, turn.Z) * 2;
            if (way.Length() < 0.5f)
            {
                _weapon.Push(-way * 7);
                _head.Push(-way * 3.5f);
            }
        }
        _lastChest = pose.Chest;
        foreach (var spring in new[] { _chest, _head, _hips, _weapon }) spring.Step(seconds);

        // Air goes in faster than out.
        var air = Mathf.Sin(_breath + 0.35f * Mathf.Sin(_breath));
        var deep = Mathf.Lerp(0.8f, 2.6f, Effort);
        var weight = new Vector3(Noise(0.23f, 0) * 0.016f, 0, Noise(0.19f, 4) * 0.011f);
        var chest = Turn(_chest.At) * BodyPose.Turned(-air * deep + Noise(0.31f, 2) * 0.9f, Noise(0.27f, 7) * 1.3f, -weight.X * 60);
        var living = pose with
        {
            HipsAt = pose.HipsAt + weight + _hips.At + Vector3.Up * air * 0.0025f * deep,
            Hips = (BodyPose.Turned(0, Noise(0.21f, 5) * 0.8f, weight.X * 70) * pose.Hips).Normalized(),
            Chest = (chest * pose.Chest).Normalized(),
            Head = (Turn(_head.At) * BodyPose.Turned(Noise(0.41f, 9) * 1.4f + air * 0.35f * deep, Noise(0.29f, 11) * 2.2f, Noise(0.35f, 13) * 0.8f) * pose.Head).Normalized(),
            Weapon = (Turn(_weapon.At * 0.6f) * BodyPose.Turned(-air * deep * 0.25f, Noise(0.37f, 15) * 0.4f) * pose.Weapon).Normalized(),
        };
        return living with
        {
            LeftFoot = _left.Hold(pose.LeftFoot, place, seconds, holdsFeet),
            RightFoot = _right.Hold(pose.RightFoot, place, seconds, holdsFeet),
        };
    }

    private static Quaternion Turn(Vector3 angles) => Quaternion.FromEuler(angles);

    /// <summary>Wanders between -1 and 1 and never repeats itself for the eye.</summary>
    private float Noise(float pace, int lane)
    {
        var time = _clock * pace * Mathf.Tau;
        return 0.6f * Mathf.Sin(time + lane + number * 2.1f) + 0.4f * Mathf.Sin(time * 1.73f + lane * 2.3f + number);
    }

    /// <summary>Is pushed and comes back, a little beyond at first.</summary>
    private sealed class Spring(float pace, float damping)
    {
        private Vector3 _speed;

        public Vector3 At { get; private set; }

        public void Push(Vector3 speed) => _speed += speed;

        public void Step(float seconds)
        {
            // In small steps, or it would swing itself up on a slow computer.
            for (var left = Mathf.Min(seconds, 0.25f); left > 0; left -= 0.008f)
            {
                var step = Mathf.Min(left, 0.008f);
                _speed += (-pace * pace * At - 2 * damping * pace * _speed) * step;
                At += _speed * step;
            }
        }
    }

    /// <summary>One foot, which stands still in the world until it has to be set somewhere else.</summary>
    private sealed class Foot
    {
        private Vector3? _stands;
        private Vector3 _from;
        private float _step = 1;

        public Vector3 Hold(Vector3 wanted, in Transform3D place, float seconds, bool holds)
        {
            var there = place * wanted;
            if (!holds || wanted.Y > StandsBelow)
            {
                // In the air it goes where the movement takes it.
                (_stands, _step) = (null, 1);
                return wanted;
            }
            if (_stands is not { } stands)
            {
                _stands = there;
                return wanted;
            }
            if (_step >= 1 && new Vector2(there.X - stands.X, there.Z - stands.Z).Length() > LongestReach) (_from, _step) = (stands, 0);
            if (_step < 1)
            {
                _step = Mathf.Min(1, _step + seconds / StepSeconds);
                _stands = stands = _from.Lerp(there, Mathf.SmoothStep(0, 1, _step)) + Vector3.Up * StepHeight * Mathf.Sin(_step * Mathf.Pi);
            }
            var held = place.AffineInverse() * stands;
            return _step < 1 ? held : held with { Y = wanted.Y };
        }
    }
}
