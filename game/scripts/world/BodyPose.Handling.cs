using Godot;

namespace Bounding.Game;

/// <summary>Work that is heard as well as seen. Wiring, hammering and disarming go round and round, a mine is laid once.</summary>
public enum Handwork
{
    Wiring,
    Hammering,
    LayingMine,
    Disarming,
}

/// <summary>What a man does with wire, mines, grenades and ammunition.</summary>
public readonly partial record struct BodyPose
{
    /// <summary>From this share of a throw on the grenade is in the air.</summary>
    private const float LetsGoAt = 0.66f;

    /// <summary>From this share of the work on, a mine lies in its hole.</summary>
    public const float MineLies = 0.52f;

    /// <summary>At these shares of a round of <see cref="Wiring"/> the hammer meets the post.</summary>
    public static readonly float[] WiringBlows = [0.74f, 0.84f, 0.94f];

    /// <summary>At this share of a round of <see cref="Hammering"/> the hammer meets the wall.</summary>
    public const float HammeringBlow = 0.72f;

    /// <summary>So far in front of his feet he sets it.</summary>
    public const float MineReach = 0.84f;

    /// <summary>A hand seen from his feet. Only a pose that is finished with <see cref="Working"/> may use it.</summary>
    private static HandHold Hand(float x, float y, float z, Vector3 fingers, Vector3 thumb) => new(new(x, y, z), fingers, thumb, 1, true);

    /// <summary>Both hands at work near the ground, given as seen from his feet, and there as well what he works with.</summary>
    private static BodyPose Working(in BodyPose pose, Tool tool, Transform3D at, HandHold right, HandHold? left)
    {
        var back = at.AffineInverse();
        return pose with
        {
            Tool = tool,
            ToolAt = Vector3.Zero,
            ToolTurn = Quaternion.Identity,
            ToolStands = 1,
            ToolGround = at,
            RightHandFree = Seen(right),
            LeftHandFree = left is { } other ? Seen(other) : null,
        };

        HandHold Seen(HandHold hold) => hold with { Wrist = back * hold.Wrist, Fingers = back.Basis * hold.Fingers, Thumb = back.Basis * hold.Thumb };
    }

    /// <summary>On one knee and bent forward so far, from 0 to 1, that he reaches the ground in front of him. The weapon is on his back.</summary>
    private static BodyPose Bent(float low, float yaw)
    {
        var chest = Turned(Mathf.Lerp(18, 80, low), yaw);
        return Treating with
        {
            HipsAt = new(0, Mathf.Lerp(0.5f, 0.41f, low), Mathf.Lerp(-0.05f, 0.12f, low)),
            Hips = Turned(Mathf.Lerp(8, 46, low), yaw * 0.3f),
            Chest = chest,
            Head = Turned(Mathf.Lerp(24, 50, low), yaw * 0.8f),
            LeftFoot = new(0.19f, Ankle, Mathf.Lerp(0.36f, 0.45f, low)),
            // The pack bends less than the shoulders do.
            Weapon = Turned(Mathf.Lerp(18, 62, low), yaw) * SlungAcross,
            WeaponAt = OnBack + new Vector3(0, -0.12f, 0.02f) * low,
        };
    }

    /// <summary>
    /// One moment of laying a mine, from 0 to 1: he scoops out a hole, takes the mine from beside him and sets it in, screws the fuse in
    /// and sweeps earth over it. While somebody clears one away, he only goes back and forth between the first and the third.
    /// </summary>
    public static BodyPose LayingMine(float share, bool isLarge)
    {
        const float dug = 0.35f, set = MineLies, armed = 0.7f;
        // Between two parts of the work the hands go on from where they were.
        if (share < dug) return Scooping(share / dug * 4);
        if (share < set) return Setting((share - dug) / (set - dug), isLarge);
        if (share < armed) return Blend(Setting(1, isLarge) with { Tool = Tool.None }, Arming((share - set) / (armed - set) * 3), Mathf.SmoothStep(set, set + 0.03f, share));
        return Blend(Arming(3), Covering((share - armed) / (1 - armed) * 3), Mathf.SmoothStep(armed, armed + 0.04f, share));
    }

    /// <summary>One moment of taking a mine out of the ground: he feels for it, frees it and unscrews its fuse.</summary>
    public static BodyPose Disarming(float phase)
    {
        phase = Mathf.PosMod(phase, 1);
        var screws = Mathf.SmoothStep(0.45f, 0.52f, phase) * (1 - Mathf.SmoothStep(0.93f, 1, phase));
        return Blend(Covering(phase * 4), Arming(-phase * 5), screws);
    }

    private static BodyPose Scooping(float strokes)
    {
        var phase = Mathf.PosMod(strokes, 1);
        var pulls = Mathf.SmoothStep(0.1f, 0.5f, phase) * (1 - Mathf.SmoothStep(0.75f, 1, phase));
        var lifts = Mathf.SmoothStep(0.45f, 0.65f, phase) * (1 - Mathf.SmoothStep(0.8f, 1, phase));
        float height = 0.11f + 0.12f * lifts, ahead = 0.78f - 0.17f * pulls, aside = -0.14f * lifts;
        return Working(Bent(1 - 0.12f * pulls, 4 - 10 * lifts), Tool.None, Transform3D.Identity,
            Hand(-0.09f + aside, height, ahead, new(0.3f, -0.8f + 0.5f * lifts, 0.6f), new(0.3f, 0.3f, 1)),
            Hand(0.09f + aside, height, ahead, new(-0.3f, -0.8f + 0.5f * lifts, 0.6f), new(-0.3f, 0.3f, 1)));
    }

    private static BodyPose Setting(float share, bool isLarge)
    {
        var turned = Mathf.SmoothStep(0, 0.3f, share) * (1 - Mathf.SmoothStep(0.45f, 0.75f, share));
        var brought = Mathf.SmoothStep(0.4f, 0.95f, share);
        var at = new Vector3(-0.34f, 0.12f, 0.3f).Lerp(new(0, 0.02f, MineReach), brought) + Vector3.Up * 0.2f * Mathf.Sin(brought * Mathf.Pi);
        var apart = isLarge ? 0.21f : 0.13f;
        var way = new Vector3(0.09f, 0.11f, 0.78f).Lerp(at + new Vector3(apart, 0.06f, -0.1f), Mathf.SmoothStep(0, 0.35f, share));
        var wayRight = new Vector3(-0.09f, 0.11f, 0.78f).Lerp(at + new Vector3(-apart, 0.06f, -0.1f), Mathf.SmoothStep(0, 0.35f, share));
        return Working(Bent(1 - 0.35f * turned, 4 - 34 * turned), share > 0.35f ? isLarge ? Tool.TankMine : Tool.Mine : Tool.None, new Transform3D(Basis.Identity, at),
            Hand(wayRight.X, wayRight.Y, wayRight.Z, new(0.45f, -0.35f, 0.8f), new(0.2f, 1, 0.2f)),
            Hand(way.X, way.Y, way.Z, new(-0.45f, -0.35f, 0.8f), new(-0.2f, 1, 0.2f)));
    }

    private static BodyPose Arming(float turns)
    {
        // The hand turns with the fuse and goes back for the next grip.
        var phase = Mathf.PosMod(turns, 1);
        var twist = Mathf.DegToRad(-55 + 110 * Mathf.SmoothStep(0, 0.65f, phase) * (1 - Mathf.SmoothStep(0.7f, 1, phase)));
        var lifted = Mathf.SmoothStep(0.65f, 0.75f, phase) * (1 - Mathf.SmoothStep(0.88f, 1, phase));
        return Working(Bent(1, 2), Tool.None, Transform3D.Identity,
            Hand(-0.03f, 0.24f + 0.04f * lifted, 0.79f, new(0.05f, -0.9f, 0.4f), new(Mathf.Cos(twist), 0, Mathf.Sin(twist) + 0.3f)),
            Hand(0.15f, 0.1f, 0.76f, new(-0.4f, -0.3f, 0.8f), new(-0.2f, 1, 0.2f)));
    }

    private static BodyPose Covering(float strokes)
    {
        // One hand after the other sweeps earth in from its side, then both press it down.
        var phase = Mathf.PosMod(strokes, 1) * Mathf.Tau;
        float left = 0.5f + 0.5f * Mathf.Sin(phase), right = 0.5f - 0.5f * Mathf.Sin(phase);
        return Working(Bent(1, 6 * (left - right)), Tool.None, Transform3D.Identity,
            Hand(-0.07f - 0.2f * right, 0.1f + 0.05f * (1 - right), 0.77f - 0.05f * right, new(0.4f, -0.45f, 0.8f), new(0.5f, 0.6f, 0.3f)),
            Hand(0.07f + 0.2f * left, 0.1f + 0.05f * (1 - left), 0.77f - 0.05f * left, new(-0.4f, -0.45f, 0.8f), new(-0.5f, 0.6f, 0.3f)));
    }

    /// <summary>One moment of putting up barbed wire: he pulls a coil apart between his hands, sets it down in front of him and drives the post in.</summary>
    public static BodyPose Wiring(float phase)
    {
        phase = Mathf.PosMod(phase, 1);
        var takes = 1 - Mathf.SmoothStep(0.02f, 0.14f, phase);
        var pulled = Mathf.SmoothStep(0.14f, 0.4f, phase);
        // Twice he gives way a little and pulls again.
        var tug = Mathf.Sin(Mathf.Clamp((phase - 0.14f) / 0.32f, 0, 1) * Mathf.Tau * 2) * 0.05f;
        var down = Mathf.SmoothStep(0.44f, 0.54f, phase);
        var span = 0.24f + 0.5f * pulled + tug * pulled;
        var yaw = -36 * takes + 60 * tug;
        var middle = new Vector3(-0.3f * takes, 0.5f - 0.2f * takes - 0.24f * down, 0.6f - 0.16f * takes + 0.12f * down);
        var turn = new Basis(Vector3.Up, Mathf.DegToRad(yaw * 0.7f));
        var coil = new Transform3D(turn, middle);
        Vector3 leftEnd = coil * new Vector3(span / 2 + 0.03f, 0.1f, -0.1f), rightEnd = coil * new Vector3(-span / 2 - 0.03f, 0.1f, -0.1f);
        var isCoil = phase < 0.56f;
        var pulls = Working(Bent(0.42f - 0.18f * pulled + 0.55f * down, yaw), isCoil ? Tool.WireCoil : Tool.None, isCoil ? coil : Transform3D.Identity,
            Hand(rightEnd.X, rightEnd.Y, rightEnd.Z, new(0.45f, -0.3f, 0.8f), new(0.2f, 0.9f, 0.3f)),
            Hand(leftEnd.X, leftEnd.Y, leftEnd.Z, new(-0.45f, -0.3f, 0.8f), new(-0.2f, 0.9f, 0.3f))) with { ToolSpan = span };
        if (phase < 0.56f) return pulls;

        // Three blows, slowly up and quickly down.
        var blow = Mathf.PosMod((phase - 0.64f) / 0.1f, 1);
        var raised = phase is < 0.64f or > 0.94f ? 0.35f : blow < 0.6f ? Mathf.SmoothStep(0, 0.6f, blow) : 1 - Mathf.Pow((blow - 0.6f) / 0.4f, 2);
        var hammer = new Transform3D(new Basis(Turned(-4 - 78 * raised, 8)), new(-0.12f, 0.84f + 0.22f * raised, 0.5f - 0.1f * raised));
        var grip = hammer * new Vector3(-0.045f, 0.06f, -0.04f);
        var drives = Working(Bent(0.18f - 0.12f * raised, 12 - 16 * raised), Tool.Hammer, hammer,
            Hand(grip.X, grip.Y, grip.Z, hammer.Basis * new Vector3(0.5f, -0.75f, 0.45f), hammer.Basis * new Vector3(0, 0.3f, 1)),
            Hand(0.08f, 0.52f, 0.66f, new(-0.4f, 0, 0.9f), new(-0.2f, 1, 0.1f)));
        return phase < 0.64f ? Blend(pulls, drives, Mathf.SmoothStep(0.56f, 0.64f, phase))
            : phase > 0.94f ? Blend(drives, Wiring(0) with { Tool = Tool.None }, Mathf.SmoothStep(0.94f, 1, phase)) : drives;
    }

    /// <summary>
    /// One moment of filling up his pouches from a box of ammunition. Set says how far, from 0 to 1, he has set the box down in
    /// front of him, the phase where he is with the next magazine.
    /// </summary>
    public static BodyPose Refilling(float phase, float set, bool isProne)
    {
        phase = Mathf.PosMod(phase, 1);
        var inBox = new Vector3(-0.02f, 0.17f, 0);
        var place = isProne ? new Vector3(0.5f, 0, 0.36f) : new Vector3(0.1f, 0, 0.6f);
        var pouch = isProne ? new Vector3(0.34f, 0.16f, -0.12f) : new Vector3(0.24f, 0.56f, 0.2f);
        var beside = isProne ? new Vector3(0.62f, 0, -0.1f) : new Vector3(0.36f, 0.3f, 0);
        var box = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(isProne ? 60 : 12)), beside.Lerp(place, set) + Vector3.Up * 0.1f * Mathf.Sin(set * Mathf.Pi));
        // From the pouch to the box, out of it with something in the hand, and into the pouch with that.
        var stowed = 1 - Mathf.SmoothStep(0.02f, 0.28f, phase) + Mathf.SmoothStep(0.4f, 0.72f, phase);
        var holds = set >= 1 && phase is > 0.32f and < 0.84f;
        var round = (box * inBox).Lerp(pouch, stowed) + Vector3.Up * 0.16f * Mathf.Sin(stowed * Mathf.Pi) + Vector3.Up * 0.03f * Mathf.Sin(Mathf.SmoothStep(0.72f, 0.95f, phase) * Mathf.Pi);
        var fingers = new Vector3(-0.1f, -0.9f, 0.45f).Lerp(new(-0.6f, -0.75f, 0.1f), stowed);
        // While he handles the box itself the hand is at its edge.
        var wrist = (box * new Vector3(0.12f, 0.3f, 0)).Lerp(round + new Vector3(0.03f, 0.13f, -0.05f), Mathf.SmoothStep(0.9f, 1, set));
        var left = Hand(wrist.X, wrist.Y, wrist.Z, fingers, new Vector3(-0.8f, 0.1f, 0.5f));
        var rim = box * new Vector3(-0.19f, 0.22f, -0.08f);
        var stance = isProne ? ProneAim with { Head = ProneAim.Head * Turned(12, 30 - 14 * stowed) } : Bent(0.62f - 0.22f * stowed, 8 + 8 * stowed);
        var pose = Working(stance, Tool.AmmoBox, box, Hand(rim.X, rim.Y, rim.Z, new(0.4f, -0.5f, 0.75f), new(0.4f, 0.7f, 0.3f)), left) with
        {
            LeftElbow = new(1, 0.1f, -0.3f),
            Rocket = holds ? box.AffineInverse() * round : null,
        };
        // Lying down he keeps the other hand on the weapon.
        return isProne ? pose with { RightHandFree = null } : pose;
    }

    /// <summary>One moment of a throw while lying down: he rolls onto his left side, swings the arm back and throws flat over his head.</summary>
    public static BodyPose ThrowingProne(float share)
    {
        var rolled = Mathf.SmoothStep(0, 0.4f, share) * (1 - Mathf.SmoothStep(0.8f, 1, share));
        var swing = Mathf.SmoothStep(0.46f, 0.74f, share);
        var chest = ProneAim.Chest.Slerp(Turned(Mathf.Lerp(38, 58, swing), Mathf.Lerp(-52, 4, swing), Mathf.Lerp(8, 0, swing)), rolled);
        var behind = new Vector3(-0.44f, 0.16f, -0.24f);
        var ahead = new Vector3(-0.2f, 0.42f, 0.26f);
        var back = Mathf.SmoothStep(0.05f, 0.4f, share);
        return (ProneAim with
        {
            Hips = ProneAim.Hips.Slerp(Turned(80, -22), rolled),
            HipsAt = ProneAim.HipsAt + new Vector3(0.02f, 0.02f, 0) * rolled,
            Chest = chest,
            Head = Turned(4, -6 * rolled),
            RightFoot = ProneAim.RightFoot + new Vector3(-0.1f, 0, 0.3f) * rolled,
            RightKnee = new(-1, -0.1f, 0),
            // He lets the weapon lie on its side and props himself on the arm that holds it.
            WeaponAt = ProneAim.WeaponAt.Lerp(new(0.16f, 0.2f, 0.3f), rolled),
            Weapon = ProneAim.Weapon.Slerp(Turned(8, 24, 55), rolled),
            RightHandFree = new(new Vector3(-0.26f, 0, 0.16f).Lerp(behind, back).Lerp(ahead, swing) + new Vector3(0, 0.2f, -0.12f) * Mathf.Sin(swing * Mathf.Pi),
                new(0, 1, swing - 0.4f), new(1, 0, 0), Mathf.SmoothStep(0, 0.12f, share) * (1 - Mathf.SmoothStep(0.84f, 1, share))),
            RightElbow = new Vector3(-1, 0.3f, 0),
        }).WithGrenade(share);
    }

    /// <summary>The grenade lies in the hand until it lets go.</summary>
    private BodyPose WithGrenade(float share)
    {
        if (share is < 0.1f or > LetsGoAt || RightHandFree is not { } hand) return this;
        var fingers = hand.Fingers.Normalized();
        return this with { Tool = Tool.Grenade, ToolAt = hand.Wrist + fingers * 0.09f + new Vector3(0, 0, 0.03f), ToolTurn = Chest * Turned(0, 0, 70) };
    }

    /// <summary>
    /// One moment of giving a machine gun a new belt, from 0 to 1: the right hand draws the bolt back, the left opens the cover,
    /// takes the empty box off, brings a full one, lays the belt in and closes the cover.
    /// </summary>
    public static BodyPose ReloadingBelt(in BodyPose stance, float share, bool isProne)
    {
        var tilt = Mathf.SmoothStep(0, 0.08f, share) * (1 - Mathf.SmoothStep(0.93f, 1, share));
        var weapon = isProne ? stance.Weapon : stance.Weapon.Slerp(Turned(-8, 16, -12), tilt);
        var weaponAt = isProne ? stance.WeaponAt : stance.WeaponAt.Lerp(new(-0.06f, -0.08f, 0.38f), tilt);
        var inChest = stance.Chest.Inverse() * weapon;
        var open = Mathf.SmoothStep(0.21f, 0.28f, share) * (1 - Mathf.SmoothStep(0.87f, 0.92f, share));

        var lid = At(WeaponModel.CoverAt(open) * new Vector3(0.06f, 0.05f, Mathf.Lerp(-0.29f, -0.19f, open)), new(-0.5f, 0.1f, 0.8f), new(0.1f, 0.6f, 0.7f));
        var box = At(new(0.17f, -0.15f, 0.02f), new(-0.35f, 0.35f, 0.85f), new(-0.1f, 0.9f, -0.2f));
        var below = At(new(0.27f, -0.2f, 0), new(-0.35f, 0.35f, 0.85f), new(-0.1f, 0.9f, -0.2f));
        var feed = At(new(0.09f, 0.15f, 0), new(-0.45f, -0.4f, 0.8f), new(-0.6f, 0.6f, 0.2f));
        var pressed = At(new(0.06f, 0.13f, 0.03f), new(-0.45f, -0.5f, 0.75f), new(-0.6f, 0.6f, 0.2f));
        var pouch = isProne
            ? new HandHold(new(0.36f, -0.06f, 0.06f), new(-0.4f, -0.8f, 0.1f), new(0, 0.3f, 1))
            : new HandHold(new(0.26f, -0.32f, 0.1f), new(-0.4f, -0.8f, 0.2f), new(0, 0.3f, 1));
        var left = share switch
        {
            < 0.21f => lid with { Share = Mathf.SmoothStep(0.1f, 0.2f, share) },
            < 0.3f => lid,
            < 0.38f => Way(lid, box, 0.3f, 0.37f),
            < 0.44f => Way(box, below, 0.38f, 0.44f),
            < 0.56f => Way(below, pouch, 0.44f, 0.54f),
            < 0.69f => Way(pouch, below, 0.58f, 0.68f),
            < 0.75f => Way(below, box, 0.69f, 0.74f),
            < 0.8f => Way(box, feed, 0.75f, 0.8f),
            < 0.84f => Way(feed, pressed, 0.8f, 0.83f),
            < 0.87f => Way(pressed, lid, 0.84f, 0.87f),
            _ => lid with { Share = 1 - Mathf.SmoothStep(0.93f, 1, share) },
        };
        var bolt = At(new(-0.09f, 0.03f, 0.03f - 0.12f * Mathf.SmoothStep(0.05f, 0.085f, share) * (1 - Mathf.SmoothStep(0.09f, 0.12f, share))), new(0.45f, 0.1f, 0.85f), new(0.3f, 0.9f, 0));
        var grasp = Mathf.SmoothStep(0, 0.045f, share) * (1 - Mathf.SmoothStep(0.12f, 0.16f, share));
        return stance with
        {
            Weapon = weapon,
            WeaponAt = weaponAt,
            Head = stance.Head.Slerp(stance.Head * Turned(16, 14), tilt),
            Chest = stance.Chest,
            LeftHandFree = left,
            RightHandFree = grasp > 0 ? bolt with { Share = grasp } : null,
            LeftElbow = new(0.9f, -0.5f, -0.2f),
            HasMagazineInHand = share is > 0.38f and < 0.74f,
            CoverOpen = open,
        };

        HandHold At(Vector3 wrist, Vector3 fingers, Vector3 thumb) => new(weaponAt + inChest * wrist, inChest * fingers, inChest * thumb);
        HandHold Way(HandHold from, HandHold to, float start, float end) => Blend(from, to, Mathf.SmoothStep(start, end, share))!.Value;
    }
}
