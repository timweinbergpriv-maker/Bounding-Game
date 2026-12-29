using System;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Finds what a man has right in front of him, such as a window sill, sandbags, a wall or the side of a trench, as it is drawn.</summary>
public sealed class Edges(GameMap map, Earthworks earthworks)
{
    /// <summary>Whoever holds his weapon ahead of him reaches so far.</summary>
    private const float Reach = 1;
    private const float Step = 0.08f;

    /// <summary>Lower things are no hindrance.</summary>
    private const float Least = 0.55f;

    /// <summary>The weapon is held so far to the right of the middle.</summary>
    private const float ToTheRight = 0.12f;

    /// <summary>Of the walls as HouseModel and StoneWalls draw them.</summary>
    private const float OuterWall = 0.36f;
    private const float InnerWall = 0.12f;
    private const float LowWall = 0.27f;
    private const float FullHeight = 3;

    /// <summary>How high it is above his feet and how far away. Lift is the height of the floor he stands on.</summary>
    public (float Top, float Distance)? Ahead(SimVector position, float lift, SimVector way)
    {
        var right = new SimVector(-way.Y, way.X) * ToTheRight;
        var hole = earthworks.OffsetAt(map.ToWorld(position));
        var isInHole = hole < -0.3f;
        (float Top, float Distance)? found = null;
        for (var gone = Step; gone < Reach; gone += Step)
        {
            var place = position + way * gone;
            var top = MathF.Max(TopAt(place, lift, way), TopAt(place + right, lift, way));
            if (isInHole) top = MathF.Max(top, earthworks.OffsetAt(map.ToWorld(place)) - hole);
            if (top < Least) continue;
            // The upper edge of a slope may be a little farther on.
            if (found is not { } first) found = (top, gone);
            else if (gone - first.Distance > 0.35f) break;
            else if (top > first.Top) found = first with { Top = top };
        }
        return found;
    }

    /// <summary>How much of the way behind him is free, up to the given length.</summary>
    public float FreeBehind(SimVector position, float lift, SimVector way, float farthest)
    {
        for (var gone = Step; gone < farthest; gone += Step)
            if (TopAt(position - way * gone, lift, way) >= Least) return gone - Step;
        return farthest;
    }

    private float TopAt(SimVector place, float lift, SimVector way)
    {
        int x = Mathf.FloorToInt(place.X), z = Mathf.FloorToInt(place.Y);
        if (!map.Contains(x, z)) return 0;
        float inX = place.X - x, inZ = place.Y - z;
        // Walls run across the way of whoever stands before them.
        var across = MathF.Abs((MathF.Abs(way.X) > MathF.Abs(way.Y) ? inX : inZ) - 0.5f);
        if (map.HouseAt(x, z) is { } house)
        {
            if (!house.IsEnterable) return FullHeight;
            if (!house.IsWall(x, z)) return 0;
            var isOuter = x == house.X || z == house.Z || x == house.X + house.Width - 1 || z == house.Z + house.Depth - 1;
            var isInWall = isOuter
                ? x == house.X && inX < OuterWall || x == house.X + house.Width - 1 && inX > 1 - OuterWall
                    || z == house.Z && inZ < OuterWall || z == house.Z + house.Depth - 1 && inZ > 1 - OuterWall
                : across < InnerWall;
            if (!isInWall) return 0;
            var floor = lift > FullHeight / 2 ? Building.StoreyHeight : 0;
            foreach (var (bottom, _) in map.GapsAt(x, z) ?? [])
                if (bottom >= floor && bottom < floor + 2) return bottom - floor;
            return FullHeight;
        }
        return map[x, z] switch
        {
            Terrain.Building => FullHeight,
            Terrain.LowWall or Terrain.Sandbags or Terrain.Stump when across < LowWall => map.ObstacleHeight(x, z),
            _ => 0,
        };
    }
}
