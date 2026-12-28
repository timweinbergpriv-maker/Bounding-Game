using System.Numerics;

namespace Bounding.Sim;

/// <summary>Finds the way a squad would take, for orders that are still waiting to be given.</summary>
public sealed class WayPreview(GameMap map)
{
    private Pathfinder? _pathfinder;

    /// <summary>The corners of the way with start and goal, or null when there is none.</summary>
    public Vector2[]? Find(Vector2 from, Vector2 to)
    {
        _pathfinder ??= new Pathfinder(map);
        return _pathfinder.FindPath(from, to) is { } way ? [from, .. way] : null;
    }
}
