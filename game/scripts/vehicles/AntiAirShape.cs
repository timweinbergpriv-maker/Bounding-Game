using Godot;

namespace Bounding.Game;

/// <summary>
/// The anti-aircraft vehicle: the hull of the carrier with a turret on it that has a fast gun on either side, a round
/// radar in front that follows the target and a flat one on top that turns all the time and searches.
/// </summary>
internal static class AntiAirShape
{
    private const float GunsAt = 0.98f;

    public static VehicleShape Create(VehiclePaint paint) => CarrierShape.Create(paint) with
    {
        Turret = Turret(paint),
        Mantlet = Guns(paint),
        Tube = Tubes(paint),
        TurretAt = new Vector3(-0.35f, CarrierShape.Roof, 0),
        GunAt = new Vector3(0.1f, 0.5f, 0),
        Muzzle = 2.55f,
        MuzzleSide = GunsAt,
        Recoil = 0.09f,
        Radar = Radar(paint),
        RadarAt = new Vector3(-0.72f, 0.86f, 0),
        Seats = [],
    };

    private static ArrayMesh Turret(VehiclePaint paint)
    {
        var turret = paint.Sketch();
        turret.Place = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), Vector3.Zero);
        turret.Lathe([new(0, 0.86f), new(0.13f, 0.86f)], 32);
        turret.Place = Transform3D.Identity;
        // A narrow body with sloped cheeks. The guns hang beside it.
        turret.Solid([new(-1.1f, 0.12f), new(0.85f, 0.12f), new(1.0f, 0.26f), new(0.62f, 0.8f), new(-0.95f, 0.8f), new(-1.2f, 0.55f)], 0.74f, 0.62f, 0.022f);
        foreach (var side in new[] { -1, 1 })
        {
            // Where the guns turn, and the plates over their belts.
            turret.Rod(new(0.1f, 0.5f, side * 0.6f), new(0.1f, 0.5f, side * 0.82f), 0.2f, 18);
            turret.Block(new(-0.62f, 0.42f, side * 0.76f), new(0.66f, 0.4f, 0.12f), 0.02f);
            VehicleShape.DrawSmokeTubes(turret, new(-0.95f, 0.5f, side * 0.72f), side, 3, paint.Metal);
        }
        // Behind it a box that cools what is inside.
        turret.Block(new(-1.24f, 0.42f, 0), new(0.26f, 0.42f, 0.96f), 0.025f);
        turret.Paint = paint.Metal;
        for (var i = 0; i < 6; i++) turret.Box(new(-1.375f, 0.28f + i * 0.055f, 0), new(0.012f, 0.025f, 0.8f));

        // The radar that follows the target sits in front between the guns.
        turret.Paint = paint.Armour;
        turret.Beam(new(0.68f, 0.56f, 0), new(0.92f, 0.62f, 0), 0.24f, 0.24f);
        turret.Place = new Transform3D(new Basis(Vector3.Back, 0.12f), new(0.9f, 0.62f, 0));
        turret.Lathe([new(0, 0), new(0, 0.24f), new(0.06f, 0.33f), new(0.13f, 0.33f), new(0.13f, 0.3f)], 26);
        turret.Paint = paint.IsBurnt ? paint.Metal : paint.Armour.Lerp(new Color("8a8872"), 0.45f);
        turret.Lathe([new(0.12f, 0.31f), new(0.165f, 0.22f), new(0.18f, 0)], 26);
        turret.Place = Transform3D.Identity;
        turret.Paint = paint.Armour;

        // The commander has a hatch and a sight beside the mast of the other radar.
        VehicleShape.DrawHatch(turret, new(-0.12f, 0.8f, 0.28f), 0.24f, 6, paint);
        turret.Block(new(0.26f, 0.88f, -0.32f), new(0.3f, 0.2f, 0.26f), 0.02f);
        turret.Paint = paint.Glass;
        turret.Box(new(0.415f, 0.89f, -0.32f), new(0.012f, 0.11f, 0.18f));
        turret.Paint = paint.Armour;
        VehicleShape.DrawAerial(turret, new(-1.0f, 0.8f, -0.5f), 1.6f, paint);
        return turret.Build(VehiclePaint.Surface(isHigh: true));
    }

    /// <summary>The flat aerial on its mast. It turns about its foot.</summary>
    private static ArrayMesh Radar(VehiclePaint paint)
    {
        var radar = paint.Sketch();
        radar.Paint = paint.Metal;
        radar.Rod(new(0, -0.08f, 0), new(0, 0.2f, 0), 0.07f, 14);
        radar.Paint = paint.Armour;
        radar.Block(new(0, 0.24f, 0), new(0.2f, 0.12f, 0.3f), 0.02f);
        radar.Place = new Transform3D(new Basis(Vector3.Back, 0.16f), new(0.07f, 0.44f, 0));
        radar.Block(Vector3.Zero, new(0.09f, 0.36f, 1.25f), 0.025f);
        radar.Paint = paint.IsBurnt ? paint.Metal : paint.Armour.Lerp(new Color("8a8872"), 0.35f);
        radar.Block(new(0.05f, 0, 0), new(0.02f, 0.29f, 1.16f), 0.008f);
        radar.Paint = paint.Metal;
        foreach (var z in new[] { -0.4f, 0f, 0.4f }) radar.Box(new(-0.052f, 0, z), new(0.02f, 0.3f, 0.04f));
        return radar.Build(VehiclePaint.Surface(isHigh: true));
    }

    /// <summary>The housings of both guns, joined by the shaft on which they rise.</summary>
    private static ArrayMesh Guns(VehiclePaint paint)
    {
        var guns = paint.Sketch();
        guns.Paint = paint.Metal;
        guns.Rod(new(0, 0, -GunsAt), new(0, 0, GunsAt), 0.09f, 14);
        guns.Paint = paint.Armour;
        foreach (var side in new[] { -1, 1 })
        {
            guns.Place = new Transform3D(Basis.Identity, new(0, 0, side * GunsAt));
            guns.Solid([new(-0.55f, -0.15f), new(0.62f, -0.15f), new(0.78f, -0.07f), new(0.78f, 0.09f), new(0.6f, 0.17f), new(-0.45f, 0.17f), new(-0.55f, 0.08f)], 0.13f, 0.12f, 0.018f);
            guns.Paint = paint.Armour.Darkened(0.3f);
            foreach (var x in new[] { -0.4f, 0.1f, 0.5f }) guns.Rod(new(x, 0.05f, side * 0.125f), new(x, 0.05f, side * 0.142f), 0.022f, 6);
            guns.Paint = paint.Armour;
        }
        guns.Place = Transform3D.Identity;
        return guns.Build(VehiclePaint.Surface(isHigh: true));
    }

    private static ArrayMesh Tubes(VehiclePaint paint)
    {
        var tubes = paint.Sketch();
        foreach (var side in new[] { -1, 1 })
        {
            tubes.Place = new Transform3D(Basis.Identity, new(0, 0, side * GunsAt));
            tubes.Paint = paint.Armour.Darkened(0.12f);
            tubes.Lathe([new(0.7f, 0.075f), new(1.15f, 0.07f), new(1.2f, 0.05f), new(1.3f, 0.042f)], 14);
            tubes.Paint = paint.Metal;
            tubes.Lathe([new(1.3f, 0.042f), new(2.25f, 0.032f), new(2.26f, 0.06f), new(2.5f, 0.066f), new(2.55f, 0.06f), new(2.55f, 0.022f), new(2.4f, 0)], 14);
        }
        return tubes.Build(VehiclePaint.Surface(isHigh: true));
    }
}
