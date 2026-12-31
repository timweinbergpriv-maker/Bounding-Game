using System.Numerics;
using static Bounding.Sim.Ground;

namespace Bounding.Sim;

/// <summary>
/// Open fields between the own line in the west and an old brickyard in the east, which is the outpost. Three ways lead there:
/// through a wood in the north, along the road in the middle, and in a dry ditch in the south.
/// </summary>
internal static class AussenpostenGround
{
    public const int Size = 440;

    private const float RoadWidth = 5;
    private const float TrackWidth = 3;
    private const float DitchWidth = 5;
    private const float DitchDepth = 1.7f;

    /// <summary>Where the crates stand, behind the farm at the own line.</summary>
    public static readonly Vector2 Depot = new(78, 212);

    public static readonly Vector2 Outpost = new(292, 204);

    /// <summary>West of here is the own line.</summary>
    public const float OwnLine = 112;

    public static readonly Vector2[] Road = [new(-1, 226), new(60, 222), new(120, 206), new(200, 196), new(280, 192), new(360, 200), new(441, 214)];
    public static readonly Vector2[] WoodTrack = [new(92, 196), new(112, 150), new(150, 108), new(206, 94), new(258, 112), new(284, 156), new(290, 190)];
    public static readonly Vector2[] Ditch = [new(96, 232), new(118, 268), new(160, 300), new(210, 312), new(258, 296), new(284, 256), new(292, 222)];

    public static GameMap Create()
    {
        var map = new GameMap(Size, Size) { Conditions = new(Daylight.Night, Weather.Clear) };
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, Height(new Vector2(x, z)));

        map.Fill(130, 214, 62, 62, Terrain.Field);
        map.Fill(206, 214, 60, 66, Terrain.Field);
        map.Fill(136, 148, 100, 34, Terrain.Field);
        map.Fill(330, 236, 70, 80, Terrain.Field);
        Lay(map, WoodTrack, TrackWidth, Terrain.Road);
        Lay(map, Road, RoadWidth, Terrain.Road);

        // The farm at the own line, and what is left of the brickyard.
        map.AddBuilding(Houses.Plan(62, 190, 13, 10, 6, 0, 1));
        map.AddBuilding(Houses.Plan(84, 236, 10, 14, 5.5f, 1, 0));
        map.AddBuilding(Houses.Plan(286, 206, 14, 11, 6, 0, -1));
        map.AddBuilding(Houses.Plan(304, 216, 9, 12, 5, -1, 0));
        map.AddBuilding(Houses.Plan(302, 176, 10, 9, 5, -1, 0));

        Row(map, 106, 150, 1, 130, Terrain.Hedge);
        Row(map, 198, 214, 1, 74, Terrain.Hedge);
        Row(map, 136, 184, 100, 1, Terrain.LowWall);
        Row(map, 272, 214, 1, 26, Terrain.LowWall);
        Row(map, 314, 186, 1, 50, Terrain.LowWall);
        Row(map, 344, 150, 1, 60, Terrain.Hedge);
        Plant(map);
        return map;
    }

    private static float Height(Vector2 p)
    {
        var land = 4 + 1.6f * MathF.Sin(p.X * 0.016f + 0.7f) * MathF.Cos(p.Y * 0.013f) + 0.3f * MathF.Sin(p.X * 0.06f + p.Y * 0.045f);
        var yard = 2.5f * Smooth(1 - Vector2.Distance(p, Outpost) / 70);
        return land + yard - DitchDepth * Smooth(1.6f - Distance(p, Ditch) / DitchWidth * 1.6f);
    }

    private static void Plant(GameMap map)
    {
        var random = new RandomStream(231, 0);
        for (var z = 2; z < Size - 3; z += 4)
            for (var x = 2; x < Size - 3; x += 4)
            {
                var place = new Vector2(x + random.Next() * 3, z + random.Next() * 3);
                var edge = 134 + 7 * MathF.Sin(place.X * 0.05f) + 4 * MathF.Sin(place.X * 0.16f);
                var isWood = place.Y < edge && place.Y > 42 && place.X is > 108 and < 272
                    || place.X < 26 + 6 * MathF.Sin(place.Y * 0.05f)
                    || Vector2.Distance(place, new Vector2(250, 420)) < 70;
                // Willows and bushes stand along the ditch, though not everywhere.
                var isBank = Distance(place, Ditch) is > 4 and < 9 && random.Next() < 0.45f;
                if (!(isWood && random.Next() > 0.22f) && !isBank || Distance(place, Road) < 7 || Distance(place, WoodTrack) < 4) continue;
                Tree(map, place);
            }
        Vector2[] single = [new(150, 200), new(176, 226), new(232, 184), new(244, 226), new(262, 168), new(330, 172), new(356, 226), new(380, 150), new(98, 176), new(48, 236)];
        foreach (var place in single) Tree(map, place);
    }
}
