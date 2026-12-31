namespace Bounding.Sim;

/// <summary>What has become of the map in one step: whole cells and houses, not what was done to them.</summary>
internal sealed record MapChanges((int Cell, GameMap.CellState State)[] Cells, (int House, float Damage, Opening[] Openings)[] Houses, WeatherState? Weather = null)
{
    public static MapChanges None { get; } = new([], []);
}

/// <summary>
/// A copy of the map for the view while the simulation changes the original on another thread. <see cref="Collect"/> belongs to
/// the thread of the simulation, <see cref="Apply"/> and <see cref="Copy"/> to that of the view.
/// </summary>
internal sealed class MapMirror
{
    private readonly GameMap _original;
    private readonly HashSet<int> _changed = [];
    private readonly List<(float Damage, Opening[] Openings)> _houses;
    private WeatherState _weather;

    public MapMirror(GameMap original)
    {
        _original = original;
        Copy = original.Copy();
        _weather = original.Weather;
        _houses = [.. original.Buildings.Select(house => (house.Damage, house.Openings))];
        original.Changed += (x, z) => _changed.Add(original.Index(x, z));
    }

    public GameMap Copy { get; }

    /// <summary>What has changed since the last call.</summary>
    public MapChanges Collect()
    {
        List<(int, float, Opening[])>? houses = null;
        for (var i = 0; i < _houses.Count; i++)
        {
            var house = _original.Buildings[i];
            if (house.Damage == _houses[i].Damage && house.Openings == _houses[i].Openings) continue;
            _houses[i] = (house.Damage, house.Openings);
            (houses ??= []).Add((i, house.Damage, house.Openings));
        }
        WeatherState? weather = _original.Weather == _weather ? null : _weather = _original.Weather;
        if (_changed.Count == 0 && houses is null && weather is null) return MapChanges.None;
        var changes = new MapChanges([.. _changed.Select(cell => (cell, _original.Read(cell)))], [.. houses ?? []], weather);
        _changed.Clear();
        return changes;
    }

    public void Apply(MapChanges changes)
    {
        if (changes.Weather is { } weather) Copy.Weather = weather;
        foreach (var (number, damage, openings) in changes.Houses)
            (Copy.Buildings[number].Damage, Copy.Buildings[number].Openings) = (damage, openings);
        foreach (var (cell, state) in changes.Cells) Copy.Write(cell, state);
    }
}
