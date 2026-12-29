using System.Numerics;
using static Bounding.Sim.Ground;

namespace Bounding.Sim;

/// <summary>
/// A small town on a river that runs from north to south, with one bridge. The town lies on the west bank and climbs a
/// hill behind it, on the east bank are the mill and a few houses. The water is too deep to wade.
/// </summary>
internal static class BrueckmuehlGround
{
    public const int Size = 400;

    private const float WaterLevel = 0;
    private const float RoadWidth = 5;
    private const float LaneWidth = 3;
    private const float HalfRiver = 8;

    public static readonly Vector2[] River = [new(194, -1), new(204, 60), new(198, 130), new(200, 190), new(200, 212), new(204, 270), new(195, 340), new(203, 401)];
    public static readonly Bridge Bridge = new(186, 197, 28, Bridge.DeckWidth + 2);

    public static readonly Vector2[] Road =
        [new(401, 196), new(330, 199), new(262, 202), new(214, 200.5f), new(186, 200.5f), new(120, 203), new(60, 197), new(-1, 188)];

    /// <summary>Along the east bank from the quarry in the north: the way of the First Platoon.</summary>
    public static readonly Vector2[] BankRoad = [new(252, -1), new(246, 60), new(234, 120), new(230, 170), new(236, 201)];

    /// <summary>From the south to the mill, a way to the bridge that does not lead past the houses.</summary>
    public static readonly Vector2[] MillTrack = [new(401, 330), new(330, 318), new(268, 288), new(238, 244), new(236, 201)];

    public static readonly Vector2[] Street = [new(158, 44), new(162, 120), new(160, 202), new(163, 290), new(158, 360)];

    public static readonly Vector2 EastEnd = new(219, 201);
    public static readonly Vector2 WestEnd = new(180, 201);
    public static readonly Vector2 QuarryRoad = new(249, 10);
    public static readonly Vector2 Mill = new(224, 219);

    /// <summary>In the town, out of sight from the other bank.</summary>
    public static readonly Vector2 Market = new(128, 202);

    public static GameMap Create()
    {
        var map = new GameMap(Size, Size) { WaterLevel = WaterLevel };
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, Height(new Vector2(x, z)));

        map.Fill(300, 40, 80, 84, Terrain.Field);
        map.Fill(276, 218, 96, 66, Terrain.Field);
        map.Fill(312, 334, 70, 52, Terrain.Field);
        map.Fill(28, 58, 70, 84, Terrain.Field);
        map.Fill(30, 262, 78, 70, Terrain.Field);

        Lay(map, BankRoad, LaneWidth, Terrain.Road);
        Lay(map, MillTrack, LaneWidth, Terrain.Road);
        Lay(map, Street, LaneWidth, Terrain.Road);
        Lay(map, Road, RoadWidth, Terrain.Road);
        Flood(map);
        BuildBridge(map);

        BuildTown(map);
        BuildEastBank(map);
        LayHedges(map);
        Plant(map);
        return map;
    }

    private static float Height(Vector2 p)
    {
        var land = 1.9f + 0.4f * MathF.Sin(p.X * 0.041f) * MathF.Cos(p.Y * 0.036f + 0.4f) + 0.12f * MathF.Sin(p.X * 0.12f + p.Y * 0.09f);
        // The hill behind the town, to which the platoon goes back, and the quarry in the northeast.
        land += 15 * Smooth((112 - p.X) / 130);
        land += 6 * Smooth(1 - Vector2.Distance(p, new Vector2(300, 6)) / 90);
        land += 2.4f * Smooth((p.X - 330) / 60);
        var fromMiddle = Distance(p, River);
        return fromMiddle < HalfRiver
            ? WaterLevel + 0.25f - 2.1f * Smooth((HalfRiver - fromMiddle) / HalfRiver)
            : WaterLevel + 0.25f + (land - 0.25f) * Smooth((fromMiddle - HalfRiver) / 11);
    }

    private static void Flood(GameMap map) => Lay(map, River, 2 * HalfRiver, Terrain.Water);

    private static void BuildBridge(GameMap map)
    {
        map.Bridges.Add(Bridge);
        map.Fill(Bridge.X, Bridge.Z, Bridge.Width, Bridge.Depth, Terrain.Road);
        map.Fill(Bridge.X, Bridge.Z, Bridge.Width, 1, Terrain.LowWall);
        map.Fill(Bridge.X, Bridge.Z + Bridge.Depth - 1, Bridge.Width, 1, Terrain.LowWall);
        for (var z = Bridge.Z; z <= Bridge.Z + Bridge.Depth; z++)
            for (var x = Bridge.X; x <= Bridge.X + Bridge.Width; x++)
                map.SetVertexHeight(x, z, WaterLevel + Bridge.DeckHeight);
    }

    private static void BuildTown(GameMap map)
    {
        (int X, int Z, int Width, int Depth, float Height, int DoorX, int DoorZ)[] houses =
        [
            // Along the main road.
            (166, 180, 11, 12, 6.5f, 0, 1), (142, 183, 12, 10, 6, 0, 1), (120, 184, 11, 12, 6.5f, 0, 1), (98, 183, 12, 10, 5.5f, 0, 1), (74, 181, 11, 10, 6, 0, 1),
            (167, 209, 10, 12, 6, 0, -1), (142, 210, 12, 11, 6.5f, 0, -1), (120, 211, 11, 10, 6, 0, -1), (96, 210, 12, 12, 6, 0, -1), (72, 208, 11, 10, 5.5f, 0, -1),
            // Along the street on the west bank.
            (168, 156, 11, 13, 6, -1, 0), (169, 132, 10, 12, 6, -1, 0), (168, 104, 11, 13, 5.5f, -1, 0), (146, 146, 10, 13, 6, 1, 0), (146, 118, 11, 12, 6, 1, 0), (144, 90, 10, 13, 5.5f, 1, 0),
            (168, 232, 11, 13, 6, -1, 0), (169, 258, 10, 12, 6, -1, 0), (168, 286, 11, 13, 5.5f, -1, 0), (146, 234, 11, 12, 6, 1, 0), (147, 262, 10, 13, 6, 1, 0), (146, 292, 11, 12, 5.5f, 1, 0),
        ];
        foreach (var (x, z, width, depth, height, doorX, doorZ) in houses) map.AddBuilding(Houses.Plan(x, z, width, depth, height, doorX, doorZ));
    }

    private static void BuildEastBank(GameMap map)
    {
        // The mill stands right beside the bridge.
        map.AddBuilding(Houses.Plan(215, 212, 13, 17, 8, 1, 0));
        map.AddBuilding(Houses.Plan(242, 184, 12, 10, 6, 0, 1));
        map.AddBuilding(Houses.Plan(268, 183, 11, 11, 6, 0, 1));
        map.AddBuilding(Houses.Plan(246, 209, 12, 11, 6, 0, -1));
        map.AddBuilding(Houses.Plan(294, 207, 13, 10, 5.5f, 0, -1));
        map.AddBuilding(Houses.Plan(240, 146, 10, 12, 5.5f, -1, 0));
        Row(map, 240, 176, 42, 1, Terrain.LowWall);
        Row(map, 246, 224, 30, 1, Terrain.LowWall);
    }

    private static void LayHedges(GameMap map)
    {
        Row(map, 299, 40, 1, 84, Terrain.Hedge);
        Row(map, 300, 125, 80, 1, Terrain.Hedge);
        Row(map, 275, 226, 1, 56, Terrain.Hedge);
        Row(map, 276, 285, 90, 1, Terrain.Hedge);
        Row(map, 338, 140, 1, 48, Terrain.Hedge);
        Row(map, 312, 333, 70, 1, Terrain.Hedge);
        Row(map, 99, 58, 1, 84, Terrain.Hedge);
        Row(map, 109, 262, 1, 70, Terrain.Hedge);
        Row(map, 60, 226, 48, 1, Terrain.LowWall);
        Row(map, 60, 170, 48, 1, Terrain.LowWall);
        Row(map, 182, 100, 1, 90, Terrain.LowWall);
        Row(map, 182, 212, 1, 90, Terrain.LowWall);
    }

    private static void Plant(GameMap map)
    {
        var random = new RandomStream(41, 0);
        // Woods on the hill in the west, at the quarry and in the southeast.
        for (var z = 2; z < Size - 3; z += 4)
            for (var x = 2; x < Size - 3; x += 4)
            {
                var place = new Vector2(x + random.Next() * 3, z + random.Next() * 3);
                var isWood = place.X < 26 + 8 * MathF.Sin(z * 0.05f) || Vector2.Distance(place, new Vector2(330, -10)) < 50 || Vector2.Distance(place, new Vector2(250, 400)) < 62;
                if (isWood && random.Next() > 0.18f && Distance(place, Road) > 6 && Distance(place, BankRoad) > 5 && Distance(place, River) > 14) Tree(map, place);
            }
        // Willows on the banks, limes on the market, fruit trees behind the houses.
        for (var z = 14; z < Size - 10; z += 17)
        {
            if (z is > 178 and < 224) continue;
            var middle = 200 + 5 * MathF.Sin(z * 0.045f);
            Tree(map, new Vector2(middle + 17, z));
            Tree(map, new Vector2(middle - 17, z + 7));
        }
        for (var x = 262; x < 292; x += 9)
            for (var z = 232; z < 262; z += 9) Tree(map, new Vector2(x, z));
        for (var x = 108; x < 136; x += 9)
            for (var z = 146; z < 174; z += 9) Tree(map, new Vector2(x, z));
    }
}
