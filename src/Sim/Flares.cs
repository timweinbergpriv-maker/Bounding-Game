using System.Numerics;

namespace Bounding.Sim;

/// <summary>Flares in the air. Whoever is in their light is seen as if it were not dark, by both sides.</summary>
internal sealed class Flares(World world)
{
    /// <summary>It flares up quickly and dies down slowly.</summary>
    private const float RiseSeconds = 1.5f;
    private const float FadeSeconds = 8;

    private static readonly FlareValues Rules = Balance.Default.Artillery.Flare;

    private readonly List<(Vector2 Place, int Tick)> _burning = [];

    public FlareState[] States => [.. _burning.Select(flare => new FlareState(PositionOf(flare.Place, flare.Tick), Strength(flare.Tick)))];

    public void Add(Vector2 place) => _burning.Add((place, world.Tick));

    public void Update() => _burning.RemoveAll(flare => Age(flare.Tick) >= Rules.Seconds);

    /// <summary>The share of the darkness that is left at a place: 1 where no flare reaches.</summary>
    public float DarknessAt(Vector2 place)
    {
        var light = 0f;
        foreach (var (middle, tick) in _burning)
        {
            var distance = Vector2.Distance(middle, place);
            if (distance >= Rules.Radius) continue;
            light = MathF.Max(light, Strength(tick) * MathF.Min(1, (Rules.Radius - distance) / (Rules.Radius - Rules.BrightRadius)));
        }
        return 1 - light * (1 - Rules.DarknessLeft);
    }

    private Vector3 PositionOf(Vector2 place, int tick) =>
        new(place.X, world.Map.HeightAt(place) + float.Lerp(Rules.Height, Rules.LowestHeight, Age(tick) / Rules.Seconds), place.Y);

    private float Age(int tick) => (world.Tick - tick) * Simulation.TickSeconds;

    private float Strength(int tick) => Math.Clamp(MathF.Min(Age(tick) / RiseSeconds, (Rules.Seconds - Age(tick)) / FadeSeconds), 0, 1);
}
