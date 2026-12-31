using System.Numerics;
using static Bounding.Sim.Ground;

namespace Bounding.Sim;

/// <summary>
/// The last hill of the war. In the west lies the own trench in front of a farm, in the east Höhe 231, between them bare
/// fields with one long wall halfway. In the north a wood reaches up to the shoulder of the hill, the only covered way.
/// </summary>
internal static class ZwoelfUhrGround
{
    public const int Size = 420;

    /// <summary>Haze of a thaw. From the own trench the hill is only a shadow.</summary>
    private const float Sight = 170;

    private const float Foot = 3;
    private const float TopHeight = 19;
    private const float LaneWidth = 3.5f;

    public static readonly Vector2 Top = new(306, 214);
    public const float TopReach = 34;

    /// <summary>The own position: the farm and the trench in front of it.</summary>
    public static readonly Vector2 Farm = new(92, 214);
    public const float FarmReach = 44;

    /// <summary>The own trench runs along here, from north to south.</summary>
    public const int TrenchX = 112;
    public const int TrenchFrom = 180;
    public const int TrenchTo = 248;

    /// <summary>The wall halfway between the two positions.</summary>
    public const int WallX = 196;
    private const int WallFrom = 150;
    private const int WallLength = 130;

    /// <summary>The trench of the enemy, a little below the top.</summary>
    public const int EnemyTrenchX = 292;
    public const int EnemyTrenchFrom = 192;
    public const int EnemyTrenchTo = 236;

    private static readonly Vector2[] Road = [new(66, -1), new(62, 110), new(70, 214), new(60, 320), new(68, 421)];
    private static readonly Vector2[] FieldWay = [new(70, 214), new(120, 262), new(196, 290), new(290, 296), new(360, 260), new(421, 254)];

    public static GameMap Create()
    {
        var map = new GameMap(Size, Size) { Sight = Sight };
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, Height(new Vector2(x, z)));

        // No corn stands on the fields in March, so they are meadow like everything else.
        Lay(map, Road, LaneWidth, Terrain.Road);
        Lay(map, FieldWay, LaneWidth, Terrain.Road);

        map.AddBuilding(Houses.Plan(80, 186, 13, 11, 6, 1, 0));
        map.AddBuilding(Houses.Plan(84, 222, 11, 16, 6, 1, 0));
        map.AddBuilding(Houses.Plan(46, 204, 12, 14, 5.5f, 1, 0));
        // A barn on the far side of the hill, where his reserve sleeps.
        map.AddBuilding(Houses.Plan(372, 206, 14, 12, 5.5f, -1, 0));

        Row(map, WallX, WallFrom, 1, WallLength, Terrain.LowWall);
        Row(map, 246, 246, 1, 40, Terrain.LowWall);
        Row(map, 222, 304, 1, 76, Terrain.Hedge);
        Row(map, 128, 302, 90, 1, Terrain.Hedge);
        Plant(map);
        return map;
    }

    private static float Height(Vector2 p)
    {
        var offset = p - Top;
        // Longer from north to south than across.
        var distance = MathF.Sqrt(offset.X * offset.X + offset.Y * offset.Y * 0.42f);
        var land = Foot + (TopHeight - Foot) * Smooth(1 - (distance - 16) / 92);
        return land + 0.4f * MathF.Sin(p.X * 0.045f) * MathF.Cos(p.Y * 0.037f + 0.4f) + 0.14f * MathF.Sin(p.X * 0.12f + p.Y * 0.09f);
    }

    /// <summary>How far south the wood reaches. It comes closest where the hill begins.</summary>
    private static float WoodEdge(float x) => 112 + 34 * Smooth((x - 210) / 70) - 40 * Smooth((x - 320) / 60) + 5 * MathF.Sin(x * 0.09f);

    private static void Plant(GameMap map)
    {
        var random = new RandomStream(231, 0);
        for (var z = 2; z < Size - 3; z += 4)
            for (var x = 2; x < Size - 3; x += 4)
            {
                var place = new Vector2(x + random.Next() * 3, z + random.Next() * 3);
                if (Distance(place, Road) < 6 || Distance(place, FieldWay) < 6) continue;
                var isWood = place.X > 104 && place.Y < WoodEdge(place.X)
                    || place.X < 22 + 6 * MathF.Sin(place.Y * 0.05f)
                    || Vector2.Distance(place, new Vector2(300, 404)) < 50;
                if (isWood && random.Next() > 0.22f) Tree(map, place);
            }
        Vector2[] single = [new(100, 172), new(98, 258), new(76, 248), new(152, 262), new(208, 188), new(212, 236), new(238, 214), new(256, 270), new(330, 246), new(352, 226), new(352, 190)];
        foreach (var place in single) Tree(map, place);
    }
}
