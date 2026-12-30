using Godot;

namespace Bounding.Game;

/// <summary>
/// Longer movements for scenes that are looked at from close by, such as the intro. Each is told by the seconds since it began,
/// and says beside it how far he has come by then. Whoever shows them moves the man on by that way.
/// </summary>
public readonly partial record struct BodyPose
{
    public const float CoverSeconds = 2.3f;
    public const float SignalSeconds = 2.8f;
    public const float NodSeconds = 1.1f;
    public const float SetOffSeconds = 1.5f;
    public const float SlideSeconds = 1.7f;

    private const float RunSpeed = 4.6f;
    private const float WalkSpeed = 1.35f;

    // He begins to look around after he has stood for a moment.
    private const float PatrolFrom = 3;
    private const float PatrolUntil = 18.5f;
    private const float PatrolJoin = 0.8f;

    /// <summary>
    /// On the march, attentive: he looks to both sides while he walks, and his shoulders follow. The number makes every man of a column
    /// different. In so many seconds he comes <see cref="MarchWay"/> ahead.
    /// </summary>
    public static BodyPose Marching(float seconds, int number)
    {
        const float length = PatrolUntil - PatrolFrom - PatrolJoin;
        // The step comes from the walk of the game, since the man who was recorded only strolls.
        var walk = Moving(MarchWay(seconds) / Stride(isRunning: false) + number * 0.37f, isRunning: false, crouch: 0.015f);
        var time = Mathf.PosMod(seconds + number * 3.7f, length);
        var looks = Moves.Patrol.AtSeconds(PatrolFrom + PatrolJoin + time);
        // The end goes over into the beginning.
        if (time > length - PatrolJoin) looks = Blend(looks, Moves.Patrol.AtSeconds(PatrolFrom + time - length + PatrolJoin), Mathf.SmoothStep(length - PatrolJoin, length, time));
        var breath = Mathf.Sin(seconds * 2.1f + number);
        var chest = (looks.Chest * walk.Chest).Normalized();
        return walk with
        {
            HipsAt = walk.HipsAt + new Vector3(0, 0, 0.01f),
            Chest = chest,
            Head = (Turned(-3) * looks.Head).Normalized(),
            // The weapon hangs before his chest and goes with it.
            Weapon = (chest * Turned(30 + breath, 48)).Normalized(),
            WeaponAt = new Vector3(-0.1f, -0.19f + 0.004f * breath, 0.24f),
        };
    }

    /// <summary>From the march into a run: the way after so many seconds, of which the first is walked.</summary>
    public static float BreakingAwayWay(float seconds) => WalkSpeed * Mathf.Min(seconds, 0) + Travelled(seconds, 0.7f, WalkSpeed, RunSpeed);

    /// <summary>At a run from the first moment on.</summary>
    public static float RunWay(float seconds) => RunSpeed * seconds;

    /// <summary>From one knee he stands up, and at the end he is on his feet with the weapon before his chest.</summary>
    public static BodyPose RisingFromKnee(float seconds)
    {
        var move = Moves.RiseFromKnee.AtSeconds(Mathf.Clamp(seconds, 0, Moves.RiseFromKnee.Seconds));
        return move.Shifted(move.HipsAt with { Y = 0 } * -1).InRightHand(Turned(20, 40, 10));
    }

    /// <summary>Behind his cover he makes himself small while something goes off, and looks up again.</summary>
    public static BodyPose Ducking(in BodyPose pose, float seconds)
    {
        var down = Mathf.SmoothStep(0, 0.14f, seconds) * (1 - 0.7f * Mathf.SmoothStep(0.8f, 1.8f, seconds));
        return pose with
        {
            HipsAt = pose.HipsAt + new Vector3(0, -0.07f, 0) * down,
            Chest = (Turned(30 * down, -10 * down) * pose.Chest).Normalized(),
            Head = (Turned(26 * down, 12 * down) * pose.Head).Normalized(),
        };
    }

    public static float MarchWay(float seconds) => WalkSpeed * seconds;
    private const float CoverRunFrom = 0.38f;
    private const float CoverSlideFrom = 1.05f;
    private const float SlideLeftFrom = 0.05f;
    private const float SlideLeftUntil = 0.47f;

    /// <summary>A shot passes over him on the march: he ducks, runs bent low and slides on his side behind a wall that is <see cref="CoverWay"/> ahead at the end.</summary>
    public static BodyPose TakingCover(float seconds)
    {
        var way = CoverWay(seconds);
        var walk = Moving(way / Stride(isRunning: false), isRunning: false, crouch: 0.02f);
        var duck = Moves.Duck.AtSeconds(0.12f + seconds * 1.25f);
        var shocked = walk with { HipsAt = duck.HipsAt with { Z = walk.HipsAt.Z }, Hips = duck.Hips, Chest = (Turned(16) * duck.Chest).Normalized(), Head = (Turned(12) * duck.Head).Normalized() };
        var pose = Blend(walk, shocked, Mathf.SmoothStep(0, 0.16f, seconds));
        pose = Blend(pose, Running(way / Stride(isRunning: true) + 0.1f, 0.24f), Mathf.SmoothStep(0.3f, 0.6f, seconds));
        if (seconds > CoverSlideFrom - 0.15f)
        {
            var slide = Sliding(Moves.SlideLeft, SlideLeftFrom + Mathf.Clamp(seconds - CoverSlideFrom, -0.05f, SlideLeftUntil - SlideLeftFrom), Turned(16, 48, 6));
            pose = Blend(pose, slide, Mathf.SmoothStep(CoverSlideFrom - 0.15f, CoverSlideFrom + 0.1f, seconds));
        }
        // The impact goes through him before he sits still.
        var jolt = seconds > 1.5f ? Mathf.Exp(-(seconds - 1.5f) * 6) * Mathf.Sin((seconds - 1.5f) * 16) : 0;
        var end = Squatting;
        end = end with { HipsAt = end.HipsAt + Vector3.Down * 0.05f * jolt, Chest = Turned(9 * jolt, 0, 4 * jolt) * end.Chest, Head = Turned(-6 * jolt) * end.Head };
        return Blend(pose, end, Mathf.SmoothStep(1.42f, 2.05f, seconds));
    }

    public static float CoverWay(float seconds) =>
        WalkSpeed * Mathf.Min(seconds, CoverRunFrom) + Travelled(Mathf.Min(seconds - CoverRunFrom, CoverSlideFrom - CoverRunFrom), CoverSlideFrom - CoverRunFrom, WalkSpeed * 0.7f, RunSpeed)
            + SlideOf(Moves.SlideLeft, SlideLeftFrom, SlideLeftUntil, seconds - CoverSlideFrom) + Braked(seconds - CoverSlideFrom - SlideLeftUntil + SlideLeftFrom, 0.16f, RunSpeed);

    /// <summary>A ready-made slide without its way, the weapon in the right hand.</summary>
    private static BodyPose Sliding(Moves move, float seconds, Quaternion weapon)
    {
        var pose = move.AtSeconds(seconds);
        return pose.Shifted((pose.HipsAt with { Y = 0, X = 0 }) * -1).InRightHand(weapon);
    }

    private static float SlideOf(Moves move, float from, float until, float seconds) =>
        move.AtSeconds(from + Mathf.Clamp(seconds, 0, until - from)).HipsAt.Z - move.AtSeconds(from).HipsAt.Z;
    /// <summary>Behind cover: he points at himself with the flat hand, then ahead, twice and short. He looks at the other man, who is on his left, and then ahead.</summary>
    public static BodyPose Signalling(float seconds)
    {
        var up = Mathf.SmoothStep(0.05f, 0.45f, seconds) * (1 - Mathf.SmoothStep(2.25f, 2.7f, seconds));
        var ahead = Mathf.SmoothStep(1.05f, 1.35f, seconds);
        var taps = 0.05f * Mathf.Max(0, Mathf.Sin((seconds - 0.45f) * 13)) * (seconds is > 0.45f and < 0.94f ? 1 : 0);
        var thrust = Mathf.Max(0, Mathf.Sin((seconds - 1.3f) * 9.5f)) * (seconds is > 1.3f and < 1.97f ? 1 : 0);
        var self = new HandHold(new(0.1f, -0.03f, 0.31f - taps), new(-0.8f, 0.15f, -0.45f), new(0.1f, 1, 0.2f));
        var there = new HandHold(new(0.24f, 0.13f, 0.47f + 0.09f * thrust), new(0.03f, 0.08f, 1), new(-0.6f, 0.8f, 0));
        var hand = Blend(self, there, ahead)!.Value with { Share = up };
        // On its way from the chest it swings outwards and not straight through the weapon.
        hand = hand with { Wrist = hand.Wrist + new Vector3(0.09f, 0.05f, 0.04f) * Mathf.Sin(ahead * Mathf.Pi) };
        var looks = Mathf.SmoothStep(0, 0.3f, seconds) * (1 - Mathf.SmoothStep(1.2f, 1.5f, seconds)) + Mathf.SmoothStep(1.9f, 2.2f, seconds) * 0.8f;
        var sitting = Blend(Squatting, KneelingAim.Tucked(1, isHigh: false), 0.45f);
        return sitting with
        {
            Chest = Turned(-8 * up, 14 * looks + 8 * thrust) * sitting.Chest,
            Head = Turned(-6, 52 * looks) * sitting.Head,
            WeaponAt = sitting.WeaponAt.Lerp(new(-0.18f, -0.22f, 0.22f), up),
            Weapon = sitting.Weapon.Slerp(Turned(34, 44), up),
            LeftHandFree = hand,
            LeftElbow = new(0.9f, -0.7f, -0.1f),
        };
    }

    /// <summary>The answer: a short clear nod towards the man on his right, once deep and once less.</summary>
    public static BodyPose Nodding(float seconds)
    {
        var share = Mathf.Clamp(seconds / NodSeconds, 0, 1);
        var nod = Mathf.Sin(share * Mathf.Pi * 2.5f) * Mathf.Exp(-share * 1.6f) * (1 - Mathf.SmoothStep(0.85f, 1, share));
        var sitting = Blend(Squatting, KneelingAim.Tucked(1, isHigh: false), 0.45f);
        return sitting with { Chest = Turned(3 * nod, -12) * sitting.Chest, Head = Turned(-6 + 19 * nod, -50) * sitting.Head };
    }

    /// <summary>From his knee into a run: he leans ahead, pushes himself off with the front foot, and his steps grow longer.</summary>
    public static BodyPose SettingOff(float seconds)
    {
        var kneeling = Blend(Squatting, KneelingAim.Tucked(1, isHigh: false), 0.6f);
        // First he loads his legs.
        var loads = Mathf.SmoothStep(0, 0.22f, seconds);
        kneeling = kneeling with
        {
            HipsAt = kneeling.HipsAt + new Vector3(0, -0.03f, 0.05f) * loads,
            Chest = Turned(16 * loads) * kneeling.Chest,
            Head = Turned(-14 * loads) * kneeling.Head,
        };
        var push = Aim with
        {
            HipsAt = new(0, 0.7f, 0.12f),
            Hips = Turned(30, -14),
            Chest = Turned(48, -16),
            Head = Turned(8),
            LeftFoot = new(0.14f, Ankle, 0.16f),
            RightFoot = new(-0.14f, 0.2f, -0.5f),
            RightFootTurn = Turned(58, -8),
            LeftKnee = new(0.1f, 0.4f, 1),
            WeaponAt = new(-0.12f, -0.17f, 0.25f),
            Weapon = Turned(22, 42),
            LeftElbow = new(0.7f, -1, -0.2f),
            RightElbow = new(-0.8f, -0.8f, -0.4f),
        };
        var run = Running(SetOffWay(seconds) / Stride(isRunning: true) + 0.52f, Mathf.Lerp(0.2f, 0.03f, Mathf.SmoothStep(0.4f, 1.4f, seconds)));
        var pose = Blend(kneeling, push, Mathf.SmoothStep(0.16f, 0.46f, seconds));
        return Blend(pose, run, Mathf.SmoothStep(0.4f, 0.68f, seconds));
    }

    public static float SetOffWay(float seconds) => Travelled(seconds - 0.2f, 0.95f, 0, RunSpeed);

    private const float SlideStarts = 0.42f;

    /// <summary>
    /// Out of a full run he throws his hips back, comes down on his right knee and slides on it, the left foot ahead. While he still slides
    /// the weapon comes up, and he has it in his shoulder as he stops.
    /// </summary>
    public static BodyPose SlidingToKnee(float seconds)
    {
        var run = Running(SlideWay(Mathf.Min(seconds, SlideStarts + 0.1f)) / Stride(isRunning: true), 0.05f);
        // The last step is long, with the weight already behind it.
        var step = Ready with
        {
            HipsAt = new(0, 0.74f, -0.16f),
            Hips = Turned(-8, -24, 3),
            Chest = Turned(6, -18, 6),
            Head = Turned(8),
            LeftFoot = new(0.15f, 0.16f, 0.52f),
            LeftFootTurn = Turned(-24, 6),
            RightFoot = new(-0.17f, 0.2f, -0.46f),
            RightFootTurn = Turned(56, -12),
            LeftKnee = new(0.12f, 0.6f, 1),
            RightKnee = new(-0.15f, 0, 1),
            WeaponAt = new(-0.1f, -0.15f, 0.27f),
            Weapon = Turned(18, 34),
        };
        var slide = KneelingAim with
        {
            HipsAt = new(-0.04f, 0.39f, -0.22f),
            Hips = Turned(-18, -32, 7),
            Chest = Turned(-7, -30, 9),
            Head = Turned(8, -2, 6),
            LeftFoot = new(0.17f, 0.13f, 0.5f),
            LeftFootTurn = Turned(-18, 8),
            RightFoot = new(-0.24f, 0.12f, -0.56f),
            RightFootTurn = Turned(74, -18),
            LeftKnee = new(0.15f, 1, 0.5f),
            WeaponAt = new(-0.08f, -0.04f, 0.37f),
            Weapon = Turned(3, 13, 4),
        };
        var pose = Blend(run, step, Mathf.SmoothStep(SlideStarts - 0.12f, SlideStarts + 0.06f, seconds));
        pose = Blend(pose, slide, Mathf.SmoothStep(SlideStarts + 0.04f, SlideStarts + 0.26f, seconds));
        // The knee strikes the ground, and the ground is not smooth.
        var down = seconds - SlideStarts - 0.2f;
        var rough = down is > 0 and < 0.6f ? (1 - down / 0.6f) * (0.018f * Mathf.Sin(down * 46) - 0.05f * Mathf.Exp(-down * 14)) : 0;
        pose = pose with { HipsAt = pose.HipsAt + Vector3.Up * rough, Chest = (Turned(rough * -220) * pose.Chest).Normalized() };
        // The body still wants to go on when he stops, and comes to rest in the aim.
        var stop = seconds > 1.05f ? Mathf.Exp(-(seconds - 1.05f) * 6) * Mathf.Sin((seconds - 1.05f) * 13) : 0;
        var aim = KneelingAim with { HipsAt = KneelingAim.HipsAt + new Vector3(0, -0.02f, 0.06f) * stop, Chest = Turned(9 * stop) * KneelingAim.Chest };
        return Blend(pose, aim, Mathf.SmoothStep(0.8f, 1.25f, seconds));
    }

    public static float SlideWay(float seconds) => RunSpeed * Mathf.Min(seconds, SlideStarts) + Braked(seconds - SlideStarts, 0.72f, RunSpeed);
    /// <summary>The way of somebody who gets from one speed to another in so many seconds and then keeps it.</summary>
    private static float Travelled(float seconds, float until, float from, float to)
    {
        seconds = Mathf.Max(0, seconds);
        var changing = Mathf.Min(seconds, until);
        return from * changing + (to - from) * changing * changing / (2 * until) + to * (seconds - changing);
    }

    /// <summary>The way that is left after he begins to stop, which takes him so many seconds.</summary>
    private static float Braked(float seconds, float until, float speed)
    {
        seconds = Mathf.Clamp(seconds, 0, until);
        return speed * (seconds - seconds * seconds / (2 * until));
    }
}
