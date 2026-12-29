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

public enum Relief : byte
{
    Flat,
    Hilly,
    Steep,
}

public enum Amount : byte
{
    None,
    Little,
    Medium,
    Much,
}

public enum WoodSize : byte
{
    Small,
    Medium,
    Large,
}

/// <summary>The most of everything that finds room on a map of one size.</summary>
/// <param name="Places">Towns, villages and farms together. Each of them is a point to capture.</param>
public sealed record MapLimits(int Places, int Towns, int Rivers, int Streams, int Woods)
{
    public static MapLimits Of(MapSize size) => size switch
    {
        MapSize.Small => new(3, 1, 1, 1, 6),
        MapSize.Medium => new(7, 1, 2, 3, 12),
        MapSize.Large => new(9, 2, 2, 4, 20),
        _ => new(11, 3, 3, 5, 30),
    };
}

/// <summary>
/// Everything a generated map depends on. The same settings give the same map on every computer,
/// so a match only has to pass on <see cref="ToCode"/> instead of the map.
/// </summary>
/// <param name="Farms">Farmsteads that stand alone, with a few buildings each.</param>
/// <param name="Rivers">Too deep to cross except on bridges and at fords.</param>
/// <param name="Streams">Narrow and shallow, can be waded everywhere.</param>
/// <param name="Hedges">Hedges and rows of trees between the parcels.</param>
public sealed record MapSettings(
    MapSize Size, Relief Relief, int Towns, int Villages, int Farms, int Rivers, int Streams,
    int Woods, WoodSize WoodSize, Amount Fields, Amount Hedges, uint Seed)
{
    /// <summary>Rises when the generator changes, because an old code would then mean another map.</summary>
    private const string Version = "gen5";

    public static MapSettings Default { get; } = new(
        MapSize.Medium, Relief.Hilly, Towns: 0, Villages: 1, Farms: 4, Rivers: 0, Streams: 1,
        Woods: 8, WoodSize.Medium, Amount.Medium, Amount.Medium, Seed: 1);

    public int Places => Towns + Villages + Farms;

    /// <summary>The same wishes, cut down to what finds room. Larger places go first, and one at least remains.</summary>
    public MapSettings Fitted()
    {
        var limits = MapLimits.Of(Size);
        var towns = Math.Clamp(Towns, 0, limits.Towns);
        var villages = Math.Clamp(Villages, 0, limits.Places - towns);
        return this with
        {
            Towns = towns,
            Villages = villages,
            Farms = Math.Clamp(Farms, towns + villages == 0 ? 1 : 0, limits.Places - towns - villages),
            Rivers = Math.Clamp(Rivers, 0, limits.Rivers),
            Streams = Math.Clamp(Streams, 0, limits.Streams),
            Woods = Math.Clamp(Woods, 0, limits.Woods),
        };
    }

    /// <summary>A similar map of another size, with places and woods as dense as here.</summary>
    public MapSettings On(MapSize size)
    {
        if (size == Size) return this;
        MapLimits from = MapLimits.Of(Size), to = MapLimits.Of(size);
        return (this with
        {
            Size = size,
            Villages = Scaled(Villages, from.Places, to.Places),
            Farms = Scaled(Farms, from.Places, to.Places),
            Woods = Scaled(Woods, from.Woods, to.Woods),
        }).Fitted();

        static int Scaled(int count, int before, int after) => count == 0 ? 0 : Math.Max(1, (2 * count * after + before) / (2 * before));
    }

    public string ToCode() => string.Create(CultureInfo.InvariantCulture,
        $"{Version}-{(int)Size}-{Relief}-{Towns}.{Villages}.{Farms}-{Rivers}.{Streams}-{Woods}.{WoodSize}-{Fields}-{Hedges}-{Seed}").ToLowerInvariant();

    /// <summary>Reads a code, which may come from another computer. Null when it is not a valid one.</summary>
    public static MapSettings? FromCode(string code)
    {
        if (code.Split('-') is not [Version, var size, var relief, var places, var waters, var woods, var fields, var hedges, var seed]) return null;
        if (Number(size) is not { } metres || !Enum.IsDefined((MapSize)metres)) return null;
        if (!uint.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
        if (places.Split('.') is not [var towns, var villages, var farms] || waters.Split('.') is not [var rivers, var streams]) return null;
        if (woods.Split('.') is not [var wood, var extent]) return null;
        var settings = Named<Relief>(relief) is { } r && Named<WoodSize>(extent) is { } e && Named<Amount>(fields) is { } f && Named<Amount>(hedges) is { } h
            && Number(towns) is { } t && Number(villages) is { } v && Number(farms) is { } a && Number(rivers) is { } deep && Number(streams) is { } narrow
            && Number(wood) is { } w
                ? new MapSettings((MapSize)metres, r, t, v, a, deep, narrow, w, e, f, h, number)
                : null;
        // More than fits would take very long to make, so nobody may ask for it.
        return settings == settings?.Fitted() ? settings : null;
    }

    private static int? Number(string text) =>
        text.Length <= 3 && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static T? Named<T>(string name) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
            if (value.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)) return value;
        return null;
    }
}
