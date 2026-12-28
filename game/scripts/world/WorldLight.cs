using Godot;

namespace Bounding.Game;

/// <summary>A low, soft sun, a pale sky and a little haze, or fog that takes away most of the light.</summary>
/// <param name="sight">In fog, how far one can see. Without end in clear air.</param>
public partial class WorldLight(float sight) : Node3D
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

    /// <summary>What fog leaves at the end of sight is a twentieth.</summary>
    private const float FogOverSight = 3;

    /// <summary>
    /// The player looks down from above the fog. He still has to see his men, so from there it only veils
    /// them, and thickens towards the horizon.
    /// </summary>
    private const float FogOverHeight = 0.26f;

    private static readonly Color FogColor = new("c9ccc8");

    private bool IsFoggy => !float.IsPositiveInfinity(sight);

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
        if (IsFoggy)
        {
            // No sun and hardly a shadow: the light comes from everywhere.
            _sun.LightColor = new Color("dfe4e6");
            _sun.LightEnergy = 0.75f;
            _sun.ShadowOpacity = 0.35f;
            (sky.SkyTopColor, sky.SkyHorizonColor, sky.GroundHorizonColor) = (new Color("b9bfc0"), FogColor, FogColor);
            _air.AmbientLightEnergy = 0.85f;
            _air.AdjustmentSaturation = 0.72f;
            _air.FogLightColor = FogColor;
            _air.FogSkyAffect = 1;
        }
        AddChild(new WorldEnvironment { Environment = _air });
    }

    /// <summary>Close up the shadows are sharp, from high above they reach as far as one can see.</summary>
    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var height = camera.GlobalPosition.Y;
        _sun.DirectionalShadowMaxDistance = Mathf.Max(Mathf.Clamp(height * 2.4f, 70, 240), height * 1.5f);
        // Seen from high above, the haze would cover the whole land.
        _air.FogDensity = IsFoggy ? Mathf.Min(FogOverSight / sight, FogOverHeight / Mathf.Max(height, 1)) : Haze * Mathf.Min(1, 130 / Mathf.Max(height, 1));
    }
}