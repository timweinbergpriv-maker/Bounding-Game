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
    private static readonly Color Steel = new("2b2d2e");
    private static readonly Color Polymer = new("33352f");

    private static readonly HandHold PistolGrip = new(new(-0.03f, -0.045f, -0.1f), new(0.22f, -0.3f, 0.9f), new(0.2f, 1, 0.2f));

    /// <summary>The middle of the magazine, seen from the weapon.</summary>
    public static readonly Vector3 MagazineAt = new(0, -0.13f, 0.115f);

    /// <summary>Where the rocket sits in the launcher. The meshes below are built with it, so it stands before them.</summary>
    public static readonly Vector3 RocketAt = new(0, 0.085f, 0.42f);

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
        DrawRifle(whole);
        if (isLong) DrawLongBarrel(whole);
        DrawMagazine(whole);
        DrawRifle(bare);
        if (isLong) DrawLongBarrel(bare);
        DrawMagazine(magazine);
        return new WeaponModel(whole.Build(material),
            new WeaponGrip(PistolGrip, new(new(0.055f, -0.015f, 0.2f), new(-0.5f, 0.1f, 0.85f), new(0.35f, 0.9f, 0.1f))),
            new(0, 0.05f, isLong ? 0.86f : 0.62f), bare.Build(material), magazine.Build(material));
    }

    /// <summary>What a marksman has more than the others: a long barrel and a large scope.</summary>
    private static void DrawLongBarrel(MeshSketch sketch)
    {
        sketch.Paint = Steel;
        sketch.Rod(new(0, 0.05f, 0.57f), new(0, 0.05f, 0.8f), 0.012f);
        sketch.Rod(new(0, 0.05f, 0.78f), new(0, 0.05f, 0.85f), 0.017f, 10);
        sketch.Rod(new(0, 0.125f, -0.08f), new(0, 0.125f, 0.2f), 0.018f, 10);
        sketch.Rod(new(0, 0.125f, 0.16f), new(0, 0.125f, 0.26f), 0.03f, 10);
    }

    private static void DrawRifle(MeshSketch sketch)
    {
        sketch.Paint = Polymer;
        sketch.Beam(new(0, 0, 0), new(0, -0.105f, -0.045f), 0.03f, 0.045f);
        sketch.Paint = Steel;
        sketch.Box(new(0, 0.035f, 0.045f), new(0.042f, 0.065f, 0.25f));
        sketch.Rod(new(0, 0.045f, -0.08f), new(0, 0.045f, -0.27f), 0.015f);
        sketch.Rod(new(0, 0.05f, 0.4f), new(0, 0.05f, 0.57f), 0.0095f);
        sketch.Rod(new(0, 0.05f, 0.55f), new(0, 0.05f, 0.61f), 0.014f);
        sketch.Paint = Polymer;
        sketch.Box(new(0, 0.025f, -0.225f), new(0.034f, 0.095f, 0.15f));
        sketch.Box(new(0, 0.005f, -0.3f), new(0.036f, 0.135f, 0.022f));
        sketch.Box(new(0, 0.048f, 0.285f), new(0.046f, 0.056f, 0.24f));
        sketch.Paint = Steel;
        sketch.Box(new(0, 0.079f, 0.16f), new(0.02f, 0.012f, 0.46f));
        sketch.Rod(new(0, 0.12f, -0.01f), new(0, 0.12f, 0.12f), 0.021f, 10);
        sketch.Box(new(0, 0.095f, 0.055f), new(0.022f, 0.03f, 0.05f));
        sketch.Box(new(0, 0.1f, 0.385f), new(0.008f, 0.04f, 0.012f));
    }

    private static WeaponModel CreateMachineGun()
    {
        var sketch = new MeshSketch { Paint = Polymer };
        sketch.Beam(new(0, 0, 0), new(0, -0.105f, -0.045f), 0.032f, 0.05f);
        sketch.Beam(new(0, 0.03f, -0.1f), new(0, 0.005f, -0.33f), 0.042f, 0.1f);
        sketch.Paint = Steel;
        sketch.Box(new(0, 0.045f, 0.08f), new(0.062f, 0.1f, 0.38f));
        sketch.Box(new(0, 0.105f, 0.05f), new(0.052f, 0.03f, 0.25f));
        sketch.Rod(new(0, 0.05f, 0.26f), new(0, 0.05f, 0.8f), 0.014f);
        sketch.Rod(new(0, 0.05f, 0.76f), new(0, 0.05f, 0.85f), 0.02f);
        sketch.Rod(new(0, 0.015f, 0.26f), new(0, 0.015f, 0.6f), 0.011f);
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
        // The belt hangs from a box on the left.
        sketch.Paint = new Color("4b5138");
        sketch.Box(new(0.075f, -0.055f, 0.1f), new(0.09f, 0.12f, 0.17f));
        sketch.Paint = new Color("a5813f");
        for (var i = 0; i < 9; i++)
            sketch.Rod(new(0.04f + i * 0.007f, 0.085f - i * i * 0.0011f, 0.06f), new(0.04f + i * 0.007f, 0.085f - i * i * 0.0011f, 0.125f), 0.0055f, 5);
        return new WeaponModel(sketch.Build(WorldMaterials.Surface(0.15f, 0.3f, 0.5f)),
            new WeaponGrip(PistolGrip, new(new(0.06f, -0.03f, 0.23f), new(-0.45f, 0.1f, 0.9f), new(0.35f, 0.9f, 0.1f))),
            new(0, 0.05f, 0.86f));
    }
}
