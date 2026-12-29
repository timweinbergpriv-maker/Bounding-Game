using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The village below the dam: the slope of the dam in the east, the houses along the road, a wooded hillside
/// in the north and the stream in the south. The road leaves in the west, towards the depot.
/// </summary>
internal static class OberlauveGround
{
    public const int Size = 400;

    /// <summary>In the morning fog hardly anything can be made out a hundred metres away.</summary>
    private const float Sight = 115;

    private const float WaterLevel = 0.2f;
    private const float RoadWidth = 5;
    private const float TrackWidth = 3;
    private const float DamHeight = 14;
    private const float DamFoot = 344;
    private const float DamCrest = 386;

    /// <summary>The way of the enemy: from the crest of the dam through the village to the depot.</summary>
    public static readonly Vector2[] Road =
        [new(399, 118), new(391, 122), new(372, 150), new(352, 190), new(330, 204), new(292, 201), new(232, 206), new(150, 215), new(84, 211), new(0, 217)];

    /// <summary>For timber: through the wood on the hillside and down behind the houses.</summary>
    public static readonly Vector2[] Track =
        [new(391, 122), new(366, 82), new(318, 72), new(262, 96), new(214, 120), new(186, 152), new(172, 212)];

    private static readonly Vector2[] SawmillLane = [new(112, 212), new(96, 240), new(72, 258)];

    private static readonly Vector2[] Stream =
        [new(344, 262), new(300, 276), new(246, 268), new(190, 286), new(132, 280), new(76, 300), new(30, 292), new(-4, 300)];

    /// <summary>The yard of the sawmill, where the platoon meets again.</summary>
    public static readonly Vector2 Sawmill = new(66, 258);

    /// <summary>Where the road leaves the map. Whoever stands here cuts the depot off.</summary>
    public static readonly Vector2 RoadOut = new(34, 215);

    /// <summary>The middle of the village.</summary>
    public static readonly Vector2 Village = new(262, 204);

    /// <summary>Where the track comes out of the wood.</summary>
    public static readonly Vector2 TrackEnd = new(190, 146);

    public static readonly Vector2 GateHouse = new(338, 172);

    public static GameMap Create()
    {
        var map = new GameMap(Size, Size) { Sight = Sight, WaterLevel = WaterLevel };
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, Height(new Vector2(x, z)));

        map.Fill(206, 224, 74, 30, Terrain.Field);
        map.Fill(120, 226, 62, 42, Terrain.Field);
        map.Fill(96, 150, 66, 46, Terrain.Field);
        map.Fill(10, 226, 34, 44, Terrain.Field);
        map.Fill(214, 296, 96, 60, Terrain.Field);
        map.Fill(60, 326, 110, 50, Terrain.Field);

        Lay(map, Stream, 5, Terrain.Shallows);
        Lay(map, Track, TrackWidth, Terrain.Road);
        Lay(map, SawmillLane, TrackWidth, Terrain.Road);
        Lay(map, Road, RoadWidth, Terrain.Road);

        BuildVillage(map);
        BuildSawmill(map);
        map.AddBuilding(Houses.Plan(334, 164, 6, 5, 3.6f, 0, 1));

        Plant(map);
        return map;
    }

    private static float Height(Vector2 p)
    {
        // The valley falls a little towards the west, as the stream does.
        var ground = 1.6f + 0.004f * p.X + 0.5f * MathF.Sin(p.X * 0.041f + 0.5f) * MathF.Cos(p.Y * 0.035f) + 0.15f * MathF.Sin(p.X * 0.12f + p.Y * 0.09f);
        ground += 24 * Smooth((150 - p.Y) / 170) * (0.85f + 0.15f * MathF.Sin(p.X * 0.028f));
        ground += 7 * Smooth((p.Y - 312) / 110);
        ground = MathF.Max(ground, DamHeight * Smooth((p.X - DamFoot) / (DamCrest - DamFoot)) + 1.6f);

        var toStream = Distance(p, Stream) - 2.5f;
        if (toStream < 0) return WaterLevel - 0.25f;
        var bank = WaterLevel + 0.35f;
        return toStream < 24 ? bank + (ground - bank) * Smooth(toStream / 24) : ground;
    }

    private static void BuildVillage(GameMap map)
    {
        // Along the road, the gables towards it, as in a place that was never planned. Every front door looks at the road.
        (int X, int Z, int Width, int Depth, float Height)[] houses =
        [
            (302, 184, 10, 9, 5.5f), (306, 209, 9, 12, 6), (282, 180, 9, 12, 6), (284, 209, 12, 9, 5.5f), (262, 186, 11, 9, 6),
            (263, 212, 9, 11, 5.5f), (242, 183, 9, 13, 6.5f), (240, 214, 13, 9, 6), (221, 188, 11, 9, 5.5f), (214, 215, 10, 12, 6),
            (199, 189, 10, 11, 6), (192, 218, 11, 8, 5), (287, 158, 14, 9, 5), (246, 158, 9, 8, 4), (212, 164, 15, 9, 5.5f),
        ];
        foreach (var (x, z, width, depth, height) in houses) map.AddBuilding(Houses.Plan(x, z, width, depth, height, 0, z < Village.Y ? 1 : -1));

        Row(map, 298, 180, 1, 17, Terrain.LowWall);
        Row(map, 315, 180, 1, 18, Terrain.LowWall);
        Row(map, 318, 209, 1, 16, Terrain.LowWall);
        Row(map, 276, 178, 1, 18, Terrain.Hedge);
        Row(map, 257, 180, 1, 18, Terrain.LowWall);
        Row(map, 236, 176, 1, 21, Terrain.Hedge);
        Row(map, 279, 209, 1, 15, Terrain.LowWall);
        Row(map, 257, 211, 1, 13, Terrain.LowWall);
        Row(map, 230, 212, 1, 12, Terrain.Hedge);
        Row(map, 206, 224, 74, 1, Terrain.LowWall);
        Row(map, 280, 225, 38, 1, Terrain.Hedge);
        Row(map, 208, 178, 28, 1, Terrain.LowWall);
        Row(map, 240, 174, 58, 1, Terrain.LowWall);
        Row(map, 206, 254, 74, 1, Terrain.Hedge);
        Row(map, 182, 226, 1, 42, Terrain.Hedge);
        Row(map, 162, 150, 1, 46, Terrain.Hedge);
        Row(map, 96, 150, 66, 1, Terrain.LowWall);
    }

    private static void BuildSawmill(GameMap map)
    {
        map.AddBuilding(Houses.Plan(42, 246, 20, 10, 6.5f, 0, 1));
        map.AddBuilding(Houses.Plan(46, 272, 12, 8, 5, 0, -1));
        // Stacks of boards, as high as a man's chest.
        map.Fill(76, 266, 8, 2, Terrain.LowWall);
        map.Fill(76, 271, 8, 2, Terrain.LowWall);
        map.Fill(84, 247, 2, 7, Terrain.LowWall);
        map.Fill(66, 278, 7, 2, Terrain.LowWall);
        Row(map, 90, 252, 1, 30, Terrain.Hedge);
    }

    private static void Plant(GameMap map)
    {
        var random = new RandomStream(12, 0);
        for (var z = 3; z < 142; z += 4)
        {
            for (var x = 3; x < 384; x += 4)
            {
                var place = new Vector2(x + random.Next() * 4 - 2, z + random.Next() * 4 - 2);
                var edge = 126 + 9 * MathF.Sin(x * 0.05f) + 5 * MathF.Sin(x * 0.17f);
                if (place.Y > edge || Distance(place, Track) < 4.5f || Distance(place, Road) < 9 || random.Next() < 0.14f) continue;
                Tree(map, place);
            }
        }
        // Alders along the stream, an orchard behind the houses, and the wood on the other side of the valley.
        for (var i = 0; i < Stream.Length - 1; i++)
        {
            for (var step = 0f; step < 1; step += 0.16f)
            {
                var side = (int)(step * 100 + i) % 2 == 0 ? 6 : -6;
                Tree(map, Vector2.Lerp(Stream[i], Stream[i + 1], step) + new Vector2(0, side));
            }
        }
        for (var z = 150; z < 172; z += 7)
            for (var x = 258; x < 284; x += 7) Tree(map, new Vector2(x, z));
        for (var z = 368; z < 398; z += 4)
            for (var x = 4; x < 396; x += 4)
                if (random.Next() > 0.14f) Tree(map, new Vector2(x + random.Next() * 4 - 2, z + random.Next() * 4 - 2));
        for (var x = 8; x < 190; x += 14) Tree(map, new Vector2(x, 206 - x % 3));
    }

    private static void Tree(GameMap map, Vector2 place)
    {
        var (x, z) = ((int)place.X, (int)place.Y);
        if (map.Contains(x, z) && map[x, z] is Terrain.Grass or Terrain.Field) map.Set(x, z, Terrain.Tree);
    }

    /// <summary>Roads and streams, as wide everywhere however they run.</summary>
    private static void Lay(GameMap map, Vector2[] way, float width, Terrain terrain)
    {
        for (var z = 0; z < Size; z++)
            for (var x = 0; x < Size; x++)
                if (Distance(new Vector2(x + 0.5f, z + 0.5f), way) <= width / 2) map.Set(x, z, terrain);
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

    private static float Distance(Vector2 p, Vector2[] way)
    {
        var least = float.MaxValue;
        for (var i = 1; i < way.Length; i++)
        {
            var (from, along) = (way[i - 1], way[i] - way[i - 1]);
            var share = Math.Clamp(Vector2.Dot(p - from, along) / along.LengthSquared(), 0, 1);
            least = MathF.Min(least, Vector2.Distance(p, from + along * share));
        }
        return least;
    }

    private static float Smooth(float share)
    {
        share = Math.Clamp(share, 0, 1);
        return share * share * (3 - 2 * share);
    }
}
