using System.Numerics;
using static Bounding.Sim.Ground;

namespace Bounding.Sim;

/// <summary>
/// A village along a road from east to west, in the rain. The First Platoon comes down from the hill in the north
/// and crosses at the middle. In the east stands the chapel, in the south the farm of the Wiebes.
/// </summary>
internal static class KaltenriedGround
{
    public const int Size = 480;

    private const float WaterLevel = -0.6f;
    private const float RoadWidth = 5;
    private const float TrackWidth = 3;

    public static readonly Vector2[] Road =
        [new(480, 230), new(420, 234), new(360, 239), new(300, 238), new(240, 240), new(180, 245), new(110, 251), new(50, 255), new(-1, 257)];

    /// <summary>Down from the hill to the middle of the village: the way of the First Platoon.</summary>
    public static readonly Vector2[] Lane = [new(236, -1), new(243, 60), new(232, 130), new(237, 200), new(240, 240)];

    /// <summary>Past the farm in the south and back to the road behind the village.</summary>
    public static readonly Vector2[] FarmTrack = [new(480, 392), new(400, 386), new(300, 373), new(214, 364), new(150, 328), new(112, 288), new(98, 252)];

    /// <summary>Hides a man from the machine gun almost up to where that stands.</summary>
    public static readonly Vector2[] Ditch = [new(272, 172), new(300, 174), new(336, 184), new(366, 192)];

    public static readonly Vector2 Crossing = new(240, 240);

    /// <summary>Behind the last house in the north, where the groups wait until the way is clear.</summary>
    public static readonly Vector2 NorthEdge = new(231, 146);

    public static readonly Vector2 LaneIn = new(240, 14);
    public static readonly Vector2 RoadOut = new(26, 256);
    public static readonly Vector2 Chapel = new(330, 276);
    public static readonly Vector2 Farm = new(214, 358);

    /// <summary>A knoll beside the road, from where one looks down the whole village.</summary>
    public static readonly Vector2 Knoll = new(396, 226);

    public static GameMap Create() => Create(new GameMap(Size, Size) { Conditions = new Conditions(Weather: Weather.Rain), WaterLevel = WaterLevel });

    /// <summary>On a dry morning in September, with mist over the fields.</summary>
    /// <param name="sight">How far one can see through it.</param>
    public static GameMap CreateMisty(float sight) => Create(new GameMap(Size, Size) { Sight = sight, WaterLevel = WaterLevel });

    private static GameMap Create(GameMap map)
    {
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, Height(new Vector2(x, z)));

        map.Fill(258, 96, 110, 62, Terrain.Field);
        map.Fill(96, 104, 118, 78, Terrain.Field);
        map.Fill(26, 150, 60, 86, Terrain.Field);
        map.Fill(350, 262, 96, 92, Terrain.Field);
        map.Fill(232, 292, 84, 60, Terrain.Field);
        map.Fill(30, 280, 62, 90, Terrain.Field);
        map.Fill(120, 384, 200, 60, Terrain.Field);
        map.Fill(392, 90, 70, 90, Terrain.Field);

        Lay(map, Lane, TrackWidth, Terrain.Road);
        Lay(map, FarmTrack, TrackWidth, Terrain.Road);
        Lay(map, Road, RoadWidth, Terrain.Road);

        BuildVillage(map);
        BuildFarm(map);
        LayHedges(map);
        Plant(map);
        return map;
    }

    private static float Height(Vector2 p)
    {
        var ground = 2.2f + 0.45f * MathF.Sin(p.X * 0.034f + 0.9f) * MathF.Cos(p.Y * 0.031f) + 0.14f * MathF.Sin(p.X * 0.11f + p.Y * 0.08f);
        // The hill in the north, from where the First Platoon comes, and the slope behind the farm.
        ground += 17 * Smooth((104 - p.Y) / 130);
        ground += 6 * Smooth((p.Y - 400) / 90);
        ground += 3.2f * Smooth(1 - Vector2.Distance(p, Knoll) / 46);
        ground += 1.4f * Smooth(1 - Vector2.Distance(p, new Vector2(338, 262)) / 40);
        var toDitch = Distance(p, Ditch);
        return ground - 1.5f * Smooth((3.4f - toDitch) / 2.2f);
    }

    private static void BuildVillage(GameMap map)
    {
        (int X, int Z, int Width, int Depth, float Height)[] houses =
        [
            (346, 219, 11, 9, 5.5f), (324, 217, 10, 11, 6), (302, 218, 12, 9, 5.5f), (280, 215, 10, 12, 6), (258, 219, 11, 10, 6),
            (212, 221, 12, 10, 6), (190, 220, 10, 12, 6), (166, 224, 12, 9, 5.5f), (142, 226, 11, 10, 6),
            (306, 249, 11, 10, 6), (284, 250, 12, 9, 5.5f), (260, 251, 10, 12, 6), (214, 253, 11, 10, 6), (190, 255, 12, 11, 6),
            (168, 257, 10, 9, 5.5f), (144, 259, 12, 10, 6),
        ];
        foreach (var (x, z, width, depth, height) in houses) map.AddBuilding(Houses.Plan(x, z, width, depth, height, 0, z < Crossing.Y ? 1 : -1));

        // Up the lane, the last ones before the fields.
        map.AddBuilding(Houses.Plan(218, 190, 10, 11, 5.5f, 1, 0));
        map.AddBuilding(Houses.Plan(246, 180, 11, 10, 6, -1, 0));
        map.AddBuilding(Houses.Plan(212, 156, 11, 10, 5.5f, 1, 0));
        map.AddBuilding(Houses.Plan(262, 160, 9, 16, 5, 0, 1));

        // The chapel looks west, its wounded lie behind it as seen from the enemy.
        map.AddBuilding(Houses.Plan(335, 256, 9, 15, 8, -1, 0));
        Row(map, 322, 262, 1, 26, Terrain.LowWall);
        Row(map, 322, 288, 28, 1, Terrain.LowWall);
        Row(map, 350, 262, 1, 26, Terrain.LowWall);
    }

    private static void BuildFarm(GameMap map)
    {
        map.AddBuilding(Houses.Plan(206, 336, 14, 11, 6.5f, 0, 1));
        map.AddBuilding(Houses.Plan(228, 338, 11, 18, 6, -1, 0));
        map.AddBuilding(Houses.Plan(188, 338, 9, 14, 4.5f, 1, 0));
        Row(map, 184, 332, 58, 1, Terrain.LowWall);
        Row(map, 184, 333, 1, 28, Terrain.LowWall);
    }

    private static void LayHedges(GameMap map)
    {
        Row(map, 382, 180, 1, 48, Terrain.Hedge);
        Row(map, 382, 242, 1, 60, Terrain.Hedge);
        Row(map, 258, 158, 110, 1, Terrain.Hedge);
        Row(map, 368, 96, 1, 62, Terrain.Hedge);
        Row(map, 316, 292, 1, 60, Terrain.Hedge);
        Row(map, 232, 291, 84, 1, Terrain.LowWall);
        Row(map, 96, 182, 118, 1, Terrain.Hedge);
        Row(map, 214, 106, 1, 48, Terrain.Hedge);
        Row(map, 92, 262, 1, 108, Terrain.Hedge);
        Row(map, 120, 383, 200, 1, Terrain.Hedge);
        Row(map, 87, 150, 1, 86, Terrain.Hedge);
        Row(map, 130, 280, 48, 1, Terrain.LowWall);
        Row(map, 276, 214, 1, 16, Terrain.LowWall);
        Row(map, 254, 218, 1, 14, Terrain.LowWall);
        Row(map, 208, 220, 1, 14, Terrain.Hedge);
        Row(map, 278, 250, 1, 16, Terrain.Hedge);
        Row(map, 208, 254, 1, 14, Terrain.LowWall);
        Row(map, 446, 90, 1, 90, Terrain.Hedge);
    }

    private static void Plant(GameMap map)
    {
        var random = new RandomStream(27, 0);
        for (var z = 3; z < 92; z += 4)
            for (var x = 3; x < Size - 4; x += 4) Wood(x, z, 78 + 10 * MathF.Sin(x * 0.04f));
        for (var z = 424; z < Size - 4; z += 4)
            for (var x = 3; x < Size - 4; x += 4)
                if (random.Next() > 0.2f && z > 446 + 8 * MathF.Sin(x * 0.05f)) Tree(map, new Vector2(x + random.Next() * 3, z + random.Next() * 3));
        // Fruit trees behind the houses and at the farm, limes along the road out.
        for (var z = 196; z < 212; z += 7)
            for (var x = 288; x < 326; x += 8) Tree(map, new Vector2(x, z));
        for (var z = 272; z < 286; z += 7)
            for (var x = 262; x < 300; x += 8) Tree(map, new Vector2(x, z));
        for (var z = 372; z < 382; z += 7)
            for (var x = 178; x < 246; x += 9) Tree(map, new Vector2(x, z));
        for (var x = 12; x < 134; x += 15) Tree(map, new Vector2(x, 247));

        void Wood(int x, int z, float edge)
        {
            var place = new Vector2(x + random.Next() * 4 - 2, z + random.Next() * 4 - 2);
            if (place.X < 1 || place.Y < 1 || place.Y > edge || Distance(place, Lane) < 5 || random.Next() < 0.2f) return;
            Tree(map, place);
        }
    }
}
