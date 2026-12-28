using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The first map: a village on a crossroads between two tree lines. It is the same for both
/// sides when turned by 180 degrees, so neither player has the better half.
/// </summary>
public static class VillageMatch
{
    public const int Size = 200;

    private static readonly SquadType[] Roster =
    [
        SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer, SquadType.Medic,
        SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer, SquadType.Medic,
        SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer,
    ];

    public static Simulation Create(uint seed)
    {
        var simulation = new Simulation(CreateMap(), seed);
        for (var i = 0; i < Roster.Length; i++)
        {
            var west = new Vector2(i % 2 == 0 ? 20 : 11, 40 + i * 12);
            simulation.AddSquad(0, Roster[i], west, 0);
            simulation.AddSquad(1, Roster[i], new Vector2(Size, Size) - west, MathF.PI);
        }
        return simulation;
    }

    public static GameMap CreateMap()
    {
        var map = new GameMap(Size, Size);
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, (Hills(x, z) + Hills(Size - x, Size - z)) / 2);

        Mirrored(map, 30, 22, 34, 30, Terrain.Field);
        Mirrored(map, 34, 128, 30, 34, Terrain.Field);
        Mirrored(map, 0, 97, 100, 5, Terrain.Road);
        Mirrored(map, 97, 0, 5, 100, Terrain.Road);

        // Village
        House(map, 84, 82, 9, 8, 6, 0, 1);
        House(map, 70, 85, 8, 7, 4, 0, 1);
        House(map, 84, 66, 8, 10, 4.5f, 1, 0);
        House(map, 106, 84, 10, 7, 6, 0, 1);
        House(map, 107, 68, 7, 9, 4, -1, 0);
        House(map, 58, 104, 11, 8, 4.5f, 0, -1);
        // Farmsteads at the outer points
        House(map, 90, 26, 6, 9, 5, 1, 0);
        House(map, 106, 30, 9, 6, 4, -1, 0);

        Wall(map, 68, 80, 14, 1);
        Wall(map, 68, 81, 1, 12);
        Wall(map, 104, 80, 16, 1);
        Wall(map, 120, 80, 1, 12);
        Wall(map, 86, 20, 26, 1);
        Wall(map, 30, 54, 34, 1);

        Hedge(map, 65, 126, 1, 36);
        Hedge(map, 74, 112, 22, 1);

        TreeLine(map, 66, 14, 66, 74, 3);
        TreeLine(map, 14, 88, 52, 88, 4);
        TreeLine(map, 126, 24, 126, 76, 3);
        Wood(map, 134, 34, 26, 24);

        map.CapturePoints.AddRange([new(99.5f, 38), new(100, 100), new(100.5f, 162)]);
        return map;
    }

    private static float Hills(float x, float z) =>
        3f * MathF.Sin(x * 0.031f + 0.6f) * MathF.Cos(z * 0.027f) + 0.6f * MathF.Sin(x * 0.11f + z * 0.07f);

    private static void Mirrored(GameMap map, int x, int z, int width, int depth, Terrain terrain)
    {
        map.Fill(x, z, width, depth, terrain);
        map.Fill(Size - x - width, Size - z - depth, width, depth, terrain);
    }

    /// <summary>A house with its front door towards the given side, and its twin on the other half.</summary>
    private static void House(GameMap map, int x, int z, int width, int depth, float height, int frontX, int frontZ)
    {
        var house = Houses.Plan(x, z, width, depth, height, frontX, frontZ);
        map.AddBuilding(house);
        map.AddBuilding(Houses.Turned(house, Size, Size));
    }

    /// <summary>A low wall with a gate every 12 m. Roads stay open.</summary>
    private static void Wall(GameMap map, int x, int z, int width, int depth) =>
        Row(map, x, z, width, depth, Terrain.LowWall);

    /// <summary>Hides whoever is behind it but stops no bullet.</summary>
    private static void Hedge(GameMap map, int x, int z, int width, int depth) =>
        Row(map, x, z, width, depth, Terrain.Hedge);

    private static void Row(GameMap map, int x, int z, int width, int depth, Terrain terrain)
    {
        for (var i = 0; i < Math.Max(width, depth); i++)
        {
            if (i % 12 is 6 or 7) continue;
            var (cx, cz) = width > depth ? (x + i, z) : (x, z + i);
            PlaceOnOpenGround(map, cx, cz, terrain);
        }
    }

    private static void TreeLine(GameMap map, int x0, int z0, int x1, int z1, int spacing)
    {
        var length = Math.Max(x1 - x0, z1 - z0);
        for (var i = 0; i <= length; i += spacing)
        {
            var x = x0 + (x1 - x0) * i / length + i * 7 % 3 - 1;
            var z = z0 + (z1 - z0) * i / length + i * 5 % 3 - 1;
            PlaceOnOpenGround(map, x, z, Terrain.Tree);
        }
    }

    private static void Wood(GameMap map, int x, int z, int width, int depth)
    {
        for (var dz = 0; dz < depth; dz += 4)
            for (var dx = 0; dx < width; dx += 4)
                PlaceOnOpenGround(map, x + dx + (dz * 3 + dx) % 3, z + dz + (dx * 5 + dz) % 3, Terrain.Tree);
    }

    private static void PlaceOnOpenGround(GameMap map, int x, int z, Terrain terrain)
    {
        Place(x, z);
        Place(Size - 1 - x, Size - 1 - z);

        void Place(int cx, int cz)
        {
            if (map[cx, cz] is Terrain.Grass or Terrain.Field) map.Set(cx, cz, terrain);
        }
    }
}
