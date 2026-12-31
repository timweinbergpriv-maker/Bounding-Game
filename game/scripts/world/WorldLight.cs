using Bounding.Sim;
using Godot;
using Environment = Godot.Environment;

namespace Bounding.Game;

/// <summary>
/// The light of the time of day and the weather: a low, soft sun in clear air, dusk, moonlight, or an even grey under clouds.
/// Fog, snow and sand in the air veil what is far away. When the weather turns, one passes slowly into the other.
/// </summary>
public partial class WorldLight(GameMap map) : Node3D
{
    /// <summary>What one kind of light looks like. The veil is the colour of the air, brightness that of smoke and dust.</summary>
    private sealed record Look(
        string Sun, float SunEnergy, float ShadowOpacity, string SkyTop, string Horizon, string Veil, float Ambient, float Saturation, float Exposure, float Brightness, float Contrast);

    /// <summary>One kind of weather at this time of day: its light, how much of it is dust, and how far one sees.</summary>
    private readonly record struct Sky(Look Look, bool IsVeiled, float Dust, float Thickness, float Sight);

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

    /// <summary>The light changes in so many steps while the weather turns. The sky is worked out anew for each.</summary>
    private const float Steps = 50;

    /// <summary>A mission may have fog of its own, whatever the weather.</summary>
    private readonly float _ownSight = map.Weather.Sight > map.Sight ? map.Sight : float.PositiveInfinity;
    private readonly ProceduralSkyMaterial _sky = new();
    private Environment _air = null!;
    private WeatherState _shown;
    private Sky _now;
    private Sky _next;
    private float _share;

    public override void _Ready()
    {
        var daylight = map.Conditions.Daylight;
        // Low in the evening, high for the moon, so that its shadows stay short.
        _sun.RotationDegrees = new Vector3(daylight switch { Daylight.Dusk => -14, Daylight.Night => -48, _ => -36 }, -148, 0);
        AddChild(_sun);
        _air = new Environment
        {
            BackgroundMode = Environment.BGMode.Sky,
            Sky = new Godot.Sky { SkyMaterial = _sky },
            AmbientLightSource = Environment.AmbientSource.Sky,
            TonemapMode = Environment.ToneMapper.Agx,
            AdjustmentEnabled = true,
            AdjustmentContrast = 1.04f,
            SsaoEnabled = true,
            SsaoRadius = 0.9f,
            SsaoIntensity = CornerShade,
            FogEnabled = true,
            FogDensity = Haze,
        };
        Show(map.Weather);
        AddChild(new WorldEnvironment { Environment = _air });
    }

    private Sky SkyIn(Weather weather)
    {
        var sight = Mathf.Min(_ownSight, new WeatherState(weather).Sight);
        var isVeiled = !float.IsPositiveInfinity(sight);
        var look = (map.Conditions.Daylight, isVeiled) switch
        {
            (Daylight.Night, false) => ClearNight,
            (Daylight.Night, true) => OvercastNight,
            (Daylight.Dusk, false) => ClearDusk,
            (Daylight.Dusk, true) => OvercastDusk,
            (_, true) => Overcast,
            _ => ClearDay,
        };
        // Over the desert the wind carries dust, and fog there is nothing but dust.
        var dust = weather == Weather.Sandstorm ? 0.92f : map.Scenery != Scenery.Desert || map.Conditions.Daylight == Daylight.Night ? 0 : isVeiled ? 0.75f : 0.35f;
        // Rain and snow hide less than fog.
        return new Sky(look, isVeiled, dust, weather switch { Weather.Rain => 0.2f, Weather.Snow => 0.22f, Weather.Sandstorm => 0.85f, _ => 0.7f }, sight);
    }

    /// <summary>Sets the light to the weather, somewhere between two kinds of it while it turns.</summary>
    private void Show(WeatherState weather)
    {
        (_shown, _now, _next, _share) = (weather, SkyIn(weather.Now), SkyIn(weather.Next), Mathf.Round(weather.Share * Steps) / Steps);
        var (daylight, from, to) = (map.Conditions.Daylight, _now.Look, _next.Look);
        var brightness = Between(from.Brightness, to.Brightness);
        WorldMaterials.SetWeather(map.Scenery == Scenery.Winter ? 1 : weather.Of(Weather.Snow), weather.Of(Weather.Rain), brightness);
        _sun.LightColor = Mixed(from.Sun, to.Sun);
        _sun.LightEnergy = Between(from.SunEnergy, to.SunEnergy);
        _sun.ShadowOpacity = Between(from.ShadowOpacity, to.ShadowOpacity);
        WorldMaterials.SetSun(_sun.Basis.Z, _sun.ShadowOpacity * 0.85f);
        // In a storm so much of it flies that it would shine in the dark.
        var isStorm = weather.Of(Weather.Sandstorm);
        var sand = Dust.Darkened(isStorm * daylight switch { Daylight.Night => 0.82f, Daylight.Dusk => 0.45f, _ => 0.06f });
        var dust = Between(_now.Dust, _next.Dust);
        var horizon = Mixed(from.Horizon, to.Horizon).Lerp(sand, dust);
        _sky.SkyTopColor = Mixed(from.SkyTop, to.SkyTop).Lerp(sand, isStorm * 0.8f);
        _sky.SkyHorizonColor = _sky.GroundHorizonColor = horizon;
        _sky.GroundBottomColor = daylight == Daylight.Day ? new Color("8c8266") : horizon.Darkened(0.4f);
        _air.AmbientLightEnergy = Between(from.Ambient, to.Ambient);
        _air.TonemapExposure = Between(from.Exposure, to.Exposure);
        _air.TonemapAgxContrast = Between(from.Contrast, to.Contrast);
        _air.AdjustmentSaturation = Between(from.Saturation, to.Saturation);
        _air.FogLightColor = Mixed(from.Veil, to.Veil).Lerp(sand, dust);
        _air.FogSkyAffect = Between(_now.IsVeiled ? 1 : 0, _next.IsVeiled ? 1 : 0);
    }

    private float Between(float now, float next) => Mathf.Lerp(now, next, _share);

    private Color Mixed(string now, string next) => new Color(now).Lerp(new Color(next), _share);

    /// <summary>Seen from high above, the haze would cover the whole land.</summary>
    private static float DensityOf(Sky sky, float height) => sky.IsVeiled
        ? sky.Thickness * Mathf.Min(FogOverSight / sky.Sight, FogOverHeight / Mathf.Max(height, 1)) : Haze * Mathf.Min(1, 130 / Mathf.Max(height, 1));

    /// <summary>Close up the shadows are sharp, from high above they reach as far as one can see.</summary>
    public override void _Process(double delta)
    {
        if (map.Weather != _shown) Show(map.Weather);
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var height = camera.GlobalPosition.Y;
        _sun.DirectionalShadowMaxDistance = Mathf.Max(Mathf.Clamp(height * 2.4f, 70, 240), height * 1.5f);
        _air.SsaoIntensity = CornerShade * (1 - Mathf.SmoothStep(ShadeFadesFrom, ShadeFadesUntil, height));
        _air.SsaoEnabled = height < ShadeFadesUntil && GameSettings.CornerShade.Pick(true, false);
        _air.FogDensity = Between(DensityOf(_now, height), DensityOf(_next, height));
    }
}