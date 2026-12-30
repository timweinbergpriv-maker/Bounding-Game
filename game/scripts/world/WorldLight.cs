using Bounding.Sim;
using Godot;
using Environment = Godot.Environment;

namespace Bounding.Game;

/// <summary>
/// The light of the time of day and the weather: a low, soft sun in clear air, dusk, moonlight, or an even grey under clouds.
/// Fog and snow in the air veil what is far away.
/// </summary>
public partial class WorldLight(GameMap map) : Node3D
{
    /// <summary>What one kind of light looks like. The veil is the colour of the air, brightness that of smoke and dust.</summary>
    private sealed record Look(
        string Sun, float SunEnergy, float ShadowOpacity, string SkyTop, string Horizon, string Veil, float Ambient, float Saturation, float Exposure, float Brightness, float Contrast);

    private static readonly Look ClearDay = new("ffe2bd", 2.7f, 1, "6f8fb0", "b9c2c8", "c2c6c4", 0.5f, 1.05f, 0.95f, 1, 1.5f);

    /// <summary>No sun and hardly a shadow: the light comes from everywhere.</summary>
    private static readonly Look Overcast = new("dfe6ec", 1.0f, 0.5f, "a9b3ba", "bcc3c6", "b9c1c4", 0.8f, 0.92f, 1.1f, 0.9f, 1.45f);

    private static readonly Look ClearDusk = new("ffb78a", 1.1f, 0.85f, "56647e", "b89a86", "8f8480", 1.5f, 0.88f, 1.7f, 0.3f, 1.35f);
    private static readonly Look OvercastDusk = new("b9b4c4", 0.35f, 0.3f, "5c6478", "7d7f8a", "7d7f8a", 1.5f, 0.8f, 1.7f, 0.28f, 1.35f);
    private static readonly Look ClearNight = new("a9bfe6", 0.95f, 0.8f, "1c2740", "3c4b69", "27324a", 1.25f, 0.6f, 1.6f, 0.09f, 1.3f);
    private static readonly Look OvercastNight = new("9badcb", 0.8f, 0.4f, "222b3b", "38445a", "2a3344", 1.4f, 0.5f, 1.6f, 0.08f, 1.3f);

    private const float Haze = 0.0004f;

    /// <summary>How dark corners are. From so many metres above the ground nobody can see it any more, and it takes the graphics card a sixth of its time.</summary>
    private const float CornerShade = 3.4f;
    private const float ShadeFadesFrom = 50;
    private const float ShadeFadesUntil = 78;

    /// <summary>What the air leaves at the end of sight is a twentieth.</summary>
    private const float FogOverSight = 3;

    /// <summary>
    /// The player looks down from above the fog. He still has to see his men, so from there it only veils
    /// them, and thickens towards the horizon.
    /// </summary>
    private const float FogOverHeight = 0.26f;

    private readonly DirectionalLight3D _sun = new()
    {
        ShadowEnabled = true,
        ShadowBlur = 0.6f,
        DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
    };

    private static readonly Color Dust = new("cdb189");

    private readonly float _sight = map.Sight;
    private Environment _air = null!;

    private bool IsVeiled => !float.IsPositiveInfinity(_sight);

    /// <summary>How thick the air looks from above. Rain and snow hide less than fog.</summary>
    private float Thickness => map.Conditions.Weather switch { Weather.Rain => 0.2f, Weather.Snow => 0.22f, _ => 0.7f };

    public override void _Ready()
    {
        var (daylight, weather) = map.Conditions;
        var look = (daylight, IsVeiled) switch
        {
            (Daylight.Night, false) => ClearNight,
            (Daylight.Night, true) => OvercastNight,
            (Daylight.Dusk, false) => ClearDusk,
            (Daylight.Dusk, true) => OvercastDusk,
            (_, true) => Overcast,
            _ => ClearDay,
        };
        WorldMaterials.SetWeather(weather == Weather.Snow || map.Scenery == Scenery.Winter ? 1 : 0, weather == Weather.Rain ? 1 : 0, look.Brightness);
        // Low in the evening, high for the moon, so that its shadows stay short.
        _sun.RotationDegrees = new Vector3(daylight switch { Daylight.Dusk => -14, Daylight.Night => -48, _ => -36 }, -148, 0);
        _sun.LightColor = new Color(look.Sun);
        _sun.LightEnergy = look.SunEnergy;
        _sun.ShadowOpacity = look.ShadowOpacity;
        AddChild(_sun);
        WorldMaterials.SetSun(_sun.Basis.Z, look.ShadowOpacity * 0.85f);
        // Over the desert the wind carries dust, and fog there is nothing but dust.
        var dust = map.Scenery != Scenery.Desert || daylight == Daylight.Night ? 0 : IsVeiled ? 0.75f : 0.35f;
        var horizon = new Color(look.Horizon).Lerp(Dust, dust);
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(look.SkyTop),
            SkyHorizonColor = horizon,
            GroundHorizonColor = horizon,
            GroundBottomColor = daylight == Daylight.Day ? new Color("8c8266") : horizon.Darkened(0.4f),
        };
        _air = new Environment
        {
            BackgroundMode = Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Environment.AmbientSource.Sky,
            AmbientLightEnergy = look.Ambient,
            TonemapMode = Environment.ToneMapper.Agx,
            TonemapExposure = look.Exposure,
            TonemapAgxContrast = look.Contrast,
            AdjustmentEnabled = true,
            AdjustmentContrast = 1.04f,
            AdjustmentSaturation = look.Saturation,
            SsaoEnabled = true,
            SsaoRadius = 0.9f,
            SsaoIntensity = CornerShade,
            FogEnabled = true,
            FogLightColor = new Color(look.Veil).Lerp(Dust, dust),
            FogDensity = Haze,
            FogSkyAffect = IsVeiled ? 1 : 0,
        };
        AddChild(new WorldEnvironment { Environment = _air });
    }

    /// <summary>Close up the shadows are sharp, from high above they reach as far as one can see.</summary>
    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var height = camera.GlobalPosition.Y;
        _sun.DirectionalShadowMaxDistance = Mathf.Max(Mathf.Clamp(height * 2.4f, 70, 240), height * 1.5f);
        _air.SsaoIntensity = CornerShade * (1 - Mathf.SmoothStep(ShadeFadesFrom, ShadeFadesUntil, height));
        _air.SsaoEnabled = height < ShadeFadesUntil;
        // Seen from high above, the haze would cover the whole land.
        _air.FogDensity = IsVeiled ? Thickness * Mathf.Min(FogOverSight / _sight, FogOverHeight / Mathf.Max(height, 1)) : Haze * Mathf.Min(1, 130 / Mathf.Max(height, 1));
    }
}