using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The infantry fighting vehicle: a high hull on tracks with a ramp at its back and a small turret with an automatic gun.
/// It runs on the wheels and tracks of the tank and has the room of the carrier.
/// </summary>
internal static class FightingVehicleShape
{
    private const float Roof = 2.08f;
    private const float Low = 1.58f, High = 1.36f;
    private const float Sponson = 1.12f;
    private const float WheelsAt = 1.27f;

    /// <summary>Where the room of the carrier lies in this hull.</summary>
    private static readonly Vector3 RoomAt = new(0.3f, -0.1f, 0);
    private const float Floor = CarrierShape.Floor - 0.1f;
    private const float Ceiling = CarrierShape.Ceiling - 0.1f;

    private static readonly Vector2 Idler = new(-2.98f, 0.66f);
    private static readonly Vector2 Sprocket = new(2.98f, 0.76f);
    private static readonly float[] Axles = [2.15f, 1.28f, 0.41f, -0.46f, -1.33f, -2.2f];

    public static VehicleShape Create(VehiclePaint paint) => new(Hull(paint), Turret(paint), Mantlet(paint), Tube(paint), TankShape.Wheel(paint))
    {
        TurretAt = new Vector3(0.2f, Roof, 0.1f),
        GunAt = new Vector3(0.72f, 0.31f, 0),
        Muzzle = 3.05f,
        Recoil = 0.16f,
        Wheels = [.. Axles.Select(x => new Vector3(x, TankShape.Radius + TankShape.Belt, WheelsAt)), new(Idler.X, Idler.Y, WheelsAt), new(Sprocket.X, Sprocket.Y, WheelsAt)],
        WheelRadius = TankShape.Radius,
        Link = TankShape.Link(paint),
        TrackAt = WheelsAt,
        TrackLine = VehicleShape.BeltAround([.. new[] { new Vector2(Axles[0], TankShape.Radius + TankShape.Belt), new Vector2(Axles[^1], TankShape.Radius + TankShape.Belt), Idler, Sprocket }
            .Select(wheel => (wheel, TankShape.Radius + TankShape.Belt / 2))], 0.155f),
        Ramp = CarrierShape.Ramp(paint),
        RampAt = CarrierShape.RampAt + RoomAt,
        Seats = [.. CarrierShape.Seats.Select(seat => seat + RoomAt)],
    };

    private static ArrayMesh Hull(VehiclePaint paint)
    {
        var hull = paint.Sketch(1.35f);
        // The trough between the tracks. At the back it is only a floor with a wall on each side, around the room.
        hull.Paint = paint.Armour.Darkened(0.2f);
        hull.Solid([new(-1.2f, 0.46f), new(2.75f, 0.46f), new(3.5f, 0.95f), new(3.3f, 1.25f), new(-1.2f, 1.25f)], 0.92f, 0.92f, 0.02f);
        hull.Solid([new(-3.35f, 0.46f), new(-1.1f, 0.46f), new(-1.1f, Floor), new(-3.45f, Floor)], 0.92f, 0.95f, 0.02f);
        foreach (var side in new[] { -1, 1 })
        {
            hull.Block(new(-2.3f, 0.88f, side * 0.98f), new(2.3f, 0.7f, 0.06f));
            hull.Block(new(-3.4f, 0.9f, side * 0.87f), new(0.12f, 0.66f, 0.28f));
        }

        // The upper hull reaches out over the tracks. Its long front keeps the engine.
        hull.Paint = paint.Armour;
        Vector2[] outline = [new(-3.55f, Sponson), new(3.42f, Sponson), new(3.6f, 1.25f), new(1.5f, 1.98f), new(1.3f, Roof), new(-3.45f, Roof)];
        const float wall = -3.2f, door = 0.68f;
        Plane[] corners = [.. new[] { 0.55f, -0.55f }.Select(lean => new Vector3(1, 0, lean).Normalized()).Select(out_ => new Plane(out_, out_.Dot(new Vector3(3.5f, 0, Mathf.Sign(out_.Z) * 1.15f))))];
        hull.Solid(outline, Low, High, 0.025f, 0, [new Plane(Vector3.Left, -wall), .. corners]);
        hull.Solid(outline, Low, High, 0.02f, new Plane(Vector3.Right, wall), new Plane(Vector3.Down, -Ceiling));
        foreach (var side in new[] { Vector3.Forward, Vector3.Back }) hull.Solid(outline, Low, High, 0.02f, new Plane(Vector3.Right, wall), new Plane(-side, -door), new Plane(Vector3.Up, Ceiling));
        hull.Place = new Transform3D(Basis.Identity, RoomAt);
        CarrierShape.DrawRoom(hull, paint);
        hull.Place = Transform3D.Identity;
        hull.Paint = paint.Armour;

        DrawSides(hull, paint);
        DrawFront(hull, paint);
        DrawRoof(hull, paint);

        // The frame of the opening at the back.
        hull.Block(new(-3.5f, 2.0f, 0), new(0.2f, 0.1f, 1.6f), 0.02f);
        hull.Block(new(-3.5f, Floor - 0.05f, 0), new(0.2f, 0.1f, 1.6f), 0.02f);
        foreach (var side in new[] { -1, 1 }) hull.Block(new(-3.5f, (Floor + 1.95f) / 2, side * 0.76f), new(0.2f, 1.95f - Floor, 0.16f), 0.02f);
        return hull.Build(VehiclePaint.Surface());
    }

    private static void DrawSides(MeshSketch hull, VehiclePaint paint)
    {
        var lean = Mathf.Atan((Low - High) / (Roof - Sponson));
        foreach (var side in new[] { -1, 1 })
        {
            // Skirts over the tracks.
            (float From, float To)[] skirts = [(-3.35f, -2.3f), (-2.27f, -1.22f), (-1.19f, -0.14f), (-0.11f, 0.94f), (0.97f, 2.02f), (2.05f, 3.0f)];
            foreach (var (from, to) in skirts)
            {
                if (paint.IsBurnt && (side > 0 ? from is > -2.4f and < -1.1f : from > 2)) continue;
                hull.Block(new((from + to) / 2, 0.93f, side * 1.56f), new(to - from, 0.56f, 0.06f), 0.014f);
                hull.Paint = paint.Armour.Darkened(0.35f);
                foreach (var x in new[] { from + 0.14f, to - 0.14f }) hull.Rod(new(x, 1.13f, side * 1.58f), new(x, 1.13f, side * 1.605f), 0.026f, 6);
                hull.Paint = paint.Armour;
            }
            // Thick plates on the sloped sides, each a little apart from the next.
            hull.Place = new Transform3D(new Basis(Vector3.Right, -side * lean), new Vector3(0, Sponson, side * Low));
            (float From, float To)[] plates = [(-3.3f, -2.24f), (-2.2f, -1.14f), (-1.1f, -0.04f), (0, 1.1f)];
            foreach (var (from, to) in plates)
            {
                if (paint.IsBurnt && from is > -1.2f and < -1) continue;
                hull.Block(new((from + to) / 2, 0.5f, side * 0.05f), new(to - from, 0.78f, 0.1f), 0.022f);
                hull.Paint = paint.Armour.Darkened(0.3f);
                foreach (var x in new[] { from + 0.1f, to - 0.1f })
                    foreach (var y in new[] { 0.22f, 0.78f }) hull.Rod(new(x, y, side * 0.095f), new(x, y, side * 0.115f), 0.024f, 6);
                hull.Paint = paint.Armour;
            }
            hull.Place = Transform3D.Identity;

            // Flaps of rubber, hooks for towing and the lights at the back.
            hull.Paint = paint.Rubber;
            if (!paint.IsBurnt) hull.Beam(new(-3.48f, 1.1f, side * WheelsAt), new(-3.55f, 0.62f, side * WheelsAt), 0.52f, 0.02f);
            hull.Beam(new(3.36f, 1.12f, side * WheelsAt), new(3.44f, 0.78f, side * WheelsAt), 0.42f, 0.02f);
            hull.Paint = paint.Metal;
            hull.Tube([new(3.36f, 0.82f, side * 0.6f), new(3.6f, 0.82f, side * 0.6f), new(3.6f, 0.96f, side * 0.6f), new(3.42f, 1.0f, side * 0.6f)], [0.035f, 0.035f, 0.035f, 0.035f], 8);
            hull.Paint = paint.IsBurnt ? paint.Glass : new Color("6b2a22");
            hull.Box(new(-3.53f, 1.3f, side * 1.38f), new(0.05f, 0.09f, 0.15f));
            hull.Paint = paint.Armour;
            // Boxes for tools beside the ramp.
            hull.Block(new(-3.62f, 1.55f, side * 1.12f), new(0.28f, 0.42f, 0.42f), 0.025f);
            if (paint.IsBurnt) continue;
            hull.Paint = paint.Cloth.Darkened(side * 0.08f);
            hull.Block(new(-3.62f, 1.84f, side * 1.12f), new(0.24f, 0.16f, 0.4f), 0.05f);
            hull.Paint = paint.Armour;
        }
    }

    private static void DrawFront(MeshSketch hull, VehiclePaint paint)
    {
        foreach (var side in new[] { -1, 1 }) VehicleShape.DrawLight(hull, new(3.0f, 1.56f, side * 1.02f), paint);
        var slope = Mathf.Atan2(1.98f - 1.25f, 3.6f - 1.5f);
        hull.Place = new Transform3D(new Basis(Vector3.Back, -slope), new(2.55f, 1.615f, 0));
        // The lid over the engine, a ledge against water and spare links of the track.
        hull.Block(new(-0.05f, 0.015f, 0.34f), new(1.25f, 0.05f, 1.1f), 0.015f);
        foreach (var side in new[] { -1, 1 }) hull.Beam(new(0.72f, 0.04f, 0), new(0.5f, 0.04f, side * 1.05f), 0.02f, 0.08f);
        hull.Paint = paint.Metal;
        foreach (var z in new[] { 0.1f, 0.6f }) hull.Rod(new(-0.5f, 0.055f, z), new(-0.3f, 0.055f, z), 0.014f, 6);
        for (var i = 0; i < 4 && !paint.IsBurnt; i++) hull.Block(new(-0.05f + i * 0.17f, 0.05f, -0.72f), new(0.14f, 0.05f, 0.5f));
        hull.Place = Transform3D.Identity;
        hull.Paint = paint.Armour;
    }

    private static void DrawRoof(MeshSketch hull, VehiclePaint paint)
    {
        // The driver sits in front on the left and looks through three windows.
        VehicleShape.DrawHatch(hull, new(1.08f, Roof - 0.02f, -0.86f), 0.25f, 0, paint);
        for (var i = -1; i <= 1; i++)
        {
            hull.Paint = paint.Armour;
            hull.Block(new(1.46f, Roof + 0.01f, -0.86f + i * 0.2f), new(0.12f, 0.13f, 0.17f));
            hull.Paint = paint.Glass;
            hull.Box(new(1.525f, Roof + 0.025f, -0.86f + i * 0.2f), new(0.01f, 0.06f, 0.13f));
        }
        // The engine breathes in on the right.
        hull.Paint = paint.Metal;
        hull.Box(new(1.2f, Roof + 0.004f, 0.85f), new(0.55f, 0.03f, 0.7f));
        hull.Paint = paint.Armour;
        for (var i = 0; i < 7; i++) hull.Beam(new(0.96f + i * 0.08f, Roof + 0.02f, 0.52f), new(0.96f + i * 0.08f, Roof + 0.02f, 1.18f), 0.035f, 0.02f, 0.5f);

        // Two hatches for those who ride in the back, and what they have tied to the roof.
        foreach (var side in new[] { -1, 1 })
        {
            hull.Block(new(-2.15f, Roof + 0.025f, side * 0.46f), new(1.35f, 0.06f, 0.76f), 0.02f);
            hull.Paint = paint.Metal;
            foreach (var x in new[] { -2.6f, -1.75f }) hull.Rod(new(x - 0.1f, Roof + 0.06f, side * 0.86f), new(x + 0.1f, Roof + 0.06f, side * 0.86f), 0.03f, 8);
            hull.Paint = paint.Armour;
        }
        if (!paint.IsBurnt)
        {
            hull.Paint = paint.Cloth;
            hull.Tube([new(-3.2f, Roof + 0.12f, -1.0f), new(-3.17f, Roof + 0.13f, -0.3f), new(-3.21f, Roof + 0.12f, 0.35f)], [0.11f, 0.13f, 0.11f], 10);
            hull.Paint = paint.Cloth.Darkened(0.15f);
            hull.Block(new(-3.18f, Roof + 0.13f, 0.75f), new(0.34f, 0.26f, 0.55f), 0.06f);
            hull.Paint = paint.Armour;
        }
        VehicleShape.DrawAerial(hull, new(-3.1f, Roof, -1.18f), 2.2f, paint);
    }

    /// <summary>Low and flat with sloped sides. The gunner and the commander sit below it, side by side.</summary>
    private static ArrayMesh Turret(VehiclePaint paint)
    {
        var turret = paint.Sketch();
        turret.Place = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), Vector3.Zero);
        turret.Lathe([new(-0.03f, 0.92f), new(0.06f, 0.92f)], 32);
        turret.Place = Transform3D.Identity;
        Plane[] cuts = [.. new[] { 0.75f, -0.75f }.Select(lean => new Vector3(0.8f, 0, lean).Normalized()).Select(out_ => new Plane(out_, out_.Dot(new Vector3(1.1f, 0, Mathf.Sign(out_.Z) * 0.42f))))];
        turret.Solid([new(-1.15f, 0.05f), new(1.0f, 0.05f), new(1.15f, 0.2f), new(0.6f, 0.56f), new(-0.95f, 0.58f), new(-1.25f, 0.3f)], 1.06f, 0.82f, 0.022f, cuts);
        // Thicker plates in front of it, left and right of the gun.
        foreach (var side in new[] { -1, 1 })
        {
            turret.Place = new Transform3D(new Basis(Vector3.Up, -side * 0.82f), new(0.78f, 0.27f, side * 0.72f));
            turret.Block(Vector3.Zero, new(0.09f, 0.3f, 0.62f), 0.02f);
            turret.Place = Transform3D.Identity;
            VehicleShape.DrawSmokeTubes(turret, new(-0.35f, 0.36f, side * 1.0f), side, 3, paint.Metal);
        }
        // The box with the belts for the gun, and a basket behind the turret.
        turret.Block(new(-1.05f, 0.4f, 0), new(0.42f, 0.3f, 1.2f), 0.02f);
        turret.Paint = paint.Metal;
        foreach (var y in new[] { 0.2f, 0.42f }) turret.Tube([new(-1.2f, y, -0.75f), new(-1.62f, y, -0.7f), new(-1.62f, y, 0.7f), new(-1.2f, y, 0.75f)], [0.013f, 0.013f, 0.013f, 0.013f], 5);
        for (var i = 0; i < 6; i++) turret.Rod(new(-1.62f, 0.18f, -0.7f + i * 0.28f), new(-1.62f, 0.43f, -0.7f + i * 0.28f), 0.009f, 5);
        if (!paint.IsBurnt)
        {
            turret.Paint = paint.Cloth;
            turret.Block(new(-1.44f, 0.33f, 0.25f), new(0.3f, 0.26f, 0.6f), 0.06f);
        }
        turret.Paint = paint.Armour;
        VehicleShape.DrawHatch(turret, new(-0.35f, 0.56f, 0.4f), 0.25f, 7, paint);
        VehicleShape.DrawHatch(turret, new(-0.4f, 0.57f, -0.42f), 0.24f, 0, paint);
        // The gunner looks through an armoured box on the left, the commander through the drum on the right.
        turret.Block(new(0.28f, 0.64f, -0.42f), new(0.42f, 0.24f, 0.32f), 0.02f);
        turret.Paint = paint.Glass;
        turret.Box(new(0.495f, 0.65f, -0.42f), new(0.012f, 0.13f, 0.22f));
        turret.Paint = paint.Armour;
        turret.Place = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), new(0.25f, 0.55f, 0.36f));
        turret.Lathe([new(0, 0.14f), new(0.07f, 0.14f), new(0.09f, 0.11f), new(0.11f, 0.135f), new(0.28f, 0.135f), new(0.31f, 0.1f), new(0.31f, 0)], 18);
        turret.Place = Transform3D.Identity;
        turret.Paint = paint.Glass;
        turret.Box(new(0.385f, 0.74f, 0.36f), new(0.015f, 0.1f, 0.13f));
        turret.Paint = paint.Armour;
        VehicleShape.DrawAerial(turret, new(-1.1f, 0.55f, 0.62f), 1.9f, paint);
        return turret.Build(VehiclePaint.Surface(isHigh: true));
    }

    private static ArrayMesh Mantlet(VehiclePaint paint)
    {
        var mantlet = paint.Sketch();
        mantlet.Solid([new(-0.1f, -0.17f), new(0.42f, -0.16f), new(0.6f, -0.07f), new(0.6f, 0.09f), new(0.38f, 0.2f), new(-0.1f, 0.21f)], 0.27f, 0.24f, 0.02f);
        // The machine gun looks out beside the large one.
        mantlet.Paint = paint.Metal;
        mantlet.Rod(new(0.5f, 0.03f, 0.17f), new(0.86f, 0.03f, 0.17f), 0.022f);
        return mantlet.Build(VehiclePaint.Surface(isHigh: true));
    }

    private static ArrayMesh Tube(VehiclePaint paint)
    {
        var tube = paint.Sketch();
        tube.Paint = paint.Armour.Darkened(0.12f);
        tube.Lathe([new(0.5f, 0.085f), new(1.02f, 0.08f), new(1.08f, 0.058f), new(1.5f, 0.055f), new(1.52f, 0.045f)], 16);
        tube.Paint = paint.Metal;
        tube.Lathe([new(1.52f, 0.045f), new(2.78f, 0.036f), new(2.79f, 0.058f), new(2.87f, 0.058f), new(2.88f, 0.04f), new(2.93f, 0.04f), new(2.94f, 0.058f), new(3.04f, 0.055f), new(3.05f, 0.04f), new(3.05f, 0.022f), new(2.9f, 0)], 14);
        return tube.Build(VehiclePaint.Surface(isHigh: true));
    }
}
