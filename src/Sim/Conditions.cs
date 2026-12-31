namespace Bounding.Sim;

public enum Daylight : byte
{
    Day,
    Dusk,
    Night,
}

public enum Weather : byte
{
    Clear,
    Rain,
    Fog,
    Snow,

    /// <summary>Only in the desert. Nobody sees far, not even through a thermal sight, and no drone flies.</summary>
    Sandstorm,
}

/// <summary>The time of day of a match and the weather it begins with.</summary>
/// <param name="IsChanging">Whether the weather changes while the match goes on. What it is like just now says <see cref="GameMap.Weather"/>.</param>
public readonly record struct Conditions(Daylight Daylight = Daylight.Day, Weather Weather = Weather.Clear, [field: IfMissing(false)] bool IsChanging = false)
{
    public bool IsKnown => Enum.IsDefined(Daylight) && Enum.IsDefined(Weather);

    /// <summary>How far the naked eye makes out a man in this light.</summary>
    internal float LightSight => Rules.Daylight[Daylight].Sight ?? float.PositiveInfinity;

    /// <summary>The same through a thermal sight.</summary>
    internal float ThermalSight => Rules.Daylight[Daylight].ThermalSight ?? float.PositiveInfinity;

    /// <summary>Multiplies the distance at which steps and engines are heard, leaving aside the weather.</summary>
    internal float Hearing => Rules.Daylight[Daylight].Hearing;

    /// <summary>
    /// The distance in metres at which a man can no longer be made out with the naked eye, given how far one sees through
    /// the air of the map. Without end on a clear day.
    /// </summary>
    public float ManSight(float airSight)
    {
        var veil = 1 / airSight + 1 / LightSight;
        return veil > 0 ? 1 / veil : float.PositiveInfinity;
    }

    private static ConditionRules Rules => Balance.Default.Conditions;
}
