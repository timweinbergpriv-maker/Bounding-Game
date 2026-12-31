using System.Numerics;
using static Bounding.Sim.Ground;

namespace Bounding.Sim;

/// <summary>
/// The Lauve in winter, frozen from bank to bank. It runs from north to south; in the west lies the own line behind a few
/// houses, in the east three farms in which somebody could hide. Two strips of wood reach down to the ice.
/// </summary>
internal static class LauveuferGround
{
    public const int Size = 440;

    private const float IceLevel = 2;
    private const float HalfRiver = 20;
    private const float BankWidth = 14;
    private const float LaneWidth = 3;

    public static readonly Vector2[] River = [new(208, -1), new(214, 60), new(206, 122), new(212, 215), new(206, 308), new(214, 370), new(208, 441)];

    /// <summary>The own side ends here, and there the enemy's begins. In between is the ice.</summary>
    public const float WestBank = 184;
    public const float EastBank = 234;

    /// <summary>Where wood comes down to the river on both sides.</summary>
    public static readonly float[] Crossings = [122, 308];

    /// <summary>The fishermen's huts, the sawmill and the nursery: in one of them are the pilots.</summary>
    public static readonly Vector2[] Hideouts = [new(304, 96), new(322, 215), new(304, 336)];

    /// <summary>The little wood in which the scouts of the Third Platoon wait.</summary>
    public static readonly Vector2 Thicket = new(368, 156);

    private static readonly Vector2[] WestRoad = [new(128, -1), new(134, 90), new(128, 215), new(136, 340), new(130, 441)];
    private static readonly Vector2[] EastRoad = [new(352, -1), new(344, 96), new(352, 215), new(342, 336), new(350, 441)];
    private static readonly Vector2[] MillRoad = [new(352, 215), new(396, 222), new(441, 216)];

    public static GameMap Create()
    {
        var map = new GameMap(Size, Size) { Conditions = new(Daylight.Night, Weather.Snow), Scenery = Scenery.Winter, Covers = [.. Ice()] };
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, Height(new Vector2(x, z)));

        map.Fill(40, 118, 66, 80, Terrain.Field);
        map.Fill(44, 236, 62, 84, Terrain.Field);
        map.Fill(376, 250, 56, 70, Terrain.Field);
        map.Fill(376, 60, 50, 60, Terrain.Field);
        foreach (var road in new[] { WestRoad, EastRoad, MillRoad }) Lay(map, road, LaneWidth, Terrain.Road);

        // The own side: houses along the road, with the bank in view.
        map.AddBuilding(Houses.Plan(138, 160, 11, 13, 6, -1, 0));
        map.AddBuilding(Houses.Plan(140, 192, 12, 11, 6, -1, 0));
        map.AddBuilding(Houses.Plan(140, 226, 11, 13, 6, -1, 0));
        map.AddBuilding(Houses.Plan(141, 262, 12, 11, 5.5f, -1, 0));
        map.AddBuilding(Houses.Plan(108, 206, 12, 14, 6, 1, 0));

        // The fishermen's huts.
        map.AddBuilding(Houses.Plan(296, 76, 10, 9, 4.5f, 0, 1));
        map.AddBuilding(Houses.Plan(312, 80, 9, 10, 4.5f, 0, 1));
        map.AddBuilding(Houses.Plan(286, 96, 8, 11, 4.5f, 1, 0));
        // The sawmill.
        map.AddBuilding(Houses.Plan(308, 190, 22, 11, 6, 0, 1));
        map.AddBuilding(Houses.Plan(300, 210, 10, 14, 5.5f, 1, 0));
        // The nursery.
        map.AddBuilding(Houses.Plan(296, 346, 18, 10, 5, 0, -1));
        map.AddBuilding(Houses.Plan(284, 322, 9, 13, 5, 1, 0));
        foreach (var yard in Hideouts) Row(map, (int)yard.X + 14, (int)yard.Y - 12, 1, 26, Terrain.LowWall);

        Row(map, 262, 60, 1, 60, Terrain.Hedge);
        Row(map, 264, 196, 1, 44, Terrain.LowWall);
        Row(map, 262, 306, 1, 60, Terrain.Hedge);
        Row(map, 170, 178, 1, 74, Terrain.LowWall);
        Row(map, 366, 248, 1, 74, Terrain.Hedge);
        Plant(map);
        return map;
    }

    /// <summary>Circles side by side down the river, a little narrower than the flat ground.</summary>
    private static IEnumerable<CoveredArea> Ice()
    {
        for (var leg = 1; leg < River.Length; leg++)
            for (var share = 0f; share < 1; share += 0.1f)
                yield return new CoveredArea(Vector2.Lerp(River[leg - 1], River[leg], share), HalfRiver - 1, Covering.Ice);
    }

    private static float Height(Vector2 p)
    {
        var land = 5.4f + 0.7f * MathF.Sin(p.X * 0.021f + 0.5f) * MathF.Cos(p.Y * 0.019f) + 0.25f * MathF.Sin(p.X * 0.07f + p.Y * 0.05f);
        land += 5 * Smooth((110 - p.X) / 110) + 4 * Smooth((p.X - 350) / 90);
        return IceLevel + (land - IceLevel) * Smooth((Distance(p, River) - HalfRiver) / BankWidth);
    }

    public static bool IsOnIce(Vector2 place) => Distance(place, River) < HalfRiver;

    private static void Plant(GameMap map)
    {
        var random = new RandomStream(271, 0);
        for (var z = 2; z < Size - 3; z += 4)
            for (var x = 2; x < Size - 3; x += 4)
            {
                var place = new Vector2(x + random.Next() * 3, z + random.Next() * 3);
                var toRiver = Distance(place, River);
                if (toRiver < HalfRiver + 3 || Distance(place, WestRoad) < 5 || Distance(place, EastRoad) < 5 || Distance(place, MillRoad) < 5) continue;
                var isStrip = Crossings.Any(at => MathF.Abs(place.Y - at) < 17 + 4 * MathF.Sin(place.X * 0.1f)) && toRiver < 74;
                var isWood = isStrip
                    || Vector2.Distance(place, Thicket) < 26
                    || place.X < 24 + 6 * MathF.Sin(place.Y * 0.05f)
                    || Vector2.Distance(place, new Vector2(390, 400)) < 56;
                if (isWood ? random.Next() > 0.3f : toRiver < HalfRiver + 12 && random.Next() < 0.1f) Tree(map, place);
            }
        Vector2[] single = [new(98, 166), new(100, 260), new(158, 212), new(160, 246), new(276, 176), new(336, 246), new(278, 372), new(330, 66), new(366, 214)];
        foreach (var place in single) Tree(map, place);
    }
}
