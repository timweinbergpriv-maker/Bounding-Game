using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The flares of the artillery: glaring points that sink on their parachutes and light up the ground below.</summary>
public partial class FlareLights(IGameSession session) : Node3D
{
    /// <summary>One call brings three, and both sides may have theirs in the air.</summary>
    private const int Most = 6;
    private const float Energy = 11;
    private const float GlareSize = 9;

    private static readonly Color Light = new("fff0d2");

    private readonly OmniLight3D[] _lights = new OmniLight3D[Most];
    private readonly MeshInstance3D[] _glares = new MeshInstance3D[Most];
    private float _time;

    public override void _Ready()
    {
        var reach = Balance.Default.Artillery.Flare;
        // Round and soft at the edge, seen from every side.
        var glow = new GradientTexture2D
        {
            Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
            Gradient = new Gradient { Offsets = [0, 0.12f, 0.35f, 1], Colors = [Colors.White, Colors.White, new Color(0.28f, 0.24f, 0.18f), Colors.Black] },
        };
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            BillboardKeepScale = true, AlbedoTexture = glow, AlbedoColor = Light, DisableFog = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        var quad = new QuadMesh { Size = Vector2.One * GlareSize, Material = material };
        for (var i = 0; i < Most; i++)
        {
            _lights[i] = new OmniLight3D { LightColor = Light, OmniRange = reach.Radius + reach.Height * 0.4f, OmniAttenuation = 1, LightSpecular = 0.3f, Visible = false };
            _glares[i] = new MeshInstance3D { Mesh = quad, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
            AddChild(_lights[i]);
            AddChild(_glares[i]);
        }
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        var flares = session.Current.Flares;
        for (var i = 0; i < Most; i++)
        {
            var isBurning = i < flares.Length;
            _lights[i].Visible = _glares[i].Visible = isBurning;
            if (!isBurning) continue;
            var flare = flares[i];
            // It swings below its parachute and burns unsteadily.
            var swing = new Vector3(MathF.Sin(_time * 1.1f + i * 2), 0, MathF.Cos(_time * 0.9f + i * 3)) * 1.2f;
            var flicker = 1 + 0.05f * MathF.Sin(_time * 23 + i) + 0.04f * MathF.Sin(_time * 37 + i * 5);
            var place = new Vector3(flare.Position.X, flare.Position.Y, flare.Position.Z) + swing;
            _lights[i].Position = _glares[i].Position = place;
            _lights[i].LightEnergy = Energy * flare.Strength * flicker;
            _glares[i].Scale = Vector3.One * MathF.Max(0.05f, flare.Strength * flicker);
        }
    }
}
