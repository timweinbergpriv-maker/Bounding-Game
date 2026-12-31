using System.Numerics;

namespace Bounding.Sim;

public static class Sceneries
{
    /// <summary>The weather as it can be there: in the desert it stays dry, in winter rain falls as snow, and sand flies only in the desert.</summary>
    public static Conditions Fit(this Scenery scenery, Conditions wish) => (scenery, wish.Weather) switch
    {
        (Scenery.Desert, Weather.Rain or Weather.Snow) => wish with { Weather = Weather.Clear },
        (Scenery.Winter, Weather.Rain) => wish with { Weather = Weather.Snow },
        (not Scenery.Desert, Weather.Sandstorm) => wish with { Weather = Weather.Clear },
        _ => wish,
    };
}

public enum Covering : byte
{
    /// <summary>On streets and what lies next to them.</summary>
    Cobbles,

    /// <summary>A frozen lake. It carries men and vehicles, and it hides nobody.</summary>
    Ice,
}

/// <summary>A circle in which the ground is covered. Only for the eye.</summary>
public readonly record struct CoveredArea(Vector2 Centre, float Radius, Covering Covering)
{
    public bool Holds(float x, float z) => Vector2.DistanceSquared(Centre, new Vector2(x, z)) < Radius * Radius;
}

/// <summary>In what part of the world and in which season a map lies. It decides what the ground, the plants and the houses look like. Snow also slows down whoever walks through it.</summary>
public enum Scenery : byte
{
    /// <summary>Central Europe in summer.</summary>
    Temperate,

    /// <summary>The same under snow, whatever the weather of the match.</summary>
    Winter,

    Desert,
}

/// <summary>What a house looks like from outside. Its walls, doors and windows are the same for all.</summary>
public enum HouseLook : byte
{
    Farmhouse,

    /// <summary>A plastered house in a street of the old town, in one of many colours.</summary>
    Townhouse,

    /// <summary>With beams that show in its walls.</summary>
    Timbered,

    Church,
    TownHall,

    /// <summary>Brick, as in factories and warehouses.</summary>
    Hall,

    /// <summary>Logs on a stone foot, as in the mountains.</summary>
    Cabin,

    /// <summary>Clay with a flat roof.</summary>
    Adobe,

    /// <summary>Square and massive, as in the wall of an old town.</summary>
    Tower,
}
