using Godot;

namespace Bounding.Game;

/// <summary>Where a wrist is and how the hand lies there.</summary>
public readonly record struct HandHold(Vector3 Wrist, Vector3 Fingers, Vector3 Thumb);

/// <summary>
/// The posture of a soldier in metres: X to his left, Y up from the ground, Z forward. The weapon
/// is placed relative to the chest. Knees and elbows are directions in which they point.
/// </summary>
public readonly record struct BodyPose
{
    public Vector3 HipsAt { get; init; }
    public Quaternion Hips { get; init; }
    public Quaternion Chest { get; init; }
    public Quaternion Head { get; init; }
    public Vector3 LeftFoot { get; init; }
    public Vector3 RightFoot { get; init; }
    public Quaternion LeftFootTurn { get; init; }
    public Quaternion RightFootTurn { get; init; }
    public Vector3 LeftKnee { get; init; }
    public Vector3 RightKnee { get; init; }
    public Vector3 WeaponAt { get; init; }
    public Quaternion Weapon { get; init; }
    public Vector3 LeftElbow { get; init; }
    public Vector3 RightElbow { get; init; }

    /// <summary>Set, relative to the chest, when the hand is not on the weapon.</summary>
    public HandHold? LeftHandFree { get; init; }
    public HandHold? RightHandFree { get; init; }

    private const float Ankle = 0.1f;

    /// <summary>Pitch leans forward, yaw turns to the left, roll tilts to the right; in degrees.</summary>
    public static Quaternion Turned(float pitch, float yaw = 0, float roll = 0) =>
        Quaternion.FromEuler(new Vector3(Mathf.DegToRad(pitch), Mathf.DegToRad(yaw), Mathf.DegToRad(roll)));

    /// <summary>Standing relaxed, weapon across the chest.</summary>
    public static BodyPose Ready => new()
    {
        HipsAt = new(0, 0.97f, 0),
        Hips = Turned(2, -12),
        Chest = Turned(7, -16),
        Head = Turned(4, 0),
        LeftFoot = new(0.15f, Ankle, 0.1f),
        RightFoot = new(-0.15f, Ankle, -0.12f),
        LeftFootTurn = Turned(0, 8),
        RightFootTurn = Turned(0, -28),
        LeftKnee = new(0.12f, 0, 1),
        RightKnee = new(-0.35f, 0, 1),
        WeaponAt = new(-0.1f, -0.2f, 0.25f),
        Weapon = Turned(38, 38),
        LeftElbow = new(0.7f, -1, -0.2f),
        RightElbow = new(-0.8f, -0.8f, -0.4f),
    };

    /// <summary>Standing in the shoulder.</summary>
    public static BodyPose Aim => Ready with
    {
        HipsAt = new(0, 0.93f, 0),
        Hips = Turned(6, -22),
        Chest = Turned(14, -28),
        Head = Turned(12, -4, 10),
        LeftFoot = new(0.14f, Ankle, 0.24f),
        RightFoot = new(-0.17f, Ankle, -0.24f),
        WeaponAt = new(-0.03f, 0.08f, 0.46f),
        Weapon = Quaternion.Identity,
        LeftElbow = new(0.35f, -1, 0),
        RightElbow = new(-0.8f, -0.75f, -0.1f),
    };

    /// <summary>The right knee on the ground, weapon in the shoulder.</summary>
    public static BodyPose KneelingAim => Aim with
    {
        HipsAt = new(-0.02f, 0.5f, -0.08f),
        Hips = Turned(8, -24),
        Chest = Turned(20, -30),
        LeftFoot = new(0.16f, Ankle, 0.3f),
        RightFoot = new(-0.2f, 0.13f, -0.42f),
        LeftFootTurn = Turned(0, 6),
        RightFootTurn = Turned(58, -14),
        LeftKnee = new(0.15f, 0.6f, 1),
        RightKnee = new(-0.3f, -0.4f, 1),
    };

    /// <summary>Flat on the ground behind the weapon.</summary>
    public static BodyPose ProneAim => Aim with
    {
        HipsAt = new(0.04f, 0.17f, -0.42f),
        Hips = Turned(86, -6),
        Chest = Turned(68, -8),
        Head = Turned(10, 0, 8),
        LeftFoot = new(0.3f, 0.09f, -1.2f),
        RightFoot = new(-0.26f, 0.09f, -1.2f),
        LeftFootTurn = Turned(80, 62),
        RightFootTurn = Turned(80, -62),
        LeftKnee = new(0.8f, -0.5f, 0),
        RightKnee = new(-0.8f, -0.5f, 0),
        WeaponAt = new(-0.09f, 0.4f, 0.235f),
        Weapon = Turned(0),
        LeftElbow = new(0.5f, -1, 0.1f),
        RightElbow = new(-0.8f, -0.9f, 0),
    };

    /// <summary>Pressed to the ground under heavy fire, face down.</summary>
    public static BodyPose Hugging => ProneAim with
    {
        HipsAt = new(0.04f, 0.15f, -0.42f),
        Chest = Turned(84, -6),
        Head = Turned(74, 24),
        WeaponAt = new(-0.09f, 0.36f, 0.09f),
        Weapon = Turned(0, 10, 80),
    };

    /// <summary>Lying on the back, unconscious or dead, the weapon next to him.</summary>
    public static BodyPose FallenOnBack => Ready with
    {
        HipsAt = new(0, 0.13f, 0.05f),
        Hips = Turned(-88, 0, 4),
        Chest = Turned(-87, 6),
        Head = Turned(-80, 0, 24),
        LeftFoot = new(0.24f, 0.09f, 0.93f),
        RightFoot = new(-0.2f, 0.09f, 0.72f),
        LeftFootTurn = Turned(-62, 30),
        RightFootTurn = Turned(-40, -40),
        LeftKnee = new(0.4f, 1, 0),
        RightKnee = new(-0.9f, 0.7f, 0),
        WeaponAt = new(-0.75f, -0.05f, -0.07f),
        Weapon = Turned(0, 35, 88),
        LeftHandFree = new(new(0.5f, -0.02f, -0.05f), new(1, -0.3f, 0), new(0, 1, 0.3f)),
        RightHandFree = new(new(-0.42f, 0.3f, -0.05f), new(-0.6f, 1, 0), new(0.3f, 0.6f, 0.4f)),
        LeftElbow = new(1, 0, 0.3f),
        RightElbow = new(-1, 0, 0.2f),
    };

    /// <summary>Lying as he fell forward.</summary>
    public static BodyPose FallenOnFace => Hugging with
    {
        Hips = Turned(87, -14),
        Chest = Turned(87, -4),
        Head = Turned(80, 0, 40),
        RightFoot = new(-0.42f, 0.09f, -0.95f),
        RightKnee = new(-1, -0.2f, 0),
        WeaponAt = new(-0.62f, 0.42f, 0.09f),
        Weapon = Turned(0, -40, 88),
        LeftHandFree = new(new(0.34f, 0.4f, 0.09f), new(-0.1f, 1, 0), new(-1, 0, 0)),
        RightHandFree = new(new(-0.42f, -0.18f, 0.09f), new(-0.3f, -1, 0), new(1, 0, 0)),
        LeftElbow = new(1, 0, 0.2f),
        RightElbow = new(-1, 0, 0),
    };

    /// <summary>Metres covered with one pull of each leg while crawling.</summary>
    public const float CrawlStride = 0.9f;

    /// <summary>One moment of crawling, with a phase like in <see cref="Moving"/>.</summary>
    public static BodyPose Crawling(float phase)
    {
        var swing = Mathf.Sin(phase * Mathf.Tau);
        float left = Mathf.Max(0, swing), right = Mathf.Max(0, -swing);
        return ProneAim with
        {
            HipsAt = new(0.04f + 0.04f * swing, 0.19f, -0.42f),
            Hips = Turned(84, 9 * swing),
            Chest = Turned(72, -7 * swing),
            LeftFoot = new(0.3f + 0.16f * left, 0.09f, -1.2f + 0.34f * left),
            RightFoot = new(-0.26f - 0.16f * right, 0.09f, -1.2f + 0.34f * right),
            LeftKnee = new(1, -0.2f, 0),
            RightKnee = new(-1, -0.2f, 0),
            WeaponAt = new(-0.05f, 0.38f + 0.06f * swing, 0.17f),
            Weapon = Turned(-4, 24, 30),
        };
    }

    /// <summary>Badly wounded, sitting against a wall behind him.</summary>
    public static BodyPose SittingWounded => Ready with
    {
        HipsAt = new(0, 0.13f, 0),
        Hips = Turned(-24),
        Chest = Turned(-10, 4, 5),
        Head = Turned(24, 14, 10),
        LeftFoot = new(0.24f, 0.1f, 0.78f),
        RightFoot = new(-0.17f, 0.1f, 0.5f),
        LeftFootTurn = Turned(-40, 25),
        RightFootTurn = Turned(-8, -12),
        LeftKnee = new(0.4f, 1, 0),
        RightKnee = new(-0.3f, 1, 0.1f),
        WeaponAt = new(-0.62f, -0.42f, 0.3f),
        Weapon = Turned(0, 20, 88),
        LeftHandFree = new(new(0.1f, -0.2f, 0.2f), new(-1, -0.25f, 0.1f), new(0, 1, 0.2f)),
        RightHandFree = new(new(-0.3f, -0.42f, 0.1f), new(-0.2f, -0.35f, 1), new(1, 0.1f, 0)),
        LeftElbow = new(1, -0.6f, 0),
        RightElbow = new(-1, -0.2f, -0.6f),
    };

    /// <summary>Kneeling over a comrade, weapon on the back.</summary>
    public static BodyPose Treating => KneelingAim with
    {
        HipsAt = new(0, 0.47f, -0.05f),
        Hips = Turned(16),
        Chest = Turned(44, 4),
        Head = Turned(46, 6),
        WeaponAt = new(-0.02f, -0.1f, -0.36f),
        Weapon = Turned(72, 0, 40),
        LeftHandFree = new(new(0.12f, -0.1f, 0.42f), new(-0.35f, -0.3f, 1), new(-0.5f, 0.8f, 0)),
        RightHandFree = new(new(-0.12f, -0.16f, 0.42f), new(0.3f, -0.4f, 1), new(0.5f, 0.8f, 0)),
        LeftElbow = new(1, -0.5f, -0.2f),
        RightElbow = new(-1, -0.5f, -0.2f),
    };

    /// <summary>One moment of digging or stacking on his knees: both hands reach down in front of him and come up again.</summary>
    public static BodyPose Digging(float phase)
    {
        var up = 0.5f + 0.5f * Mathf.Sin(phase * Mathf.Tau);
        return Treating with
        {
            HipsAt = new(0, 0.46f + 0.05f * up, -0.05f),
            Chest = Turned(50 - 22 * up, 14 * up),
            Head = Turned(34),
            LeftHandFree = new(new(0.1f, -0.2f + 0.12f * up, 0.44f), new(-0.35f, -0.5f, 1), new(-0.5f, 0.8f, 0)),
            RightHandFree = new(new(-0.14f, -0.24f + 0.16f * up, 0.4f), new(0.3f, -0.5f, 1), new(0.5f, 0.8f, 0)),
        };
    }

    /// <summary>One moment of throwing on one knee: the right arm swings from behind the head to the front.</summary>
    public static BodyPose Throwing(float share)
    {
        var swing = Mathf.SmoothStep(0.45f, 0.75f, share);
        var behind = new Vector3(-0.42f, 0.2f, -0.28f);
        var ahead = new Vector3(-0.2f, 0.2f, 0.5f);
        return KneelingAim with
        {
            Chest = Turned(Mathf.Lerp(-6, 30, swing), Mathf.Lerp(-44, 14, swing)),
            Head = Turned(4),
            WeaponAt = new(0.12f, -0.24f, 0.24f),
            Weapon = Turned(50, 20),
            LeftElbow = new(0.8f, -0.8f, -0.2f),
            RightHandFree = new(behind.Lerp(ahead, swing) + Vector3.Up * 0.3f * Mathf.Sin(swing * Mathf.Pi), new(0, 1, swing - 0.4f), new(1, 0, 0)),
            RightElbow = new(-1, 0.2f, 0.2f - swing),
        };
    }

    /// <summary>Stretched out on the back with the hands on the belly. The weapon lies beside him.</summary>
    public static BodyPose OnStretcher => FallenOnBack with
    {
        Hips = Turned(-90),
        Chest = Turned(-88),
        Head = Turned(-82, 0, 8),
        LeftFoot = new(0.13f, 0.09f, 0.92f),
        RightFoot = new(-0.13f, 0.09f, 0.92f),
        LeftFootTurn = Turned(-60, 14),
        RightFootTurn = Turned(-60, -14),
        LeftKnee = new(0.1f, 1, 0),
        RightKnee = new(-0.1f, 1, 0),
        WeaponAt = new(-0.24f, -0.35f, 0.03f),
        Weapon = Turned(0, 0, 88),
        LeftHandFree = new(new(0.09f, -0.22f, 0.2f), new(-1, -0.3f, 0), new(0, 1, 0.2f)),
        RightHandFree = new(new(-0.09f, -0.3f, 0.2f), new(1, -0.3f, 0), new(0, 1, 0.2f)),
        LeftElbow = new(1, -0.2f, 0),
        RightElbow = new(-1, -0.2f, 0),
    };

    /// <summary>One moment of carrying a stretcher, a handle in each hand and the weapon on the back.</summary>
    public static BodyPose Carrying(float phase) => Moving(phase, isRunning: false, crouch: 0.03f) with
    {
        Hips = Turned(4),
        Chest = Turned(8),
        WeaponAt = new(-0.02f, -0.08f, -0.24f),
        Weapon = Turned(72, 0, 40),
        LeftHandFree = new(new(0.27f, -0.5f, 0.06f), new(0, -1, 0.35f), new(0, 0.2f, 1)),
        RightHandFree = new(new(-0.27f, -0.5f, 0.06f), new(0, -1, 0.35f), new(0, 0.2f, 1)),
        LeftElbow = new(0.6f, -0.2f, -1),
        RightElbow = new(-0.6f, -0.2f, -1),
    };

    /// <summary>One moment of pulling a wounded man along behind him, bent low.</summary>
    public static BodyPose Dragging(float phase) => Moving(phase, isRunning: false, crouch: 0.26f) with
    {
        WeaponAt = new(0.1f, -0.18f, 0.26f),
        Weapon = Turned(30, 20),
        RightHandFree = new(new(-0.3f, -0.42f, -0.22f), new(-0.1f, -1, -0.5f), new(1, 0, 0)),
        RightElbow = new(-1, 0, -0.6f),
    };

    /// <summary>
    /// One moment of walking or running. The phase runs from 0 to 1 over two steps and must grow with
    /// the ground covered, one <see cref="Stride"/> per cycle, then the feet do not slide.
    /// </summary>
    public static BodyPose Moving(float phase, bool isRunning, float crouch = 0)
    {
        var stride = Stride(isRunning);
        // Share of the cycle in which a foot stands on the ground. Below one half there is a flight.
        var standing = isRunning ? 0.36f : 0.6f;
        var left = Step(phase);
        var right = Step(phase + 0.5f);
        var swing = Mathf.Sin((phase + 0.06f) * Mathf.Tau);
        var bob = Mathf.Cos((phase * 2 - standing) * Mathf.Tau);
        var hips = isRunning ? 0.9f - 0.035f * bob : 0.925f - 0.014f * bob;
        var lean = (isRunning ? 17 : 9) + crouch * 60;
        var sideways = new Vector3(isRunning ? 0.07f : 0.1f, 0, 0);
        return Ready with
        {
            HipsAt = new Vector3(-0.018f * swing, hips - crouch, -crouch * 0.35f),
            Hips = Turned(lean * 0.45f, -8 + swing * (isRunning ? -11 : -6), swing * 2),
            Chest = Turned(lean, -10 + swing * (isRunning ? 10 : 5)),
            Head = Turned(isRunning ? 6 : 5),
            LeftFoot = left.Ankle + sideways,
            RightFoot = right.Ankle - sideways,
            LeftFootTurn = Turned(left.Pitch, 5),
            RightFootTurn = Turned(right.Pitch, -7),
            LeftKnee = new(0.08f, 0.1f, 1),
            RightKnee = new(-0.1f, 0.1f, 1),
            WeaponAt = new Vector3(-0.1f, isRunning ? -0.17f : -0.12f, isRunning ? 0.25f : 0.3f),
            Weapon = isRunning ? Turned(28 + 4 * bob, 40 + 5 * swing) : Turned(20 + 1.5f * bob, 14 + 2 * swing),
        };

        (Vector3 Ankle, float Pitch) Step(float at)
        {
            at = Mathf.PosMod(at, 1);
            var reach = stride * standing;
            // A runner lands closer to his centre than he pushes off.
            var front = reach * (isRunning ? 0.42f : 0.5f);
            if (at < standing)
            {
                var share = at / standing;
                // Rolls from the heel to the toes; the heel comes up before the foot leaves.
                var landing = Mathf.Lerp(isRunning ? -6 : -16, 0, Mathf.SmoothStep(0, 0.2f, share));
                var push = (isRunning ? 52 : 34) * Mathf.SmoothStep(0.55f, 1, share);
                return (new Vector3(0, Ankle + 0.0021f * push, front - reach * share), landing + push);
            }
            var air = (at - standing) / (1 - standing);
            var forward = Mathf.Lerp(front - reach, front, air - Mathf.Sin(air * Mathf.Tau) * 0.085f);
            var lift = isRunning
                ? 0.40f * Mathf.Sin(Mathf.Pi * Mathf.Pow(air, 0.72f)) + 0.109f * (1 - air)
                : 0.10f * Mathf.Sin(Mathf.Pi * Mathf.Pow(air, 0.7f)) + 0.071f * (1 - air);
            var pitch = isRunning
                ? Mathf.Lerp(52, -6, Mathf.SmoothStep(0.15f, 0.9f, air)) + 28 * Mathf.Sin(Mathf.Pi * air) * (1 - air)
                : Mathf.Lerp(34, -16, Mathf.SmoothStep(0.05f, 0.85f, air));
            return (new Vector3(0, Ankle + lift, forward), pitch);
        }
    }

    /// <summary>Metres covered with two steps.</summary>
    public static float Stride(bool isRunning) => isRunning ? 2.5f : 1.45f;

    public static BodyPose Blend(in BodyPose a, in BodyPose b, float share) => new()
    {
        HipsAt = a.HipsAt.Lerp(b.HipsAt, share),
        Hips = a.Hips.Slerp(b.Hips, share),
        Chest = a.Chest.Slerp(b.Chest, share),
        Head = a.Head.Slerp(b.Head, share),
        LeftFoot = a.LeftFoot.Lerp(b.LeftFoot, share),
        RightFoot = a.RightFoot.Lerp(b.RightFoot, share),
        LeftFootTurn = a.LeftFootTurn.Slerp(b.LeftFootTurn, share),
        RightFootTurn = a.RightFootTurn.Slerp(b.RightFootTurn, share),
        LeftKnee = a.LeftKnee.Lerp(b.LeftKnee, share),
        RightKnee = a.RightKnee.Lerp(b.RightKnee, share),
        WeaponAt = a.WeaponAt.Lerp(b.WeaponAt, share),
        Weapon = a.Weapon.Slerp(b.Weapon, share),
        LeftElbow = a.LeftElbow.Lerp(b.LeftElbow, share),
        RightElbow = a.RightElbow.Lerp(b.RightElbow, share),
        LeftHandFree = share < 0.5f ? a.LeftHandFree : b.LeftHandFree,
        RightHandFree = share < 0.5f ? a.RightHandFree : b.RightHandFree,
    };
}
