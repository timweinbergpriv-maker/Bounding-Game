namespace Bounding.Sim;

/// <summary>In what part of the world and in which season a map lies. It decides what the ground, the plants and the houses look like, never how anyone fights.</summary>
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
}
