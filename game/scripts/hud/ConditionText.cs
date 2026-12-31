using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Night and weather in a few words, with how far a man can see.</summary>
public static class ConditionText
{
    /// <summary>Beyond this the weather makes no difference worth a word.</summary>
    private const float Free = 1000;

    /// <summary>Null on a clear day, when there is nothing to say.</summary>
    public static string? Of(GameMap map)
    {
        var sight = map.Conditions.ManSight(map.Sight);
        if (sight > Free) return null;
        var metres = Mathf.RoundToInt(sight / 10) * 10;
        var light = map.Conditions.Daylight switch { Daylight.Night => "Nacht", Daylight.Dusk => "Dämmerung", _ => null };
        // A mission may have fog of its own.
        var air = NameOf(Named(map.Weather)) ?? (float.IsPositiveInfinity(map.Sight) ? null : "Nebel");
        return light is not null && air is not null
            ? Words.Of($"{Words.Of(light)}, {Words.Of(air)}: Sicht {metres} m")
            : Words.Of($"{Words.Of((light ?? air)!)}: Sicht {metres} m");
    }

    /// <summary>While it turns, the weather that gives way or comes is named, not the clear sky.</summary>
    private static Weather Named(WeatherState weather) =>
        weather.Main != Weather.Clear || weather.Share is 0 ? weather.Main : weather.Now != Weather.Clear ? weather.Now : weather.Next;

    /// <summary>What the player should know about the weather that is on its way, or null once it is there and named.</summary>
    public static string? Forecast(GameMap map) => !map.Weather.IsTurning || (Of(map) is not null && Named(map.Weather) == map.Weather.Next) ? null : map.Weather.Next switch
    {
        Weather.Rain => "Regen zieht auf",
        Weather.Fog => "Nebel zieht auf",
        Weather.Snow => "Schneefall zieht auf",
        Weather.Sandstorm => "Ein Sandsturm zieht auf",
        _ => "Es klart auf",
    };

    /// <summary>Null when it is clear.</summary>
    public static string? NameOf(Weather weather) => weather switch
    {
        Weather.Rain => "Regen",
        Weather.Snow => "Schnee",
        Weather.Fog => "Nebel",
        Weather.Sandstorm => "Sandsturm",
        _ => null,
    };
}
