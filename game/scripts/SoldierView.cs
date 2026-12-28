using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Placeholder figure of one soldier, animated from its activity.</summary>
public partial class SoldierView : Node3D
{
    private static readonly CapsuleMesh Leg = new() { Radius = 0.09f, Height = 0.9f, RadialSegments = 8, Rings = 2 };
    private static readonly BoxMesh Torso = new() { Size = new Vector3(0.42f, 0.6f, 0.26f) };
    private static readonly BoxMesh Pack = new() { Size = new Vector3(0.34f, 0.42f, 0.18f) };
    private static readonly CapsuleMesh Arm = new() { Radius = 0.065f, Height = 0.62f, RadialSegments = 8, Rings = 2 };
    private static readonly SphereMesh Head = new() { Radius = 0.12f, Height = 0.26f, RadialSegments = 10, Rings = 6 };
    private static readonly SphereMesh Helmet = new() { Radius = 0.165f, Height = 0.2f, RadialSegments = 10, Rings = 4, IsHemisphere = true };
    private static readonly BoxMesh Rifle = new() { Size = new Vector3(0.05f, 0.09f, 0.85f) };
    private static readonly BoxMesh MachineGun = new() { Size = new Vector3(0.09f, 0.13f, 1.2f) };
    private static readonly StandardMaterial3D Skin = WorldSpace.Paint(new Color("b58a6c"));
    private static readonly StandardMaterial3D Steel = WorldSpace.Paint(new Color("25272a"), 0.5f);
    private static readonly StandardMaterial3D MedicWhite = WorldSpace.Paint(new Color("d9d6cc"));

    private readonly Node3D _body = new();
    private readonly MeshInstance3D _leftLeg;
    private readonly MeshInstance3D _rightLeg;
    private readonly MeshInstance3D _ring;
    private float _stride;

    public SoldierView(SquadType type, bool carriesMachineGun, Material uniform, Material gear, Material ring)
    {
        AddChild(_body);
        _leftLeg = Part(Leg, new Vector3(-0.11f, 0.45f, 0), uniform);
        _rightLeg = Part(Leg, new Vector3(0.11f, 0.45f, 0), uniform);
        Part(Torso, new Vector3(0, 1.16f, 0), gear);
        Part(Pack, new Vector3(0, 1.2f, 0.2f), type == SquadType.Medic ? MedicWhite : uniform);
        Part(Arm, new Vector3(-0.2f, 1.2f, -0.2f), uniform).RotationDegrees = new Vector3(65, -25, 0);
        Part(Arm, new Vector3(0.25f, 1.15f, -0.12f), uniform).RotationDegrees = new Vector3(50, 10, 0);
        Part(Head, new Vector3(0, 1.6f, 0), Skin);
        Part(Helmet, new Vector3(0, 1.62f, 0), type == SquadType.Medic ? MedicWhite : gear);
        Part(carriesMachineGun ? MachineGun : Rifle, new Vector3(0.08f, 1.15f, -0.42f), Steel).RotationDegrees = new Vector3(-8, 8, 0);

        _ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.5f, OuterRadius = 0.62f, Rings = 24, RingSegments = 4 },
            MaterialOverride = ring,
            Position = Vector3.Up * 0.06f,
            Scale = new Vector3(1, 0.3f, 1),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_ring);
    }

    public bool Selected
    {
        set => _ring.Visible = value;
    }

    public void Show(Vector3 position, float facing, Stance stance, Activity activity, float metresMoved)
    {
        Position = position;
        _body.Rotation = new Vector3(0, WorldSpace.ToYaw(facing), 0);

        // The legs follow the ground covered, so the feet do not slide.
        _stride += metresMoved * (activity == Activity.Running ? 2.6f : 3.6f);
        var reach = activity switch
        {
            Activity.Running => 0.75f,
            Activity.Walking => 0.45f,
            Activity.Climbing => 0.9f,
            _ => 0f,
        };
        var swing = Mathf.Sin(_stride) * reach;
        _leftLeg.Rotation = new Vector3(swing, 0, 0);
        _rightLeg.Rotation = new Vector3(-swing, 0, 0);
        _body.Rotation += new Vector3(activity == Activity.Running ? -0.16f : 0, 0, 0);
        // Until there are real animations, a kneeling soldier is simply lower.
        _body.Scale = new Vector3(1, stance == Stance.Kneeling ? 0.72f : 1, 1);
        _body.Position = Vector3.Up * (activity == Activity.Climbing ? 0.8f : Mathf.Abs(swing) * 0.05f);
    }

    private MeshInstance3D Part(Mesh mesh, Vector3 position, Material material)
    {
        var part = new MeshInstance3D { Mesh = mesh, Position = position, MaterialOverride = material };
        _body.AddChild(part);
        return part;
    }
}
