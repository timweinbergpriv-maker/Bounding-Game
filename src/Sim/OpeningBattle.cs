using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The land of the film before the title at dusk: a road leads north into a village, past pieces of wall that stand by turns on its
/// left and on its right, to the tall house whose machine gun bars the way. The men are actors of the film and not in here.
/// The map is made for the camera, which looks north into the low sun.
/// </summary>
public static class OpeningBattle
{
    /// <summary>The pieces of wall, by turns left and right. The first is the farthest from the house.</summary>
    public const int Walls = 8;

    private const int Width = 190, Depth = 190;
    private const uint Seed = 11;
    private const int WallLength = 5, FirstWall = 118, WallsApart = 6;

    public static Simulation Create() => new(CreateMap(), Seed);

    /// <summary>The middle of a wall.</summary>
    public static Vector2 WallAt(int number) => new((number % 2 == 0 ? 91 : 103) + WallLength / 2f, FirstWall - number * WallsApart + 0.5f);

    /// <summary>The upper window from which the machine gun fires, on the ground below it, and its height.</summary>
    public static Vector2 WindowAt => new(105.4f, 68.2f);
    public const float WindowHeight = 4.3f;

    private static GameMap CreateMap()
    {
        var map = new GameMap(Width, Depth) { Conditions = new Conditions(Daylight.Dusk) };
        for (var z = 0; z <= Depth; z++)
            for (var x = 0; x <= Width; x++)
                map.SetVertexHeight(x, z, HeightOf(x, z));

        map.Fill(97, 0, 5, Depth, Terrain.Road);
        map.Fill(56, 90, 36, 26, Terrain.Field);
        House(map, 103, 60, 11, 8, 6, 0, 1);
        House(map, 82, 52, 10, 8, 4.5f, 0, 1);
        House(map, 105, 36, 8, 10, 4.5f, -1, 0);
        House(map, 84, 36, 9, 7, 6, 1, 0);
        House(map, 66, 58, 9, 7, 4.5f, 0, 1);
        House(map, 120, 72, 8, 10, 4.5f, -1, 0);
        for (var wall = 0; wall < Walls; wall++)
            for (var i = 0; i < WallLength; i++) map.Set((int)WallAt(wall).X - WallLength / 2 + i, (int)WallAt(wall).Y, Terrain.LowWall);
        for (var i = 0; i < 12; i++) Tree(map, 50 + i * 7 % 4, 56 + i * 5);
        for (var i = 0; i < 9; i++) Tree(map, 122 + i * 5 % 4, 60 + i * 6);
        House(map, 146, 96, 11, 8, 6, -1, 0);
        for (var i = 0; i < 26; i++) Tree(map, 134 + i * 17 % 48, 84 + i * 29 % 46);
        // A wood on the ridge hides where the land ends.
        for (var x = 4; x < Width - 4; x += 4)
            for (var z = 6; z < 24; z += 5) Tree(map, x + z * 3 % 4, z + x * 5 % 3);
        return map;
    }

    /// <summary>Gently rolling, with a ridge behind the village.</summary>
    private static float HeightOf(int x, int z)
    {
        var up = Math.Clamp((44 - z) / 36f, 0, 1);
        return 1.1f * MathF.Sin(x * 0.045f + 0.8f) * MathF.Cos(z * 0.036f) + 9 * up * up * (3 - 2 * up);
    }

    private static void House(GameMap map, int x, int z, int width, int depth, float height, int frontX, int frontZ)
    {
        var level = map.SurfaceAt(new Vector2(x + width / 2f, z + depth / 2f));
        for (var cz = z; cz <= z + depth; cz++)
            for (var cx = x; cx <= x + width; cx++)
                map.SetVertexHeight(cx, cz, level);
        map.AddBuilding(Houses.Plan(x, z, width, depth, height, frontX, frontZ));
    }

    private static void Tree(GameMap map, int x, int z)
    {
        if (map[x, z] is Terrain.Grass) map.Set(x, z, Terrain.Tree);
    }
}
