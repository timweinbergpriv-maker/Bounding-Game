using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Placeholder figure of one soldier with jointed legs, posed from stance and activity.</summary>
public partial class SoldierView : Node3D
{
    private const float HipHeight = 0.9f;
    private const float LegPart = HipHeight / 2;

    private static readonly CapsuleMesh Thigh = new() { Radius = 0.085f, Height = LegPart + 0.12f, RadialSegments = 10, Rings = 3 };
    private static readonly CapsuleMesh Shin = new() { Radius = 0.065f, Height = LegPart + 0.06f, RadialSegments = 10, Rings = 3 };
    private static readonly BoxMesh Boot = new() { Size = new Vector3(0.1f, 0.1f, 0.27f) };
    private static readonly CapsuleMesh Torso = new() { Radius = 0.17f, Height = 0.66f, RadialSegments = 14, Rings = 5 };
    private static readonly CapsuleMesh Vest = new() { Radius = 0.19f, Height = 0.46f, RadialSegments = 14, Rings = 5 };
    private static readonly BoxMesh Pack = new() { Size = new Vector3(0.3f, 0.4f, 0.17f) };
    private static readonly CapsuleMesh Arm = new() { Radius = 0.055f, Height = 0.6f, RadialSegments = 10, Rings = 3 };
    private static readonly SphereMesh Head = new() { Radius = 0.1f, Height = 0.23f, RadialSegments = 12, Rings = 8 };
    private static readonly SphereMesh Helmet = new() { Radius = 0.14f, Height = 0.17f, RadialSegments = 14, Rings = 6, IsHemisphere = true };
    private static readonly BoxMesh Rifle = new() { Size = new Vector3(0.045f, 0.08f, 0.85f) };
    private static readonly BoxMesh MachineGun = new() { Size = new Vector3(0.07f, 0.12f, 1.15f) };
    private static readonly StandardMaterial3D Skin = WorldSpace.Paint(new Color("b58a6c"));
    private static readonly StandardMaterial3D Leather = WorldSpace.Paint(new Color("4b382a"));
    private static readonly StandardMaterial3D Steel = WorldSpace.Paint(new Color("25272a"), 0.5f);
    private static readonly StandardMaterial3D MedicWhite = WorldSpace.Paint(new Color("d9d6cc"));

    private readonly Node3D _figure = new();
    private readonly Node3D _body = new();
    private readonly Node3D _upperBody = new();
    private readonly Node3D _arms = new();
    private readonly (Node3D Hip, Node3D Knee) _left;
    private readonly (Node3D Hip, Node3D Knee) _right;
    private readonly MeshInstance3D _weapon;
    private readonly MeshInstance3D _ring;
    private readonly Material _ringMaterial;
    private readonly Material _selectedMaterial;
    private readonly Label3D _alert = WorldSpace.Sign(30);
    private Pose _pose;
    private bool _isPosed;
    private float _stride;

    /// <summary>Everything that blends when the soldier changes his stance.</summary>
    private readonly record struct Pose(float Hip, float Lean, float Lying, float Kneeling, float Arms, Vector3 Weapon);

    /// <summary>The weapon this figure was built with.</summary>
    public WeaponType Weapon { get; }

    public SoldierView(bool isMedic, WeaponType weapon, Material uniform, Material gear, Material ring, Material selected)
    {
        Weapon = weapon;
        (_ringMaterial, _selectedMaterial) = (ring, selected);
        AddChild(_figure);
        _figure.AddChild(_body);
        _body.AddChild(_upperBody);
        _upperBody.AddChild(_arms);
        _left = AddLeg(-0.1f, uniform);
        _right = AddLeg(0.1f, uniform);

        // Heights of the upper body are measured from the hip.
        AddPart(_upperBody, Torso, new Vector3(0, 0.27f, 0), uniform);
        AddPart(_upperBody, Vest, new Vector3(0, 0.32f, 0), gear);
        AddPart(_upperBody, Pack, new Vector3(0, 0.32f, 0.23f), isMedic ? MedicWhite : gear);
        AddPart(_upperBody, Head, new Vector3(0, 0.7f, -0.02f), Skin);
        AddPart(_upperBody, Helmet, new Vector3(0, 0.71f, -0.01f), isMedic ? MedicWhite : gear);
        _arms.Position = new Vector3(0, 0.5f, 0);
        AddPart(_arms, Arm, new Vector3(-0.17f, -0.22f, -0.03f), uniform).RotationDegrees = new Vector3(8, 0, 22);
        AddPart(_arms, Arm, new Vector3(0.2f, -0.2f, 0.02f), uniform).RotationDegrees = new Vector3(-12, 0, -8);
        _weapon = AddPart(_figure, weapon == WeaponType.MachineGun ? MachineGun : Rifle, Vector3.Zero, Steel);

        _ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.62f, OuterRadius = 0.68f, Rings = 40, RingSegments = 4 },
            Position = Vector3.Up * 0.06f,
            Scale = new Vector3(1, 0.3f, 1),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = ring,
        };
        AddChild(_ring);
        AddChild(_alert);
    }

    public bool Selected
    {
        set
        {
            _ring.MaterialOverride = value ? _selectedMaterial : _ringMaterial;
            _ring.Scale = value ? new Vector3(1.12f, 0.5f, 1.12f) : new Vector3(1, 0.3f, 1);
        }
    }

    public void Show(Vector3 position, float facing, in SoldierState state, float metresMoved, float seconds)
    {
        Position = position;
        _figure.Rotation = new Vector3(0, WorldSpace.ToYaw(facing), 0);
        _ring.Visible = state.Wound < Wound.Critical;
        ShowAlert(state);

        var wanted = PoseOf(state);
        var share = _isPosed ? 1 - Mathf.Exp(-9 * seconds) : 1;
        _isPosed = true;
        _pose = new Pose(
            Mathf.Lerp(_pose.Hip, wanted.Hip, share), Mathf.Lerp(_pose.Lean, wanted.Lean, share),
            Mathf.Lerp(_pose.Lying, wanted.Lying, share), Mathf.Lerp(_pose.Kneeling, wanted.Kneeling, share),
            Mathf.Lerp(_pose.Arms, wanted.Arms, share), _pose.Weapon.Lerp(wanted.Weapon, share));

        _body.Position = new Vector3(0, _pose.Hip, 0.35f * _pose.Lying);
        _body.Rotation = new Vector3(-Mathf.Pi / 2 * _pose.Lying, 0, 0);
        _upperBody.Rotation = new Vector3(-_pose.Lean, 0, 0);
        _arms.Rotation = new Vector3(_pose.Arms, 0, 0);
        _weapon.Position = _pose.Weapon;
        _weapon.Rotation = new Vector3(0, state.Wound >= Wound.Critical ? 1.1f : 0, 0);
        MoveLegs(state.Activity, metresMoved);
    }

    private static Pose PoseOf(in SoldierState state)
    {
        if (state.Wound >= Wound.Critical) return new Pose(0.15f, 0, 1, 0, 0.4f, new Vector3(0.55f, 0.05f, -0.4f));
        if (state.Stance == Stance.Prone) return new Pose(0.16f, -0.18f, 1, 0, 2.6f, new Vector3(0.1f, 0.27f, -0.95f));

        // The head is as high as the simulation says; legs and back share the difference.
        var isMoving = state.Activity != Activity.Idle;
        var missing = Mathf.Max(0, 1.67f - state.Height);
        var lean = isMoving ? state.Activity == Activity.Running ? 0.25f : 0.12f + missing * 0.5f : missing * 0.4f;
        var hip = Mathf.Clamp(state.Height - 0.12f - 0.68f * Mathf.Cos(lean), 0.42f, HipHeight);
        var kneeling = !isMoving && hip < 0.7f ? 1 : 0;
        var weaponHeight = isMoving ? hip + 0.28f : state.Height - 0.2f;
        return new Pose(hip, lean, 0, kneeling, isMoving ? 0.9f : 1.35f, new Vector3(0.09f, weaponHeight, -0.42f));
    }

    private void MoveLegs(Activity activity, float metresMoved)
    {
        // The legs follow the ground covered, so the feet do not slide.
        _stride += metresMoved * (activity == Activity.Running ? 2.6f : 3.6f);
        var reach = activity switch
        {
            Activity.Running => 0.8f,
            Activity.Walking => 0.45f,
            Activity.Climbing => 0.9f,
            _ => 0f,
        };
        var swing = Mathf.Sin(_stride) * reach;
        var bend = Mathf.Acos(Mathf.Clamp(_pose.Hip / HipHeight, 0, 1)) * (1 - _pose.Lying);
        // One foot in front and the other knee on the ground.
        Pose(_left, swing, front: 1.5f);
        Pose(_right, -swing, front: 0.1f);

        void Pose((Node3D Hip, Node3D Knee) leg, float legSwing, float front)
        {
            var kneel = _pose.Kneeling * (1 - _pose.Lying);
            leg.Hip.Rotation = new Vector3(Mathf.Lerp(bend + legSwing, front, kneel), 0, 0);
            var knee = -2 * bend - Mathf.Max(0, -legSwing) * 1.2f - Mathf.Abs(legSwing) * 0.3f;
            leg.Knee.Rotation = new Vector3(Mathf.Lerp(knee, -1.5f, kneel), 0, 0);
        }
    }

    private void ShowAlert(in SoldierState state)
    {
        (_alert.Text, _alert.Modulate) = state switch
        {
            { Details: null } or { Wound: Wound.Dead } => ("", Colors.White),
            { Wound: >= Wound.Severe } => ("+", new Color("c8402f")),
            { Details.Spirit: Spirit.Broken } => ("!!", new Color("c8402f")),
            { Details.Pressure: >= Pressure.Pinned } => ("!", new Color("d98a1f")),
            _ => ("", Colors.White),
        };
        _alert.Position = Vector3.Up * (state.Height + 0.55f);
    }

    private (Node3D Hip, Node3D Knee) AddLeg(float side, Material uniform)
    {
        var hip = new Node3D { Position = new Vector3(side, 0, 0) };
        var knee = new Node3D { Position = Vector3.Down * LegPart };
        _body.AddChild(hip);
        hip.AddChild(knee);
        AddPart(hip, Thigh, Vector3.Down * LegPart / 2, uniform);
        AddPart(knee, Shin, Vector3.Down * LegPart / 2, uniform);
        AddPart(knee, Boot, new Vector3(0, 0.05f - LegPart, -0.05f), Leather);
        return (hip, knee);
    }

    private static MeshInstance3D AddPart(Node3D parent, Mesh mesh, Vector3 position, Material material)
    {
        var part = new MeshInstance3D { Mesh = mesh, Position = position, MaterialOverride = material };
        parent.AddChild(part);
        return part;
    }
}
