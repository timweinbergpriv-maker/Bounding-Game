using System;

namespace Bounding.Game;

/// <summary>
/// Which way a body is shown to face. The simulation may turn a man around within a blink; here he turns with weight:
/// his head goes first, his body follows, and what passes at once does not move him at all.
/// </summary>
public sealed class BodyTurn
{
    /// <summary>A man at rest only turns his body for more than this, for less he turns his head.</summary>
    private const float Slack = 0.45f;

    /// <summary>So long somebody at rest looks at something before he turns towards it.</summary>
    private const float Patience = 0.8f;

    private const float FarthestLook = 1.0f;

    private float? _yaw;
    private float _speed;
    private float _wanted;
    private bool _isTurning;

    /// <summary>The body, as an angle around the vertical axis.</summary>
    public float Yaw => _yaw ?? 0;

    /// <summary>How far the head is turned away from the body, to the left.</summary>
    public float Head { get; private set; }

    /// <summary>With haste he turns quickly and exactly, as for a shot or on the run.</summary>
    public void Follow(float wanted, bool isHasty, float seconds)
    {
        if (_yaw is not { } yaw)
        {
            (_yaw, _wanted) = (wanted, wanted);
            return;
        }
        // The more often the wish changes, the longer it takes until it counts.
        _wanted = isHasty ? wanted : _wanted + Between(_wanted, wanted) * (1 - MathF.Exp(-seconds / Patience));
        var missing = Between(yaw, _wanted);
        if (isHasty || MathF.Abs(missing) > Slack) _isTurning = true;
        else if (MathF.Abs(missing) < 0.03f && MathF.Abs(_speed) < 0.1f) _isTurning = false;

        var time = isHasty ? 0.12f : 0.4f;
        var fastest = isHasty ? 5f : 2f;
        // A spring without overshoot, which starts and ends gently.
        var way = Math.Clamp(_isTurning ? missing : 0, -fastest * time, fastest * time);
        var pull = 2 / time;
        var fade = 1 / (1 + pull * seconds + 0.48f * MathF.Pow(pull * seconds, 2) + 0.235f * MathF.Pow(pull * seconds, 3));
        var rest = (_speed - pull * way) * seconds;
        _speed = (_speed - pull * rest) * fade;
        _yaw = MathF.IEEERemainder(yaw + way + (rest - way) * fade, MathF.Tau);

        var look = Math.Clamp(Between(Yaw, _wanted), -FarthestLook, FarthestLook);
        Head += (look - Head) * (1 - MathF.Exp(-4 * seconds));
    }

    private static float Between(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);
}