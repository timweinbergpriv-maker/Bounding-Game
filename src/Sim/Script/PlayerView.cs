using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// What the player has on the screen and does there without a command: the script of a lesson
/// asks for it. The game reports it, the simulation itself never reads it.
/// </summary>
public sealed record PlayerView
{
    /// <summary>The place in the middle of the picture.</summary>
    public Vector2 Focus { get; init; }

    /// <summary>Metres from the camera to that place.</summary>
    public float Distance { get; init; } = 60;

    public float Yaw { get; init; }

    /// <summary>True while the player pulls the ground along with the mouse.</summary>
    public bool IsDragging { get; init; }

    public int[] Selected { get; init; } = [];

    /// <summary>The number keys and the squads they select.</summary>
    public Dictionary<int, int[]> Groups { get; init; } = [];

    /// <summary>The card at a target.</summary>
    public bool IsCardOpen { get; init; }

    /// <summary>He has open how the selected squads go about their orders.</summary>
    [field: IfMissing(false)]
    public bool IsConductOpen { get; init; }

    /// <summary>True while the flat map takes the place of the 3D view.</summary>
    public bool IsMap { get; init; }

    public bool ShowsPlans { get; init; }

    /// <summary>He looks at how far a squad can fire and what it has in view.</summary>
    [field: IfMissing(false)]
    public bool ShowsReach { get; init; }

    /// <summary>True while the match is held for planning.</summary>
    public bool IsHeld { get; init; }

    /// <summary>How often the match has been saved since it was started or loaded.</summary>
    public int Saves { get; init; }
}
