using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>Where the two hands hold a weapon.</summary>
public sealed record WeaponGrip(HandHold Right, HandHold Left);

/// <summary>
/// A weapon with its muzzle towards +Z and its pistol grip at the origin. The shapes belong to no
/// real manufacturer. While the magazine is changed, the weapon is drawn without it.
/// </summary>
public sealed record WeaponModel(Mesh Mesh, WeaponGrip Grip, Vector3 Muzzle, Mesh? Bare = null, Mesh? Magazine = null)
{
    /// <summary>Where the left hand holds the magazine, seen from the weapon.</summary>
    public Vector3 MagazineAt { get; init; } = new(0, -0.13f, 0.115f);

    /// <summary>The feed cover of a machine gun, built around its hinge, and the gun without it but with its box.</summary>
    public Mesh? Cover { get; init; }
    public Mesh? Opened { get; init; }

    private static readonly Color Steel = new("2b2d2e");
    private static readonly Color Polymer = new("33352f");

    private static readonly HandHold PistolGrip = new(new(-0.03f, -0.045f, -0.1f), new(0.22f, -0.3f, 0.9f), new(0.2f, 1, 0.2f));

    /// <summary>Where the rocket sits in the launcher. The meshes below are built with it, so it stands before them.</summary>
    public static readonly Vector3 RocketAt = new(0, 0.085f, 0.42f);

    /// <summary>Where a bomb goes into the mortar.</summary>
    public static readonly Vector3 MuzzleAt = new(0, 0, 0.78f);

    private static readonly Color Canvas = new("565b43");

    /// <summary>A short spade with its handle at the origin and its blade along +Z.</summary>
    public static Mesh Spade { get; } = CreateSpade();

    public static WeaponModel Rifle { get; } = CreateRifle();
    public static WeaponModel Marksman { get; } = CreateRifle(isLong: true);
    public static WeaponModel MachineGun { get; } = CreateMachineGun();

    /// <summary>A hammer with its handle at the origin and its head along +Z, which strikes towards -Y.</summary>
    public static Mesh Hammer { get; } = CreateHammer();

    /// <summary>What a pilot steers with: a screen between two grips. It lies flat, its far side towards +Z.</summary>
    public static Mesh Controller { get; } = CreateController();

    /// <summary>A directional antenna on a pistol grip, which stands at the origin. It points along +Z.</summary>
    public static Mesh Antenna { get; } = CreateAntenna();

    /// <summary>A tube for rockets, fired from the shoulder, without a rocket. Its grip is at the origin and its muzzle towards +Z.</summary>
    public static Mesh Launcher { get; } = CreateLauncher();

    /// <summary>What sticks out of the tube at the front, from the muzzle on.</summary>
    public static Mesh Rocket { get; } = CreateRocket();

    /// <summary>The tube of a light mortar along +Z, with its base plate at the origin and its sight to the left.</summary>
    public static Mesh Mortar { get; } = CreateMortar();

    /// <summary>Its two legs, from the joint towards -Z.</summary>
    public static Mesh MortarLegs { get; } = CreateMortarLegs();

    /// <summary>A bomb with its tail at the origin and its nose towards +Z.</summary>
    public static Mesh Bomb { get; } = CreateBomb();

    /// <summary>One metre of a small coil of barbed wire along X, around the origin. It is squeezed or pulled apart along that way.</summary>
    public static Mesh WireCoil { get; } = CreateWireCoil();

    /// <summary>An open box of ammunition that stands on the ground at the origin, its lid towards +Z.</summary>
    public static Mesh AmmoBox { get; } = CreateAmmoBox();

    /// <summary>Where the cover of the machine gun is hinged, and how it stands when it is open so far.</summary>
    public static Transform3D CoverAt(float open) => new(new Basis(Vector3.Right, Mathf.DegToRad(78 * open)), CoverHinge);

    private static Vector3 CoverHinge => new(0, 0.093f, 0.175f);

    private static ArrayMesh CreateWireCoil()
    {
        const int loops = 7, corners = 12;
        var sketch = new MeshSketch { Paint = new Color("6f6a63") };
        var points = Enumerable.Range(0, loops * corners + 1).Select(i =>
        {
            var turn = Mathf.Tau * i / corners;
            return new Vector3((float)i / (loops * corners) - 0.5f, 0.2f * Mathf.Sin(turn), 0.2f * Mathf.Cos(turn));
        }).ToArray();
        sketch.Tube(points, [.. points.Select(_ => 0.008f)], 3);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f, 0.5f));
    }

    private static ArrayMesh CreateAmmoBox()
    {
        var sketch = new MeshSketch { Paint = new Color("4b5138") };
        sketch.Box(new(0, 0.01f, 0), new(0.34f, 0.02f, 0.2f));
        foreach (var side in new[] { -1, 1 })
        {
            sketch.Box(new(side * 0.165f, 0.095f, 0), new(0.012f, 0.19f, 0.2f));
            sketch.Box(new(0, 0.095f, side * 0.095f), new(0.34f, 0.19f, 0.012f));
            sketch.Rod(new(side * 0.178f, 0.13f, -0.04f), new(side * 0.178f, 0.13f, 0.04f), 0.008f, 6);
        }
        sketch.Beam(new(0, 0.19f, 0.1f), new(0, 0.36f, 0.16f), 0.34f, 0.012f);
        // What is still in it stands upright side by side.
        sketch.Paint = Steel;
        for (var i = 0; i < 6; i++) sketch.Box(new(-0.125f + i * 0.05f, 0.09f, 0), new(0.03f, 0.15f, 0.12f));
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f, 0.3f));
    }

    /// <summary>The legs lie along the tube, from 0, or stand on the ground, up to 1.</summary>
    public static Transform3D LegsAt(float open) => new(new Basis(Vector3.Right, Mathf.DegToRad(-46 * open)) * Basis.FromScale(new Vector3(Mathf.Lerp(0.3f, 1, open), 1, 1)), new Vector3(0, -0.055f, 0.52f));

    private static ArrayMesh CreateMortar()
    {
        var sketch = new MeshSketch { Paint = new Color("40463a") };
        sketch.Tube([new(0, 0, 0.02f), new(0, 0, 0.06f), new(0, 0, 0.1f), new(0, 0, 0.75f), new(0, 0, 0.75f), new(0, 0, 0.78f)], [0.03f, 0.045f, 0.036f, 0.036f, 0.043f, 0.043f], 14);
        sketch.Paint = new Color("161716");
        sketch.Rod(new(0, 0, 0.77f), new(0, 0, 0.783f), 0.031f, 14);
        sketch.Paint = Polymer;
        sketch.Rod(new(0, 0, 0.49f), new(0, 0, 0.55f), 0.048f, 14);
        sketch.Box(new(0, -0.05f, 0.52f), new(0.05f, 0.04f, 0.05f));
        sketch.Rod(new(0.02f, 0.02f, 0.52f), new(0.085f, 0.03f, 0.52f), 0.011f);
        sketch.Rod(new(0.085f, 0.03f, 0.52f), new(0.1f, 0.03f, 0.52f), 0.032f, 12);
        sketch.Paint = Steel;
        sketch.Rod(new(0.07f, 0.06f, 0.56f), new(0.07f, 0.06f, 0.67f), 0.017f, 10);
        sketch.Rod(new(0.02f, 0.02f, 0.6f), new(0.07f, 0.06f, 0.6f), 0.009f);
        // The plate lies flat on the ground when the tube points up as steeply as it always does.
        sketch.Paint = new Color("353a30");
        var up = new Vector3(0, 0.309f, 0.951f);
        sketch.Rod(-up * 0.02f, up * 0.012f, 0.155f, 16);
        sketch.Rod(up * 0.01f, up * 0.035f, 0.06f, 12);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f, 0.3f));
    }

    private static ArrayMesh CreateMortarLegs()
    {
        var sketch = new MeshSketch { Paint = new Color("40463a") };
        foreach (var side in new[] { -1, 1 })
        {
            Vector3 foot = new(side * 0.21f, 0, -0.55f);
            sketch.Rod(new(side * 0.015f, 0, 0), foot, 0.012f);
            sketch.Rod(foot * 0.97f, foot * 1.02f, 0.026f);
        }
        sketch.Rod(new(-0.115f, 0, -0.3f), new(0.115f, 0, -0.3f), 0.007f, 6);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f, 0.3f));
    }

    private static ArrayMesh CreateBomb()
    {
        var sketch = new MeshSketch { Paint = new Color("5d5c3c") };
        sketch.Tube([new(0, 0, 0.05f), new(0, 0, 0.09f), new(0, 0, 0.13f), new(0, 0, 0.18f), new(0, 0, 0.24f)], [0.012f, 0.022f, 0.03f, 0.03f, 0.012f], 12);
        sketch.Paint = Steel;
        sketch.Rod(new(0, 0, 0), new(0, 0, 0.07f), 0.01f);
        sketch.Rod(new(0, 0, 0.235f), new(0, 0, 0.262f), 0.01f);
        sketch.Box(new(0, 0, 0.02f), new(0.056f, 0.004f, 0.04f));
        sketch.Box(new(0, 0, 0.02f), new(0.004f, 0.056f, 0.04f));
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f));
    }

    private static ArrayMesh CreateLauncher()
    {
        var axis = Vector3.Up * RocketAt.Y;
        var sketch = new MeshSketch { Paint = new Color("474d36") };
        sketch.Tube([axis + Along(-0.56f), axis + Along(-0.49f), axis + Along(-0.45f), axis + Along(0.4f), axis + Along(0.4f), axis + Along(0.42f)],
            [0.064f, 0.058f, 0.041f, 0.041f, 0.048f, 0.048f], 14);
        // The rear is open, so its inside is dark.
        sketch.Paint = new Color("161716");
        sketch.Rod(axis + Along(-0.563f), axis + Along(-0.55f), 0.055f, 14);
        sketch.Rod(axis + Along(0.41f), axis + Along(0.423f), 0.036f, 14);
        sketch.Paint = Polymer;
        sketch.Tube([axis + Along(-0.27f), axis + Along(-0.26f), axis + Along(-0.08f), axis + Along(-0.07f)], [0.041f, 0.05f, 0.05f, 0.041f], 14);
        sketch.Beam(new(0, 0.05f, 0), new(0, -0.085f, -0.035f), 0.03f, 0.042f);
        sketch.Box(new(0, 0.035f, 0.03f), new(0.03f, 0.03f, 0.12f));
        sketch.Beam(new(0, 0.05f, 0.2f), new(0, -0.07f, 0.2f), 0.032f, 0.038f);
        // The sight stands out to the side where his head is.
        foreach (var z in new[] { 0.02f, 0.11f }) sketch.Rod(new(0.02f, 0.095f, z), new(0.08f, 0.145f, z), 0.013f);
        sketch.Paint = Steel;
        sketch.Rod(new(0.08f, 0.145f, -0.02f), new(0.08f, 0.145f, 0.15f), 0.021f, 10);
        sketch.Rod(new(0.08f, 0.145f, -0.04f), new(0.08f, 0.145f, -0.015f), 0.026f, 10);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f));

        static Vector3 Along(float z) => new(0, 0, z);
    }

    private static ArrayMesh CreateRocket()
    {
        var sketch = new MeshSketch { Paint = new Color("5d5c3c") };
        sketch.Rod(new(0, 0, -0.1f), new(0, 0, 0.09f), 0.03f, 14);
        sketch.Tube([new(0, 0, -0.02f), new(0, 0, 0.03f), new(0, 0, 0.07f), new(0, 0, 0.15f), new(0, 0, 0.255f)], [0.028f, 0.028f, 0.056f, 0.056f, 0.016f], 14);
        sketch.Paint = Steel;
        sketch.Rod(new(0, 0, 0.25f), new(0, 0, 0.285f), 0.013f);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f));
    }

    private static ArrayMesh CreateController()
    {
        var sketch = new MeshSketch { Paint = new Color("3a3d38") };
        sketch.Box(new(0, 0, 0), new(0.2f, 0.028f, 0.12f), 0.92f);
        foreach (var side in new[] { -1, 1 })
        {
            sketch.Paint = Polymer;
            sketch.Beam(new(side * 0.115f, -0.004f, 0.05f), new(side * 0.12f, -0.012f, -0.075f), 0.05f, 0.04f);
            sketch.Rod(new(side * 0.112f, 0.012f, 0.015f), new(side * 0.112f, 0.034f, 0.015f), 0.007f, 6);
            sketch.Rod(new(side * 0.07f, 0, 0.06f), new(side * 0.09f, 0.07f, 0.17f), 0.006f, 6);
        }
        sketch.Paint = new Color("7f98a0");
        sketch.Box(new(0, 0.0145f, 0), new(0.15f, 0.003f, 0.088f));
        return sketch.Build(WorldMaterials.Surface(0.1f, 0.3f, 0.5f));
    }

    private static ArrayMesh CreateAntenna()
    {
        var sketch = new MeshSketch { Paint = Polymer };
        sketch.Beam(new(0, 0.02f, 0), new(0, -0.105f, -0.045f), 0.03f, 0.045f);
        sketch.Box(new(0, 0.045f, 0.02f), new(0.055f, 0.07f, 0.2f));
        sketch.Rod(new(0, 0.04f, -0.08f), new(0, 0.03f, -0.24f), 0.013f);
        sketch.Box(new(0, 0.005f, -0.25f), new(0.032f, 0.11f, 0.02f));
        sketch.Paint = Steel;
        sketch.Rod(new(0, 0.045f, 0.1f), new(0, 0.045f, 0.66f), 0.009f);
        for (var i = 0; i < 6; i++)
        {
            var reach = 0.15f - i * 0.014f;
            sketch.Rod(new(-reach, 0.045f, 0.17f + i * 0.095f), new(reach, 0.045f, 0.17f + i * 0.095f), 0.0055f, 6);
        }
        return sketch.Build(WorldMaterials.Surface(0.15f, 0.3f, 0.5f));
    }

    private static ArrayMesh CreateHammer()
    {
        var sketch = new MeshSketch { Paint = new Color("8a6f4c") };
        sketch.Rod(new(0, 0, -0.08f), new(0, 0, 0.27f), 0.014f);
        sketch.Paint = Steel;
        sketch.Box(new(0, -0.01f, 0.27f), new(0.035f, 0.13f, 0.035f));
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.3f, 0.6f));
    }

    private static ArrayMesh CreateSpade()
    {
        var sketch = new MeshSketch { Paint = new Color("8a6f4c") };
        sketch.Rod(new(0, 0, 0), new(0, 0, 0.52f), 0.014f);
        sketch.Rod(new(-0.06f, 0, 0), new(0.06f, 0, 0), 0.014f);
        sketch.Paint = Canvas.Darkened(0.35f);
        sketch.Rod(new(0, 0, 0.46f), new(0, 0, 0.56f), 0.02f);
        sketch.Box(new(0, 0, 0.64f), new(0.16f, 0.008f, 0.19f));
        sketch.Beam(new(0, 0, 0.73f), new(0, 0, 0.79f), 0.1f, 0.008f);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.3f, 0.6f));
    }

    private static void DrawMagazine(MeshSketch sketch)
    {
        sketch.Paint = Steel;
        sketch.Beam(new(0, 0.01f, 0.085f), new(0, -0.09f, 0.1f), 0.026f, 0.065f);
        sketch.Beam(new(0, -0.08f, 0.098f), new(0, -0.17f, 0.13f), 0.026f, 0.062f);
    }

    private static WeaponModel CreateRifle(bool isLong = false)
    {
        var material = WorldMaterials.Surface(0.15f, 0.3f, 0.5f);
        MeshSketch whole = new(), bare = new(), magazine = new();
        DrawRifle(whole, isLong);
        DrawMagazine(whole);
        DrawRifle(bare, isLong);
        DrawMagazine(magazine);
        return new WeaponModel(whole.Build(material),
            new WeaponGrip(PistolGrip, new(new(0.055f, -0.015f, 0.2f), new(-0.5f, 0.1f, 0.85f), new(0.35f, 0.9f, 0.1f))),
            new(0, 0.05f, isLong ? 0.86f : 0.62f), bare.Build(material), magazine.Build(material));
    }

    /// <summary>What a marksman has instead of the small sight: a long barrel, a large scope in two rings, a rest for the cheek and two legs folded under the front.</summary>
    private static void DrawMarksmanParts(MeshSketch sketch)
    {
        sketch.Rod(new(0, 0.05f, 0.4f), new(0, 0.05f, 0.8f), 0.012f);
        sketch.Rod(new(0, 0.05f, 0.78f), new(0, 0.05f, 0.86f), 0.017f, 10);
        sketch.Tube([new(0, 0.132f, -0.09f), new(0, 0.132f, -0.04f), new(0, 0.132f, -0.02f), new(0, 0.132f, 0.13f), new(0, 0.132f, 0.17f), new(0, 0.132f, 0.25f)], [0.021f, 0.021f, 0.015f, 0.015f, 0.027f, 0.028f], 12);
        sketch.Rod(new(0, 0.132f, 0.055f), new(0, 0.162f, 0.055f), 0.011f);
        sketch.Rod(new(0, 0.132f, 0.055f), new(-0.03f, 0.132f, 0.055f), 0.011f);
        foreach (var along in new[] { 0.005f, 0.105f }) sketch.Box(new(0, 0.108f, along), new(0.026f, 0.05f, 0.022f));
        foreach (var side in new[] { -1, 1 })
        {
            sketch.Rod(new(side * 0.02f, 0.012f, 0.39f), new(side * 0.024f, 0.008f, 0.2f), 0.007f, 6);
            sketch.Rod(new(side * 0.024f, 0.008f, 0.215f), new(side * 0.024f, 0.008f, 0.19f), 0.011f, 6);
        }
        sketch.Paint = Polymer;
        sketch.Box(new(0, 0.083f, -0.21f), new(0.03f, 0.026f, 0.11f));
    }

    private static void DrawRifle(MeshSketch sketch, bool isLong)
    {
        sketch.Paint = Polymer;
        sketch.Beam(new(0, 0, 0), new(0, -0.105f, -0.045f), 0.03f, 0.045f);
        sketch.Paint = Steel;
        sketch.Box(new(0, 0.035f, 0.045f), new(0.042f, 0.065f, 0.25f));
        sketch.Rod(new(0, 0.045f, -0.08f), new(0, 0.045f, -0.27f), 0.015f);
        sketch.Paint = Polymer;
        sketch.Box(new(0, 0.025f, -0.225f), new(0.034f, 0.095f, 0.15f));
        sketch.Box(new(0, 0.005f, -0.3f), new(0.036f, 0.135f, 0.022f));
        sketch.Box(new(0, 0.048f, 0.285f), new(0.046f, 0.056f, 0.24f));
        sketch.Paint = Steel;
        sketch.Box(new(0, 0.079f, 0.16f), new(0.02f, 0.012f, 0.46f));
        if (isLong)
        {
            DrawMarksmanParts(sketch);
            return;
        }
        sketch.Rod(new(0, 0.05f, 0.4f), new(0, 0.05f, 0.57f), 0.0095f);
        sketch.Rod(new(0, 0.05f, 0.55f), new(0, 0.05f, 0.61f), 0.014f);
        sketch.Rod(new(0, 0.12f, -0.01f), new(0, 0.12f, 0.12f), 0.021f, 10);
        sketch.Box(new(0, 0.095f, 0.055f), new(0.022f, 0.03f, 0.05f));
        sketch.Box(new(0, 0.1f, 0.385f), new(0.008f, 0.04f, 0.012f));
    }

    private static WeaponModel CreateMachineGun()
    {
        var material = WorldMaterials.Surface(0.15f, 0.3f, 0.5f);
        MeshSketch whole = new(), opened = new(), bare = new(), box = new(), cover = new() { Place = new Transform3D(Basis.Identity, -CoverHinge) };
        foreach (var sketch in new[] { whole, opened, bare }) DrawMachineGun(sketch);
        foreach (var sketch in new[] { whole, opened, box }) DrawBelt(sketch);
        foreach (var sketch in new[] { whole, cover }) DrawCover(sketch);
        return new WeaponModel(whole.Build(material),
            new WeaponGrip(PistolGrip, new(new(0.06f, -0.03f, 0.23f), new(-0.45f, 0.1f, 0.9f), new(0.35f, 0.9f, 0.1f))),
            new(0, 0.05f, 0.86f), bare.Build(material), box.Build(material))
        {
            MagazineAt = new(0.1f, -0.1f, 0.1f),
            Opened = opened.Build(material),
            Cover = cover.Build(material),
        };
    }

    private static void DrawMachineGun(MeshSketch sketch)
    {
        sketch.Paint = Polymer;
        sketch.Beam(new(0, 0, 0), new(0, -0.105f, -0.045f), 0.032f, 0.05f);
        sketch.Beam(new(0, 0.03f, -0.1f), new(0, 0.005f, -0.33f), 0.042f, 0.1f);
        sketch.Paint = Steel;
        sketch.Box(new(0, 0.045f, 0.08f), new(0.062f, 0.1f, 0.38f));
        sketch.Rod(new(0, 0.05f, 0.26f), new(0, 0.05f, 0.8f), 0.014f);
        sketch.Rod(new(0, 0.05f, 0.76f), new(0, 0.05f, 0.85f), 0.02f);
        sketch.Rod(new(0, 0.015f, 0.26f), new(0, 0.015f, 0.6f), 0.011f);
        // The handle that draws the bolt back is on the right.
        sketch.Rod(new(-0.03f, 0.05f, 0.12f), new(-0.07f, 0.05f, 0.12f), 0.008f, 6);
        sketch.Paint = Polymer;
        sketch.Box(new(0, 0.035f, 0.36f), new(0.056f, 0.062f, 0.2f));
        sketch.Paint = Steel;
        sketch.Beam(new(0, 0.1f, 0.24f), new(0.05f, 0.17f, 0.32f), 0.014f, 0.02f);
        sketch.Beam(new(0.05f, 0.17f, 0.32f), new(0.05f, 0.17f, 0.42f), 0.022f, 0.022f);
        foreach (var side in new[] { -1, 1 })
        {
            sketch.Rod(new(0, 0.03f, 0.58f), new(side * 0.15f, -0.24f, 0.62f), 0.009f, 6);
            sketch.Box(new(side * 0.15f, -0.24f, 0.62f), new(0.045f, 0.012f, 0.06f));
        }
    }

    private static void DrawCover(MeshSketch sketch)
    {
        sketch.Paint = Steel;
        sketch.Box(new(0, 0.105f, 0.05f), new(0.052f, 0.03f, 0.25f));
    }

    /// <summary>The belt hangs from a box on the left.</summary>
    private static void DrawBelt(MeshSketch sketch)
    {
        sketch.Paint = new Color("4b5138");
        sketch.Box(new(0.075f, -0.055f, 0.1f), new(0.09f, 0.12f, 0.17f));
        sketch.Paint = new Color("a5813f");
        for (var i = 0; i < 9; i++)
            sketch.Rod(new(0.04f + i * 0.007f, 0.085f - i * i * 0.0011f, 0.06f), new(0.04f + i * 0.007f, 0.085f - i * i * 0.0011f, 0.125f), 0.0055f, 5);
    }
}
