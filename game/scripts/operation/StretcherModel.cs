using System;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>A stretcher of two poles with canvas between them. It lies along X, on four short feet.</summary>
public partial class StretcherModel : Node3D
{
    /// <summary>From one bearer to the other.</summary>
    public const float Length = 2.2f;

    /// <summary>The canvas above the ground when it stands.</summary>
    public const float CanvasHeight = 0.16f;

    /// <summary>So much higher it is while two men carry it.</summary>
    public const float CarriedHeight = 0.6f;

    private const float Side = 0.27f;
    private const float Bed = 0.92f;
    private const float Sag = 0.035f;

    private static readonly Color Pole = new("3d4038");
    private static readonly Color Grip = new("232524");
    private static readonly Color Canvas = new("6b6a50");
    private static readonly Color Strap = new("2f3029");

    private static readonly Mesh Frame = CreateFrame();
    private static readonly Mesh Straps = CreateStraps();

    private readonly MeshInstance3D _straps = new() { Mesh = Straps, Visible = false };

    public StretcherModel()
    {
        AddChild(new MeshInstance3D { Mesh = Frame });
        AddChild(_straps);
    }

    /// <summary>Folded and rolled up behind the shoulder of a medic.</summary>
    public static Mesh OnBack { get; } = CreateFolded(new Transform3D(new Basis(Vector3.Back, 0.2f) * new Basis(Vector3.Up, Mathf.Pi), new Vector3(0.21f, 0, -0.42f)));

    /// <summary>Whoever lies on it is strapped down.</summary>
    public bool HasPatient { set => _straps.Visible = value; }

    private static ArrayMesh CreateFrame()
    {
        const float half = Length / 2 + 0.1f, foot = Bed - 0.17f;
        var sketch = new MeshSketch();
        foreach (var z in new[] { -Side, Side })
        {
            sketch.Paint = Pole;
            sketch.Rod(new Vector3(-half, CanvasHeight, z), new Vector3(half, CanvasHeight, z), 0.019f, 8);
            foreach (var x in new[] { -foot, foot })
            {
                sketch.Rod(new Vector3(x, 0.012f, z), new Vector3(x, CanvasHeight, z), 0.012f, 6);
                sketch.Box(new Vector3(x, 0.01f, z), new Vector3(0.1f, 0.02f, 0.035f));
            }
            sketch.Paint = Grip;
            foreach (var end in new[] { -1, 1 }) sketch.Rod(new Vector3(end * (half - 0.17f), CanvasHeight, z), new Vector3(end * (half + 0.005f), CanvasHeight, z), 0.025f, 8);
        }
        sketch.Paint = Pole;
        foreach (var x in new[] { -foot, foot }) sketch.Rod(new Vector3(x, CanvasHeight - 0.055f, -Side), new Vector3(x, CanvasHeight - 0.055f, Side), 0.011f, 6);
        // The canvas is laid around the poles and hangs a little between them.
        sketch.Paint = Canvas;
        const int strips = 8;
        for (var i = 0; i < strips; i++)
        {
            Vector3 At(float x, int strip, float below) => new(x, HeightAt(strip * 2f / strips - 1) - below, (strip * 2f / strips - 1) * (Side + 0.022f));
            sketch.Quad(At(-Bed, i, 0), At(-Bed, i + 1, 0), At(Bed, i + 1, 0), At(Bed, i, 0));
            sketch.Quad(At(-Bed, i + 1, 0.008f), At(-Bed, i, 0.008f), At(Bed, i, 0.008f), At(Bed, i + 1, 0.008f));
        }
        foreach (var z in new[] { -Side, Side }) sketch.Rod(new Vector3(-Bed, CanvasHeight, z), new Vector3(Bed, CanvasHeight, z), 0.026f, 8);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f));

        static float HeightAt(float across) => CanvasHeight + 0.02f - Sag * (1 - across * across);
    }

    /// <summary>One belt over the chest and one over the thighs.</summary>
    private static ArrayMesh CreateStraps()
    {
        var sketch = new MeshSketch { Paint = Strap };
        AddBelt(-0.27f, 0.25f);
        AddBelt(0.42f, 0.13f);
        return sketch.Build(WorldMaterials.Surface(0.15f, 0.3f));

        void AddBelt(float x, float height)
        {
            Vector3[] way = [.. Enumerable.Range(0, 11).Select(i => i / 10f * Mathf.Pi).Select(angle =>
                new Vector3(x, CanvasHeight + 0.02f + height * MathF.Sqrt(MathF.Max(0, Mathf.Sin(angle))), -Mathf.Cos(angle) * (Side + 0.02f)))];
            foreach (var (from, to) in way.Zip(way.Skip(1))) sketch.Beam(from, to, 0.045f, 0.008f, Mathf.Pi / 2);
        }
    }

    private static ArrayMesh CreateFolded(Transform3D place)
    {
        var sketch = new MeshSketch { Place = place };
        AddFolded(sketch);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f));
    }

    /// <summary>Draws a folded one, 1.04 m long, upright around the origin of the sketch.</summary>
    public static void AddFolded(MeshSketch sketch)
    {
        const float half = 0.52f;
        sketch.Paint = Canvas;
        sketch.Rod(new Vector3(0, -half + 0.13f, 0), new Vector3(0, half - 0.13f, 0), 0.062f, 10);
        foreach (var x in new[] { -0.045f, 0.045f })
        {
            sketch.Paint = Pole;
            sketch.Rod(new Vector3(x, -half, 0.045f), new Vector3(x, half, 0.045f), 0.017f, 8);
            sketch.Paint = Grip;
            foreach (var end in new[] { -1, 1 }) sketch.Rod(new Vector3(x, end * (half - 0.12f), 0.045f), new Vector3(x, end * half, 0.045f), 0.022f, 8);
        }
        sketch.Paint = Strap;
        foreach (var y in new[] { -0.2f, 0.2f }) sketch.Rod(new Vector3(0, y - 0.02f, 0.01f), new Vector3(0, y + 0.02f, 0.01f), 0.075f, 10);
    }
}