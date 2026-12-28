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

    /// <summary>In the hands of a man it is closer to its real size.</summary>
    private const float InHand = 1.25f;
    private const float GrowSeconds = 1.6f;

    private static readonly Color Carbon = new("26282a");
    private static readonly Color Shell = new("4d5148");
    private static readonly Color Olive = new("50563a");
    private static readonly Color Strap = new("6f6a52");

    private static readonly Mesh Scout = Create(isStrike: false, 1);
    private static readonly Mesh Strike = Create(isStrike: true, 1);
    private static readonly Mesh Blades = CreateBlades();
    private static readonly StandardMaterial3D Blur = new()
    {
        AlbedoColor = new Color(0.12f, 0.13f, 0.14f, 0.22f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private readonly Node3D[] _rotors = new Node3D[4];
    private readonly MeshInstance3D[] _discs = new MeshInstance3D[4];
    private bool _isRunning = true;
    private float _age = GrowSeconds;

    /// <summary>As its pilot holds it before the start, its nose towards +Z.</summary>
    public static Mesh Held { get; } = Create(isStrike: false, InHand, withBlades: true);

    public DroneModel(bool isStrike)
    {
        Scale = Vector3.One * Enlarged;
        AddChild(new MeshInstance3D { Mesh = isStrike ? Strike : Scout });
        for (var i = 0; i < 4; i++)
        {
            // The turning blades blur into a disc in which one still sees them flicker.
            _rotors[i] = new Node3D { Position = RotorAt(i) };
            _discs[i] = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.002f, RadialSegments = 24, Rings = 1 },
                MaterialOverride = Blur,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _rotors[i].AddChild(_discs[i]);
            _rotors[i].AddChild(new MeshInstance3D { Mesh = Blades });
            AddChild(_rotors[i]);
        }
    }

    private static Vector3 WayOf(int arm) => new(Mathf.Cos(Mathf.Pi / 4 + arm * Mathf.Pi / 2), 0, Mathf.Sin(Mathf.Pi / 4 + arm * Mathf.Pi / 2));
    private static Vector3 RotorAt(int arm) => WayOf(arm) * ArmLength + Vector3.Up * 0.052f;

    private static ArrayMesh Create(bool isStrike, float size, bool withBlades = false)
    {
        var turn = withBlades ? new Basis(Vector3.Up, Mathf.Pi) : Basis.Identity;
        var sketch = new MeshSketch { Place = new Transform3D(turn.Scaled(Vector3.One * size), Vector3.Zero), Paint = Carbon };
        for (var i = 0; i < 4; i++)
        {
            var way = WayOf(i);
            sketch.Beam(way * 0.03f, way * ArmLength, 0.028f, 0.014f);
            sketch.Tube([way * ArmLength + Vector3.Down * 0.012f, way * ArmLength + Vector3.Up * 0.03f, way * ArmLength + Vector3.Up * 0.045f], [0.024f, 0.022f, 0.01f], 10);
            if (withBlades) DrawBlades(sketch, RotorAt(i), i);
        }
        if (isStrike) DrawStrike(sketch);
        else DrawScout(sketch);
        return sketch.Build(WorldMaterials.Surface(0.12f, 0.3f, 0.6f));
    }

    /// <summary>A closed shell with a camera under its nose, on two skids.</summary>
    private static void DrawScout(MeshSketch sketch)
    {
        sketch.Paint = Shell;
        sketch.Tube([new(0, 0.012f, -0.15f), new(0, 0.014f, -0.13f), new(0, 0.018f, -0.05f), new(0, 0.018f, 0.06f), new(0, 0.012f, 0.13f), new(0, 0.01f, 0.15f)],
            [0.012f, 0.04f, 0.056f, 0.054f, 0.036f, 0.01f], 12);
        sketch.Paint = Carbon;
        sketch.Box(new(0, 0.074f, 0.015f), new(0.05f, 0.016f, 0.1f), 0.8f);
        sketch.Rod(new(0, -0.03f, -0.09f), new(0, -0.055f, -0.1f), 0.012f);
        sketch.Rod(new(-0.03f, -0.066f, -0.1f), new(0.03f, -0.066f, -0.1f), 0.024f, 10);
        sketch.Paint = new Color("0d1114");
        sketch.Rod(new(0, -0.068f, -0.1f), new(0, -0.074f, -0.132f), 0.015f, 10);
        sketch.Paint = Carbon;
        foreach (var side in new[] { -1, 1 })
        {
            sketch.Rod(new(side * 0.075f, -0.11f, -0.09f), new(side * 0.075f, -0.11f, 0.1f), 0.005f, 6);
            sketch.Rod(new(side * 0.035f, -0.02f, -0.04f), new(side * 0.075f, -0.11f, -0.05f), 0.005f, 6);
            sketch.Rod(new(side * 0.035f, -0.02f, 0.05f), new(side * 0.075f, -0.11f, 0.06f), 0.005f, 6);
        }
    }

    /// <summary>A bare frame of plates with the battery strapped on top and the charge below.</summary>
    private static void DrawStrike(MeshSketch sketch)
    {
        sketch.Paint = Carbon;
        sketch.Box(new(0, 0, 0), new(0.07f, 0.008f, 0.2f));
        sketch.Box(new(0, 0.034f, 0), new(0.06f, 0.006f, 0.17f));
        foreach (var x in new[] { -0.025f, 0.025f })
            foreach (var z in new[] { -0.07f, 0.07f }) sketch.Rod(new(x, 0, z), new(x, 0.034f, z), 0.004f, 6);
        sketch.Box(new(0, 0.02f, -0.095f), new(0.035f, 0.032f, 0.025f));
        sketch.Rod(new(0, 0.03f, 0.08f), new(0, 0.12f, 0.13f), 0.004f, 6);
        sketch.Paint = new Color("3a3c3a");
        sketch.Box(new(0, 0.058f, 0.01f), new(0.048f, 0.04f, 0.125f));
        sketch.Paint = Strap;
        sketch.Box(new(0, 0.058f, -0.02f), new(0.052f, 0.044f, 0.016f));
        sketch.Box(new(0, 0.058f, 0.045f), new(0.052f, 0.044f, 0.016f));
        sketch.Paint = Olive;
        sketch.Tube([new(0, -0.045f, -0.21f), new(0, -0.045f, -0.15f), new(0, -0.045f, -0.02f), new(0, -0.045f, 0.03f), new(0, -0.045f, 0.13f)],
            [0.006f, 0.034f, 0.036f, 0.018f, 0.016f], 12);
        for (var i = 0; i < 4; i++)
        {
            var way = WayOf(i);
            sketch.Beam(new Vector3(0, -0.045f, 0.11f) + new Vector3(way.X, way.Z, 0) * 0.012f, new Vector3(0, -0.045f, 0.13f) + new Vector3(way.X, way.Z, 0) * 0.04f, 0.004f, 0.03f);
        }
        sketch.Paint = Strap;
        sketch.Box(new(0, -0.03f, -0.06f), new(0.078f, 0.07f, 0.012f));
    }

    private static ArrayMesh CreateBlades()
    {
        var sketch = new MeshSketch { Paint = Carbon };
        DrawBlades(sketch, Vector3.Zero, 0);
        return sketch.Build(WorldMaterials.Surface(0.05f, 0.3f, 0.6f));
    }

    private static void DrawBlades(MeshSketch sketch, Vector3 at, int number)
    {
        var way = Vector3.Right.Rotated(Vector3.Up, number * 1.1f);
        sketch.Paint = Carbon;
        sketch.Beam(at - way * 0.118f, at, 0.017f, 0.003f, 0.2f);
        sketch.Beam(at, at + way * 0.118f, 0.017f, 0.003f, -0.2f);
    }

    /// <summary>It has just left the hands of its pilot and grows from the size it had there.</summary>
    public void StartFromHand()
    {
        _age = 0;
        Scale = Vector3.One * InHand;
    }

    /// <summary>False once it falls.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (_isRunning == value) return;
            _isRunning = value;
            // One can tell the single blades when they stand still.
            foreach (var disc in _discs) disc.Visible = value;
        }
    }

    public override void _Process(double delta)
    {
        if (_age < GrowSeconds)
        {
            _age += (float)delta;
            Scale = Vector3.One * Mathf.Lerp(InHand, Enlarged, Mathf.SmoothStep(0, GrowSeconds, _age));
        }
        if (!IsRunning) return;
        for (var i = 0; i < _rotors.Length; i++) _rotors[i].RotateY((i % 2 == 0 ? 1 : -1) * Mathf.Tau * RotorTurns * (float)delta);
    }
}
