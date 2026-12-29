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
}

/// <summary>The time of day and the weather of a match. They stay the same from beginning to end.</summary>
public readonly record struct Conditions(Daylight Daylight = Daylight.Day, Weather Weather = Weather.Clear)
{
    public bool IsKnown => Enum.IsDefined(Daylight) && Enum.IsDefined(Weather);

    /// <summary>How far one can see through the air, whatever the light.</summary>
    internal float AirSight => Rules.Weather[Weather].Sight ?? float.PositiveInfinity;

    /// <summary>How far the naked eye makes out a man in this light.</summary>
    internal float LightSight => Rules.Daylight[Daylight].Sight ?? float.PositiveInfinity;

    /// <summary>The same through a thermal sight.</summary>
    internal float ThermalSight => Rules.Daylight[Daylight].ThermalSight ?? float.PositiveInfinity;

    /// <summary>Multiplies the distance at which steps and engines are heard.</summary>
    internal float Hearing => Rules.Daylight[Daylight].Hearing * Rules.Weather[Weather].Hearing;

    /// <summary>Multiplies the error with which a man places a shot he hears.</summary>
    internal float ShotError => Rules.Weather[Weather].ShotError;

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
