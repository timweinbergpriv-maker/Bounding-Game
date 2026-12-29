using Godot;

namespace Bounding.Game;

/// <summary>What a man holds in his hands to work with. A spade points along Z, a sandbag lies along X.</summary>
public enum Tool : byte
{
    None,
    Spade,
    Sandbag,
    Hammer,
    Drone,
    Controller,
    Antenna,
    Launcher,
    Mortar,
    WireCoil,
    Mine,
    TankMine,
    Grenade,
    AmmoBox,
}

/// <summary>Where a wrist is and how the hand lies there. A free hand with a share below 1 is still on its way from the weapon or back to it. IsOnTool: seen from what he works with, not from the chest.</summary>
public readonly record struct HandHold(Vector3 Wrist, Vector3 Fingers, Vector3 Thumb, float Share = 1, bool IsOnTool = false);

/// <summary>
/// The posture of a soldier in metres: X to his left, Y up from the ground, Z forward. The weapon
/// is placed relative to the chest. Knees and elbows are directions in which they point.
/// </summary>
public readonly partial record struct BodyPose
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

    /// <summary>The magazine is in the left hand and not in the weapon.</summary>
    public bool HasMagazineInHand { get; init; }

    /// <summary>How far the feed cover of a machine gun is open.</summary>
    public float CoverOpen { get; init; }

    /// <summary>What he works with, placed like the weapon.</summary>
    public Tool Tool { get; init; }
    public Vector3 ToolAt { get; init; }
    public Quaternion ToolTurn { get; init; }

    /// <summary>What he works with stands so far, from 0 to 1, on the ground at this place, seen from his feet, and no longer in his hands.</summary>
    public float ToolStands { get; init; }
    public Transform3D ToolGround { get; init; }

    /// <summary>How far the legs of the mortar are folded out.</summary>
    public float ToolLegs { get; init; }

    /// <summary>How many metres a coil of wire is pulled apart.</summary>
    public float ToolSpan { get; init; }

    /// <summary>Set while there is a rocket with the launcher or a bomb with the mortar: how far it is from its place at the muzzle, seen from the tube. With a box of ammunition it is what he takes out of it, seen from the box.</summary>
    public Vector3? Rocket { get; init; }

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

    /// <summary>One moment of being pulled along on his back by the shoulder, the weapon on his chest and the legs trailing.</summary>
    public static BodyPose Dragged(float phase)
    {
        var sway = Mathf.Sin(phase * Mathf.Tau);
        return FallenOnBack with
        {
            HipsAt = new(0.02f * sway, 0.13f, 0.02f),
            Hips = Turned(-84, 0, 5 * sway),
            Chest = Turned(-66, 4, 6 * sway),
            Head = Turned(-46, 0, 14 + 12 * sway),
            LeftFoot = new(0.14f + 0.03f * sway, 0.09f, 0.95f),
            RightFoot = new(-0.12f + 0.04f * sway, 0.09f, 0.93f),
            LeftFootTurn = Turned(-66, 34),
            RightFootTurn = Turned(-66, -38),
            RightKnee = new(-0.4f, 1, 0),
            WeaponAt = new(0.06f, -0.3f, 0.2f),
            Weapon = Turned(10, 22, 88),
            LeftHandFree = new(new(0.42f, -0.22f, -0.08f), new(0.5f, -0.9f, 0), new(0, 0.3f, 1)),
            RightHandFree = new(new(-0.16f, 0.52f, 0.02f), new(0.1f, 1, 0.1f), new(0.8f, 0, 0.6f)),
        };
    }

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
        WeaponAt = OnBack,
        Weapon = Turned(44, 4) * SlungAcross,
        LeftHandFree = new(new(0.12f, -0.1f, 0.42f), new(-0.35f, -0.3f, 1), new(-0.5f, 0.8f, 0)),
        RightHandFree = new(new(-0.12f, -0.16f, 0.42f), new(0.3f, -0.4f, 1), new(0.5f, 0.8f, 0)),
        LeftElbow = new(1, -0.5f, -0.2f),
        RightElbow = new(-1, -0.5f, -0.2f),
    };

    /// <summary>One moment of dressing a wound: the hands wind the bandage around it.</summary>
    public static BodyPose Bandaging(float phase)
    {
        var (sin, cos) = (Mathf.Sin(phase * Mathf.Tau), Mathf.Cos(phase * Mathf.Tau));
        return Treating with
        {
            Chest = Turned(44 + 2 * sin, 4 + 4 * cos),
            LeftHandFree = Treating.LeftHandFree!.Value with { Wrist = new(0.12f + 0.04f * sin, -0.13f + 0.05f * cos, 0.42f) },
            RightHandFree = Treating.RightHandFree!.Value with { Wrist = new(-0.1f + 0.07f * cos, -0.14f + 0.07f * sin, 0.41f) },
        };
    }

    /// <summary>One moment of dressing the own thigh, low on the ground.</summary>
    public static BodyPose SelfAid(float phase)
    {
        var (sin, cos) = (Mathf.Sin(phase * Mathf.Tau), Mathf.Cos(phase * Mathf.Tau));
        return SittingWounded with
        {
            Hips = Turned(-42),
            Chest = Turned(-14 + 2 * sin, 6),
            Head = Turned(34, 6),
            RightFoot = new(-0.2f, 0.1f, 0.46f),
            LeftHandFree = new(new(-0.02f + 0.05f * cos, -0.24f + 0.03f * sin, 0.36f), new(-0.8f, -0.3f, 0.6f), new(0, 1, 0.2f)),
            RightHandFree = new(new(-0.24f - 0.05f * cos, -0.24f + 0.06f * sin, 0.34f), new(0.4f, -0.4f, 0.8f), new(0.3f, 1, 0)),
        };
    }

    /// <summary>Has given himself up: both hands up and open beside his head, the weapon slung on his back.</summary>
    public static BodyPose GivenUp => HandsUp(Ready with { Hips = Turned(2), Chest = Turned(5), Head = Turned(10) });

    /// <summary>The same on his way into captivity.</summary>
    public static BodyPose GivenUpWalking(float phase) => HandsUp(Moving(phase, isRunning: false, crouch: 0));

    private static BodyPose HandsUp(BodyPose pose) => pose with
    {
        WeaponAt = new(0.04f, -0.16f, -0.2f),
        Weapon = Turned(-78, 0, 24),
        LeftHandFree = new(new(0.36f, 0.38f, 0.1f), new(0.1f, 1, 0.1f), new(-1, 0.1f, 0.2f)),
        RightHandFree = new(new(-0.36f, 0.38f, 0.1f), new(-0.1f, 1, 0.1f), new(1, 0.1f, 0.2f)),
        LeftElbow = new(1, -0.5f, -0.1f),
        RightElbow = new(-1, -0.5f, -0.1f),
        HasMagazineInHand = false,
        Tool = Tool.None,
    };

    /// <summary>Sitting on the ground with the weapon across his knees.</summary>
    public static BodyPose Resting => Ready with
    {
        HipsAt = new(0, 0.14f, -0.05f),
        Hips = Turned(-12),
        Chest = Turned(20, 4),
        Head = Turned(16),
        LeftFoot = new(0.17f, 0.1f, 0.55f),
        RightFoot = new(-0.19f, 0.1f, 0.42f),
        LeftFootTurn = Turned(-6, 14),
        RightFootTurn = Turned(0, -20),
        LeftKnee = new(0.35f, 1, 0),
        RightKnee = new(-0.4f, 1, 0),
        WeaponAt = new(-0.14f, -0.12f, 0.3f),
        Weapon = Turned(4, 72, 0),
    };

    /// <summary>One moment of digging on his knees: the spade goes into the earth, lifts it and throws it to the side.</summary>
    public static BodyPose Digging(float phase)
    {
        phase = Mathf.PosMod(phase, 1);
        var lift = Mathf.SmoothStep(0.34f, 0.6f, phase) * (1 - Mathf.SmoothStep(0.74f, 1, phase));
        var push = Mathf.SmoothStep(0.05f, 0.22f, phase) * (1 - Mathf.SmoothStep(0.34f, 0.5f, phase));
        var toss = Mathf.SmoothStep(0.55f, 0.68f, phase) * (1 - Mathf.SmoothStep(0.74f, 0.95f, phase));
        var chest = Turned(40 + 10 * push - 16 * lift, 4 + 26 * toss);
        var spade = Turned(Mathf.Lerp(62, 12, lift), 6 + 52 * toss, 70 * toss);
        var spadeAt = new Vector3(-0.08f + 0.04f * lift, -0.02f - 0.05f * push, 0.2f + 0.06f * push);
        // The hands hold the shaft, which is placed in the rig, while they are told where to go from the chest.
        var inChest = chest.Inverse() * spade;
        return Treating with
        {
            HipsAt = new(0, 0.5f - 0.04f * push + 0.05f * lift, -0.05f),
            Chest = chest,
            Head = Turned(40 - 14 * lift, 30 * toss),
            Tool = Tool.Spade,
            ToolAt = spadeAt,
            ToolTurn = spade,
            RightHandFree = new(spadeAt + inChest * new Vector3(-0.05f, 0.04f, -0.02f), inChest * new Vector3(0.8f, -0.3f, 0.5f), inChest * new Vector3(0, 0.4f, 1)),
            LeftHandFree = new(spadeAt + inChest * new Vector3(0.06f, -0.03f, 0.34f), inChest * new Vector3(-0.8f, 0.4f, 0.4f), inChest * new Vector3(0, 0.3f, 1)),
        };
    }

    /// <summary>One moment of hammering at a wall in front of him, the weapon on his back.</summary>
    public static BodyPose Hammering(float phase, bool isKneeling)
    {
        phase = Mathf.PosMod(phase, 1);
        // Slowly up, quickly down, and a short rest on the nail.
        var raised = phase < 0.55f ? Mathf.SmoothStep(0, 0.55f, phase) : 1 - Mathf.Pow(Mathf.Clamp((phase - 0.55f) / 0.17f, 0, 1), 2);
        var chest = Turned(isKneeling ? 16 : 10, 14 - 20 * raised);
        var wrist = new Vector3(-0.15f, 0.02f + 0.27f * raised, 0.42f - 0.24f * raised);
        var hammer = Turned(-12 - 96 * raised, 6);
        var inChest = chest.Inverse() * hammer;
        var stance = isKneeling ? KneelingAim : Ready;
        return stance with
        {
            Chest = chest,
            Head = Turned(isKneeling ? 10 : 4),
            WeaponAt = Treating.WeaponAt,
            Weapon = chest * Treating.Chest.Inverse() * Treating.Weapon,
            Tool = Tool.Hammer,
            ToolAt = wrist + inChest * new Vector3(0.045f, -0.06f, 0.04f),
            ToolTurn = hammer,
            RightHandFree = new(wrist, inChest * new Vector3(0.5f, -0.75f, 0.45f), inChest * new Vector3(0, 0.3f, 1)),
            LeftHandFree = new(new(0.13f, 0.02f, 0.44f), new(-0.35f, 0.5f, 0.8f), new(-0.8f, 0.5f, 0)),
            RightElbow = new(-0.9f, -0.4f, -0.3f),
        };
    }

    /// <summary>
    /// One moment of starting a drone on one knee: he looks it over in his hands, lifts it above his head and lets go at the end.
    /// </summary>
    public static BodyPose Launching(float share)
    {
        var raised = Mathf.SmoothStep(0.6f, 0.88f, share);
        var tilt = Mathf.Sin(share * 11) * (1 - Mathf.SmoothStep(0.45f, 0.6f, share));
        var chest = Turned(16 - 14 * raised, -6 - 8 * raised);
        var drone = Turned(-14 * (1 - raised) + 7 * tilt, 0, 9 * tilt);
        var inChest = chest.Inverse() * drone;
        var at = new Vector3(-0.02f, -0.1f, 0.44f).Lerp(new Vector3(-0.17f, 0.6f, 0.26f), raised);
        return Unarmed(chest) with
        {
            Head = Turned(30 - 52 * raised, -4),
            Tool = Tool.Drone,
            ToolAt = at,
            ToolTurn = drone,
            RightHandFree = new(at + new Vector3(-0.13f, -0.07f, -0.1f).Lerp(new Vector3(-0.01f, -0.17f, -0.05f), raised),
                (inChest * new Vector3(0.4f, 0.1f, 1)).Lerp(new Vector3(0.05f, 1, 0.35f), raised), new(-0.4f, 0.8f, 0)),
            LeftHandFree = new((at + new Vector3(0.13f, -0.07f, -0.1f)).Lerp(new Vector3(0.14f, -0.26f, 0.34f), raised),
                new Vector3(-0.4f, 0.1f, 1).Lerp(new Vector3(-0.2f, -0.35f, 1), raised), new(0.4f, 0.8f, 0)),
        };
    }

    /// <summary>One moment of flying a drone: on one knee, bent over the screen in his hands.</summary>
    public static BodyPose Steering(float phase)
    {
        var sway = Mathf.Sin(phase * Mathf.Tau);
        var chest = Turned(20, -6 + 2 * sway);
        var board = Turned(-34 + 2 * sway, 0, 5 * Mathf.Sin(phase * Mathf.Tau * 1.7f));
        var inChest = chest.Inverse() * board;
        Vector3 at = new(0, -0.1f, 0.34f);
        return Unarmed(chest) with
        {
            Head = Turned(36, 3 * sway),
            Tool = Tool.Controller,
            ToolAt = at,
            ToolTurn = board,
            RightHandFree = new(at + inChest * new Vector3(-0.135f, -0.03f, -0.12f), inChest * new Vector3(0.15f, 0.05f, 1), inChest * new Vector3(0.5f, 1, 0.2f)),
            LeftHandFree = new(at + inChest * new Vector3(0.135f, -0.03f, -0.12f), inChest * new Vector3(-0.15f, 0.05f, 1), inChest * new Vector3(-0.5f, 1, 0.2f)),
        };
    }

    /// <summary>The same flat on the ground: the antenna lies where otherwise the weapon would.</summary>
    public static BodyPose JammingProne(float phase)
    {
        var sweep = 6 * Mathf.Sin(phase * Mathf.Tau);
        var chest = ProneAim.Chest;
        var antenna = Turned(-20, sweep);
        var inChest = chest.Inverse() * antenna;
        var at = ProneAim.WeaponAt + chest.Inverse() * new Vector3(0, 0.03f, 0);
        return ProneAim with
        {
            Head = Turned(-6, sweep),
            WeaponAt = Treating.WeaponAt,
            Weapon = chest * Treating.Chest.Inverse() * Treating.Weapon,
            Tool = Tool.Antenna,
            ToolAt = at,
            ToolTurn = antenna,
            RightHandFree = new(at + inChest * new Vector3(-0.03f, -0.045f, -0.1f), inChest * new Vector3(0.22f, -0.3f, 0.9f), inChest * new Vector3(0.2f, 1, 0.2f)),
            LeftHandFree = new(at + inChest * new Vector3(0.055f, -0.01f, 0.04f), inChest * new Vector3(-0.5f, 0.1f, 0.85f), inChest * new Vector3(0.35f, 0.9f, 0.1f)),
        };
    }

    /// <summary>One moment of jamming on one knee: he points an antenna at the sky and slowly sweeps it.</summary>
    public static BodyPose Jamming(float phase)
    {
        var sweep = 9 * Mathf.Sin(phase * Mathf.Tau);
        var chest = Turned(4, -26 + sweep);
        var antenna = Turned(-36, sweep);
        var inChest = chest.Inverse() * antenna;
        Vector3 at = new(-0.1f, 0.05f, 0.3f);
        return Unarmed(chest) with
        {
            Head = Turned(-14, sweep),
            Tool = Tool.Antenna,
            ToolAt = at,
            ToolTurn = antenna,
            RightHandFree = new(at + inChest * new Vector3(-0.03f, -0.045f, -0.1f), inChest * new Vector3(0.22f, -0.3f, 0.9f), inChest * new Vector3(0.2f, 1, 0.2f)),
            LeftHandFree = new(at + inChest * new Vector3(0.055f, -0.01f, 0.04f), inChest * new Vector3(-0.5f, 0.1f, 0.85f), inChest * new Vector3(0.35f, 0.9f, 0.1f)),
        };
    }

    /// <summary>How the launcher hangs on his back, seen from the chest: outside of the backpack, the rocket over his right shoulder.</summary>
    public static readonly Transform3D SlungLauncher = new(new Basis(Vector3.Forward, new Vector3(-0.86f, -0.51f, 0), new Vector3(-0.51f, 0.86f, 0)).Orthonormalized(), new Vector3(0.063f, 0.198f, -0.46f));

    private static readonly HandHold LauncherGrip = new(new(-0.03f, -0.045f, -0.1f), new(0.22f, -0.3f, 0.9f), new(0.2f, 1, 0.2f));
    private static readonly HandHold LauncherFront = new(new(0.045f, -0.05f, 0.14f), new(-0.4f, 0.1f, 0.9f), new(0.35f, 0.9f, 0.1f));
    private static readonly HandHold LauncherTube = new(new(-0.06f, 0.02f, 0.26f), new(0.6f, 0.5f, 0.6f), new(-0.2f, 0.2f, 1));
    private static readonly HandHold AtKnee = new(new(0.14f, -0.24f, 0.36f), new(-0.2f, -0.5f, 1), new(-0.7f, 0.6f, 0));

    /// <summary>The launcher on the right shoulder, the eye at its sight.</summary>
    public static BodyPose AimingRocket(in BodyPose stance) => WithLauncher(stance, Turned(6, -20), Turned(4, -3, 9),
        new(-0.2f, 0.15f, 0.12f), Quaternion.Identity, LauncherGrip, LauncherFront) with { Rocket = Vector3.Zero };

    /// <summary>One moment of taking the launcher from the back over the right shoulder, until he aims with it.</summary>
    public static BodyPose Shouldering(in BodyPose stance, float share)
    {
        var swung = Mathf.SmoothStep(0.12f, 0.9f, share);
        var aim = AimingRocket(stance);
        var chest = Turned(14, -24).Slerp(aim.Chest, swung);
        var at = SlungLauncher.Origin.Lerp(aim.ToolAt, swung) + new Vector3(-0.14f, 0.24f, 0) * Mathf.Sin(swung * Mathf.Pi);
        var turn = (chest * SlungLauncher.Basis.GetRotationQuaternion()).Slerp(aim.ToolTurn, swung);
        var pose = WithLauncher(stance, chest, Turned(12, -4).Slerp(aim.Head, swung), at, turn,
            Blend(LauncherTube, LauncherGrip, Mathf.SmoothStep(0.55f, 0.85f, share))!.Value, LauncherFront);
        return pose with { LeftHandFree = Blend(AtKnee, pose.LeftHandFree, Mathf.SmoothStep(0.5f, 0.85f, share)), Rocket = Vector3.Zero };
    }

    /// <summary>One moment of pushing a new rocket into the launcher, which lies across his lap. Before the first and after the last he only holds it.</summary>
    public static BodyPose LoadingRocket(in BodyPose stance, float share) =>
        LoadingRocket(stance, Turned(20, -14), Turned(34, 8), new(-0.12f, -0.2f, 0.1f), Turned(-34, 22), share);

    /// <summary>The same flat on the ground, with the launcher in front of him.</summary>
    public static BodyPose LoadingRocketProne(float share) => LoadingRocket(ProneAim, ProneAim.Chest, Turned(14, 14),
        ProneAim.WeaponAt + ProneAim.Chest.Inverse() * new Vector3(-0.17f, -0.12f, -0.2f), Turned(-5, 40, -50), share);

    private static BodyPose LoadingRocket(in BodyPose stance, Quaternion chest, Quaternion head, Vector3 at, Quaternion turn, float share)
    {
        var inChest = chest.Inverse() * turn;
        Vector3 pouch = new(0.27f, -0.2f, 0.02f);
        var ahead = new Vector3(0, 0, 0.13f);
        var inPouch = inChest.Inverse() * (pouch - at) - WeaponModel.RocketAt - ahead;
        Vector3? rocket = share switch
        {
            < 0.25f => null,
            < 0.62f => inPouch.Lerp(ahead, Mathf.SmoothStep(0.28f, 0.6f, share)),
            _ => ahead.Lerp(Vector3.Zero, Mathf.SmoothStep(0.64f, 0.78f, share)),
        };
        var warhead = new HandHold(WeaponModel.RocketAt + (rocket ?? inPouch) + new Vector3(0.06f, -0.04f, -0.02f), new(-0.35f, 0.2f, 0.9f), new(0.3f, 0.9f, 0.1f));
        var hand = share < 0.25f ? Blend(LauncherFront, warhead, Mathf.SmoothStep(0, 0.22f, share)) : Blend(warhead, LauncherFront, Mathf.SmoothStep(0.82f, 1, share));
        return WithLauncher(stance, chest, head, at, turn, LauncherGrip, hand!.Value) with { Rocket = rocket };
    }

    /// <summary>The launcher in his hands, which hold it as seen from the launcher, and the weapon on his back.</summary>
    private static BodyPose WithLauncher(in BodyPose stance, Quaternion chest, Quaternion head, Vector3 at, Quaternion turn, HandHold right, HandHold left)
    {
        var inChest = chest.Inverse() * turn;
        return stance with
        {
            Chest = chest,
            Head = head,
            WeaponAt = OnBack,
            Weapon = chest * SlungAcross,
            Tool = Tool.Launcher,
            ToolAt = at,
            ToolTurn = turn,
            RightHandFree = Held(right),
            LeftHandFree = Held(left),
            LeftElbow = new(0.45f, -1, 0.1f),
            RightElbow = new(-0.8f, -0.8f, -0.1f),
        };

        HandHold Held(HandHold hold) => new(at + inChest * hold.Wrist, inChest * hold.Fingers, inChest * hold.Thumb);
    }

    /// <summary>How the folded mortar hangs on his back, seen from the chest.</summary>
    public static readonly Transform3D SlungMortar = new(SlungLauncher.Basis, new Vector3(0.2f, -0.215f, -0.5f));

    /// <summary>From this moment of setting it up on, the mortar is on the ground.</summary>
    public const float MortarStands = 0.34f;

    /// <summary>Where the mortar stands in front of him, seen from his feet.</summary>
    private static readonly Transform3D StandingMortar = new(new Basis(Turned(-72)), new Vector3(-0.11f, 0.04f, 0.43f));

    private static BodyPose AtMortar => KneelingAim with
    {
        Hips = Turned(12, -8),
        Chest = Turned(26, -8),
        Head = Turned(30, -4),
        WeaponAt = OnBack,
        Weapon = Turned(26, -8) * SlungAcross,
        LeftElbow = new(0.8f, -0.7f, -0.1f),
        RightElbow = new(-0.8f, -0.7f, -0.1f),
        Tool = Tool.Mortar,
        ToolTurn = Quaternion.Identity,
        ToolGround = StandingMortar,
    };

    private static readonly HandHold TubeRight = new(new(-0.07f, 0.06f, 0.56f), new(0.5f, -0.75f, 0.2f), new(0.3f, 0.2f, 1), 1, true);
    private static readonly HandHold TubeLeft = new(new(0.07f, 0.06f, 0.42f), new(-0.5f, -0.75f, 0.2f), new(-0.3f, 0.2f, 1), 1, true);

    /// <summary>A hand somewhere near the standing mortar, seen from his feet.</summary>
    private static HandHold Near(Vector3 wrist, Vector3 fingers, Vector3 thumb)
    {
        var back = StandingMortar.AffineInverse();
        return new HandHold(back * wrist, back.Basis * fingers, back.Basis * thumb, 1, true);
    }

    /// <summary>One moment of setting up a mortar: from the back to the ground, pressed down, the legs out, then he looks through the sight and turns the wheel.</summary>
    public static BodyPose SettingUpMortar(float share)
    {
        var swung = Mathf.SmoothStep(0.05f, MortarStands - 0.03f, share);
        var pressed = Mathf.SmoothStep(MortarStands, 0.4f, share) * (1 - Mathf.SmoothStep(0.46f, 0.54f, share));
        var aims = Mathf.SmoothStep(0.64f, 0.74f, share);
        var turning = Mathf.Sin(share * 60) * aims * (1 - Mathf.SmoothStep(0.94f, 1, share));
        var chest = Turned(8, -14).Slerp(AtMortar.Chest * Turned(9 * pressed + 5 * aims), swung);
        var wheel = new HandHold(new(0.1f, 0.07f, 0.5f + 0.015f * turning), new Vector3(-0.6f, -0.6f, 0.4f * turning), new(-0.3f, 0.2f, 1), 1, true);
        var knee = Near(new(0.2f, 0.62f, 0.3f), new(0, -0.5f, 1), new(-1, 0.2f, 0));
        return AtMortar with
        {
            Chest = chest,
            Weapon = chest * SlungAcross,
            Head = Turned(10, -4).Slerp(AtMortar.Head * Turned(4 * pressed + 6 * aims, 0, 7 * aims), swung),
            ToolAt = SlungMortar.Origin + new Vector3(-0.14f, 0.34f, 0) * Mathf.Sin(swung * Mathf.Pi),
            ToolTurn = chest * SlungMortar.Basis.GetRotationQuaternion(),
            ToolStands = swung,
            ToolLegs = Mathf.SmoothStep(0.46f, 0.6f, share),
            RightHandFree = TubeRight,
            LeftHandFree = share < 0.5f ? Blend(knee, TubeLeft, Mathf.SmoothStep(0.2f, MortarStands, share)) : Blend(TubeLeft, wheel, aims),
        };
    }

    /// <summary>One moment between two bombs: he lets one go into the tube, holds his ears, takes the next from the bag at his hip and holds it over the muzzle.</summary>
    public static BodyPose DroppingBombs(float share)
    {
        var ducks = Mathf.SmoothStep(0.03f, 0.1f, share) * (1 - Mathf.SmoothStep(0.26f, 0.36f, share));
        var reaches = Mathf.SmoothStep(0.3f, 0.42f, share) * (1 - Mathf.SmoothStep(0.5f, 0.64f, share));
        var chest = AtMortar.Chest * Turned(12 * ducks - 4 * reaches, -10 * reaches);
        var above = new Vector3(0, 0, 0.05f);
        var bag = StandingMortar.AffineInverse() * new Vector3(-0.32f, 0.42f, 0.1f) - WeaponModel.MuzzleAt;
        Vector3? bomb = share switch
        {
            < 0.06f => above.Lerp(new(0, 0, -0.3f), share / 0.06f * share / 0.06f),
            < 0.46f => null,
            _ => bag.Lerp(above + new Vector3(0, 0.05f, 0.06f), Mathf.SmoothStep(0.48f, 0.74f, share)).Lerp(above, Mathf.SmoothStep(0.74f, 0.86f, share)),
        };
        var over = HandAt(above);
        var ear = Near(new(-0.18f, 0.94f, 0.22f), new(0.2f, 1, 0.1f), new(0, 0.1f, 1));
        var otherEar = Near(new(0.1f, 0.94f, 0.24f), new(-0.2f, 1, 0.1f), new(0, 0.1f, 1));
        var hand = share switch
        {
            < 0.28f => Blend(over, ear, Mathf.SmoothStep(0.05f, 0.13f, share)),
            < 0.46f => Blend(ear, HandAt(bag), Mathf.SmoothStep(0.29f, 0.43f, share)),
            _ => HandAt(bomb!.Value),
        };
        return AtMortar with
        {
            Chest = chest,
            Weapon = chest * SlungAcross,
            Head = AtMortar.Head * Turned(14 * ducks, -30 * reaches),
            ToolStands = 1,
            ToolLegs = 1,
            Rocket = bomb,
            RightHandFree = hand,
            LeftHandFree = Blend(TubeLeft, otherEar, Mathf.SmoothStep(0.05f, 0.13f, share) * (1 - Mathf.SmoothStep(0.28f, 0.4f, share))),
        };

        static HandHold HandAt(Vector3 bomb) => new(WeaponModel.MuzzleAt + bomb + new Vector3(-0.05f, 0.09f, 0.08f), new(0.35f, -0.9f, 0.1f), new(0.4f, 0, 0.9f), 1, true);
    }

    /// <summary>On one knee with both hands free, the weapon on his back.</summary>
    private static BodyPose Unarmed(Quaternion chest) => KneelingAim with
    {
        Hips = Turned(4, -10),
        Chest = chest,
        WeaponAt = Treating.WeaponAt,
        Weapon = chest * Treating.Chest.Inverse() * Treating.Weapon,
        LeftElbow = new(0.8f, -0.8f, -0.1f),
        RightElbow = new(-0.8f, -0.8f, -0.1f),
    };

    /// <summary>Waiting beside a door, close to the wall, the muzzle up so that it is out of the way of the others.</summary>
    public static BodyPose AtDoor(bool isKneeling)
    {
        var stance = isKneeling ? KneelingAim : Ready;
        return stance with
        {
            HipsAt = stance.HipsAt - new Vector3(0, isKneeling ? 0 : 0.05f, 0),
            Chest = Turned(8, -14),
            Head = Turned(6, 12),
            WeaponAt = new(-0.08f, -0.1f, 0.24f),
            Weapon = Turned(-58, 16, -8),
        };
    }

    /// <summary>One moment of building with sandbags: he takes one from beside him, sets it on the wall and beats it firm.</summary>
    public static BodyPose Stacking(float phase)
    {
        phase = Mathf.PosMod(phase, 1);
        var aside = 1 - Mathf.SmoothStep(0.22f, 0.46f, phase) + Mathf.SmoothStep(0.9f, 1, phase);
        var raised = Mathf.SmoothStep(0.14f, 0.32f, phase) * (1 - Mathf.SmoothStep(0.46f, 0.6f, phase));
        var beat = phase is > 0.68f and < 0.9f ? Mathf.Abs(Mathf.Sin((phase - 0.68f) / 0.22f * Mathf.Tau)) : 0;
        var sackAt = new Vector3(-0.2f * aside, -0.36f + 0.2f * raised, 0.44f - 0.1f * aside);
        var apart = Mathf.Lerp(0.24f, 0.13f, Mathf.SmoothStep(0.6f, 0.68f, phase) * (1 - Mathf.SmoothStep(0.9f, 1, phase)));
        var chest = Turned(46 - 22 * raised, -44 * aside);
        return Treating with
        {
            HipsAt = new(0, 0.5f + 0.05f * raised, -0.05f),
            Chest = chest,
            Head = Turned(40 - 12 * raised, -40 * aside),
            Tool = phase is > 0.1f and < 0.64f ? Tool.Sandbag : Tool.None,
            ToolAt = sackAt,
            ToolTurn = Turned(0, -44 * aside),
            LeftHandFree = new(sackAt + new Vector3(apart, 0.03f + 0.13f * beat, -0.06f), new(-0.5f, -0.45f, 0.75f), new(0, 0.8f, 0.6f)),
            RightHandFree = new(sackAt + new Vector3(-apart, 0.03f + 0.13f * beat, -0.06f), new(0.5f, -0.45f, 0.75f), new(0, 0.8f, 0.6f)),
        };
    }

    /// <summary>
    /// One moment of changing the magazine, from 0 to 1. The weapon stays up, the left hand takes the
    /// old one out, fetches a new one from the pouch and works the bolt.
    /// </summary>
    public static BodyPose Reloading(in BodyPose stance, float share, bool isProne)
    {
        var tilt = Mathf.SmoothStep(0, 0.12f, share) * (1 - Mathf.SmoothStep(0.88f, 1, share));
        var weapon = stance.Weapon.Slerp(isProne ? Turned(-6, 6, -38) : Turned(-20, 14, -24), tilt);
        var weaponAt = stance.WeaponAt.Lerp(isProne ? new Vector3(-0.1f, 0.38f, 0.2f) : new Vector3(-0.07f, -0.04f, 0.36f), tilt);
        var inChest = stance.Chest.Inverse() * weapon;
        var well = new HandHold(weaponAt + inChest * new Vector3(0.05f, -0.2f, 0.06f), inChest * new Vector3(-0.5f, 0.6f, 0.6f), inChest * new Vector3(0.2f, 0.7f, 0.6f));
        var below = well with { Wrist = well.Wrist + inChest * new Vector3(0.05f, -0.13f, 0.02f) };
        var pouch = isProne
            ? new HandHold(new(0.26f, -0.02f, 0.06f), new(-0.7f, -0.6f, 0.1f), new(0, 0.3f, 1))
            : new HandHold(new(0.2f, -0.3f, 0.14f), new(-0.6f, -0.7f, 0.1f), new(0, 0.3f, 1));
        var bolt = new HandHold(weaponAt + inChest * new Vector3(0.08f, 0.08f, 0.04f), inChest * new Vector3(-0.8f, 0, 0.5f), inChest * new Vector3(0, 0.4f, -1));
        var drawn = bolt with { Wrist = bolt.Wrist + inChest * new Vector3(0.01f, 0, -0.1f) };
        var hand = share switch
        {
            < 0.12f => well with { Share = Mathf.SmoothStep(0, 0.12f, share) },
            < 0.22f => Way(well, below, 0.13f, 0.22f),
            < 0.4f => Way(below, pouch, 0.22f, 0.36f),
            < 0.62f => Way(pouch, below, 0.44f, 0.62f),
            < 0.7f => Way(below, well, 0.62f, 0.69f),
            < 0.8f => Way(well, bolt, 0.72f, 0.8f),
            < 0.85f => Way(bolt, drawn, 0.8f, 0.85f),
            _ => drawn with { Share = 1 - Mathf.SmoothStep(0.87f, 0.98f, share) },
        };
        return stance with
        {
            Weapon = weapon,
            WeaponAt = weaponAt,
            Head = stance.Head.Slerp(stance.Head * Turned(14, 8), tilt),
            LeftHandFree = hand,
            LeftElbow = new(0.7f, -0.9f, -0.1f),
            HasMagazineInHand = share is > 0.14f and < 0.69f,
        };

        HandHold Way(HandHold from, HandHold to, float start, float end) => Blend(from, to, Mathf.SmoothStep(start, end, share))!.Value;
    }

    /// <summary>Halfway to the ground after a leap, the body stretched out.</summary>
    public static BodyPose Diving => ProneAim with
    {
        HipsAt = new(0.02f, 0.56f, -0.2f),
        Hips = Turned(62, -6),
        Chest = Turned(66, -8),
        Head = Turned(24),
        LeftFoot = new(0.16f, 0.42f, -0.98f),
        RightFoot = new(-0.16f, 0.14f, -0.86f),
        LeftKnee = new(0.3f, -1, 0.2f),
        RightKnee = new(-0.3f, -1, 0.2f),
        WeaponAt = new(-0.1f, 0.12f, 0.42f),
        Weapon = Turned(6, 30, 20),
    };

    /// <summary>The knees give way under a man who has been hit. He drops the weapon.</summary>
    public static BodyPose Buckling(bool isBackwards) => Ready with
    {
        HipsAt = new(isBackwards ? 0.05f : -0.04f, 0.44f, isBackwards ? -0.2f : 0.08f),
        Hips = isBackwards ? Turned(-22, 10, 6) : Turned(30, -14, 8),
        Chest = isBackwards ? Turned(-30, 22, 10) : Turned(56, -22, 12),
        Head = isBackwards ? Turned(-42, 10, 14) : Turned(78, -10, 16),
        LeftFoot = new(0.16f, Ankle, 0.12f),
        RightFoot = new(-0.18f, 0.13f, -0.36f),
        RightFootTurn = Turned(54, -14),
        LeftKnee = new(0.35f, 0.4f, 1),
        RightKnee = new(-0.4f, -0.3f, 1),
        WeaponAt = new(-0.36f, -0.28f, 0.28f),
        Weapon = Turned(34, 20, 60),
        LeftHandFree = new(isBackwards ? new(0.5f, 0.1f, 0.12f) : new(0.12f, -0.1f, 0.22f), isBackwards ? new(0.8f, 0.6f, 0.2f) : new(-0.9f, -0.2f, -0.2f), new(0, 0.6f, 0.8f)),
        RightHandFree = new(new(-0.34f, -0.26f, 0.2f), new(-0.2f, -0.8f, 0.5f), new(0.6f, 0.2f, 0.6f)),
    };

    /// <summary>One moment of getting over a wall, from 0 to 1: a hand on its top and one leg after the other.</summary>
    public static BodyPose Vaulting(float share)
    {
        var over = Mathf.Sin(Mathf.Clamp(share, 0, 1) * Mathf.Pi);
        return Ready with
        {
            HipsAt = new(-0.03f, 0.5f + 0.08f * over, Mathf.Lerp(-0.12f, 0.1f, share)),
            Hips = Turned(26, -18, -10),
            Chest = Turned(42, -14, -8),
            Head = Turned(14),
            LeftFoot = new(0.17f, Mathf.Lerp(0, 0.12f, over) + Ankle, Mathf.Lerp(-0.55f, 0.24f, Mathf.SmoothStep(0.35f, 1, share))),
            RightFoot = new(-0.2f, Mathf.Lerp(0, 0.2f, over) + Ankle, Mathf.Lerp(-0.3f, 0.5f, Mathf.SmoothStep(0, 0.6f, share))),
            LeftFootTurn = Turned(30 * (1 - share), 10),
            LeftKnee = new(0.7f, 0.5f, 1),
            RightKnee = new(-0.5f, 0.6f, 1),
            WeaponAt = new(-0.14f, -0.1f, 0.26f),
            Weapon = Turned(10, 34, 20),
            LeftHandFree = new(new(0.24f, -0.44f, 0.2f), new(0.1f, -0.5f, 0.9f), new(-1, 0, 0)),
            LeftElbow = new(1, 0.2f, -0.4f),
        };
    }
    /// <summary>One moment of throwing on one knee: the right arm swings from behind the head to the front.</summary>
    public static BodyPose Throwing(float share)
    {
        var swing = Mathf.SmoothStep(0.45f, 0.75f, share);
        var behind = new Vector3(-0.42f, 0.2f, -0.28f);
        var ahead = new Vector3(-0.2f, 0.2f, 0.5f);
        return (KneelingAim with
        {
            Chest = Turned(Mathf.Lerp(-6, 30, swing), Mathf.Lerp(-44, 14, swing)),
            Head = Turned(4),
            WeaponAt = new(0.12f, -0.24f, 0.24f),
            Weapon = Turned(50, 20),
            LeftElbow = new(0.8f, -0.8f, -0.2f),
            RightHandFree = new(behind.Lerp(ahead, swing) + Vector3.Up * 0.3f * Mathf.Sin(swing * Mathf.Pi), new(0, 1, swing - 0.4f), new(1, 0, 0)),
            RightElbow = new(-1, 0.2f, 0.2f - swing),
        }).WithGrenade(share);
    }

    /// <summary>Where a slung weapon hangs, outside of the backpack.</summary>
    private static readonly Vector3 OnBack = new(-0.05f, 0.02f, -0.42f);
    private static readonly Quaternion SlungAcross = Turned(0, 0, 24) * Turned(90, 0, 90);

    /// <summary>The same with a slung weapon so much farther out, for a man who has more than his backpack to carry.</summary>
    public BodyPose OverGear(float depth) => WeaponAt.Z > OnBack.Z + 0.01f ? this : this with { WeaponAt = WeaponAt + Vector3.Forward * depth };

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

    /// <summary>On a bench in a vehicle, the weapon upright between the knees. Each man holds himself a little differently.</summary>
    public static BodyPose Sitting(int number)
    {
        var sway = Mathf.Sin(number * 2.4f);
        return Ready with
        {
            HipsAt = new(0, 0.5f, -0.02f),
            Hips = Turned(-8),
            Chest = Turned(9 + 4 * sway, 4 * sway),
            Head = Turned(10 + 8 * sway, -22 * sway),
            LeftFoot = new(0.13f, Ankle, 0.36f + 0.05f * sway),
            RightFoot = new(-0.13f, Ankle, 0.36f - 0.05f * sway),
            LeftFootTurn = Turned(0, 10),
            RightFootTurn = Turned(0, -10),
            LeftKnee = new(0.12f, 0.8f, 1),
            RightKnee = new(-0.12f, 0.8f, 1),
            WeaponAt = new(-0.02f, -0.24f, 0.32f),
            Weapon = Turned(-78, 6 * sway),
            LeftElbow = new(0.7f, -1, 0),
            RightElbow = new(-0.7f, -1, 0),
        };
    }

    /// <summary>One moment of carrying a stretcher, a handle in each hand and the weapon on the back.</summary>
    public static BodyPose Carrying(float phase) => Moving(phase, isRunning: false, crouch: 0.03f) with
    {
        Hips = Turned(4),
        Chest = Turned(8),
        WeaponAt = OnBack,
        Weapon = Turned(8) * SlungAcross,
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

    /// <summary>One moment of going through a house: short steps, the weapon in the shoulder, looking into the corners.</summary>
    public static BodyPose Clearing(float phase, float glance)
    {
        var walk = Moving(phase, isRunning: false, crouch: 0.1f);
        var swing = Mathf.Sin(phase * Mathf.Tau);
        var turn = Turned(0, 14 * glance);
        return walk with
        {
            Hips = Aim.Hips.Slerp(walk.Hips, 0.5f),
            Chest = turn * Aim.Chest * Turned(6, 0, 1.5f * swing),
            Head = turn * Aim.Head,
            WeaponAt = Aim.WeaponAt + new Vector3(0, -0.01f + 0.006f * swing, 0),
            Weapon = turn * Aim.Weapon * Turned(3),
        };
    }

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

    /// <summary>He has something to work with, or at least his hands are placed as if he had.</summary>
    private bool HasPlace => Tool != Tool.None || ToolStands > 0;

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
        LeftHandFree = Blend(a.LeftHandFree, b.LeftHandFree, share),
        RightHandFree = Blend(a.RightHandFree, b.RightHandFree, share),
        HasMagazineInHand = share < 0.5f ? a.HasMagazineInHand : b.HasMagazineInHand,
        Tool = share < 0.5f ? a.Tool : b.Tool,
        ToolAt = !a.HasPlace ? b.ToolAt : !b.HasPlace ? a.ToolAt : a.ToolAt.Lerp(b.ToolAt, share),
        ToolStands = !a.HasPlace ? b.ToolStands : !b.HasPlace ? a.ToolStands : Mathf.Lerp(a.ToolStands, b.ToolStands, share),
        ToolGround = a.ToolStands > 0 && (share < 0.5f || b.ToolStands == 0) ? a.ToolGround : b.ToolGround,
        CoverOpen = Mathf.Lerp(a.CoverOpen, b.CoverOpen, share),
        ToolSpan = a.Tool != Tool.WireCoil ? b.ToolSpan : b.Tool != Tool.WireCoil ? a.ToolSpan : Mathf.Lerp(a.ToolSpan, b.ToolSpan, share),
        ToolLegs = Mathf.Lerp(a.Tool == Tool.None ? b.ToolLegs : a.ToolLegs, b.Tool == Tool.None ? a.ToolLegs : b.ToolLegs, share),
        Rocket = a.Rocket is { } old && b.Rocket is { } next ? old.Lerp(next, share) : share < 0.5f ? a.Rocket : b.Rocket,
        ToolTurn = !a.HasPlace ? b.ToolTurn : !b.HasPlace ? a.ToolTurn : a.ToolTurn.Slerp(b.ToolTurn, share),
    };

    private static HandHold? Blend(HandHold? a, HandHold? b, float share) => (a, b) switch
    {
        ({ } old, { } next) => new HandHold(old.Wrist.Lerp(next.Wrist, share), old.Fingers.Lerp(next.Fingers, share), old.Thumb.Lerp(next.Thumb, share), Mathf.Lerp(old.Share, next.Share, share), share < 0.5f ? old.IsOnTool : next.IsOnTool),
        ({ } old, null) => old with { Share = old.Share * (1 - share) },
        (null, { } next) => next with { Share = next.Share * share },
        _ => null,
    };
}
