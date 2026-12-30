using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>The battle tank: a low hull between its tracks and a wide, wedge-shaped turret with a large gun.</summary>
internal static class TankShape
{
    private const float Deck = 1.42f;
    private const float WheelsAt = 1.35f;
    internal const float Radius = 0.34f;
    internal const float Belt = 0.05f;

    private static readonly Vector2 Sprocket = new(-3.02f, 0.72f);
    private static readonly Vector2 Idler = new(3.0f, 0.74f);
    private static readonly float[] Axles = [2.2f, 1.47f, 0.74f, 0.01f, -0.72f, -1.45f, -2.18f];

    public static VehicleShape Create(VehiclePaint paint) => new(Hull(paint), Turret(paint), Mantlet(paint), Tube(paint), Wheel(paint))
    {
        TurretAt = new Vector3(0.05f, Deck + 0.02f, 0),
        GunAt = new Vector3(1.05f, 0.42f, 0),
        Muzzle = 5f,
        Recoil = 0.42f,
        Wheels = [.. Axles.Select(x => new Vector3(x, Radius + Belt, WheelsAt)), new(Sprocket.X, Sprocket.Y, WheelsAt), new(Idler.X, Idler.Y, WheelsAt)],
        WheelRadius = Radius,
        Link = Link(paint),
        TrackAt = WheelsAt,
        TrackLine = VehicleShape.BeltAround([(new(Axles[0], Radius + Belt), Radius + Belt / 2), (new(Axles[^1], Radius + Belt), Radius + Belt / 2), (Sprocket, Radius + Belt / 2), (Idler, Radius + Belt / 2)], 0.155f),
    };

    private static ArrayMesh Hull(VehiclePaint paint)
    {
        var hull = paint.Sketch(1.25f);
        hull.Paint = paint.Armour.Darkened(0.2f);
        hull.Solid([new(-3.3f, 0.48f), new(2.7f, 0.48f), new(3.55f, 0.92f), new(3.3f, 1.2f), new(-3.5f, 1.2f), new(-3.5f, 0.75f)], 1.02f, 1.02f, 0.02f);
        hull.Paint = paint.Armour;
        // The upper hull reaches out over the tracks. Its front is long and flat.
        hull.Solid([new(-3.55f, 1.12f), new(3.5f, 0.98f), new(3.58f, 1.04f), new(1.75f, Deck), new(-3.45f, Deck)], 1.62f, 1.58f, 0.025f,
            new Plane(new Vector3(1, 0, 0.9f).Normalized(), new Vector3(1, 0, 0.9f).Normalized().Dot(new Vector3(3.4f, 0, 1.45f))),
            new Plane(new Vector3(1, 0, -0.9f).Normalized(), new Vector3(1, 0, -0.9f).Normalized().Dot(new Vector3(3.4f, 0, -1.45f))));

        foreach (var side in new[] { -1, 1 })
        {
            // Skirts over the tracks: thick ones in front, thin ones behind them.
            (float From, float To, bool IsThick)[] skirts = [(-3.35f, -2.35f, false), (-2.32f, -1.32f, false), (-1.29f, -0.29f, false), (-0.26f, 0.72f, true), (0.75f, 1.73f, true), (1.76f, 2.74f, true)];
            foreach (var (from, to, isThick) in skirts)
            {
                if (paint.IsBurnt && (side > 0 ? from is > -1.4f and < -0.2f : from < -3)) continue;
                var thick = isThick ? 0.09f : 0.035f;
                var low = isThick ? 0.62f : 0.7f;
                hull.Block(new((from + to) / 2, (low + 1.36f) / 2, side * (1.61f + thick / 2)), new(to - from, 1.36f - low, thick), 0.014f);
                hull.Paint = paint.Armour.Darkened(0.35f);
                foreach (var x in new[] { from + 0.14f, to - 0.14f })
                    hull.Rod(new(x, 1.27f, side * (1.62f + thick)), new(x, 1.27f, side * (1.65f + thick)), 0.026f, 6);
                hull.Paint = paint.Armour;
            }
            hull.Block(new(-0.3f, 1.39f, side * 1.63f), new(6.1f, 0.05f, 0.12f), 0.01f);
            // Flaps of rubber before and behind the tracks.
            hull.Paint = paint.Rubber;
            if (!paint.IsBurnt) hull.Beam(new(-3.52f, 1.1f, side * WheelsAt), new(-3.6f, 0.62f, side * WheelsAt), 0.55f, 0.02f);
            hull.Beam(new(3.42f, 1.0f, side * 1.3f), new(3.5f, 0.72f, side * 1.3f), 0.4f, 0.02f);
            hull.Paint = paint.Armour;

            VehicleShape.DrawLight(hull, new(3.05f, 1.27f, side * 1.05f), paint);
            hull.Paint = paint.Metal;
            hull.Tube([new(3.36f, 0.8f, side * 0.62f), new(3.62f, 0.8f, side * 0.62f), new(3.62f, 0.95f, side * 0.62f), new(3.42f, 1.0f, side * 0.62f)], [0.035f, 0.035f, 0.035f, 0.035f], 8);
            hull.Tube([new(-3.4f, 0.78f, side * 0.62f), new(-3.62f, 0.78f, side * 0.62f), new(-3.62f, 0.92f, side * 0.62f), new(-3.44f, 0.95f, side * 0.62f)], [0.035f, 0.035f, 0.035f, 0.035f], 8);
            // Ropes along the deck.
            hull.Tube([new(-3.2f, Deck + 0.02f, side * 1.42f), new(-2.2f, Deck + 0.02f, side * 1.46f), new(-1.2f, Deck + 0.02f, side * 1.46f)], [0.02f, 0.02f, 0.02f], 6);
            hull.Paint = paint.IsBurnt ? paint.Glass : new Color("6b2a22");
            hull.Box(new(-3.56f, 1.24f, side * 1.4f), new(0.05f, 0.08f, 0.16f));
            hull.Paint = paint.Armour;
        }

        // The engine under its two grilles, and the hot air out at the back.
        foreach (var side in new[] { -1, 1 })
        {
            hull.Paint = paint.Metal;
            hull.Box(new(-2.75f, Deck + 0.004f, side * 0.62f), new(1.1f, 0.03f, 0.95f));
            hull.Paint = paint.Armour;
            hull.Block(new(-2.75f, Deck + 0.02f, side * 0.62f), new(0.05f, 0.05f, 0.95f));
            foreach (var x in new[] { -3.31f, -2.19f }) hull.Block(new(x, Deck + 0.02f, side * 0.62f), new(0.05f, 0.05f, 1.02f));
            for (var i = 0; i < 9; i++) hull.Beam(new(-3.3f, Deck + 0.028f, side * (0.2f + i * 0.105f)), new(-2.2f, Deck + 0.028f, side * (0.2f + i * 0.105f)), 0.035f, 0.02f, 0.5f);
        }
        hull.Paint = paint.Metal;
        hull.Box(new(-3.505f, 1.0f, 0), new(0.03f, 0.22f, 1.7f));
        hull.Paint = paint.Armour;
        for (var i = 0; i < 4; i++) hull.Beam(new(-3.53f, 0.92f + i * 0.055f, -0.85f), new(-3.53f, 0.92f + i * 0.055f, 0.85f), 0.045f, 0.012f, 0.5f);

        // The driver lies in the middle of the front, under a flat hatch with three windows.
        hull.Block(new(1.58f, Deck + 0.03f, 0), new(0.55f, 0.06f, 0.72f), 0.02f);
        for (var i = -1; i <= 1; i++)
        {
            hull.Paint = paint.Armour;
            hull.Block(new(1.92f, Deck + 0.01f, i * 0.22f), new(0.12f, 0.12f, 0.18f));
            hull.Paint = paint.Glass;
            hull.Box(new(1.985f, Deck + 0.02f, i * 0.22f), new(0.01f, 0.06f, 0.14f));
        }
        // A ledge on the front throws water to the sides.
        hull.Paint = paint.Armour;
        foreach (var side in new[] { -1, 1 }) hull.Beam(new(2.72f, 1.245f, 0), new(2.35f, 1.32f, side * 1.2f), 0.02f, 0.07f);
        return hull.Build(VehiclePaint.Surface());
    }

    private static ArrayMesh Turret(VehiclePaint paint)
    {
        var turret = paint.Sketch();
        turret.Place = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), Vector3.Zero);
        turret.Lathe([new(-0.03f, 1.12f), new(0.08f, 1.12f)], 32);
        turret.Place = Transform3D.Identity;

        // The core, and in front of it two wedges with the gun in between.
        turret.Solid([new(-1.2f, 0.06f), new(0.35f, 0.06f), new(0.45f, 0.74f), new(-1.2f, 0.8f)], 1.18f, 1.02f, 0.02f);
        foreach (var side in new[] { -1, 1 })
        {
            Vector3 out_ = new Vector3(0.62f, 0, side).Normalized(), down = new Vector3(1, -1.9f, side * 0.5f).Normalized(), up = new Vector3(0.55f, 1.5f, side * 0.35f).Normalized(), in_ = new(0, 0, -side);
            var tip = new Vector3(1.95f, 0.42f, side * 0.3f);
            turret.Solid([
                new Plane(out_, out_.Dot(tip)), new Plane(down, down.Dot(tip)), new Plane(up, up.Dot(tip)), new Plane(in_, in_.Dot(tip)),
                new Plane(new Vector3(0, -0.12f, side).Normalized(), 1.42f), new Plane(Vector3.Up, 0.77f), new Plane(Vector3.Down, -0.09f), new Plane(Vector3.Left, 0.25f)], 0.022f);
            // Boxes along the sides, up to the back.
            turret.Place = new Transform3D(Basis.Identity, new(0, 0, side * 1.24f));
            turret.Solid([new(-1.75f, 0.16f), new(-0.28f, 0.12f), new(-0.28f, 0.74f), new(-1.75f, 0.74f)], 0.17f, 0.13f, 0.018f);
            turret.Place = Transform3D.Identity;
            VehicleShape.DrawSmokeTubes(turret, new(-0.45f, 0.42f, side * 1.38f), side, 4, paint.Metal);
        }

        // The rounds lie in the back, under plates that fly off before the crew does.
        turret.Solid([new(-2.05f, 0.18f), new(-1.1f, 0.1f), new(-1.1f, 0.78f), new(-2.05f, 0.76f)], 1.05f, 0.98f, 0.022f);
        foreach (var side in new[] { -1, 1 }) turret.Block(new(-1.58f, 0.785f, side * 0.48f), new(0.78f, 0.03f, 0.86f));
        turret.Paint = paint.Metal;
        // A basket behind it for the baggage.
        foreach (var y in new[] { 0.24f, 0.46f, 0.68f }) turret.Tube([new(-2.03f, y, -1.0f), new(-2.48f, y, -0.96f), new(-2.48f, y, 0.96f), new(-2.03f, y, 1.0f)], [0.014f, 0.014f, 0.014f, 0.014f], 5);
        for (var i = 0; i < 7; i++) turret.Rod(new(-2.48f, 0.22f, -0.96f + i * 0.32f), new(-2.48f, 0.69f, -0.96f + i * 0.32f), 0.01f, 5);
        if (!paint.IsBurnt)
        {
            turret.Paint = paint.Cloth;
            turret.Block(new(-2.25f, 0.42f, -0.55f), new(0.36f, 0.34f, 0.7f), 0.07f);
            turret.Block(new(-2.25f, 0.38f, 0.2f), new(0.34f, 0.27f, 0.55f), 0.06f);
            turret.Paint = paint.Cloth.Darkened(0.15f);
            turret.Tube([new(-2.25f, 0.6f, -0.9f), new(-2.27f, 0.62f, -0.2f), new(-2.24f, 0.6f, 0.86f)], [0.1f, 0.12f, 0.1f], 10);
            turret.Tube([new(-2.24f, 0.6f, 0.86f), new(-2.25f, 0.6f, -0.9f)], [0.09f, 0.09f], 10);
        }
        turret.Paint = paint.Armour;

        VehicleShape.DrawHatch(turret, new(-0.45f, 0.76f, 0.52f), 0.3f, 8, paint);
        VehicleShape.DrawHatch(turret, new(-0.5f, 0.77f, -0.5f), 0.29f, 0, paint);
        // The gunner looks through an armoured box on the right, the commander through the drum on the left.
        turret.Place = new Transform3D(Basis.Identity, new(0, 0, 0.56f));
        turret.Solid([new(0.3f, 0.7f), new(0.92f, 0.7f), new(0.9f, 0.98f), new(0.35f, 0.98f)], 0.21f, 0.18f, 0.02f);
        turret.Place = Transform3D.Identity;
        turret.Paint = paint.Glass;
        turret.Box(new(0.915f, 0.86f, 0.56f), new(0.015f, 0.15f, 0.25f));
        turret.Paint = paint.Armour;
        turret.Place = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), new(0.25f, 0.74f, -0.48f));
        turret.Lathe([new(0, 0.19f), new(0.09f, 0.19f), new(0.11f, 0.15f), new(0.13f, 0.18f), new(0.36f, 0.18f), new(0.4f, 0.14f), new(0.4f, 0)], 20);
        turret.Place = Transform3D.Identity;
        turret.Paint = paint.Glass;
        turret.Box(new(0.428f, 1.0f, -0.48f), new(0.02f, 0.13f, 0.17f));
        // The loader's machine gun on its ring.
        turret.Paint = paint.Metal;
        turret.Rod(new(-0.15f, 0.8f, -0.55f), new(-0.15f, 1.06f, -0.55f), 0.025f);
        turret.Beam(new(-0.42f, 1.1f, -0.55f), new(0.06f, 1.1f, -0.55f), 0.06f, 0.09f);
        turret.Rod(new(0.06f, 1.11f, -0.55f), new(0.62f, 1.11f, -0.55f), 0.014f);
        turret.Box(new(-0.12f, 1.07f, -0.67f), new(0.2f, 0.14f, 0.11f));
        // It feels the wind from a small mast.
        turret.Rod(new(-1.9f, 0.76f, 0), new(-1.9f, 1.1f, 0), 0.014f, 6);
        turret.Rod(new(-1.9f, 1.1f, 0), new(-1.9f, 1.16f, 0), 0.028f, 8);
        turret.Paint = paint.Armour;
        VehicleShape.DrawAerial(turret, new(-1.85f, 0.76f, 0.85f), 2.1f, paint);
        VehicleShape.DrawAerial(turret, new(-1.85f, 0.76f, -0.85f), 2.1f, paint);
        return turret.Build(VehiclePaint.Surface(isHigh: true));
    }

    private static ArrayMesh Mantlet(VehiclePaint paint)
    {
        var mantlet = paint.Sketch();
        mantlet.Solid([new(-0.1f, -0.27f), new(0.55f, -0.24f), new(0.78f, -0.1f), new(0.78f, 0.12f), new(0.5f, 0.27f), new(-0.1f, 0.3f)], 0.27f, 0.25f, 0.025f);
        mantlet.Lathe([new(0.7f, 0.17f), new(0.92f, 0.16f), new(0.95f, 0.13f), new(0.95f, 0)], 20);
        mantlet.Paint = paint.Metal;
        mantlet.Rod(new(0.7f, 0.05f, 0.2f), new(0.86f, 0.05f, 0.2f), 0.02f);
        return mantlet.Build(VehiclePaint.Surface(isHigh: true));
    }

    private static ArrayMesh Tube(VehiclePaint paint)
    {
        var tube = paint.Sketch();
        tube.Paint = paint.Armour.Darkened(0.06f);
        // Sleeves keep the sun from bending it. The thick piece sucks the smoke out.
        tube.Lathe([new(0.6f, 0.125f), new(1.9f, 0.115f), new(1.92f, 0.105f), new(1.96f, 0.105f), new(1.98f, 0.113f), new(2.45f, 0.11f), new(2.5f, 0.138f), new(2.56f, 0.146f), new(3.1f, 0.146f), new(3.16f, 0.138f), new(3.21f, 0.105f),
            new(3.25f, 0.105f), new(3.27f, 0.1f), new(4.1f, 0.096f), new(4.12f, 0.086f), new(4.16f, 0.086f), new(4.18f, 0.095f), new(4.82f, 0.091f), new(4.84f, 0.082f)], 20);
        tube.Paint = paint.Metal;
        tube.Lathe([new(4.84f, 0.082f), new(5f, 0.08f), new(5f, 0.06f), new(4.7f, 0.06f), new(4.7f, 0)], 20);
        tube.Box(new(4.92f, 0.095f, 0), new(0.1f, 0.04f, 0.05f));
        return tube.Build(VehiclePaint.Surface(isHigh: true));
    }

    internal static ArrayMesh Wheel(VehiclePaint paint)
    {
        var wheel = new MeshSketch { Paint = paint.Rubber.Lerp(new Color("6f6450"), 0.25f), Place = new Transform3D(new Basis(Vector3.Up, -Mathf.Pi / 2), Vector3.Zero) };
        // Two discs, between which the teeth of the track run.
        foreach (var at in new[] { -0.15f, 0.15f })
            wheel.Lathe([new(at - 0.09f, 0.27f), new(at - 0.09f, 0.325f), new(at - 0.075f, Radius), new(at + 0.075f, Radius), new(at + 0.09f, 0.325f), new(at + 0.09f, 0.27f)], 24);
        wheel.Paint = (paint.IsBurnt ? paint.Metal : paint.Armour).Lerp(new Color("6f6450"), 0.25f);
        wheel.Lathe([new(0.06f, 0), new(0.06f, 0.27f), new(0.24f, 0.275f), new(0.235f, 0.25f), new(0.17f, 0.23f), new(0.15f, 0.13f), new(0.24f, 0.11f), new(0.27f, 0.08f), new(0.27f, 0)], 24);
        wheel.Paint = paint.Metal;
        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / 8);
            wheel.Rod(new(0.15f, cos * 0.18f, sin * 0.18f), new(0.19f, cos * 0.18f, sin * 0.18f), 0.02f, 6);
        }
        return wheel.Build(VehiclePaint.Surface());
    }

    /// <summary>One link of the track. Its outer side is up.</summary>
    internal static ArrayMesh Link(VehiclePaint paint)
    {
        var link = new MeshSketch { Paint = paint.Metal.Lerp(new Color("7a6c52"), paint.IsBurnt ? 0.1f : 0.32f) };
        link.Box(new(0, 0, 0), new(0.13f, 0.035f, 0.56f));
        link.Rod(new(0.075f, 0, -0.29f), new(0.075f, 0, 0.29f), 0.018f, 6);
        // The tooth between the wheels.
        link.Box(new(0, -0.05f, 0), new(0.07f, 0.07f, 0.05f), 1.3f);
        link.Paint = paint.Rubber;
        foreach (var side in new[] { -1, 1 }) link.Box(new(0, 0.026f, side * 0.14f), new(0.1f, 0.025f, 0.22f), 0.9f);
        return link.Build(VehiclePaint.Surface());
    }
}