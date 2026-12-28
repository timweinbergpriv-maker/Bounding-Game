using System.Numerics;

namespace Bounding.Sim;

/// <summary>The land on which the lessons take place: open country in the west, a farm behind a wall in the east.</summary>
internal static class PracticeGround
{
    public const int Width = 180;
    public const int Depth = 130;

    /// <summary>Where the player's squads start. They look east.</summary>
    public static readonly Vector2 Start = new(24, 66);

    /// <summary>The low wall in front of the start.</summary>
    public static readonly Vector2 Wall = new(45, 66);

    /// <summary>The same wall on the other side of the road.</summary>
    public static readonly Vector2 SouthWall = new(47.5f, 80.5f);

    /// <summary>Behind the hedge, half way to the farm.</summary>
    public static readonly Vector2 Hedge = new(73, 84);

    /// <summary>At the edge of the wood in the north, from where a covered way leads to the farm.</summary>
    public static readonly Vector2 Wood = new(72, 36);

    /// <summary>The yard between the houses.</summary>
    public static readonly Vector2 Farm = new(134, 64);

    /// <summary>Behind the wall of the farm, looking at the open land.</summary>
    public static readonly Vector2 FarmWall = new(121, 64);

    /// <summary>The small farm on the road that can be taken in the lesson about operations.</summary>
    public static readonly Vector2 Roadside = new(94, 73);

    /// <summary>The same land with a farm on the road, half way between the two sides.</summary>
    public static GameMap CreateWithRoadside()
    {
        var map = Create();
        map.AddBuilding(new Building(86, 58, 9, 7, 5));
        map.AddBuilding(new Building(100, 59, 7, 8, 4.5f));
        map.CapturePoints.Add(Roadside);
        return map;
    }

    public static GameMap Create()
    {
        var map = new GameMap(Width, Depth);
        for (var z = 0; z <= Depth; z++)
            for (var x = 0; x <= Width; x++)
                map.SetVertexHeight(x, z, 1.6f * MathF.Sin(x * 0.034f + 0.4f) * MathF.Cos(z * 0.031f) + 0.4f * MathF.Sin(x * 0.09f + z * 0.06f));

        map.Fill(84, 82, 30, 34, Terrain.Field);
        map.Fill(16, 92, 40, 26, Terrain.Field);
        map.Fill(0, 71, Width, 5, Terrain.Road);
        map.Fill(148, 0, 5, 71, Terrain.Road);

        map.AddBuilding(new Building(136, 48, 10, 8, 6));
        map.AddBuilding(new Building(128, 78, 13, 8, 5));
        map.AddBuilding(new Building(156, 60, 8, 9, 4.5f));

        Row(map, 47, 54, 1, 16, Terrain.LowWall);
        Row(map, 47, 77, 1, 9, Terrain.LowWall);
        Row(map, 123, 50, 1, 20, Terrain.LowWall);
        Row(map, 123, 77, 1, 12, Terrain.LowWall);
        Row(map, 124, 50, 11, 1, Terrain.LowWall);
        Row(map, 76, 77, 1, 22, Terrain.Hedge);
        Row(map, 56, 100, 21, 1, Terrain.Hedge);

        for (var z = 6; z < 34; z += 4)
            for (var x = 62; x < 112; x += 4)
                Plant(map, x + (z * 3 + x) % 3, z + (x * 5 + z) % 3);
        for (var x = 8; x < 60; x += 7) Plant(map, x, 40 + x * 5 % 4);
        for (var z = 82; z < 124; z += 6) Plant(map, 160 + z * 3 % 5, z);
        for (var x = 84; x < 146; x += 6) Plant(map, x, 120 + x * 7 % 4);
        return map;
    }

    private static void Row(GameMap map, int x, int z, int width, int depth, Terrain terrain)
    {
        for (var i = 0; i < Math.Max(width, depth); i++)
        {
            // Gates, so that nobody has to climb.
            if (i % 12 is 6 or 7) continue;
            var (cx, cz) = width > depth ? (x + i, z) : (x, z + i);
            if (map[cx, cz] is Terrain.Grass or Terrain.Field) map.Set(cx, cz, terrain);
        }
    }

    private static void Plant(GameMap map, int x, int z)
    {
        if (map[x, z] is Terrain.Grass or Terrain.Field) map.Set(x, z, Terrain.Tree);
    }
}
