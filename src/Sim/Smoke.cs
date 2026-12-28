using System.Numerics;

namespace Bounding.Sim;

/// <summary>Smoke clouds on the battlefield. They hide, but stop no bullet.</summary>
internal sealed class Smoke(World world)
{
    /// <summary>Share of the view that is lost per metre of dense smoke.</summary>
    private const float Density = 0.6f;

    private static readonly SmokeValues Rules = Balance.Default.Smoke;

    private readonly List<(Vector3 Centre, int Tick)> _clouds = [];

    public IEnumerable<SmokeState> Clouds =>
        _clouds.Select(cloud => new SmokeState(cloud.Centre, Radius(cloud.Tick), Strength(cloud.Tick)));

    public void Add(Vector2 place) =>
        _clouds.Add((new Vector3(place.X, world.Map.HeightAt(place) + 1, place.Y), world.Tick));

    public void Update() => _clouds.RemoveAll(cloud => Age(cloud.Tick) > Rules.Seconds);

    /// <summary>1 when no smoke is in the way, close to 0 through a dense cloud.</summary>
    public float Visibility(Vector3 from, Vector3 to)
    {
        var visibility = 1f;
        var way = to - from;
        var length = way.Length();
        if (length < 0.01f) return 1;
        foreach (var (centre, tick) in _clouds)
        {
            var middle = Vector3.Dot(centre - from, way) / length;
            var radius = Radius(tick);
            var half = radius * radius - Vector3.DistanceSquared(centre, from + way / length * middle);
            if (half <= 0) continue;
            half = MathF.Sqrt(half);
            var inside = Math.Clamp(middle + half, 0, length) - Math.Clamp(middle - half, 0, length);
            visibility *= MathF.Pow(1 - Density * Strength(tick), inside);
        }
        return visibility;
    }

    private float Age(int tick) => (world.Tick - tick) * Simulation.TickSeconds;
    private float Radius(int tick) => Rules.Radius * MathF.Min(1, 0.2f + Age(tick) / Rules.GrowSeconds);
    private float Strength(int tick) => Math.Clamp((Rules.Seconds - Age(tick)) / 10, 0, 1);
}
