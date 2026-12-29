using System;
using System.Collections.Generic;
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

    /// <summary>He needs so much room on every side.</summary>
    private const float Elbows = 0.46f;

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

    /// <summary>How far he has to step aside so that neither his knees nor his elbows are in a wall. Walls run along the cells of the map.</summary>
    public SimVector Aside(SimVector position, float lift)
    {
        return new SimVector(Between(SimVector.UnitX), Between(SimVector.UnitY));

        float Between(SimVector way)
        {
            float before = Free(-way), behind = Free(way);
            // Between two walls he stays in the middle.
            return before + behind >= 2 * Elbows ? MathF.Max(0, Elbows - before) - MathF.Max(0, Elbows - behind) : (behind - before) / 2;
        }

        float Free(SimVector way)
        {
            for (var gone = Step / 2; gone < 2 * Elbows; gone += Step / 2)
                if (TopAt(position + way * gone, lift, way) >= Least) return gone;
            return 2 * Elbows;
        }
    }
    /// <summary>What of a cell is massive, as boxes in the world.</summary>
    public IEnumerable<Aabb> Solids(int x, int z)
    {
        if (!map.Contains(x, z)) yield break;
        var ground = map.HeightAt(new SimVector(x + 0.5f, z + 0.5f));
        if (map.HouseAt(x, z) is { } house)
        {
            if (!house.IsEnterable)
            {
                yield return Box(0, 0, 1, 1, 0, house.Height);
                yield break;
            }
            if (!house.IsWall(x, z)) yield break;
            var from = 0f;
            var levels = new List<(float Low, float High)>();
            foreach (var (bottom, top) in map.GapsAt(x, z) ?? [])
            {
                if (bottom > from + 0.05f) levels.Add((from, bottom));
                from = top;
            }
            if (house.Height > from) levels.Add((from, house.Height));
            bool west = x == house.X, east = x == house.X + house.Width - 1, north = z == house.Z, south = z == house.Z + house.Depth - 1;
            var runsInX = house.Contains(x - 1, z) && house.IsWall(x - 1, z) || house.Contains(x + 1, z) && house.IsWall(x + 1, z);
            foreach (var (low, high) in levels)
            {
                if (west) yield return Box(0, 0, OuterWall, 1, low, high);
                if (east) yield return Box(1 - OuterWall, 0, 1, 1, low, high);
                if (north) yield return Box(0, 0, 1, OuterWall, low, high);
                if (south) yield return Box(0, 1 - OuterWall, 1, 1, low, high);
                if (west || east || north || south) continue;
                yield return runsInX ? Box(0, 0.5f - InnerWall, 1, 0.5f + InnerWall, low, high) : Box(0.5f - InnerWall, 0, 0.5f + InnerWall, 1, low, high);
            }
            yield break;
        }
        var kind = map[x, z];
        if (kind == Terrain.Building) yield return Box(0, 0, 1, 1, 0, map.ObstacleHeight(x, z));
        if (kind == Terrain.Tree) yield return Box(0.33f, 0.33f, 0.67f, 0.67f, 0, 4);
        if (kind is not (Terrain.LowWall or Terrain.Sandbags or Terrain.Stump)) yield break;
        var height = map.ObstacleHeight(x, z);
        const float edge = 0.5f - LowWall;
        yield return Box(Is(x - 1, z) ? 0 : edge, edge, Is(x + 1, z) ? 1 : 1 - edge, 1 - edge, 0, height);
        if (Is(x, z - 1) || Is(x, z + 1)) yield return Box(edge, Is(x, z - 1) ? 0 : edge, 1 - edge, Is(x, z + 1) ? 1 : 1 - edge, 0, height);

        bool Is(int nx, int nz) => map.Contains(nx, nz) && map[nx, nz] == kind;

        // What stands on the ground also reaches a little into it.
        Aabb Box(float left, float near, float right, float far, float low, float high) =>
            new(new Vector3(x + left, ground + low - (low == 0 ? 0.3f : 0), z + near), new Vector3(right - left, high - low + (low == 0 ? 0.3f : 0), far - near));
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
