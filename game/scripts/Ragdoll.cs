using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A body without a will of its own: eleven weights with joints between them that the physics throws about. What becomes of
/// it is read as a <see cref="BodyPose"/>, so every other movement can begin where it has come to rest. Its weapon falls by itself.
/// </summary>
public sealed class Ragdoll
{
    /// <summary>The parts of the body, each named after the bone at its upper end.</summary>
    public enum Part
    {
        Hips,
        Chest,
        Head,
        LeftArm,
        LeftForeArm,
        RightArm,
        RightForeArm,
        LeftLeg,
        LeftShin,
        RightLeg,
        RightShin,
    }

    public const int Parts = 11;

    private const uint BodyLayer = 1 << 10;
    public const uint GroundLayer = 1 << 11;

    private const float RestsBelow = 0.22f;
    private const float RestSeconds = 0.35f;
    private const float LongestSeconds = 6;
    private static readonly Vector3 Away = new(0, -400, 0);

    private readonly RigidBody3D[] _bodies = new RigidBody3D[Parts];
    private readonly Transform3D[] _inRest = new Transform3D[Parts];
    private readonly Transform3D[] _last = new Transform3D[Parts + 1];
    private readonly Transform3D[] _now = new Transform3D[Parts + 1];
    private readonly RigidBody3D _weapon;
    private readonly SoldierRig.Build _frame;
    private Vector3 _goal;
    private float _age;
    private float _still;
    private float _flight;

    public bool IsBusy { get; private set; }

    /// <summary>Nothing moves any more. The pose stays as it is.</summary>
    public bool IsAtRest => _still >= RestSeconds || _age > LongestSeconds;

    /// <summary>Has to be made with the body in the middle of what its joints allow, since they count from there.</summary>
    public Ragdoll(Node3D parent, SoldierRig.Build frame, int number)
    {
        _frame = frame;
        var place = Away + Vector3.Right * number * 5;
        for (var i = 0; i < Parts; i++)
        {
            var part = (Part)i;
            var (from, to) = frame.Ends(part);
            _inRest[i] = new Transform3D(Along(to - from), (from + to) / 2);
        }
        Span<Basis> turns = stackalloc Basis[Parts];
        Span<Vector3> joints = stackalloc Vector3[Parts];
        for (var i = 0; i < Parts; i++)
        {
            var part = (Part)i;
            var above = Above(part);
            var (from, to) = frame.Ends(part);
            var middle = part switch
            {
                Part.LeftArm => new Vector3(0.75f, -0.5f, 0.45f),
                Part.RightArm => new Vector3(-0.75f, -0.5f, 0.45f),
                Part.LeftLeg => new Vector3(0.12f, -0.9f, 0.28f),
                Part.RightLeg => new Vector3(-0.12f, -0.9f, 0.28f),
                _ => Vector3.Zero,
            };
            turns[i] = middle != Vector3.Zero ? new Basis(new Quaternion((to - from).Normalized(), middle.Normalized()))
                : part is Part.LeftForeArm or Part.RightForeArm or Part.LeftShin or Part.RightShin ? turns[(int)above] : Basis.Identity;
            joints[i] = i == 0 ? place + from : joints[(int)above] + turns[(int)above] * (frame.JointOf(part) - frame.JointOf(above));
            var body = _bodies[i] = Weight(part, to - from);
            parent.AddChild(body);
            body.GlobalTransform = new Transform3D(turns[i] * _inRest[i].Basis, joints[i] + turns[i] * (_inRest[i].Origin - frame.JointOf(part)));
            if (i == 0) continue;
            var along = turns[i] * (to - from).Normalized();
            Joint3D joint;
            if (part is Part.LeftForeArm or Part.RightForeArm or Part.LeftShin or Part.RightShin)
            {
                var isKnee = part is Part.LeftShin or Part.RightShin;
                var hinge = turns[i] * (to - from).Cross(isKnee ? Vector3.Forward : Vector3.Back).Normalized();
                var bend = new HingeJoint3D { Basis = new Basis(along, hinge.Cross(along), hinge) };
                bend.SetFlag(HingeJoint3D.Flag.UseLimit, true);
                bend.SetParam(HingeJoint3D.Param.LimitLower, Mathf.DegToRad(-130));
                bend.SetParam(HingeJoint3D.Param.LimitUpper, Mathf.DegToRad(2));
                joint = bend;
            }
            else
            {
                var (swing, twist) = part switch { Part.Chest => (26f, 24f), Part.Head => (38f, 40f), Part.LeftLeg or Part.RightLeg => (46f, 22f), _ => (82f, 45f) };
                var cone = new ConeTwistJoint3D { Basis = Along(along) * new Basis(Vector3.Up, Vector3.Left, Vector3.Back) };
                cone.SetParam(ConeTwistJoint3D.Param.SwingSpan, Mathf.DegToRad(swing));
                cone.SetParam(ConeTwistJoint3D.Param.TwistSpan, Mathf.DegToRad(twist));
                joint = cone;
            }
            joint.Position = joints[i];
            joint.NodeA = _bodies[(int)above].GetPath();
            joint.NodeB = body.GetPath();
            parent.AddChild(joint);
        }
        _weapon = Loose(4, 0.25f);
        _weapon.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.05f, 0.15f, 0.72f) }, Position = new Vector3(0, 0.01f, 0.16f) });
        parent.AddChild(_weapon);
        Release();
    }

    /// <summary>
    /// The body goes limp as the rig stands just now. Before is where its parts were so many seconds ago, for a man who is already falling.
    /// </summary>
    /// <param name="speed">What it gets in addition.</param>
    /// <param name="spin">How it turns over, around its middle.</param>
    /// <param name="goal">Where the simulation has him.</param>
    public void Begin(SoldierRig rig, Transform3D[]? before, float seconds, Vector3 speed, Vector3 spin, Vector3 goal, Random random)
    {
        (IsBusy, _age, _still, _goal) = (true, 0, 0, goal);
        _flight = 2 * Mathf.Max(0, speed.Y) / 9.8f;
        var middle = rig.PlaceOf(Part.Hips).Origin.Lerp(rig.PlaceOf(Part.Chest).Origin, 0.5f);
        for (var i = 0; i < Parts; i++)
        {
            var place = rig.PlaceOf((Part)i) * _inRest[i];
            var body = _bodies[i];
            var carried = Vector3.Zero;
            var turning = Vector3.Zero;
            if (before is not null && seconds > 0.001f)
            {
                var last = before[i] * _inRest[i];
                carried = ((place.Origin - last.Origin) / seconds).LimitLength(7);
                var turn = (place.Basis * last.Basis.Inverse()).GetRotationQuaternion();
                if (turn.W < 0) turn = -turn;
                var angle = turn.GetAngle();
                if (angle > 0.001f) turning = turn.GetAxis() * Mathf.Min(angle / seconds, 9);
            }
            var isLimb = i > (int)Part.Head;
            var loose = isLimb ? new Vector3(Some(random), Some(random), Some(random)) * 0.12f * speed.Length() : Vector3.Zero;
            Start(body, place, carried + speed + spin.Cross(place.Origin - middle) + loose, turning + spin);
            if (isLimb) body.AngularDamp = 3.5f;
            _now[i] = _last[i] = place;
        }
        var weapon = rig.WeaponPlace;
        Start(_weapon, weapon, _bodies[(int)Part.RightForeArm].LinearVelocity * 0.8f + new Vector3(Some(random), 0.6f + Some(random), Some(random)), spin * 0.5f + new Vector3(Some(random), Some(random), Some(random)) * 4);
        _now[Parts] = _last[Parts] = weapon;
    }

    /// <summary>Once for every step of the physics.</summary>
    public void Step(float seconds, Func<Vector3, float> ground)
    {
        _age += seconds;
        var fastest = 0f;
        for (var i = 0; i <= Parts; i++)
        {
            var body = i < Parts ? _bodies[i] : _weapon;
            // Nothing sinks into the earth for good.
            if (body.GlobalPosition.Y < ground(body.GlobalPosition) - 0.35f)
            {
                body.GlobalPosition = body.GlobalPosition with { Y = ground(body.GlobalPosition) + 0.15f };
                body.LinearVelocity = Vector3.Zero;
            }
            _last[i] = _now[i];
            _now[i] = body.GlobalTransform;
            fastest = Mathf.Max(fastest, body.LinearVelocity.Length());
        }
        // In the air his muscles still hold the limbs a little, on the ground they give way.
        if (_age > _flight && _age - seconds <= _flight)
            for (var i = (int)Part.Head + 1; i < Parts; i++) _bodies[i].AngularDamp = 0.9f;
        // The simulation has him where he comes down, so in the air and as he slides he is led there, no harder than anybody would notice.
        var hips = _bodies[(int)Part.Hips];
        var chest = _bodies[(int)Part.Chest];
        var missing = (_goal - hips.GlobalPosition) with { Y = 0 };
        var speed = (hips.LinearVelocity * hips.Mass + chest.LinearVelocity * chest.Mass) / (hips.Mass + chest.Mass);
        speed.Y = 0;
        var left = _flight - _age;
        var pull = left > 0.1f ? ((missing / left - speed) * 5).LimitLength(12) : _age < _flight + 1.5f ? (missing * 14 - speed * 5).LimitLength(10) : Vector3.Zero;
        for (var i = 0; i < Parts; i++) _bodies[i].ApplyCentralForce(pull * _bodies[i].Mass);
        // Nobody stays kneeling on his face.
        if (left < -0.3f && hips.GlobalPosition.Y > ground(hips.GlobalPosition) + 0.27f) hips.ApplyCentralForce(Vector3.Down * hips.Mass * 25);
        _still = fastest < RestsBelow ? _still + seconds : 0;
    }

    /// <summary>Its pose between the last two steps, seen from a rig at this place.</summary>
    public BodyPose PoseIn(in Transform3D rig, float share)
    {
        var inverse = rig.AffineInverse();
        Span<Basis> turns = stackalloc Basis[Parts];
        Span<Vector3> joints = stackalloc Vector3[Parts];
        for (var i = 0; i < Parts; i++)
        {
            var place = inverse * _last[i].InterpolateWith(_now[i], share);
            turns[i] = (place.Basis * _inRest[i].Basis.Inverse()).Orthonormalized();
            joints[i] = place.Origin + turns[i] * (_frame.JointOf((Part)i) - _inRest[i].Origin);
        }
        var chest = turns[(int)Part.Chest];
        return BodyPose.FallenOnBack with
        {
            HipsAt = joints[(int)Part.Hips],
            Hips = turns[(int)Part.Hips].GetRotationQuaternion(),
            Chest = chest.GetRotationQuaternion(),
            Head = turns[(int)Part.Head].GetRotationQuaternion(),
            LeftFoot = EndOf(Part.LeftShin, turns, joints, _frame.LeftAnkle),
            RightFoot = EndOf(Part.RightShin, turns, joints, _frame.RightAnkle),
            LeftFootTurn = (turns[(int)Part.LeftShin].GetRotationQuaternion() * BodyPose.Turned(22, 10)).Normalized(),
            RightFootTurn = (turns[(int)Part.RightShin].GetRotationQuaternion() * BodyPose.Turned(22, -10)).Normalized(),
            LeftKnee = Pole(joints[(int)Part.LeftLeg], joints[(int)Part.LeftShin], EndOf(Part.LeftShin, turns, joints, _frame.LeftAnkle), turns[(int)Part.LeftLeg] * Vector3.Back),
            RightKnee = Pole(joints[(int)Part.RightLeg], joints[(int)Part.RightShin], EndOf(Part.RightShin, turns, joints, _frame.RightAnkle), turns[(int)Part.RightLeg] * Vector3.Back),
            LeftHandFree = HandOf(Part.LeftForeArm, _frame.LeftWrist, _frame.LeftFingers, turns, joints),
            RightHandFree = HandOf(Part.RightForeArm, _frame.RightWrist, _frame.RightFingers, turns, joints),
            LeftElbow = Pole(joints[(int)Part.LeftArm], joints[(int)Part.LeftForeArm], EndOf(Part.LeftForeArm, turns, joints, _frame.LeftWrist), turns[(int)Part.LeftArm] * Vector3.Forward),
            RightElbow = Pole(joints[(int)Part.RightArm], joints[(int)Part.RightForeArm], EndOf(Part.RightForeArm, turns, joints, _frame.RightWrist), turns[(int)Part.RightArm] * Vector3.Forward),
            WeaponLies = 1,
            WeaponGround = inverse * _last[Parts].InterpolateWith(_now[Parts], share).Orthonormalized(),
        };
    }

    /// <summary>Which way he would look on getting up as he lies now, and whether he lies on his back.</summary>
    public (float Yaw, bool IsOnBack) Lie()
    {
        var up = _now[(int)Part.Chest].Origin - _now[(int)Part.Hips].Origin;
        var ahead = _now[(int)Part.Chest].Basis * _inRest[(int)Part.Chest].Basis.Inverse() * Vector3.Back;
        var isOnBack = ahead.Y > 0;
        // From his back he sits up towards his feet, from his face he gets up where his head is.
        var way = isOnBack ? -up : up;
        return (Mathf.Atan2(way.X, way.Z), isOnBack);
    }

    /// <summary>Back into the store.</summary>
    public void Release()
    {
        IsBusy = false;
        foreach (var body in _bodies) Stop(body);
        Stop(_weapon);
    }

    private static void Start(RigidBody3D body, in Transform3D place, Vector3 speed, Vector3 spin)
    {
        body.Freeze = false;
        body.CollisionMask = GroundLayer;
        body.GlobalTransform = place.Orthonormalized();
        body.LinearVelocity = speed;
        body.AngularVelocity = spin.LimitLength(14);
        body.Sleeping = false;
    }

    private static void Stop(RigidBody3D body)
    {
        body.LinearVelocity = body.AngularVelocity = Vector3.Zero;
        body.CollisionMask = 0;
        body.Freeze = true;
    }

    private static HandHold HandOf(Part arm, Vector3 wristInRest, Vector3 fingersInRest, ReadOnlySpan<Basis> turns, ReadOnlySpan<Vector3> joints, Vector3 chestJoint, SoldierRig.Build frame)
    {
        var inverse = turns[(int)Part.Chest].Inverse();
        var turn = turns[(int)arm];
        var wrist = joints[(int)arm] + turn * (wristInRest - frame.JointOf(arm));
        return new HandHold(inverse * (wrist - chestJoint), inverse * (turn * fingersInRest), inverse * (turn * Vector3.Back));
    }

    private HandHold HandOf(Part arm, Vector3 wrist, Vector3 fingers, ReadOnlySpan<Basis> turns, ReadOnlySpan<Vector3> joints) =>
        HandOf(arm, wrist, fingers, turns, joints, joints[(int)Part.Chest] + turns[(int)Part.Chest] * (_frame.ChestBone - _frame.JointOf(Part.Chest)), _frame);

    private Vector3 EndOf(Part part, ReadOnlySpan<Basis> turns, ReadOnlySpan<Vector3> joints, Vector3 inRest) =>
        joints[(int)part] + turns[(int)part] * (inRest - _frame.JointOf(part));

    /// <summary>Which way a knee or an elbow points. A straight limb points where it would bend to.</summary>
    private static Vector3 Pole(Vector3 root, Vector3 joint, Vector3 end, Vector3 straight)
    {
        var way = (end - root).Normalized();
        var aside = joint - root - way * way.Dot(joint - root);
        return (aside + (straight - way * way.Dot(straight)) * 0.02f).Normalized();
    }

    private static Part Above(Part part) => part switch
    {
        Part.Hips or Part.Chest or Part.LeftLeg or Part.RightLeg => Part.Hips,
        Part.Head or Part.LeftArm or Part.RightArm => Part.Chest,
        _ => part - 1,
    };

    private static RigidBody3D Loose(float mass, float bounce) => new()
    {
        Mass = mass,
        CollisionLayer = BodyLayer,
        CollisionMask = 0,
        ContinuousCd = true,
        CanSleep = false,
        PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.85f, Bounce = bounce },
        LinearDamp = 0.05f,
        AngularDamp = 0.8f,
    };

    private static RigidBody3D Weight(Part part, Vector3 way)
    {
        var (mass, thickness) = part switch
        {
            Part.Hips => (15f, 0.13f),
            Part.Chest => (30f, 0.15f),
            Part.Head => (6f, 0.12f),
            Part.LeftLeg or Part.RightLeg => (9f, 0.08f),
            Part.LeftShin or Part.RightShin => (5f, 0.06f),
            Part.LeftArm or Part.RightArm => (3f, 0.055f),
            _ => (2.2f, 0.045f),
        };
        var body = Loose(mass, 0.08f);
        // Muscles and clothes keep the limbs from whirling around.
        body.AngularDamp = part > Part.Head ? 3.5f : 1.2f;
        var length = way.Length();
        var turn = Along(way).Inverse();
        if (part == Part.Hips) Box(new Vector3(0.32f, 0.2f, 0.22f), Vector3.Zero);
        else if (part == Part.Chest)
        {
            Box(new Vector3(0.34f, length + 0.08f, 0.25f), Vector3.Zero);
            // The backpack keeps him from lying flat on his back.
            Box(new Vector3(0.28f, 0.36f, 0.15f), new Vector3(0, 0, -0.2f));
        }
        else body.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = thickness, Height = Mathf.Max(length, thickness * 2.05f) } });
        if (part is Part.LeftShin or Part.RightShin)
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.09f, 0.07f, 0.22f) }, Transform = new Transform3D(turn, turn * (way / 2 + new Vector3(0, -0.02f, 0.06f))) });
        return body;

        void Box(Vector3 size, Vector3 at) => body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Transform = new Transform3D(turn, turn * at) });
    }

    /// <summary>A frame whose Y runs along the part.</summary>
    private static Basis Along(Vector3 way)
    {
        var y = way.Normalized();
        var x = y.Cross(Mathf.Abs(y.Z) > 0.9f ? Vector3.Up : Vector3.Back).Normalized();
        return new Basis(x, y, x.Cross(y));
    }

    private static float Some(Random random) => random.NextSingle() * 2 - 1;
}
