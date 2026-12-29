using System;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Bends the skeleton of the soldier model into a <see cref="BodyPose"/>. The pose only says where
/// hips, feet and weapon are; knees, elbows and hands follow from that, so feet stay on the ground
/// and hands on the weapon in every blend between two poses.
/// Inside the rig X is the soldier's left, Y is up and Z is where he looks.
/// </summary>
public partial class SoldierRig : Node3D
{
    /// <summary>His fifteen thousand triangles thin out sooner than usual, since there may be hundreds of him.</summary>
    private const float BodyDetail = 0.35f;

    private static PackedScene? _model;
    private static ArrayMesh? _bodyWithoutPack;

    private readonly Skeleton3D _skeleton;
    private readonly MeshInstance3D _body;
    private readonly Mesh _bodyWithPack;
    private readonly Node3D _weapon = new();
    private readonly Node3D _back = new();
    private readonly int[] _spine;
    private readonly int _hips, _neck, _head;
    private readonly Limb _leftLeg, _rightLeg, _leftArm, _rightArm;
    private readonly Transform3D[] _rest;
    private readonly Transform3D[] _now;
    private readonly WeaponModel _model3D;
    private readonly WeaponGrip _grip;
    private readonly MeshInstance3D _weaponMesh;
    // Only made for a man who needs them.
    private MeshInstance3D? _magazine;
    private MeshInstance3D? _tool;
    private MeshInstance3D? _rocket;
    private MeshInstance3D? _legs;
    private MeshInstance3D? _cover;

    /// <summary>The bones of an arm or a leg and the two lengths between its joints.</summary>
    private sealed record Limb(int Root, int Upper, int Lower, int End, int Tip, float UpperLength, float LowerLength);

    public SoldierRig(WeaponModel weapon, Material? uniform = null)
    {
        _model ??= GD.Load<PackedScene>("res://models/soldier.glb");
        var model = _model.Instantiate<Node3D>();
        // The game looks along -Z.
        RotationDegrees = new Vector3(0, 180, 0);
        AddChild(model);
        _skeleton = (Skeleton3D)model.FindChildren("*", nameof(Skeleton3D), owned: false)[0];
        _body = (MeshInstance3D)model.FindChildren("*", nameof(MeshInstance3D), owned: false)[0];
        _bodyWithPack = _body.Mesh;
        _body.LodBias = BodyDetail;
        if (uniform is not null) _body.MaterialOverride = uniform;
        _skeleton.AddChild(_weapon);
        _skeleton.AddChild(_back);
        _weaponMesh = new MeshInstance3D { Mesh = weapon.Mesh };
        _weapon.AddChild(_weaponMesh);
        (_model3D, _grip) = (weapon, weapon.Grip);

        _rest = new Transform3D[_skeleton.GetBoneCount()];
        _now = new Transform3D[_rest.Length];
        for (var bone = 0; bone < _rest.Length; bone++) _rest[bone] = _skeleton.GetBoneGlobalRest(bone);
        _hips = Bone("Hips");
        _spine = [Bone("Spine"), Bone("Spine1"), Bone("Spine2")];
        _neck = Bone("Neck");
        _head = Bone("Head");
        _leftLeg = LimbOf(_hips, "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase");
        _rightLeg = LimbOf(_hips, "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase");
        _leftArm = LimbOf(Bone("LeftShoulder"), "LeftArm", "LeftForeArm", "LeftHand", "LeftHandMiddle4");
        _rightArm = LimbOf(Bone("RightShoulder"), "RightArm", "RightForeArm", "RightHand", "RightHandMiddle4");
    }

    /// <summary>Adds something to his gear, placed relative to the chest.</summary>
    public MeshInstance3D Wear(Mesh gear)
    {
        var worn = new MeshInstance3D { Mesh = gear };
        _back.AddChild(worn);
        return worn;
    }

    /// <summary>How worn his uniform is, from -1 for new to 1.</summary>
    public void Wear(float share) => _body.SetInstanceShaderParameter("wear", share);

    /// <summary>What he takes out of a box of ammunition, if it is not a magazine for his weapon.</summary>
    public Mesh? Round { get; set; }

    /// <summary>False once somebody has taken the backpack off him.</summary>
    public bool HasPack { set => _body.Mesh = value ? _bodyWithPack : _bodyWithoutPack ??= WithoutPack(_bodyWithPack); }

    /// <summary>The model is one piece, so what stands out behind the back is pressed flat against it.</summary>
    private static ArrayMesh WithoutPack(Mesh body)
    {
        const float back = -0.05f;
        var arrays = body.SurfaceGetArrays(0);
        var places = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        for (var i = 0; i < places.Length; i++)
        {
            if (places[i].Z >= back || places[i].Y is < 0.86f or > 1.58f) continue;
            places[i].Z = back;
            normals[i] = Vector3.Forward;
        }
        arrays[(int)Mesh.ArrayType.Vertex] = places;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        var flat = new ArrayMesh();
        flat.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        flat.SurfaceSetMaterial(0, body.SurfaceGetMaterial(0));
        return flat;
    }

    /// <summary>Where the joints of the body are while it stands with its arms spread, for <see cref="Ragdoll"/>.</summary>
    public sealed record Build(Vector3[] Joints, Vector3[] FarEnds, Vector3 ChestBone, Vector3 LeftAnkle, Vector3 RightAnkle, Vector3 LeftWrist, Vector3 RightWrist, Vector3 LeftFingers, Vector3 RightFingers)
    {
        public Vector3 JointOf(Ragdoll.Part part) => Joints[(int)part];

        public (Vector3 From, Vector3 To) Ends(Ragdoll.Part part) => (Joints[(int)part], FarEnds[(int)part]);
    }

    private int BoneOf(Ragdoll.Part part) => part switch
    {
        Ragdoll.Part.Hips => _hips,
        Ragdoll.Part.Chest => _spine[^1],
        Ragdoll.Part.Head => _head,
        Ragdoll.Part.LeftArm => _leftArm.Upper,
        Ragdoll.Part.LeftForeArm => _leftArm.Lower,
        Ragdoll.Part.RightArm => _rightArm.Upper,
        Ragdoll.Part.RightForeArm => _rightArm.Lower,
        Ragdoll.Part.LeftLeg => _leftLeg.Upper,
        Ragdoll.Part.LeftShin => _leftLeg.Lower,
        Ragdoll.Part.RightLeg => _rightLeg.Upper,
        _ => _rightLeg.Lower,
    };

    public Build Measures()
    {
        var joints = new Vector3[Ragdoll.Parts];
        for (var i = 0; i < joints.Length; i++) joints[i] = _rest[BoneOf((Ragdoll.Part)i)].Origin;
        // He bends in the small of his back and not where the chest begins.
        joints[(int)Ragdoll.Part.Chest] = _rest[_spine[0]].Origin;
        Vector3[] ends =
        [
            joints[0] + Vector3.Up * 0.08f, _rest[_neck].Origin, joints[2] + Vector3.Up * 0.2f,
            joints[4], _rest[_leftArm.Tip].Origin, joints[6], _rest[_rightArm.Tip].Origin,
            joints[8], _rest[_leftLeg.End].Origin, joints[10], _rest[_rightLeg.End].Origin,
        ];
        return new Build(joints, ends, _rest[_spine[^1]].Origin, _rest[_leftLeg.End].Origin, _rest[_rightLeg.End].Origin, _rest[_leftArm.End].Origin, _rest[_rightArm.End].Origin,
            (_rest[_leftArm.Tip].Origin - _rest[_leftArm.End].Origin).Normalized(), (_rest[_rightArm.Tip].Origin - _rest[_rightArm.End].Origin).Normalized());
    }

    /// <summary>What carries a point of this part from where it is in <see cref="Measures"/> to where it is now, in the world.</summary>
    public Transform3D PlaceOf(Ragdoll.Part part)
    {
        var bone = BoneOf(part);
        var turn = _now[bone].Basis * _rest[bone].Basis.Inverse();
        return GlobalTransform * new Transform3D(turn, _now[bone].Origin - turn * _rest[bone].Origin);
    }

    public Transform3D WeaponPlace => (GlobalTransform * _weapon.Transform).Orthonormalized();

    /// <summary>Where the bullets leave the weapon, in the world.</summary>
    public Vector3 Muzzle => _weapon.GlobalTransform * _model3D.Muzzle;

    public void Take(in BodyPose pose)
    {
        var hips = new Basis(pose.Hips);
        Put(_hips, pose.HipsAt, hips);
        _skeleton.SetBonePosePosition(_hips, pose.HipsAt);
        var parent = _hips;
        for (var i = 0; i < _spine.Length; i++)
        {
            Turn(_spine[i], parent, new Basis(pose.Hips.Slerp(pose.Chest, (i + 1f) / _spine.Length)));
            parent = _spine[i];
        }
        Turn(_neck, parent, new Basis(pose.Chest.Slerp(pose.Head, 0.5f)));
        Turn(_head, _neck, new Basis(pose.Head));

        Bend(_leftLeg, pose.LeftFoot, pose.LeftKnee, Vector3.Forward);
        Bend(_rightLeg, pose.RightFoot, pose.RightKnee, Vector3.Forward);
        Turn(_leftLeg.End, _leftLeg.Lower, new Basis(pose.LeftFootTurn));
        Turn(_rightLeg.End, _rightLeg.Lower, new Basis(pose.RightFootTurn));

        var chest = new Transform3D(new Basis(pose.Chest), _now[_spine[^1]].Origin);
        _back.Transform = chest;
        Turn(_leftArm.Root, _spine[^1], chest.Basis);
        Turn(_rightArm.Root, _spine[^1], chest.Basis);
        var weapon = new Transform3D(new Basis(pose.Weapon), chest * pose.WeaponAt);
        if (pose.WeaponLies > 0) weapon = weapon.InterpolateWith(pose.WeaponGround, pose.WeaponLies);
        _weapon.Transform = weapon;
        var tool = new Transform3D(new Basis(pose.ToolTurn), chest * pose.ToolAt);
        if (pose.ToolStands > 0) tool = tool.InterpolateWith(pose.ToolGround, pose.ToolStands);
        Hold(_rightArm, weapon, _grip.Right, pose.RightHandFree, pose.RightHandFree is { IsOnTool: true } ? tool : chest, pose.RightElbow);
        Hold(_leftArm, weapon, _grip.Left, pose.LeftHandFree, pose.LeftHandFree is { IsOnTool: true } ? tool : chest, pose.LeftElbow);
        ShowMagazine(pose.HasMagazineInHand && _model3D.Magazine is not null, weapon.Basis, pose.CoverOpen);
        if (pose.Tool != Tool.None && _tool is null) _skeleton.AddChild(_tool = new MeshInstance3D());
        if (_tool is null) return;
        _tool.Visible = pose.Tool != Tool.None;
        if (!_tool.Visible) return;
        _tool.Mesh = pose.Tool switch
        {
            Tool.Spade => WeaponModel.Spade,
            Tool.Hammer => WeaponModel.Hammer,
            Tool.Drone => DroneModel.Held,
            Tool.Controller => WeaponModel.Controller,
            Tool.Antenna => WeaponModel.Antenna,
            Tool.Launcher => WeaponModel.Launcher,
            Tool.Mortar => WeaponModel.Mortar,
            Tool.WireCoil => WeaponModel.WireCoil,
            Tool.Mine => ObstacleModel.HeldMine,
            Tool.TankMine => ObstacleModel.HeldTankMine,
            Tool.Grenade => GrenadeEffects.Held,
            Tool.AmmoBox => WeaponModel.AmmoBox,
            _ => Sandbags.Full,
        };
        _tool.Transform = pose.Tool == Tool.WireCoil ? tool.ScaledLocal(new Vector3(pose.ToolSpan, 1, 1)) : tool;
        if (pose.Tool == Tool.Mortar && _legs is null) _tool.AddChild(_legs = new MeshInstance3D { Mesh = WeaponModel.MortarLegs });
        if (_legs is not null) (_legs.Visible, _legs.Transform) = (pose.Tool == Tool.Mortar, WeaponModel.LegsAt(pose.ToolLegs));
        if (pose.Rocket is not null && _rocket is null) _tool.AddChild(_rocket = new MeshInstance3D());
        if (_rocket is null) return;
        _rocket.Visible = pose is { Tool: Tool.Launcher or Tool.Mortar or Tool.AmmoBox, Rocket: not null };
        (_rocket.Mesh, var place) = pose.Tool switch
        {
            Tool.Mortar => (WeaponModel.Bomb, WeaponModel.MuzzleAt),
            Tool.AmmoBox => Round is null ? (_model3D.Magazine, -_model3D.MagazineAt) : (Round, Vector3.Zero),
            _ => (WeaponModel.Rocket, WeaponModel.RocketAt),
        };
        _rocket.Position = place + (pose.Rocket ?? Vector3.Zero);
    }

    private void ShowMagazine(bool isInHand, Basis turn, float open)
    {
        if (_model3D.Cover is null) open = 0;
        if (open > 0 && _cover is null) _weapon.AddChild(_cover = new MeshInstance3D { Mesh = _model3D.Cover });
        if (_cover is not null) _cover.Visible = open > 0;
        if (open > 0) _cover!.Transform = WeaponModel.CoverAt(open);
        if (isInHand && _magazine is null) _skeleton.AddChild(_magazine = new MeshInstance3D { Mesh = _model3D.Magazine });
        if (_magazine is null && _cover is null) return;
        _weaponMesh.Mesh = isInHand ? _model3D.Bare : open > 0 ? _model3D.Opened : _model3D.Mesh;
        if (_magazine is null) return;
        _magazine.Visible = isInHand;
        if (!isInHand) return;
        var palm = _now[_leftArm.End].Origin.Lerp(_now[_leftArm.End] * (_rest[_leftArm.End].AffineInverse() * _rest[_leftArm.Tip].Origin), 0.6f);
        _magazine.Transform = new Transform3D(turn, palm - turn * _model3D.MagazineAt);
    }

    /// <summary>Puts a hand on the weapon, or where the pose wants it when it is free.</summary>
    private void Hold(Limb arm, in Transform3D weapon, HandHold hold, HandHold? free, in Transform3D chest, Vector3 elbow)
    {
        var (wrist, fingers, thumb) = (weapon * hold.Wrist, weapon.Basis * hold.Fingers, weapon.Basis * hold.Thumb);
        if (free is { } own)
        {
            wrist = wrist.Lerp(chest * own.Wrist, own.Share);
            fingers = fingers.Normalized().Lerp(chest.Basis * own.Fingers.Normalized(), own.Share);
            thumb = thumb.Normalized().Lerp(chest.Basis * own.Thumb.Normalized(), own.Share);
        }
        Bend(arm, wrist, elbow, Vector3.Back);
        var wanted = Frame(fingers, thumb);
        var rest = Frame(_rest[arm.Tip].Origin - _rest[arm.End].Origin, Vector3.Back);
        Turn(arm.End, arm.Lower, wanted * rest.Transposed());
    }

    /// <summary>Reaches for a target with two bones. The joint between them points to the pole.</summary>
    private void Bend(Limb limb, Vector3 target, Vector3 pole, Vector3 foldsTo)
    {
        var from = _now[limb.Root] * (_rest[limb.Root].AffineInverse() * _rest[limb.Upper].Origin);
        var way = target - from;
        var longest = (limb.UpperLength + limb.LowerLength) * 0.995f;
        var distance = Mathf.Clamp(way.Length(), Mathf.Abs(limb.UpperLength - limb.LowerLength) + 0.02f, longest);
        way = way.Normalized();
        var aside = (pole - way * pole.Dot(way)).Normalized();
        var cos = (limb.UpperLength * limb.UpperLength + distance * distance - limb.LowerLength * limb.LowerLength) / (2 * limb.UpperLength * distance);
        var sin = Mathf.Sqrt(Mathf.Max(0, 1 - cos * cos));
        var joint = from + (way * cos + aside * sin) * limb.UpperLength;
        var end = from + way * distance;

        var hinge = way.Cross(-aside);
        var upperRest = _rest[limb.Lower].Origin - _rest[limb.Upper].Origin;
        var lowerRest = _rest[limb.End].Origin - _rest[limb.Lower].Origin;
        Turn(limb.Upper, limb.Root, Frame(joint - from, hinge) * Frame(upperRest, upperRest.Cross(foldsTo)).Transposed());
        Turn(limb.Lower, limb.Upper, Frame(end - joint, hinge) * Frame(lowerRest, lowerRest.Cross(foldsTo)).Transposed());
    }

    private static Basis Frame(Vector3 along, Vector3 aside)
    {
        var y = along.Normalized();
        var x = (aside - y * aside.Dot(y)).Normalized();
        return new Basis(x, y, x.Cross(y));
    }

    /// <summary>Turns a bone away from its rest by the given rotation, measured in the rig.</summary>
    private void Turn(int bone, int parent, Basis turn)
    {
        var at = _now[parent] * (_rest[parent].AffineInverse() * _rest[bone].Origin);
        Put(bone, at, turn);
        _skeleton.SetBonePoseRotation(bone, (_now[parent].Basis.Inverse() * _now[bone].Basis).GetRotationQuaternion());
    }

    private void Put(int bone, Vector3 at, Basis turn)
    {
        _now[bone] = new Transform3D(turn * _rest[bone].Basis, at);
        if (bone == _hips) _skeleton.SetBonePoseRotation(bone, _now[bone].Basis.GetRotationQuaternion());
    }

    private Limb LimbOf(int root, string upper, string lower, string end, string tip)
    {
        int a = Bone(upper), b = Bone(lower), c = Bone(end);
        return new Limb(root, a, b, c, Bone(tip),
            _rest[a].Origin.DistanceTo(_rest[b].Origin), _rest[b].Origin.DistanceTo(_rest[c].Origin));
    }

    private int Bone(string name)
    {
        for (var bone = 0; bone < _skeleton.GetBoneCount(); bone++)
            if (_skeleton.GetBoneName(bone).EndsWith(name, StringComparison.Ordinal)) return bone;
        throw new InvalidOperationException($"The soldier model has no bone {name}.");
    }
}
