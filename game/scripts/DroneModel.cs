using System;
using Godot;

namespace Bounding.Game;

/// <summary>A small machine with four rotors. The one for strikes carries a charge under its belly, the one for watching a camera.</summary>
public partial class DroneModel : Node3D
{
    private const float ArmLength = 0.24f;
    private const float RotorTurns = 5;

    /// <summary>Drawn larger than life, or nobody would find it in the sky.</summary>
    private const float Enlarged = 2.2f;

    private static readonly StandardMaterial3D Frame = WorldSpace.Paint(new Color("23262a"), 0.6f);
    private static readonly StandardMaterial3D Body = WorldSpace.Paint(new Color("5c6066"), 0.5f);
    private static readonly StandardMaterial3D Charge = WorldSpace.Paint(new Color("5a5f3a"), 0.7f);
    private static readonly StandardMaterial3D Lens = WorldSpace.Paint(new Color("101418"), 0.15f);
    private static readonly StandardMaterial3D Blur = new()
    {
        AlbedoColor = new Color(0.12f, 0.13f, 0.14f, 0.4f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private readonly Node3D[] _rotors = new Node3D[4];

    public DroneModel(bool isStrike)
    {
        Scale = Vector3.One * Enlarged;
        Part(new BoxMesh { Size = new Vector3(0.12f, 0.06f, 0.2f) }, isStrike ? Frame : Body, Vector3.Zero);
        for (var i = 0; i < 4; i++)
        {
            var angle = Mathf.Pi / 4 + i * Mathf.Pi / 2;
            var way = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var arm = Part(new BoxMesh { Size = new Vector3(ArmLength, 0.018f, 0.03f) }, Frame, way * ArmLength / 2);
            arm.Rotation = new Vector3(0, -angle, 0);
            Part(new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.05f, RadialSegments = 8 }, Frame, way * ArmLength + Vector3.Up * 0.02f);
            // The turning blades blur into a disc in which one still sees them flicker.
            var rotor = new Node3D { Position = way * ArmLength + Vector3.Up * 0.05f };
            rotor.AddChild(Mesh(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.003f, RadialSegments = 20 }, Blur));
            rotor.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.23f, 0.005f, 0.018f) }, Frame));
            AddChild(rotor);
            _rotors[i] = rotor;
        }
        if (isStrike)
        {
            var charge = Part(new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.05f, Height = 0.3f, RadialSegments = 10 }, Charge, new Vector3(0, -0.07f, -0.02f));
            charge.Rotation = new Vector3(Mathf.Pi / 2, 0, 0);
        }
        else Part(new SphereMesh { Radius = 0.04f, Height = 0.08f, RadialSegments = 10, Rings = 6 }, Lens, new Vector3(0, -0.05f, -0.08f));
    }

    /// <summary>False once it falls.</summary>
    public bool IsRunning { get; set; } = true;

    public override void _Process(double delta)
    {
        if (!IsRunning) return;
        for (var i = 0; i < _rotors.Length; i++) _rotors[i].RotateY((i % 2 == 0 ? 1 : -1) * Mathf.Tau * RotorTurns * (float)delta);
    }

    private MeshInstance3D Part(Mesh mesh, Material material, Vector3 place)
    {
        var part = Mesh(mesh, material);
        part.Position = place;
        AddChild(part);
        return part;
    }

    private static MeshInstance3D Mesh(Mesh mesh, Material material) => new() { Mesh = mesh, MaterialOverride = material };
}
