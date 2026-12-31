using System.Text.Json.Serialization;

namespace Bounding.Sim;

/// <summary>
/// The weather at one moment. As long as Next is the same as Now it stays. Once another one is known to come, both differ,
/// and Share says how far it has turned: 0 while it is only in sight, up to 1.
/// </summary>
public readonly record struct WeatherState(Weather Now, Weather Next, float Share = 0)
{
    public WeatherState(Weather steady) : this(steady, steady)
    {
    }

    public bool IsKnown => Enum.IsDefined(Now) && Enum.IsDefined(Next) && Share is >= 0 and <= 1;

    /// <summary>True from when the next weather is in sight until it is there.</summary>
    public bool IsTurning => Next != Now;

    /// <summary>The weather there is more of.</summary>
    public Weather Main => Share < 0.5f ? Now : Next;

    /// <summary>How much there is of one kind of weather, from 0 to 1.</summary>
    public float Of(Weather weather) => (Now == weather ? 1 - Share : 0) + (Next == weather ? Share : 0);

    /// <summary>How far one sees through the air. While it turns the veil grows evenly, not the distance. Endless in clear air, which JSON cannot write.</summary>
    [JsonIgnore]
    public float Sight
    {
        get
        {
            var veil = float.Lerp(1 / SightIn(Now), 1 / SightIn(Next), Share);
            return veil > 0 ? 1 / veil : float.PositiveInfinity;
        }
    }

    /// <summary>Multiplies the distance at which steps and engines are heard.</summary>
    internal float Hearing => float.Lerp(Rules[Now].Hearing, Rules[Next].Hearing, Share);

    /// <summary>Multiplies the error with which a man places a shot he hears.</summary>
    internal float ShotError => float.Lerp(Rules[Now].ShotError, Rules[Next].ShotError, Share);

    /// <summary>True when the wind is too strong and the air too thick for drones.</summary>
    internal bool GroundsDrones => Rules[Main].GroundsDrones;

    private static float SightIn(Weather weather) => Rules[weather].Sight ?? float.PositiveInfinity;

    private static Dictionary<Weather, WeatherValues> Rules => Balance.Default.Conditions.Weather;
}

/// <summary>Lets the weather change during a match, if it was set up that way. It is the same for both sides, and both see it come.</summary>
internal sealed class WeatherCourse(GameMap map, uint seed)
{
    private static readonly WeatherCourseValues Rules = Balance.Default.Conditions.Course;

    private readonly RandomStream _random = new(seed, 0x5E47);
    private int _turnAt;

    public void Update(int tick)
    {
        if (!map.Conditions.IsChanging) return;
        if (_turnAt == 0) _turnAt = tick + World.Ticks(Between(Rules.FirstAfter));
        var state = map.Weather;
        var seconds = (tick - _turnAt) * Simulation.TickSeconds;
        if (!state.IsTurning)
        {
            if (seconds >= -Rules.ForecastSeconds) map.Weather = new(state.Now, After(state.Now));
            return;
        }
        // Once a second is often enough, and whoever follows it has less to do.
        if (seconds < 0 || tick % Simulation.TicksPerSecond != 0) return;
        if (seconds < Rules.TurnSeconds)
        {
            map.Weather = state with { Share = seconds / Rules.TurnSeconds };
            return;
        }
        map.Weather = new(state.Next);
        _turnAt = tick + World.Ticks(Between(state.Next == Weather.Clear ? Rules.ClearSeconds : Rules.BadSeconds));
    }

    /// <summary>What comes next. Bad weather mostly clears up, and never turns into the same again.</summary>
    private Weather After(Weather now)
    {
        if (now != Weather.Clear && _random.Next() < Rules.ClearsUp) return Weather.Clear;
        var possible = map.Scenery switch
        {
            Scenery.Desert => [Weather.Sandstorm],
            // Where snow lies it does not rain, and in summer it does not snow.
            _ when map.HasSnow => [Weather.Snow, Weather.Fog],
            _ => new[] { Weather.Rain, Weather.Fog },
        };
        var others = possible.Where(weather => weather != now).ToArray();
        return others.Length == 0 ? Weather.Clear : others[(int)(_random.Next() * others.Length)];
    }

    private float Between(float[] range) => float.Lerp(range[0], range[1], _random.Next());
}
