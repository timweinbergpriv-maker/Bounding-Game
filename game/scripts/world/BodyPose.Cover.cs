using Godot;

namespace Bounding.Game;

/// <summary>What a man does behind a window sill, sandbags, a wall or in a trench.</summary>
public readonly partial record struct BodyPose
{
    /// <summary>How high the weapon is held above the ground in <see cref="KneelingAim"/> and in <see cref="Aim"/>.</summary>
    private const float KneelingWeapon = 0.8f;
    private const float StandingWeapon = 1.28f;

    /// <summary>So far the barrel lies above what the weapon is laid on.</summary>
    private const float ForeEnd = 0.03f;

    /// <summary>The highest edge that a man can lay his weapon on.</summary>
    public const float HighestRest = 1.45f;

    /// <summary>The weapon laid on an edge of this height, the body behind it as high as it takes.</summary>
    public static BodyPose Rested(float edge)
    {
        var share = (edge + ForeEnd - KneelingWeapon) / (StandingWeapon - KneelingWeapon);
        var pose = Blend(KneelingAim, Aim, Mathf.Clamp(share, 0, 1));
        if (share > 1)
        {
            // Behind a high one, such as the side of a trench, he stands upright and lifts the weapon to his eyes.
            var up = edge + ForeEnd - StandingWeapon;
            return pose with
            {
                HipsAt = pose.HipsAt + Vector3.Up * Mathf.Min(up, 0.05f),
                WeaponAt = pose.WeaponAt + pose.Chest.Inverse() * (Vector3.Up * Mathf.Max(0, up - 0.05f)),
                Head = (Turned(-6) * pose.Head).Normalized(),
                LeftElbow = new(0.7f, -1, 0),
                RightElbow = new(-1, -0.45f, -0.1f),
            };
        }
        // Behind a very low edge he sits back on his heel.
        return share >= 0 ? pose : pose with { HipsAt = pose.HipsAt + Vector3.Up * Mathf.Max(-0.24f, share * (StandingWeapon - KneelingWeapon)) };
    }

    /// <summary>Squatting behind something with his head down, the weapon across his chest where nobody outside sees it.</summary>
    public static BodyPose Squatting => (KneelingAim with
    {
        HipsAt = new(0, 0.27f, -0.14f),
        Hips = Turned(14, -10),
        Chest = Turned(36, -10),
        Head = Turned(20, 0),
        LeftFoot = new(0.17f, Ankle, 0.2f),
        RightFoot = new(-0.18f, 0.13f, -0.08f),
        RightFootTurn = Turned(30, -16),
        LeftKnee = new(0.35f, 0.8f, 1),
        RightKnee = new(-0.45f, 0.5f, 1),
    }).Tucked(1, isHigh: false);

    /// <summary>The weapon taken back against the body, so that it does not strike what is in front of him: across the chest, or before a high wall with the muzzle up.</summary>
    public BodyPose Tucked(float share, bool isHigh) => this with
    {
        WeaponAt = WeaponAt.Lerp(isHigh ? new(-0.08f, -0.1f, 0.24f) : new(-0.17f, -0.15f, 0.25f), share),
        Weapon = Weapon.Slerp(isHigh ? Turned(-58, 16, -8) : Turned(-14, 74), share),
        LeftElbow = LeftElbow.Lerp(new(0.7f, -1, -0.2f), share),
        RightElbow = RightElbow.Lerp(new(-0.8f, -0.8f, -0.4f), share),
    };
}
