using Godot;

namespace Bounding.Game;

/// <summary>What a man does at full speed: he runs, gets over a wall, aims, feels the kick of his weapon and falls.</summary>
public readonly partial record struct BodyPose
{
    /// <summary>Where the butt rests, seen from the chest. Around it the weapon is raised and lowered.</summary>
    private static readonly Vector3 Shoulder = new(-0.14f, 0.1f, 0.1f);

    /// <summary>The metres that the ready-made run covers in one cycle.</summary>
    private const float ChargeStride = 3.36f;

    /// <summary>One moment of running, with a phase like in <see cref="Moving"/>. The legs and the body come from the ready-made run, the weapon stays across the chest.</summary>
    public static BodyPose Running(float phase, float crouch)
    {
        phase = Mathf.PosMod(phase, 1);
        var run = Moves.Charge.At(phase);
        var carried = Moving(phase, isRunning: true, crouch);
        var shorter = Stride(isRunning: true) / ChargeStride;
        var lean = Turned(crouch * 45);
        return carried with
        {
            HipsAt = run.HipsAt with { Y = run.HipsAt.Y - crouch, Z = run.HipsAt.Z * shorter - crouch * 0.3f },
            Hips = lean * run.Hips,
            Chest = lean * run.Chest,
            Head = run.Head,
            LeftFoot = Foot(run.LeftFoot),
            RightFoot = Foot(run.RightFoot),
            LeftFootTurn = run.LeftFootTurn,
            RightFootTurn = run.RightFootTurn,
            LeftKnee = run.LeftKnee,
            RightKnee = run.RightKnee,
        };

        Vector3 Foot(Vector3 at) => at with { Z = at.Z * shorter };
    }

    /// <summary>From where he begins to climb until he runs on again he covers so many metres, half of them before the middle of the wall.</summary>
    public const float VaultLength = 1.8f;

    /// <summary>
    /// One moment of getting over a wall, from 0 where he comes to it to 1 where he has left it. He puts his left hand on the top,
    /// swings the right leg over beside it and pulls the left one after. All heights are above the ground.
    /// </summary>
    public static BodyPose Vaulting(float share, float height = 1)
    {
        // The middle of the wall comes towards him and stays behind.
        var wall = (0.5f - share) * VaultLength;
        var over = Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.Clamp(share, 0, 1) * Mathf.Pi)), 0.8f);
        var hips = Mathf.Lerp(0.86f, Mathf.Max(0.95f, height + 0.16f), over);
        var lean = Mathf.SmoothStep(0, 0.35f, share) * (1 - Mathf.SmoothStep(0.65f, 1, share));
        var chest = Turned(18 + 26 * lean, -14 - 10 * lean, -20 * lean);
        // The right leg is over when the left one leaves the ground.
        var right = Mathf.SmoothStep(0.05f, 0.62f, share);
        var left = Mathf.SmoothStep(0.36f, 0.95f, share);
        var leads = Mathf.Sin(right * Mathf.Pi);
        var follows = Mathf.Sin(left * Mathf.Pi);
        var hold = Mathf.SmoothStep(0, 0.12f, share) * (1 - Mathf.SmoothStep(0.62f, 0.8f, share));
        return Ready with
        {
            HipsAt = new(-0.06f * lean, hips, Mathf.Lerp(-0.05f, 0.05f, share)),
            Hips = Turned(10 + 14 * lean, -18 * lean, -16 * lean),
            Chest = chest,
            Head = Turned(16, -4),
            LeftFoot = new(0.12f - 0.24f * follows, Ankle + (height + 0.04f) * follows, Mathf.Lerp(0.18f - 0.75f * share, 0.3f, left)),
            RightFoot = new(-0.16f - 0.24f * leads, Ankle + (height + 0.1f) * leads, Mathf.Lerp(-0.3f, 0.42f - 0.35f * Mathf.SmoothStep(0.62f, 1, share), right)),
            LeftFootTurn = Turned(46 * follows, 8),
            RightFootTurn = Turned(34 * leads, -24 * leads),
            LeftKnee = new(0.5f * follows, 0.7f * follows, 1),
            RightKnee = new(-0.7f * leads, 0.7f * leads, 1),
            WeaponAt = new(-0.15f, -0.12f, 0.27f),
            Weapon = Turned(-24, 14, -10),
            LeftHandFree = Hand(0.26f, height + 0.09f, Mathf.Clamp(wall, -0.35f, 0.5f), new(-0.25f, -0.35f, 0.9f), new(-1, 0.1f, 0)) with { Share = hold },
            LeftElbow = new(1, 0.1f, -0.5f),
            ToolStands = 1,
            ToolGround = Transform3D.Identity,
            ToolTurn = Quaternion.Identity,
        };
    }

    /// <summary>One moment of falling after a hit, from 0 to 1, until he lies as he is found.</summary>
    public static BodyPose Falling(bool isBackwards, float share)
    {
        var move = isBackwards ? Moves.FallBack : Moves.FallForward;
        var end = isBackwards ? FallenOnBack : FallenOnFace;
        var pose = move.At(share);
        // In the end he lies where the simulation has him, and not where he has stumbled to.
        var strayed = (move.At(1).HipsAt - end.HipsAt) with { Y = 0 } * Mathf.SmoothStep(0.1f, 0.9f, share);
        // The weapon hangs in his right hand until it slips out and falls beside him.
        var dropped = Mathf.Pow(Mathf.Clamp((share - 0.22f) / 0.2f, 0, 1), 2);
        var hanging = Aim.Weapon.Slerp(Turned(62, -20), Mathf.SmoothStep(0, 0.2f, share));
        pose = pose with
        {
            WeaponLies = dropped,
            WeaponGround = isBackwards ? new(new Basis(end.Weapon), new(-0.75f, 0.06f, -0.29f)) : new(new Basis(end.Weapon), new(-0.62f, 0.08f, 0.39f)),
            HipsAt = pose.HipsAt - strayed,
            LeftFoot = pose.LeftFoot - strayed,
            RightFoot = pose.RightFoot - strayed,
            WeaponAt = pose.RightHandFree!.Value.Wrist - pose.Chest.Inverse() * (hanging * new Vector3(-0.03f, -0.045f, -0.1f)),
            Weapon = hanging,
        };
        return Blend(pose, end, Mathf.SmoothStep(0.72f, 1, share));
    }

    /// <summary>One moment of being thrown through the air by a blast, from 0 to 1, until he lies as he is found. The way itself is not in it.</summary>
    public static BodyPose Thrown(bool isBackwards, float share)
    {
        var limp = Falling(isBackwards, Mathf.Lerp(0.3f, 0.62f, share));
        return Blend(limp, isBackwards ? FallenOnBack : FallenOnFace, Mathf.SmoothStep(0.62f, 1, share));
    }

    /// <summary>The same with the weapon and the upper body turned up or down towards the target, in degrees, positive for down.</summary>
    public BodyPose AimedAt(float pitch)
    {
        if (Mathf.Abs(pitch) < 0.2f) return this;
        var chest = Turned(pitch * 0.35f) * Chest;
        return (this with { Chest = chest, Head = Turned(pitch * 0.6f) * Head }).Swung(Turned(pitch));
    }

    /// <summary>
    /// The kick of a weapon: it comes back so many metres, the muzzle climbs and swings a little to the side, and the shoulder gives way.
    /// </summary>
    public BodyPose Kicked(float back, float aside, bool isProne)
    {
        var body = isProne ? 0.4f : 1;
        var kicked = this with
        {
            WeaponAt = WeaponAt + Chest.Inverse() * (Weapon * new Vector3(0, 0, -back)),
            Chest = Chest * Turned(-95 * back * body, 60 * back * body),
            Head = Head * Turned(-50 * back * body),
            HipsAt = HipsAt + new Vector3(0, 0, isProne ? 0 : -0.25f * back),
        };
        return kicked.Swung(Weapon * Turned(-75 * back, 60 * aside) * Weapon.Inverse());
    }

    /// <summary>Turns the weapon around the shoulder.</summary>
    private BodyPose Swung(Quaternion turn) => this with
    {
        Weapon = (turn * Weapon).Normalized(),
        WeaponAt = Shoulder + Chest.Inverse() * (turn * (Chest * (WeaponAt - Shoulder))),
    };
}
