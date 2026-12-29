using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Night and weather in a few words, with how far a man can see.</summary>
public static class ConditionText
{
    /// <summary>Null on a clear day, when there is nothing to say.</summary>
    public static string? Of(GameMap map)
    {
        var sight = map.Conditions.ManSight(map.Sight);
        if (float.IsPositiveInfinity(sight)) return null;
        var metres = Mathf.RoundToInt(sight / 10) * 10;
        var light = map.Conditions.Daylight switch { Daylight.Night => "Nacht", Daylight.Dusk => "Dämmerung", _ => null };
        // A mission may have fog of its own.
        var air = map.Conditions.Weather switch { Weather.Rain => "Regen", Weather.Snow => "Schnee", Weather.Fog => "Nebel", _ => float.IsPositiveInfinity(map.Sight) ? null : "Nebel" };
        return light is not null && air is not null
            ? Words.Of($"{Words.Of(light)}, {Words.Of(air)}: Sicht {metres} m")
            : Words.Of($"{Words.Of((light ?? air)!)}: Sicht {metres} m");
    }
}
