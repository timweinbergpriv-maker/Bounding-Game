using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Altenwall: a German country town. The old town lies on level ground inside what is left of its wall, with crooked lanes,
/// houses wall to wall and yards behind them. Church and town hall face each other across the market. An avenue runs
/// around the wall. Outside there are a suburb at each gate, a manor with its park and a brick factory.
/// </summary>
internal static class OldTownMap
{
    private const int Size = 600;
    private const float MainRoad = 6;
    private const float Street = 5;
    private const float Lane = 4;

    /// <summary>The wall of the old town around its western half, from the northern gate to the southern one. The street inside it runs along it.</summary>
    private static readonly Vector2[] Wall =
        [new(300, 194), new(268, 195), new(236, 203), new(210, 220), new(194, 246), new(189, 280), new(190, 312), new(200, 350), new(219, 382), new(246, 401), new(274, 406)];

    private static readonly Vector2[] MainStreet = [new(186, 287), new(214, 291), new(242, 289), new(272, 296)];
    private static readonly Vector2[] SouthStreet = [new(284, 320), new(280, 346), new(275, 372), new(281, 408)];
    private static readonly Vector2[] NorthLane = [new(212, 232), new(246, 243), new(276, 245), new(300, 241), new(323, 234)];
    private static readonly Vector2[] SouthLane = [new(211, 350), new(242, 340), new(262, 344), new(280, 346)];
    private static readonly Vector2[] CrossLane = [new(254, 208), new(250, 244), new(243, 268), new(247, 290), new(239, 316), new(242, 340), new(252, 392)];
    private static readonly Vector2[] InsideWallNorth = [new(236, 212), new(268, 205), new(300, 204), new(332, 202)];
    private static readonly Vector2[] InsideWallWest = [new(217, 225), new(204, 250), new(199, 282), new(200, 310), new(209, 346), new(225, 374)];
    private static readonly Vector2[] InsideWallSouth = [new(225, 374), new(249, 391), new(268, 398), new(281, 397)];

    private static readonly HouseLook[] OldTown = [HouseLook.Townhouse, HouseLook.Timbered, HouseLook.Townhouse];

    public static GameMap Create()
    {
        var plan = new LandPlan(Size, 137);
        var hills = new Noise(733);
        plan.Shape(p => HeightAt(p, hills));

        plan.Twice(() => LayStreets(plan));
        plan.Flatten(300, 300, 116, 8);
        plan.Square(270, 277, 60, 46);
        plan.Cover(Covering.Cobbles, 300, 300, 122);
        plan.Twice(() => plan.Cover(Covering.Cobbles, 150, 488, 34));
        plan.Looks = [HouseLook.Church];
        plan.House(289, 250, 22, 13, 9, 0, 1);
        plan.Looks = [HouseLook.TownHall];
        plan.House(289, 337, 22, 13, 9, 0, -1);
        plan.Twice(() => BuildOldTown(plan));
        plan.Twice(() => BuildSuburb(plan));
        plan.Twice(() => BuildManor(plan));
        plan.Twice(() => BuildFactory(plan));
        plan.Settle();

        plan.Twice(() => Enclose(plan));
        plan.Twice(() => Plant(plan));
        plan.Tidy();
        plan.Mirror(fromWest: true);
        plan.Point(300, 300);
        return plan.ToMap();
    }

    private static float HeightAt(Vector2 p, Noise hills)
    {
        var turned = new Vector2(Size) - p;
        var rolling = (hills.Layered(p.X / 130, p.Y / 130, 3) + hills.Layered(turned.X / 130, turned.Y / 130, 3)) / 2;
        var land = 6 + 7 * rolling;
        // The town stands on level ground.
        var beyond = Vector2.Distance(p, new(300)) - 118;
        return land + (8 - land) * (1 - LandPlan.Ease(beyond, 0, 70));
    }

    private static void LayStreets(LandPlan plan)
    {
        // From the western border through the suburb and the gate to the market.
        plan.Road(MainRoad, [new(0, 308), new(50, 303), new(100, 296), new(150, 290), .. MainStreet]);
        // From the market through the southern gate.
        plan.Road(MainRoad, [.. SouthStreet, new(288, 460), new(286, 500), new(276, 550), new(280, 600)]);
        plan.Road(Lane, [.. InsideWallNorth.Reverse(), .. InsideWallWest, .. InsideWallSouth[1..]]);
        plan.Road(Lane, NorthLane);
        plan.Road(Lane, SouthLane);
        plan.Road(Lane, CrossLane);
        // The suburb.
        plan.Road(Street, new(130, 293), new(130, 240), new(136, 200), new(150, 130));
        plan.Road(Street, new(130, 293), new(130, 350), new(140, 410), new(150, 488));
        plan.Road(Lane, new(130, 240), new(92, 246), new(86, 298));
        // Manor and factory with their ways to the country roads.
        plan.Road(Street, new(150, 130), new(146, 70), new(156, 0));
        plan.Road(Street, new(150, 130), new(220, 116), new(280, 108), new(312, 110));
        plan.Road(Street, new(0, 470), new(60, 478), new(150, 488), new(220, 494), new(286, 500));
        plan.Road(Street, new(150, 488), new(146, 546), new(152, 600));
        plan.Point(131, 293);
        plan.Point(150, 131);
        plan.Point(150, 488);
    }

    private static void BuildOldTown(LandPlan plan)
    {
        // Towers of the wall: one on each side of a gate, and where it turns.
        plan.Looks = [HouseLook.Tower];
        plan.House(184, 274, 7, 7, 8.5f, 1, 0);
        plan.House(184, 293, 7, 7, 8.5f, 1, 0);
        plan.House(270, 403, 7, 7, 8.5f, 0, -1);
        plan.House(286, 403, 7, 7, 8.5f, 0, -1);
        plan.House(205, 209, 7, 7, 8.5f, 1, 0);
        plan.House(203, 370, 7, 7, 8.5f, 1, 0);

        plan.Looks = OldTown;
        // Around the market.
        plan.Terrace([new(270, 270), new(270, 330)], 300, 326, -1, 1, (9, 11), (4, 5));
        plan.Terrace([new(240, 277), new(300, 277)], 256, 286, -1, 1, (9, 10), (4, 5));
        plan.Terrace(MainStreet, 208, 239, -1, 4, (9, 11), (3, 4));
        plan.Terrace(MainStreet, 208, 238, 1, 4, (9, 11), (3, 4));
        plan.Terrace(MainStreet, 250, 270, 1, 4, (9, 10), (3, 4));
        plan.Terrace(SouthStreet, 326, 341, -1, 4, (9, 10), (2, 3));
        plan.Terrace(SouthStreet, 350, 391, -1, 4, (9, 11), (3, 4));
        plan.Terrace(SouthStreet, 352, 391, 1, 4, (9, 11), (3, 4));
        // The lanes.
        plan.Terrace(NorthLane, 218, 246, -1, 3, (8, 10), (3, 4));
        plan.Terrace(NorthLane, 256, 299, -1, 3, (8, 10), (3, 5));
        plan.Terrace(NorthLane, 214, 244, 1, 3, (8, 11), (3, 4));
        plan.Terrace(NorthLane, 253, 285, 1, 3, (8, 10), (3, 4));
        plan.Terrace(SouthLane, 214, 236, -1, 3, (8, 10), (2, 4));
        plan.Terrace(SouthLane, 246, 268, -1, 3, (8, 10), (2, 4));
        plan.Terrace(SouthLane, 218, 239, 1, 3, (8, 10), (2, 4));
        plan.Terrace(SouthLane, 248, 270, 1, 3, (8, 10), (2, 4));
        plan.Terrace(CrossLane, 250, 284, -1, 3, (8, 10), (3, 4));
        plan.Terrace(CrossLane, 250, 286, 1, 3, (8, 10), (3, 4));
        plan.Terrace(CrossLane, 296, 334, -1, 3, (8, 10), (3, 4));
        plan.Terrace(CrossLane, 296, 334, 1, 3, (8, 10), (3, 4));
        plan.Terrace(CrossLane, 348, 384, -1, 3, (8, 10), (3, 4));
        plan.Terrace(CrossLane, 348, 386, 1, 3, (8, 10), (3, 4));
        // Along the inside of the wall.
        plan.Terrace(InsideWallNorth, 226, 250, 1, 3, (7, 9), (2, 4));
        plan.Terrace(InsideWallNorth, 258, 299, 1, 3, (7, 9), (3, 5));
        plan.Terrace(InsideWallWest, 240, 280, 1, 3, (7, 10), (2, 4));
        plan.Terrace(InsideWallWest, 296, 342, 1, 3, (7, 10), (2, 4));
        plan.Terrace(InsideWallWest, 354, 374, 1, 3, (7, 9), (2, 4));
        plan.Terrace(InsideWallSouth, 232, 270, -1, 3, (7, 9), (2, 4));
    }

    private static void BuildSuburb(LandPlan plan)
    {
        plan.Looks = [HouseLook.Farmhouse, HouseLook.Townhouse, HouseLook.Farmhouse];
        plan.Houses(new(92, 297), new(126, 295), (5, 9), (7, 9), 0.6f);
        plan.Houses(new(136, 293), new(178, 293), (5, 9), (7, 9), 0.7f);
        plan.Houses(new(130, 222), new(130, 282), (5, 9), (7, 9), 0.4f);
        plan.Houses(new(130, 306), new(131, 366), (5, 9), (7, 9), 0.4f);
        plan.Houses(new(89, 252), new(88, 286), (6, 10), (7, 9), 0.2f, sides: -1);
    }

    private static void BuildManor(LandPlan plan)
    {
        // The manor looks over its yard, stables and barns close it on both sides.
        plan.Looks = [HouseLook.TownHall];
        plan.House(168, 134, 12, 24, 7.5f, -1, 0);
        plan.Looks = [HouseLook.Timbered];
        plan.House(158, 172, 22, 10, 5, 0, -1);
        plan.House(112, 116, 11, 24, 5, 1, 0);
        plan.House(116, 150, 20, 10, 5, 0, -1);
        plan.House(120, 92, 16, 9, 4.5f, 0, 1);
    }

    private static void BuildFactory(LandPlan plan)
    {
        plan.Looks = [HouseLook.Hall];
        plan.House(160, 454, 30, 14, 7, 0, 1);
        plan.House(100, 456, 34, 13, 5, 0, 1);
        plan.House(160, 508, 26, 16, 7, 0, -1);
        plan.House(118, 502, 13, 28, 5, 1, 0);
        plan.House(196, 466, 12, 18, 5, 0, 1);
        plan.House(160, 532, 12, 9, 4.5f, -1, 0);
        plan.Looks = [HouseLook.Farmhouse];
        // Sheds of the allotments.
        foreach (var (x, z) in ((int, int)[])[(214, 440), (236, 440), (258, 440), (214, 464), (236, 464), (258, 464)]) plan.House(x, z, 6, 5, 3, 0, 1);
    }

    private static void Enclose(LandPlan plan)
    {
        // Fountains on the market.
        plan.Basin(281, 288, 5);
        // What is left of the town wall.
        plan.Fence(Terrain.LowWall, [.. Wall, new(300, 406)]);
        // The manor with its park, and the yard of the factory.
        plan.Fence(Terrain.LowWall, new(106, 86), new(188, 86), new(190, 188), new(108, 188), new(106, 86));
        plan.Fence(Terrain.LowWall, new(94, 448), new(208, 446), new(212, 546), new(96, 546), new(94, 448));
        // The graveyard before the northern wall.
        plan.Fence(Terrain.LowWall, new(222, 130), new(292, 126), new(292, 162), new(222, 164), new(222, 130));
        // Hedges between the allotments and behind the gardens of the suburb.
        for (var x = 210; x <= 276; x += 22) plan.Fence(Terrain.Hedge, new(x, 434), new(x, 484));
        for (var z = 434; z <= 484; z += 25) plan.Fence(Terrain.Hedge, new(210, z), new(276, z));
        plan.Fence(Terrain.Hedge, new(110, 214), new(110, 284));
        plan.Fence(Terrain.Hedge, new(151, 214), new(151, 274));
        plan.Fence(Terrain.Hedge, new(110, 310), new(110, 370), new(152, 374), new(152, 312));
        for (var z = 230; z <= 268; z += 19) plan.Fence(Terrain.LowWall, new(110, z), new(124, z));
        for (var z = 238; z <= 262; z += 19) plan.Fence(Terrain.LowWall, new(136, z), new(151, z));
        for (var z = 324; z <= 362; z += 19) plan.Fence(Terrain.LowWall, new(110, z), new(152, z));
    }

    private static void Plant(LandPlan plan)
    {
        // The avenue on the filled up moat.
        plan.Trees(8, false, [.. Wall.Select(p => new Vector2(300) + (p - new Vector2(300)) * 1.1f)]);
        // Lindens on the market and trees in the yards.
        plan.Trees(9, false, new(275, 284), new(275, 292));
        foreach (var (x, z) in ((int, int)[])[(219, 262), (221, 312), (222, 358), (256, 262), (254, 312), (260, 366), (270, 226)]) plan.Orchard(x, z, 10, 10);
        plan.Trees(7, true, new(292, 268), new(308, 268));

        plan.Field(new(6, 60), new(96, 50), new(100, 190), new(74, 236), new(6, 240));
        plan.Field(new(6, 322), new(100, 314), new(102, 380), new(96, 440), new(6, 456));
        plan.Field(new(166, 12), new(300, 8), new(302, 96), new(200, 104), new(160, 76));
        plan.Field(new(8, 494), new(88, 496), new(90, 560), new(8, 590));
        plan.Field(new(170, 556), new(262, 512), new(264, 592), new(168, 594));
        plan.Wood(0.7f, new(16, 6), new(140, 4), new(136, 66), new(100, 78), new(60, 40));
        plan.Wood(0.55f, new(192, 126), new(216, 122), new(214, 160), new(192, 172));
        plan.Wood(0.9f, new(160, 392), new(196, 424), new(200, 440), new(156, 440), new(150, 410));
        plan.Wood(0.9f, new(2, 246), new(60, 246), new(56, 284), new(2, 290));
        plan.Trees(8, false, new(6, 300), new(80, 293));
        plan.Trees(5, true, new(104, 60), new(106, 200));
        plan.Trees(5, true, new(60, 484), new(4, 477));
        plan.Trees(8, false, new(292, 428), new(296, 500), new(286, 550));
        plan.Trees(7, false, new(228, 136), new(286, 134));
        plan.Trees(7, false, new(228, 156), new(286, 154));
        plan.Orchard(114, 324, 7, 36);
        plan.Orchard(142, 324, 7, 36);
        plan.Orchard(62, 254, 14, 30);
    }
}
