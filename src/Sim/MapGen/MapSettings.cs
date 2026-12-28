using System.Globalization;

namespace Bounding.Sim;

/// <summary>Length of a side in metres.</summary>
public enum MapSize
{
    Small = 200,
    Medium = 400,
    Large = 600,
    Huge = 800,
}

public enum Settlement : byte
{
    /// <summary>Scattered farmsteads only.</summary>
    Farms,
    Village,
    Villages,
    Town,
}

public enum Waters : byte
{
    None,

    /// <summary>Narrow and shallow, can be waded everywhere.</summary>
    Stream,

    /// <summary>Too deep to cross except on bridges and at fords.</summary>
    River,
}

public enum Relief : byte
{
    Flat,
    Hilly,
    Steep,
}

public enum Amount : byte
{
    Little,
    Medium,
    Much,
}

/// <summary>
/// Everything a generated map depends on. The same settings give the same map on every computer,
/// so a match only has to pass on <see cref="ToCode"/> instead of the map.
/// </summary>
public sealed record MapSettings(
    MapSize Size, Settlement Settlement, Waters Waters, Relief Relief, Amount Woods, Amount Fields, uint Seed)
{
    /// <summary>Rises when the generator changes, because an old code would then mean another map.</summary>
    private const string Version = "gen1";

    public static MapSettings Default { get; } = new(
        MapSize.Medium, Settlement.Village, Waters.Stream, Relief.Hilly, Amount.Medium, Amount.Medium, Seed: 1);

    public string ToCode() => string.Create(CultureInfo.InvariantCulture,
        $"{Version}-{(int)Size}-{Settlement}-{Waters}-{Relief}-{Woods}-{Fields}-{Seed}").ToLowerInvariant();

    /// <summary>Reads a code, which may come from another computer. Null when it is not a valid one.</summary>
    public static MapSettings? FromCode(string code)
    {
        if (code.Split('-') is not [Version, var size, var settlement, var waters, var relief, var woods, var fields, var seed]) return null;
        if (!int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out var metres) || !Enum.IsDefined((MapSize)metres)) return null;
        if (!uint.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
        return Named<Settlement>(settlement) is { } s && Named<Waters>(waters) is { } w && Named<Relief>(relief) is { } r
            && Named<Amount>(woods) is { } trees && Named<Amount>(fields) is { } crops
                ? new MapSettings((MapSize)metres, s, w, r, trees, crops, number)
                : null;
    }

    private static T? Named<T>(string name) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
            if (value.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)) return value;
        return null;
    }
}
