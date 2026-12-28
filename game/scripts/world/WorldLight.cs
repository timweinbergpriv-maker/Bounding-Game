using Godot;

namespace Bounding.Game;

/// <summary>A low, soft sun, a pale sky and a little haze.</summary>
public partial class WorldLight : Node3D
{
    private readonly DirectionalLight3D _sun = new()
    {
        RotationDegrees = new Vector3(-36, -148, 0),
        LightColor = new Color("ffe6c4"),
        LightEnergy = 2.1f,
        ShadowEnabled = true,
        ShadowBlur = 1.3f,
        DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
    };

    private const float Haze = 0.0007f;

    private Environment _air = null!;

    public override void _Ready()
    {
        AddChild(_sun);
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("8fa6b8"),
            SkyHorizonColor = new Color("dcd8cb"),
            GroundHorizonColor = new Color("dcd8cb"),
            GroundBottomColor = new Color("8c8266"),
        };
        _air = new Environment
        {
            BackgroundMode = Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.7f,
            TonemapMode = Environment.ToneMapper.Agx,
            TonemapExposure = 1.05f,
            AdjustmentEnabled = true,
            AdjustmentContrast = 1.12f,
            AdjustmentSaturation = 0.94f,
            SsaoEnabled = true,
            SsaoRadius = 0.9f,
            SsaoIntensity = 2.2f,
            FogEnabled = true,
            FogLightColor = new Color("d9d3c2"),
            FogDensity = Haze,
            FogSkyAffect = 0,
        };
        AddChild(new WorldEnvironment { Environment = _air });
    }

    /// <summary>Close up the shadows are sharp, from high above they reach as far as one can see.</summary>
    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var height = camera.GlobalPosition.Y;
        _sun.DirectionalShadowMaxDistance = Mathf.Max(Mathf.Clamp(height * 2.4f, 70, 240), height * 1.5f);
        // Seen from high above, the haze would cover the whole land.
        _air.FogDensity = Haze * Mathf.Min(1, 130 / Mathf.Max(height, 1));
    }
}