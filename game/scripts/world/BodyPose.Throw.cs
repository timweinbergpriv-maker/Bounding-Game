using System;
using Godot;

namespace Bounding.Game;

/// <summary>Throwing a hand grenade from one knee, as one movement from the pouch to the cover afterwards.</summary>
public readonly partial record struct BodyPose
{
    /// <summary>How long it takes, and when the grenade leaves his hand.</summary>
    public const float KneelThrowSeconds = 5.4f;
    public const float KneelThrowRelease = 3.5f;

    /// <summary>From here until there he has the grenade in his hand, and until then the left hand is at the pin.</summary>
    private const float GrenadeFrom = 0.35f;

    private static readonly Lazy<Moves> KneelThrow = new(() => Moves.OfScene("KneelThrow"));

    /// <summary>
    /// He takes the grenade from his belt, pulls the pin before his chest, draws back far and throws high over his cover, and
    /// ducks. The weapon is slung on his back all the while. He throws to where he looks.
    /// </summary>
    public static BodyPose KneelThrowing(float seconds)
    {
        var move = KneelThrow.Value;
        var pose = move.At(Mathf.Clamp(seconds, 0, KneelThrowSeconds) / move.Seconds);
        // The man who was recorded moves a little about. Here he kneels where he is.
        var first = move.At(0).HipsAt;
        var last = move.At(KneelThrowSeconds / move.Seconds).HipsAt;
        var strayed = first.Lerp(last, Mathf.SmoothStep(0.2f, 1.2f, seconds)) with { Y = 0 };
        pose = pose.Shifted(-strayed) with
        {
            WeaponAt = OnBack,
            Weapon = (pose.Chest * SlungAcross).Normalized(),
        };
        if (seconds < GrenadeFrom || seconds > KneelThrowRelease || pose.RightHandFree is not { } hand) return pose;
        return pose with { Tool = Tool.Grenade, ToolAt = hand.Wrist + hand.Fingers.Normalized() * 0.09f + new Vector3(0, 0, 0.03f), ToolTurn = (pose.Chest * Turned(0, 0, 70)).Normalized() };
    }
}
