using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>What a vehicle leaves in the air: dust behind its wheels, smoke when it is hit, and flames when it burns.</summary>
public partial class VehicleSmoke : Node3D
{
    private const int Most = 240;

    private static readonly Color Dust = new("c2a47a");
    private static readonly Color Thin = new("8b8579");
    private static readonly Color Flame = new(1.75f, 1.05f, 0.42f);
    private static readonly Color Flash = new(2.2f, 1.75f, 1.05f);
    private static readonly Color Black = new("26221e");
    private static readonly Vector3 Wind = new(0.55f, 0.12f, 0.2f);

    private readonly List<Puff> _puffs = [];
    private readonly OmniLight3D _light = new() { LightColor = new Color("ffc88a"), OmniRange = 14, Visible = false };
    private float _glow;
    private MultiMesh _smoke = null!;

    private sealed record Puff(Vector3 Place, Vector3 Way, float Size, float Life, Color Color, float Strength, bool IsFlame)
    {
        public float Age { get; set; }
    }

    public override void _Ready()
    {
        // What is in the air stays where it is when the vehicle drives on.
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;
        var smoke = WorldMaterials.Smoke();
        smoke.SetShaderParameter("fade_metres", 0.5f);
        AddChild(_light);
        _smoke = AddMany(new QuadMesh { Size = Vector2.One, Material = smoke });
    }

    public void RaiseDust(Vector3 place, float speed)
    {
        var strength = Mathf.Clamp(speed / 12, 0, 1);
        Add(new Puff(place + Some(0.2f), Vector3.Up * 0.5f + Some(0.4f), 1.5f + strength, 1.8f + strength, Dust, 0.2f + 0.4f * strength, false));
    }

    /// <summary>One puff of smoke, from the thin grey of a hit engine at 0 to the black of a burning wreck at 1.</summary>
    public void Smoke(Vector3 place, float heaviness) =>
        Add(new Puff(place + Some(0.25f), Vector3.Up * (1.1f + heaviness) + Some(0.25f), 0.9f + 1.1f * heaviness, 2.6f + 2.4f * heaviness, Thin.Lerp(Black, heaviness), 0.4f + 0.4f * heaviness, false));

    public void Burn(Vector3 place)
    {
        for (var i = 0; i < 3; i++)
            Add(new Puff(place + Some(0.45f), Vector3.Up * (float)GD.RandRange(1.3f, 2.6f) + Some(0.3f), (float)GD.RandRange(0.35f, 0.8f), (float)GD.RandRange(0.35f, 0.7f), Flame, 0.9f, true));
    }

    /// <summary>What a large gun blows out in front of it, and the dust it lifts from the ground below.</summary>
    public void Blow(Vector3 muzzle, Vector3 ahead)
    {
        for (var i = 0; i < 7; i++)
            Add(new Puff(muzzle + ahead * i * 0.32f, ahead * 5 + Some(1.2f), 2f - i * 0.17f, 0.17f, Flash, 1, true));
        for (var i = 0; i < 9; i++)
            Add(new Puff(muzzle + ahead * i * 0.4f, ahead * (float)GD.RandRange(0.6f, 2.4f) + Some(0.9f), 1.7f, (float)GD.RandRange(1.4f, 2.8f), Thin.Lightened(0.35f), 0.7f, false));
        for (var i = 0; i < 10; i++)
            Add(new Puff(muzzle with { Y = muzzle.Y - 1.5f } + ahead * i * 0.35f, ahead * 0.7f + Some(1.6f), 2.2f, (float)GD.RandRange(1.6f, 3f), Dust, 0.65f, false));
        _light.Position = muzzle + ahead;
        _glow = 1;
    }

    public override void _Process(double delta)
    {
        _glow = Mathf.Max(0, _glow - (float)delta * 9);
        (_light.Visible, _light.LightEnergy) = (_glow > 0, _glow * 7);
        var smoke = 0;
        foreach (var puff in _puffs)
        {
            puff.Age += (float)delta;
            var share = puff.Age / puff.Life;
            if (share >= 1) continue;
            var place = puff.Place + puff.Way * puff.Age + (puff.IsFlame ? Vector3.Zero : Wind * puff.Age);
            if (puff.IsFlame)
            {
                var size = puff.Size * Mathf.Sin(Mathf.Pi * Mathf.Sqrt(share));
                _smoke.SetInstanceTransform(smoke, new Transform3D(Basis.FromScale(Vector3.One * size * 1.5f), place));
                _smoke.SetInstanceColor(smoke++, new Color(puff.Color.Lerp(new Color(1.2f, 0.4f, 0.12f), share), puff.Strength));
                continue;
            }
            _smoke.SetInstanceTransform(smoke, new Transform3D(Basis.FromScale(Vector3.One * puff.Size * (0.6f + 1.6f * Mathf.Sqrt(share))), place));
            _smoke.SetInstanceColor(smoke++, new Color(puff.Color.Lerp(Thin, puff.Color == Dust ? 0 : share * 0.5f), puff.Strength * Mathf.Min(1, puff.Age * 12) * Mathf.Pow(1 - share, 1.4f)));
        }
        _puffs.RemoveAll(puff => puff.Age >= puff.Life);
        _smoke.VisibleInstanceCount = smoke;
    }

    private void Add(Puff puff)
    {
        if (_puffs.Count < Most) _puffs.Add(puff);
    }

    private static Vector3 Some(float most) => new((float)GD.RandRange(-most, most), (float)GD.RandRange(-most, most) * 0.5f, (float)GD.RandRange(-most, most));

    private MultiMesh AddMany(Mesh mesh)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = Most, VisibleInstanceCount = 0 };
        // Without a box of its own it would vanish as soon as the vehicle has left the place where it started.
        AddChild(new MultiMeshInstance3D { Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(Vector3.One * -2000, Vector3.One * 4000) });
        return many;
    }
}