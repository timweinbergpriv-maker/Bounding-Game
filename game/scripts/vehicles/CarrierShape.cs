using Godot;

namespace Bounding.Game;

/// <summary>The troop carrier: a high hull of sloped plates on eight wheels, with a machine gun on its roof.</summary>
internal static class CarrierShape
{
    private const float Radius = 0.59f;
    private const float WheelsAt = 1.2f;
    internal const float Roof = 2.2f;
    internal const float Floor = 0.68f;
    internal const float Ceiling = 2.05f;

    /// <summary>The benches in the back: how high they are, how far from the middle and where the men sit on them.</summary>
    private const float Bench = Floor + 0.4f;
    private const float BenchAt = 0.73f;
    private static readonly float[] Places = [-3.2f, -2.68f, -2.16f, -1.74f];

    private static readonly float[] Axles = [2.55f, 1.2f, -0.75f, -2.1f];

    public static VehicleShape Create(VehiclePaint paint) => new(Hull(paint), Station(paint), Cradle(paint), Tube(paint), Wheel(paint))
    {
        TurretAt = new Vector3(0.1f, Roof, 0),
        GunAt = new Vector3(0, 0.46f, 0),
        Muzzle = 1.5f,
        Recoil = 0.03f,
        Wheels = System.Array.ConvertAll(Axles, x => new Vector3(x, Radius, WheelsAt)),
        WheelRadius = Radius,
        Steered = 2,
        Scale = 0.923f,
        Ramp = Ramp(paint),
        RampAt = RampAt,
        Seats = Seats,
    };

    internal static readonly Vector3 RampAt = new(-3.93f, Floor - 0.02f, 0);
    internal static readonly Vector3[] Seats = [.. System.Linq.Enumerable.SelectMany(Places, x => new[] { new Vector3(x, Floor, -BenchAt), new Vector3(x, Floor, BenchAt) })];

    private static ArrayMesh Hull(VehiclePaint paint)
    {
        var hull = paint.Sketch(1.5f);
        // The trough between the wheels, with a keel against mines.
        hull.Paint = paint.Armour.Darkened(0.25f);
        hull.Solid([new(-1.4f, 0.52f), new(2.9f, 0.52f), new(3.7f, 1.1f), new(3.7f, 1.35f), new(-1.4f, 1.35f)], 0.55f, 1f, 0.02f);
        hull.Solid([new(-3.5f, 0.5f), new(-1.3f, 0.5f), new(-1.3f, Floor), new(-3.7f, Floor)], 0.55f, 0.85f, 0.02f);
        foreach (var side in new[] { -1, 1 })
        {
            hull.Block(new(-2.55f, 0.97f, side * 1.01f), new(2.4f, 0.6f, 0.06f));
            hull.Block(new(-3.74f, 0.97f, side * 0.88f), new(0.08f, 0.6f, 0.32f));
        }
        hull.Paint = paint.Metal;
        foreach (var x in Axles)
        {
            hull.Rod(new(x, Radius, -1.05f), new(x, Radius, 1.05f), 0.085f, 10);
            foreach (var side in new[] { -1, 1 })
            {
                hull.Rod(new(x + 0.16f, 0.62f, side * 0.86f), new(x + 0.2f, 1.3f, side * 0.8f), 0.05f, 8);
                hull.Beam(new(x - 0.2f, 0.66f, side * 0.5f), new(x, 0.56f, side * 1.0f), 0.12f, 0.06f);
            }
        }

        hull.Paint = paint.Armour;
        Vector2[] outline = [new(-3.86f, 1.22f), new(3.72f, 1.22f), new(3.9f, 1.36f), new(2.05f, 2.04f), new(1.72f, Roof), new(-3.62f, Roof)];
        const float low = 1.4f, high = 1.13f;
        // The back is hollow, with a wall around the way in.
        const float wall = -3.5f, door = 0.68f;
        hull.Solid(outline, low, high, 0.025f, 0, new Plane(Vector3.Left, -wall));
        hull.Solid(outline, low, high, 0.02f, new Plane(Vector3.Right, wall), new Plane(Vector3.Down, -Ceiling));
        foreach (var side in new[] { Vector3.Forward, Vector3.Back }) hull.Solid(outline, low, high, 0.02f, new Plane(Vector3.Right, wall), new Plane(-side, -door), new Plane(Vector3.Up, Ceiling));
        DrawRoom(hull, paint);
        hull.Paint = paint.Armour;

        // Plates screwed onto the sloped sides, each a little apart from the next.
        var lean = Mathf.Atan((low - high) / (Roof - 1.22f));
        foreach (var side in new[] { -1, 1 })
        {
            var before = hull.Place;
            hull.Place = new Transform3D(new Basis(Vector3.Right, -side * lean), new Vector3(0, 1.22f, side * low));
            (float From, float To)[] plates = [(-3.6f, -2.5f), (-2.46f, -1.4f), (-1.36f, -0.3f), (-0.26f, 0.8f), (0.84f, 1.75f)];
            foreach (var (from, to) in plates)
            {
                if (paint.IsBurnt && from is > -1.4f and < -1.3f) continue;
                hull.Block(new((from + to) / 2, 0.42f, side * 0.035f), new(to - from, 0.72f, 0.07f), 0.018f);
                hull.Paint = paint.Armour.Darkened(0.3f);
                foreach (var x in new[] { from + 0.09f, to - 0.09f })
                    foreach (var y in new[] { 0.14f, 0.7f })
                        hull.Rod(new(x, y, side * 0.065f), new(x, y, side * 0.082f), 0.022f, 6);
                hull.Paint = paint.Armour;
            }
            // Guards over the wheels.
            hull.Block(new(-0.02f, 0.02f, side * 0.06f), new(7.1f, 0.035f, 0.14f), 0.01f);
            hull.Place = before;

            // The mirror, the hook for towing and the lights in front.
            VehicleShape.DrawLight(hull, new(3.42f, 1.63f, side * 0.93f), paint);
            hull.Paint = paint.Metal;
            hull.Tube([new(3.68f, 0.92f, side * 0.5f), new(3.86f, 0.94f, side * 0.5f), new(3.86f, 1.05f, side * 0.5f), new(3.7f, 1.08f, side * 0.5f)], [0.03f, 0.03f, 0.03f, 0.03f], 8);
            hull.Rod(new(1.95f, 2.02f, side * 1.12f), new(2.2f, 2.3f, side * 1.32f), 0.012f, 6);
            hull.Paint = paint.Armour;
            hull.Block(new(2.2f, 2.38f, side * 1.32f), new(0.05f, 0.26f, 0.16f));

            // Steps at the back, with a can for water beside the door.
            hull.Block(new(-3.92f, 0.86f, side * 1.05f), new(0.3f, 0.05f, 0.36f));
            if (!paint.IsBurnt)
            {
                hull.Paint = paint.Cloth.Darkened(0.12f);
                hull.Block(new(-3.83f, 1.62f, side * 0.99f), new(0.2f, 0.46f, 0.3f), 0.04f);
                hull.Paint = paint.Armour;
            }
            hull.Paint = paint.IsBurnt ? paint.Glass : new Color("6b2a22");
            hull.Box(new(-3.84f, 1.36f, side * 1.22f), new(0.05f, 0.09f, 0.15f));
            hull.Paint = paint.Armour;
        }

        // The frame of the opening at the back.
        hull.Block(new(-3.8f, 2.09f, 0), new(0.24f, 0.1f, 1.6f), 0.02f);
        hull.Block(new(-3.8f, Floor - 0.05f, 0), new(0.24f, 0.1f, 1.6f), 0.02f);
        foreach (var side in new[] { -1, 1 }) hull.Block(new(-3.8f, (Floor + 2.04f) / 2, side * 0.76f), new(0.24f, 2.04f - Floor, 0.16f), 0.02f);
        // On the sloped front: a board that keeps water off, a tow rope and the driver's hatch.
        var slope = Mathf.Atan2(2.04f - 1.36f, 3.9f - 2.05f);
        hull.Place = new Transform3D(new Basis(Vector3.Back, -slope), new(2.98f, 1.7f, 0));
        hull.Paint = paint.Armour;
        hull.Block(new(0.2f, 0.035f, 0), new(0.9f, 0.05f, 1.35f), 0.015f);
        hull.Paint = paint.Metal;
        hull.Tube([new(-0.35f, 0.05f, -0.85f), new(0.45f, 0.05f, -0.82f), new(0.62f, 0.05f, -0.6f), new(0.62f, 0.05f, 0.6f)], [0.018f, 0.018f, 0.018f, 0.018f], 6);
        hull.Place = Transform3D.Identity;
        hull.Paint = paint.Armour;
        VehicleShape.DrawHatch(hull, new(1.45f, Roof, -0.62f), 0.27f, 0, paint);
        for (var i = -1; i <= 1; i++)
        {
            hull.Paint = paint.Armour;
            hull.Block(new(1.83f, 2.17f, -0.62f + i * 0.2f), new(0.12f, 0.13f, 0.17f));
            hull.Paint = paint.Glass;
            hull.Box(new(1.895f, 2.185f, -0.62f + i * 0.2f), new(0.01f, 0.06f, 0.13f));
        }

        // The engine beside the driver breathes through a grille and blows out to the side.
        hull.Paint = paint.Metal;
        hull.Box(new(1.35f, Roof + 0.005f, 0.6f), new(0.75f, 0.03f, 0.75f));
        hull.Paint = paint.Armour;
        for (var i = 0; i < 9; i++) hull.Beam(new(1.01f + i * 0.085f, Roof + 0.025f, 0.24f), new(1.01f + i * 0.085f, Roof + 0.025f, 0.96f), 0.035f, 0.02f, 0.5f);
        hull.Block(new(1.35f, Roof + 0.02f, 0.21f), new(0.85f, 0.05f, 0.05f));
        hull.Block(new(1.35f, Roof + 0.02f, 0.99f), new(0.85f, 0.05f, 0.05f));

        // Two hatches for those who ride in the back.
        foreach (var side in new[] { -1, 1 })
        {
            hull.Block(new(-2.35f, Roof + 0.025f, side * 0.44f), new(1.5f, 0.06f, 0.74f), 0.02f);
            hull.Paint = paint.Metal;
            hull.Rod(new(-2.9f, Roof + 0.06f, side * 0.84f), new(-2.7f, Roof + 0.06f, side * 0.84f), 0.03f, 8);
            hull.Rod(new(-2.0f, Roof + 0.06f, side * 0.84f), new(-1.8f, Roof + 0.06f, side * 0.84f), 0.03f, 8);
            hull.Rod(new(-2.45f, Roof + 0.09f, side * 0.2f), new(-2.25f, Roof + 0.09f, side * 0.2f), 0.012f, 6);
            hull.Paint = paint.Armour;
        }
        if (!paint.IsBurnt)
        {
            // Rolled nets and packs tied to the roof.
            hull.Paint = paint.Cloth;
            hull.Tube([new(-3.45f, Roof + 0.14f, -0.95f), new(-3.42f, Roof + 0.15f, -0.4f), new(-3.46f, Roof + 0.14f, 0.2f), new(-3.43f, Roof + 0.14f, 0.92f)], [0.12f, 0.14f, 0.13f, 0.12f], 10);
            hull.Tube([new(-3.43f, Roof + 0.14f, 0.92f), new(-3.45f, Roof + 0.14f, -0.95f)], [0.1f, 0.1f], 10);
            hull.Paint = paint.Metal;
            foreach (var z in new[] { -0.6f, 0f, 0.6f })
            {
                hull.Place = new Transform3D(new Basis(Vector3.Up, -Mathf.Pi / 2), new(-3.44f, Roof + 0.145f, z));
                hull.Lathe([new(-0.02f, 0.145f), new(0.02f, 0.145f)], 10);
            }
            hull.Place = Transform3D.Identity;
            hull.Paint = paint.Armour;
        }
        foreach (var side in new[] { -1, 1 })
        {
            hull.Block(new(0.8f, Roof + 0.03f, side * 0.98f), new(0.5f, 0.07f, 0.12f));
            VehicleShape.DrawSmokeTubes(hull, new(0.97f, Roof + 0.07f, side * 0.96f), side, 4, paint.Metal);
        }
        VehicleShape.DrawAerial(hull, new(-3.3f, Roof, -1.0f), 2.3f, paint);
        VehicleShape.DrawAerial(hull, new(-1.2f, Roof, 1.02f), 1.7f, paint);
        return hull.Build(VehiclePaint.Surface());
    }

    /// <summary>Two benches along the walls, with the light of a grey afternoon falling in from behind.</summary>
    internal static void DrawRoom(MeshSketch hull, VehiclePaint paint)
    {
        var dust = hull.Dust;
        hull.Dust = null;
        hull.Paint = paint.IsBurnt ? paint.Glass : new Color("3c4138");
        hull.Room(new(-3.72f, Floor, -0.98f), new(-1.45f, Ceiling, 0.98f));
        foreach (var side in new[] { -1, 1 })
        {
            hull.Paint = paint.IsBurnt ? paint.Metal : paint.Cloth.Darkened(0.25f);
            foreach (var x in Places)
            {
                hull.Block(new(x, Bench - 0.03f, side * 0.77f), new(0.44f, 0.06f, 0.4f), 0.015f);
                if (!paint.IsBurnt) hull.Block(new(x, Bench + 0.36f, side * 0.95f), new(0.4f, 0.5f, 0.05f), 0.015f);
            }
            hull.Paint = paint.Metal;
            hull.Rod(new(-3.45f, Bench - 0.07f, side * 0.6f), new(-1.5f, Bench - 0.07f, side * 0.6f), 0.018f, 6);
        }
        hull.Dust = dust;
    }

    /// <summary>The ramp in its place. It turns about its lower edge, which is the origin.</summary>
    internal static ArrayMesh Ramp(VehiclePaint paint)
    {
        var ramp = paint.Sketch(1);
        ramp.Block(new(-0.035f, 0.68f, 0), new(0.07f, 1.36f, 1.5f), 0.02f);
        ramp.Block(new(-0.08f, 0.72f, 0), new(0.03f, 1.06f, 0.76f), 0.012f);
        ramp.Paint = paint.Metal;
        ramp.Rod(new(-0.12f, 0.66f, 0.24f), new(-0.12f, 0.84f, 0.24f), 0.014f, 6);
        // Ribs to walk on, on the side that is on top when it lies open.
        for (var i = 0; i < 9; i++) ramp.Box(new(0.008f, 0.14f + i * 0.135f, 0), new(0.016f, 0.03f, 1.2f));
        foreach (var side in new[] { -1, 1 }) ramp.Rod(new(-0.03f, 0, side * 0.45f), new(-0.03f, 0, side * 0.7f), 0.045f, 8);
        return ramp.Build(VehiclePaint.Surface());
    }

    /// <summary>A machine gun on the roof that is aimed from inside: a ring, two arms and a box with eyes.</summary>
    private static ArrayMesh Station(VehiclePaint paint)
    {
        var station = paint.Sketch();
        station.Place = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), Vector3.Zero);
        station.Lathe([new(0, 0.52f), new(0.07f, 0.52f), new(0.09f, 0.48f), new(0.09f, 0.34f), new(0.17f, 0.3f), new(0.17f, 0)], 24);
        station.Place = Transform3D.Identity;
        station.Solid([new(-0.34f, 0.17f), new(0.22f, 0.17f), new(0.26f, 0.22f), new(0.2f, 0.27f), new(-0.34f, 0.27f)], 0.3f, 0.3f, 0.012f);
        foreach (var side in new[] { -1, 1 })
        {
            station.Place = new Transform3D(Basis.Identity, new(0, 0, side * 0.2f));
            station.Solid([new(-0.2f, 0.2f), new(0.2f, 0.2f), new(0.1f, 0.54f), new(-0.08f, 0.54f)], 0.03f, 0.03f, 0.01f);
        }
        station.Place = Transform3D.Identity;
        return station.Build(VehiclePaint.Surface(isHigh: true));
    }

    /// <summary>What rises and sinks with the gun.</summary>
    private static ArrayMesh Cradle(VehiclePaint paint)
    {
        var cradle = paint.Sketch();
        cradle.Solid([new(-0.34f, -0.075f), new(0.3f, -0.075f), new(0.36f, -0.02f), new(0.3f, 0.09f), new(-0.34f, 0.09f)], 0.085f, 0.085f, 0.012f);
        cradle.Paint = paint.Metal;
        cradle.Rod(new(0, 0, -0.26f), new(0, 0, 0.26f), 0.035f, 10);
        cradle.Paint = paint.Armour;
        // Eyes on the right, the box with the belt on the left.
        cradle.Block(new(0.02f, 0.06f, 0.41f), new(0.36f, 0.25f, 0.24f), 0.022f);
        cradle.Paint = paint.Glass;
        cradle.Rod(new(0.19f, 0.09f, 0.36f), new(0.204f, 0.09f, 0.36f), 0.05f, 14);
        cradle.Rod(new(0.19f, 0.08f, 0.47f), new(0.204f, 0.08f, 0.47f), 0.032f, 12);
        cradle.Paint = paint.Armour;
        cradle.Block(new(0.12f, 0.2f, 0.41f), new(0.26f, 0.012f, 0.26f), 0.004f);
        cradle.Block(new(-0.05f, 0.02f, -0.4f), new(0.42f, 0.27f, 0.2f), 0.015f);
        cradle.Paint = paint.Metal;
        cradle.Beam(new(-0.05f, 0.1f, -0.3f), new(-0.05f, 0.06f, -0.06f), 0.13f, 0.03f);
        return cradle.Build(VehiclePaint.Surface(isHigh: true));
    }

    private static ArrayMesh Tube(VehiclePaint paint)
    {
        var tube = paint.Sketch();
        tube.Paint = paint.Metal;
        tube.Lathe([new(0.28f, 0), new(0.28f, 0.045f), new(0.62f, 0.042f), new(0.64f, 0.026f), new(1.36f, 0.021f), new(1.36f, 0.033f), new(1.48f, 0.033f), new(1.5f, 0.026f), new(1.5f, 0.01f), new(1.4f, 0)], 12);
        for (var i = 0; i < 5; i++) tube.Lathe([new(0.66f + i * 0.05f, 0.024f), new(0.665f + i * 0.05f, 0.036f), new(0.68f + i * 0.05f, 0.036f), new(0.685f + i * 0.05f, 0.024f)], 10);
        return tube.Build(VehiclePaint.Surface(isHigh: true));
    }
    private static ArrayMesh Wheel(VehiclePaint paint)
    {
        var wheel = new MeshSketch { Paint = paint.Rubber.Lerp(new Color("6f6450"), 0.22f), Place = new Transform3D(new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero) };
        if (!paint.IsBurnt)
        {
            wheel.Lathe([new(-0.19f, 0), new(-0.19f, 0.36f), new(-0.18f, 0.51f), new(-0.13f, 0.565f), new(0.13f, 0.565f), new(0.18f, 0.51f), new(0.19f, 0.37f)], 28);
            var before = wheel.Place;
            for (var i = 0; i < 30; i++)
            {
                wheel.Place = before * new Transform3D(new Basis(Vector3.Right, Mathf.Tau * i / 30), Vector3.Zero);
                var side = i % 2 == 0 ? 1 : -1;
                wheel.Box(new(side * 0.09f, 0.572f, 0), new(0.18f, 0.036f, 0.06f), 0.9f);
                wheel.Box(new(side * 0.178f, 0.525f, 0), new(0.022f, 0.08f, 0.055f));
            }
            wheel.Place = before;
        }
        else wheel.Lathe([new(-0.2f, 0), new(-0.2f, 0.36f), new(-0.17f, 0.42f), new(0.17f, 0.42f), new(0.21f, 0.37f)], 20);
        wheel.Paint = (paint.IsBurnt ? paint.Metal : paint.Armour).Lerp(new Color("6f6450"), 0.2f);
        wheel.Lathe([new(-0.17f, 0), new(-0.17f, 0.36f), new(0.19f, 0.37f), new(0.195f, 0.345f), new(0.1f, 0.32f), new(0.05f, 0.2f), new(0.12f, 0.18f), new(0.15f, 0.12f), new(0.21f, 0.11f), new(0.22f, 0.08f), new(0.22f, 0)], 24);
        wheel.Paint = paint.Metal;
        for (var i = 0; i < 10; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / 10);
            wheel.Rod(new(0.05f, cos * 0.25f, sin * 0.25f), new(0.095f, cos * 0.25f, sin * 0.25f), 0.018f, 6);
        }
        return wheel.Build(VehiclePaint.Surface());
    }
}