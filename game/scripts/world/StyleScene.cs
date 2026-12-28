using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A small farmstead that shows the final look before the battlefield is rebuilt with it. It runs
/// on its own (F6) and has no simulation behind it.
/// </summary>
public partial class StyleScene : Node3D
{
    private readonly List<Vector3> _bareSpots = [new(-8, 5.5f, -8), new(8, 6, -9), new(0, 5, -3)];
    private readonly FastNoiseLite _bumps = new() { Seed = 7, Frequency = 0.35f, FractalOctaves = 3 };

    public override void _Ready()
    {
        RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.SoftHigh);
        AddLight();
        AddGround();
        AddFarmstead();
        AddPlants();
        AddSoldiers();
        AddChild(new StyleCamera(Ground));
    }

    /// <summary>Height of the ground, including the ruts of the track.</summary>
    private float Ground(Vector3 p)
    {
        var hills = 0.5f * Mathf.Sin(p.X * 0.05f + 1) * Mathf.Cos(p.Z * 0.045f) + 0.035f * _bumps.GetNoise2D(p.X, p.Z);
        return hills - 0.075f * Rut(p);
    }

    private static float FromTrack(Vector3 p) => p.Z - (9.5f + 2.2f * Mathf.Sin(p.X / 11) - 0.12f * p.X);

    private float Rut(Vector3 p)
    {
        var aside = Mathf.Abs(Mathf.Abs(FromTrack(p) + 0.1f * _bumps.GetNoise2D(p.X, 0)) - 0.78f);
        return Mathf.Exp(-aside * aside / 0.03f) * (0.75f + 0.5f * _bumps.GetNoise2D(p.X * 0.6f, 9));
    }

    private void AddLight()
    {
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-34, -58, 0),
            LightColor = new Color("ffe6c4"),
            LightEnergy = 2.1f,
            LightAngularDistance = 0.5f,
            ShadowEnabled = true,
            ShadowBlur = 1.3f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 110,
        });
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("8fa6b8"),
            SkyHorizonColor = new Color("dcd8cb"),
            GroundHorizonColor = new Color("dcd8cb"),
            GroundBottomColor = new Color("8c8266"),
        };
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = sky },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightEnergy = 0.7f,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
                TonemapExposure = 1.05f,
                AdjustmentEnabled = true,
                AdjustmentContrast = 1.12f,
                AdjustmentSaturation = 0.94f,
                SsaoEnabled = true,
                SsaoRadius = 0.9f,
                SsaoIntensity = 2.2f,
                FogEnabled = true,
                FogLightColor = new Color("d9d3c2"),
                FogDensity = 0.0007f,
                FogSkyAffect = 0,
            },
        });
    }

    private void AddGround()
    {
        // Fine in the middle, coarse towards the horizon.
        var lines = new List<float>();
        for (var at = -30f; at <= 30; at += 0.2f) lines.Add(at);
        for (float at = 30, step = 0.4f; at < 260; step *= 1.25f)
        {
            at += step;
            lines.Add(at);
            lines.Insert(0, -at);
        }
        var sketch = new MeshSketch();
        var count = lines.Count;
        for (var row = 0; row < count; row++)
        {
            for (var column = 0; column < count; column++)
            {
                var p = new Vector3(lines[column], 0, lines[row]);
                p.Y = Ground(p);
                const float near = 0.1f;
                var normal = new Vector3(
                    Ground(p + Vector3.Left * near) - Ground(p + Vector3.Right * near), 2 * near,
                    Ground(p + Vector3.Forward * near) - Ground(p + Vector3.Back * near)).Normalized();
                sketch.Paint = Cover(p);
                var corner = sketch.Vertex(p, normal);
                if (row == 0 || column == 0) continue;
                sketch.Triangle(corner - count - 1, corner - count, corner - 1);
                sketch.Triangle(corner - count, corner, corner - 1);
            }
        }
        AddChild(new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Ground()), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>What the ground is made of, for its shader: earth, track, damp.</summary>
    private Color Cover(Vector3 p)
    {
        var aside = Mathf.Abs(FromTrack(p));
        var track = 1 - Mathf.SmoothStep(1.2f, 2.4f, aside);
        var yard = 0f;
        foreach (var spot in _bareSpots) // X and Z are the place, Y is the radius.
            yard = Mathf.Max(yard, 1 - Mathf.SmoothStep(spot.Y * 0.45f, spot.Y * 1.35f, new Vector2(p.X - spot.X, p.Z - spot.Z).Length()));
        var strip = 0.4f * (1 - Mathf.SmoothStep(0.1f, 0.5f, aside));
        var worn = 0.34f + 0.3f * _bumps.GetNoise2D(p.X * 0.22f, p.Z * 0.22f + 40);
        var earth = Mathf.Max(Mathf.Max(track - strip, yard * 0.85f), worn);
        return new Color(Mathf.Clamp(earth, 0, 1), track, Mathf.Clamp(Rut(p) * 0.8f, 0, 1));
    }

    private void AddFarmstead()
    {
        AddHouse(new HouseModel(9.5f, 7, 2.9f, 3, new Color("d8cfba")), new Vector3(-8.5f, 0, -9.5f), 4);
        AddHouse(new HouseModel(8.5f, 6.6f, 2.9f, 8, new Color("d3c8ae")), new Vector3(7.5f, 0, -11), -14);

        AddWall(new(-14.5f, 0, -1), new(-14.5f, 0, 5.2f), 1);
        AddWall(new(-14.5f, 0, 5.2f), new(-2.5f, 0, 3.9f), 2);
        AddWall(new(13.5f, 0, -8), new(19.5f, 0, -5), 3);
        AddChild(Barriers.Fence(new(-14.5f, 0, -1), new(-15.5f, 0, -13), Ground, 4));
        AddChild(Barriers.Fence(new(19.5f, 0, -5), new(29.5f, 0, -3), Ground, 5));
        AddChild(Barriers.Fence(new(-18, 0, 15.5f), new(-6, 0, 16.5f), Ground, 6));

        var boxes = new MeshSketch { Paint = new Color("8a7558") };
        AddCrate(new(3.4f, 0, -7.6f), 0.95f, 12);
        AddCrate(new(3.1f, 0, -8.7f), 0.75f, 40);
        AddChild(new MeshInstance3D { Mesh = boxes.Build(WorldMaterials.Surface(0.45f, 0.5f)) });

        void AddWall(Vector3 from, Vector3 to, int seed) => AddChild(Barriers.StoneWall(from, to, Ground, seed));

        void AddHouse(HouseModel house, Vector3 place, float yaw)
        {
            house.Position = place with { Y = Ground(place) + 0.05f };
            house.RotationDegrees = new Vector3(0, yaw, 0);
            AddChild(house);
        }

        void AddCrate(Vector3 place, float size, float yaw)
        {
            boxes.Place = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yaw)), place with { Y = Ground(place) + size / 2 });
            boxes.Box(Vector3.Zero, Vector3.One * size * 0.94f);
            var half = size / 2;
            foreach (var x in new[] { -1, 1 })
            {
                foreach (var z in new[] { -1, 1 }) boxes.Box(new Vector3(x * half * 0.93f, 0, z * half * 0.93f), new Vector3(0.09f, size, 0.09f));
                foreach (var y in new[] { -1, 1 })
                {
                    boxes.Box(new Vector3(0, y * half * 0.9f, x * half * 0.95f), new Vector3(size, 0.1f, 0.05f));
                    boxes.Box(new Vector3(x * half * 0.95f, y * half * 0.9f, 0), new Vector3(0.05f, 0.1f, size));
                }
            }
        }
    }

    private void AddSoldiers()
    {
        // A fireteam behind the wall, one man at the machine gun next to its end.
        Add(new(-9.6f, 0, 3.95f), 183, WeaponModel.Rifle, BodyPose.KneelingAim);
        Add(new(-7.6f, 0, 3.7f), 176, WeaponModel.Rifle, BodyPose.KneelingAim);
        Add(new(-5.2f, 0, 3.4f), 180, WeaponModel.Rifle, BodyPose.Aim);
        Add(new(-1.4f, 0, 3.9f), 172, WeaponModel.MachineGun, BodyPose.ProneAim);
        // A wounded man against the house and the one who looks after him.
        Add(new(-2.9f, 0, -5.4f), 184, WeaponModel.Rifle, BodyPose.SittingWounded);
        Add(new(-2.1f, 0, -4.75f), 40, WeaponModel.Rifle, BodyPose.Treating);
        // Others on their way along the hedge and over the yard.
        for (var i = 0; i < 3; i++)
        {
            AddChild(new StyleSoldier(Ground, new(4 + i * 0.4f, 0, 4.6f + i * 0.3f), -80, WeaponModel.Rifle, BodyPose.KneelingAim)
            {
                Goal = new Vector3(21, 0, 5.2f + i * 0.3f), Runs = true, Start = 1.1f + i * 0.65f,
            });
        }
        AddChild(new StyleSoldier(Ground, new(-1, 0, 0), 160, WeaponModel.Rifle, BodyPose.Ready) { Goal = new Vector3(4, 0, -4), Start = 1.4f });
        Add(new(1.2f, 0, -6.2f), 200, WeaponModel.Rifle, BodyPose.Ready);

        AddCrowd();

        void Add(Vector3 place, float facing, WeaponModel weapon, BodyPose pose) =>
            AddChild(new StyleSoldier(Ground, place, facing, weapon, pose));
    }

    /// <summary>Started with "-- --crowd=88" that many more soldiers walk, run and aim, to measure the speed.</summary>
    private void AddCrowd()
    {
        var count = 0;
        foreach (var argument in OS.GetCmdlineUserArgs())
            if (argument.StartsWith("--crowd=", StringComparison.Ordinal)) count = int.Parse(argument[8..]);
        var random = new Random(3);
        for (var i = 0; i < count; i++)
        {
            var from = new Vector3(random.NextSingle() * 36 - 18, 0, random.NextSingle() * 16 - 2);
            var stays = i % 3 == 0;
            AddChild(new StyleSoldier(Ground, from, random.NextSingle() * 360, WeaponModel.Rifle, i % 2 == 0 ? BodyPose.KneelingAim : BodyPose.Aim)
            {
                Goal = stays ? null : from + new Vector3(random.NextSingle() * 20 - 10, 0, random.NextSingle() * 8 + 1),
                Runs = i % 3 == 1,
                Start = random.NextSingle() * 6,
            });
        }
    }

    private void AddPlants()
    {
        var random = new Random(21);
        (Vector3 Place, int Kind)[] trees =
        [
            (new(-17, 0, 9.5f), 0), (new(0.3f, 0, -15), 1), (new(18, 0, -14), 2), (new(-20, 0, -16), 1),
            (new(24, 0, 12), 0), (new(-6, 0, -22), 2), (new(12, 0, -25), 0), (new(-27, 0, 2), 2),
        ];
        for (var kind = 0; kind < 3; kind++)
        {
            var places = new List<Transform3D>();
            foreach (var tree in trees)
                if (tree.Kind == kind) places.Add(Upright(tree.Place, random, 0.9f, 1.15f));
            AddChild(Scatter.Many(Nature.Tree(kind + 1), places));
        }

        var bushes = new List<Transform3D>();
        for (var x = 7.5f; x < 22; x += 0.7f) bushes.Add(Upright(new(x, 0, 1.6f + 0.06f * x + random.NextSingle() * 0.5f), random, 1.1f, 1.6f));
        foreach (var place in new Vector3[] { new(-13, 0, 11), new(-3.5f, 0, 17), new(14, 0, 14), new(14.6f, 0, 14.6f), new(-19, 0, 4), new(13.4f, 0, -13), new(-14.8f, 0, 15) })
            bushes.Add(Upright(place, random, 0.9f, 1.4f));
        for (var kind = 0; kind < 3; kind++)
            AddChild(Scatter.Many(Nature.Bush(kind + 5), bushes.FindAll(bush => bushes.IndexOf(bush) % 3 == kind)));

        AddGrass(random);
    }

    private void AddGrass(Random random)
    {
        var kinds = new List<Transform3D>[3];
        for (var i = 0; i < kinds.Length; i++) kinds[i] = [];
        var meadow = new FastNoiseLite { Seed = 5, Frequency = 0.12f, FractalOctaves = 2 };
        for (var i = 0; i < 90000; i++)
        {
            var p = new Vector3(random.NextSingle() * 90 - 45, 0, random.NextSingle() * 90 - 45);
            var cover = Cover(p);
            // Dense islands with calm ground in between, and always along the foot of a wall.
            var share = Mathf.SmoothStep(0.1f, 0.42f, meadow.GetNoise2D(p.X, p.Z)) * 0.8f;
            var isAtWall = p.X is > -15.6f and < -2.3f && Mathf.Abs(p.Z - (5.2f - (p.X + 14.5f) * 0.108f)) is > 0.3f and < 0.75f;
            var isAtHedge = p.X is > 7 and < 22 && Mathf.Abs(p.Z - 1.9f - 0.06f * p.X) < 1.3f;
            if (isAtWall || isAtHedge) share = 0.8f;
            if (random.NextSingle() > share * (1 - cover.R * 1.15f) || IsInHouse(p)) continue;
            kinds[random.Next(kinds.Length)].Add(Upright(p, random, 0.7f, 1.9f));
        }
        for (var i = 0; i < kinds.Length; i++)
        {
            var grass = Scatter.Many(Nature.Tuft(i + 1), kinds[i]);
            grass.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            AddChild(grass);
        }

        static bool IsInHouse(Vector3 p) =>
            (Mathf.Abs(p.X + 8.5f) < 5.2f && Mathf.Abs(p.Z + 9.5f) < 4.1f) || (Mathf.Abs(p.X - 7.5f) < 5.2f && Mathf.Abs(p.Z + 11) < 4.6f);
    }

    private Transform3D Upright(Vector3 place, Random random, float smallest, float largest)
    {
        var size = Mathf.Lerp(smallest, largest, random.NextSingle());
        var basis = new Basis(Vector3.Up, random.NextSingle() * Mathf.Tau) * Basis.FromScale(Vector3.One * size);
        return new Transform3D(basis, place with { Y = Ground(place) - 0.02f });
    }
}
