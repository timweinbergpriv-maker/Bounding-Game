using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

public enum VehicleKind : byte
{
    /// <summary>Eight wheels, room for a squad and a machine gun on the roof.</summary>
    Carrier,
    /// <summary>Tracks, heavy armour and a large gun.</summary>
    Tank,
    /// <summary>Tracks, an automatic gun and room for a squad.</summary>
    FightingVehicle,
    /// <summary>Eight wheels, a radar and two fast guns against drones.</summary>
    AntiAir,
}

/// <summary>The colours of a vehicle.</summary>
public sealed record VehiclePaint(Color Armour, Color Metal, Color Rubber, Color Glass, Color Cloth, bool IsBurnt)
{
    private static readonly Color Dust = new("85775a");

    public static readonly VehiclePaint Own = new(new("4a5040"), new("2c2e2d"), new("252624"), new("141b1f"), new("5c5a43"), false);
    public static readonly VehiclePaint Enemy = Own with { Armour = new("5a5043"), Cloth = new("5e503b") };
    public static readonly VehiclePaint Burnt = new(new("38302a"), new("2a2420"), new("241d18"), new("0c0b0a"), new("2b2622"), true);

    /// <summary>The road leaves its dust on everything up to this height, on nothing if it is 0.</summary>
    public MeshSketch Sketch(float dustHeight = 0) => new() { Paint = Armour, Dust = dustHeight > 0 ? (IsBurnt ? new Color("4c3526") : Dust, 0.1f, dustHeight) : null };

    /// <param name="isHigh">On top of the hull, where the road throws no mud.</param>
    public static ShaderMaterial Surface(bool isHigh = false) => WorldMaterials.Vehicle(isHigh);
}

/// <summary>
/// The parts a vehicle is put together from. Its front looks along +X, its middle stands at the
/// origin on the ground. The gun turns about the origin of its mesh, and so does the turret.
/// </summary>
public sealed record VehicleShape(Mesh Hull, Mesh Turret, Mesh Mantlet, Mesh Tube, Mesh Wheel)
{
    public required Vector3 TurretAt { get; init; }
    public required Vector3 GunAt { get; init; }

    /// <summary>How far in front of the axis of the gun its muzzle is.</summary>
    public required float Muzzle { get; init; }

    /// <summary>How far beside that axis each of two guns is that fire in turn. 0 with a single one.</summary>
    public float MuzzleSide { get; init; }

    /// <summary>What turns on top of the turret all the time, about the origin of its mesh, or null.</summary>
    public Mesh? Radar { get; init; }
    public Vector3 RadarAt { get; init; }

    /// <summary>How far the tube comes back when it fires.</summary>
    public required float Recoil { get; init; }

    /// <summary>The wheels of the right side. Those of the left side stand opposite.</summary>
    public required Vector3[] Wheels { get; init; }
    public required float WheelRadius { get; init; }
    /// <summary>So many axles from the front turn into a bend.</summary>
    public int Steered { get; init; }

    /// <summary>All of it is drawn at this size.</summary>
    public float Scale { get; init; } = 1;

    public Mesh? Ramp { get; init; }
    public Vector3 RampAt { get; init; }
    public float RampLength { get; init; } = 1.36f;

    /// <summary>On the floor below each seat in the back. Whoever sits there looks to the middle.</summary>
    public Vector3[] Seats { get; init; } = [];

    public Mesh? Link { get; init; }

    /// <summary>The line the links of a track run along, seen from the right, over the top to the front.</summary>
    public Vector2[] TrackLine { get; init; } = [];
    public float TrackAt { get; init; }

    private static readonly Dictionary<(VehicleKind, VehiclePaint), VehicleShape> Known = [];

    public static VehicleShape Of(VehicleKind kind, VehiclePaint paint)
    {
        if (Known.TryGetValue((kind, paint), out var shape)) return shape;
        return Known[(kind, paint)] = kind switch
        {
            VehicleKind.Tank => TankShape.Create(paint),
            VehicleKind.FightingVehicle => FightingVehicleShape.Create(paint),
            VehicleKind.AntiAir => AntiAirShape.Create(paint),
            _ => CarrierShape.Create(paint),
        };
    }

    /// <summary>Four or so tubes that throw smoke, pointing outwards and up.</summary>
    public static void DrawSmokeTubes(MeshSketch sketch, Vector3 at, int side, int count, Color metal)
    {
        var (before, paint) = (sketch.Place, sketch.Paint);
        for (var i = 0; i < count; i++)
        {
            var turn = new Basis(Vector3.Up, -side * Mathf.DegToRad(22 + i * 13)) * new Basis(Vector3.Back, Mathf.DegToRad(28));
            sketch.Place = before * new Transform3D(turn, at + new Vector3(-0.115f * i, 0, side * 0.035f * i));
            sketch.Paint = paint;
            sketch.Lathe([new(-0.02f, 0), new(-0.02f, 0.045f), new(0.2f, 0.045f), new(0.2f, 0.036f), new(0.16f, 0.036f)], 10);
            sketch.Paint = metal;
            sketch.Lathe([new(0.16f, 0.036f), new(0.17f, 0)], 10);
        }
        (sketch.Place, sketch.Paint) = (before, paint);
    }

    /// <summary>A round hatch with its hinge and a ring of small windows.</summary>
    public static void DrawHatch(MeshSketch sketch, Vector3 at, float radius, int windows, VehiclePaint paint)
    {
        var before = sketch.Place;
        sketch.Place = before * new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), at);
        sketch.Lathe([new(0, radius * 1.18f), new(0.05f, radius * 1.18f), new(0.065f, radius * 1.1f), new(0.065f, radius), new(0.09f, radius * 0.96f), new(0.105f, radius * 0.8f), new(0.105f, 0)], 20);
        sketch.Place = before;
        sketch.Block(at + new Vector3(-radius, 0.09f, 0), new Vector3(0.12f, 0.06f, 0.2f));
        sketch.Rod(at + new Vector3(0.1f, 0.13f, -0.07f), at + new Vector3(0.1f, 0.13f, 0.07f), 0.012f, 6);
        for (var i = 0; i < windows; i++)
        {
            var angle = Mathf.Tau * i / windows;
            var out_ = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            sketch.Place = before * new Transform3D(new Basis(out_, Vector3.Up, out_.Cross(Vector3.Up)), at + out_ * radius * 1.3f);
            sketch.Paint = paint.Armour;
            sketch.Block(new Vector3(0, 0.055f, 0), new Vector3(0.1f, 0.11f, 0.17f));
            sketch.Paint = paint.Glass;
            sketch.Box(new Vector3(0.05f, 0.065f, 0), new Vector3(0.008f, 0.05f, 0.13f));
        }
        (sketch.Place, sketch.Paint) = (before, paint.Armour);
    }

    /// <summary>A thin aerial on its spring.</summary>
    public static void DrawAerial(MeshSketch sketch, Vector3 at, float length, VehiclePaint paint)
    {
        if (paint.IsBurnt) return;
        sketch.Paint = paint.Metal;
        sketch.Rod(at, at + Vector3.Up * 0.16f, 0.028f);
        sketch.Tube([at + Vector3.Up * 0.16f, at + new Vector3(-length * 0.02f, length * 0.5f, 0), at + new Vector3(-length * 0.08f, length, 0)], [0.009f, 0.007f, 0.004f], 5);
        sketch.Paint = paint.Armour;
    }

    /// <summary>A headlight behind its bars.</summary>
    public static void DrawLight(MeshSketch sketch, Vector3 at, VehiclePaint paint)
    {
        sketch.Block(at, new Vector3(0.16f, 0.17f, 0.3f), 0.02f);
        sketch.Paint = paint.IsBurnt ? paint.Glass : new Color("8d9290");
        foreach (var side in new[] { -1, 1 }) sketch.Rod(at + new Vector3(0.06f, 0, side * 0.07f), at + new Vector3(0.09f, 0, side * 0.07f), 0.05f, 12);
        sketch.Paint = paint.Metal;
        foreach (var side in new[] { -1, 0, 1 })
            sketch.Tube([at + new Vector3(0.05f, -0.12f, side * 0.13f), at + new Vector3(0.17f, -0.08f, side * 0.13f), at + new Vector3(0.17f, 0.1f, side * 0.13f), at + new Vector3(0.02f, 0.14f, side * 0.13f)], [0.01f, 0.01f, 0.01f, 0.01f], 5);
        sketch.Paint = paint.Armour;
    }

    /// <summary>The line of a belt around these wheels, from point to point about as far apart as one link is long.</summary>
    public static Vector2[] BeltAround(IEnumerable<(Vector2 Centre, float Radius)> wheels, float link)
    {
        var points = wheels.SelectMany(wheel => Enumerable.Range(0, 48).Select(i => wheel.Centre + Vector2.FromAngle(Mathf.Tau * i / 48) * wheel.Radius))
            .OrderBy(point => point.X).ThenBy(point => point.Y).ToList();
        // Over the top from the rear to the front, then back along the ground.
        var hull = new List<Vector2>();
        foreach (var line in new[] { points, Enumerable.Reverse(points).ToList() })
        {
            var start = hull.Count;
            foreach (var point in line)
            {
                while (hull.Count >= start + 2 && (hull[^1] - hull[^2]).Cross(point - hull[^2]) >= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        var length = hull.Select((point, i) => point.DistanceTo(hull[(i + 1) % hull.Count])).Sum();
        var count = Mathf.RoundToInt(length / link);
        var belt = new Vector2[count];
        var (at, passed) = (0, 0f);
        for (var i = 0; i < count; i++)
        {
            var wanted = length * i / count;
            float step;
            while (passed + (step = hull[at].DistanceTo(hull[(at + 1) % hull.Count])) < wanted) (passed, at) = (passed + step, at + 1);
            belt[i] = hull[at].Lerp(hull[(at + 1) % hull.Count], (wanted - passed) / step);
        }
        return belt;
    }
}