using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Lauvebrück: the river splits around an island with the church and the oldest houses. The town stands on both
/// banks, with quays along the water. Six bridges lead across: four over the island, one north and one south of the town.
/// </summary>
internal static class RiverTownMap
{
    private const int Size = 600;
    private const float WaterLevel = 1;
    private const float MainRoad = 5;
    private const float Lane = 3.6f;

    /// <summary>The western arm. The eastern one is the same, turned around the middle; where both run together the river is one.</summary>
    private static readonly Vector2[] WestArm =
        [new(330, 0), new(318, 90), new(296, 170), new(256, 232), new(245, 285), new(247, 330), new(262, 372), new(304, 430), new(282, 510), new(270, 600)];

    public static GameMap Create()
    {
        var plan = new LandPlan(Size, 71);
        var hills = new Noise(911);
        plan.Shape(p =>
        {
            var turned = new Vector2(Size, Size) - p;
            var rolling = (hills.Layered(p.X / 110, p.Y / 110, 3) + hills.Layered(turned.X / 110, turned.Y / 110, 3)) / 2;
            // Flat meadows by the river, higher ground towards the borders in the west and east.
            var toRiver = MathF.Abs(p.X - 300);
            return 3.1f + 0.6f * rolling + LandPlan.Ease(toRiver, 130, 290) * (6 + 5 * rolling);
        });

        Vector2[] eastArm = [.. WestArm.Reverse().Select(point => new Vector2(Size, Size) - point)];
        plan.Fill(WaterLevel,
            plan.Water(true, true, 17, WestArm), plan.Water(true, true, 17, eastArm),
            plan.Water(false, false, 3.4f, new(0, 172), new(60, 178), new(120, 166), new(180, 176), new(240, 160), new(294, 164)),
            plan.Water(false, false, 3.4f, new(306, 436), new(360, 440), new(420, 424), new(480, 434), new(540, 422), new(600, 428)));

        plan.Twice(() => LayRoads(plan));
        plan.Twice(() => BuildTown(plan));
        plan.Twice(() => BuildMill(plan));
        plan.Twice(() => BuildFarm(plan));
        BuildIsland(plan);
        plan.Settle();

        plan.Twice(() => Enclose(plan));
        plan.Gardens(0.5f, 8);
        plan.Twice(() => Plant(plan));
        plan.Banks(p => p.Y is > 215 and < 385 && (p.X < 262 || p.X > 338));
        plan.Tidy();
        plan.Mirror(fromWest: true);
        plan.Point(300, 300);
        return plan.ToMap();
    }

    private static void LayRoads(LandPlan plan)
    {
        var island = plan.Bridge(245, 286);
        var second = plan.Bridge(252, 346);
        var north = plan.Bridge(318, 96);
        var south = plan.Bridge(282, 504);

        // From the border through the town to the island.
        plan.Road(MainRoad, new(0, 296), new(50, 300), new(100, 292), new(150, island.First.Y), new(island.First.X, island.First.Y));
        plan.Road(MainRoad, island.First, island.Second, new(280, island.Second.Y));
        plan.Road(MainRoad, new(280, island.Second.Y), new(286, 300), new(300, 300));
        plan.Road(Lane, new(150, second.First.Y), second.First, second.Second, new(282, second.Second.Y), new(284, 320), new(286, 300));
        // Along the river from north to south.
        plan.Road(MainRoad, new(186, 0), new(178, 50), new(182, 98), new(184, 150), new(176, 210), new(176, 286));
        plan.Road(MainRoad, new(176, 286), new(176, 380), new(164, 420), new(134, 462), new(128, 500), new(140, 552), new(134, 600));
        plan.Road(MainRoad, new(182, 98), new(230, 92), new(270, north.First.Y), north.First, north.Second);
        // The streets of the town.
        plan.Road(Lane, new(136, 242), new(176, 238), new(212, 232));
        plan.Road(Lane, new(136, 242), new(131, 292), new(134, 330), new(150, second.First.Y));
        plan.Road(Lane, new(212, 232), new(215, 285), new(214, 330), new(220, 374));
        plan.Road(Lane, new(220, 374), new(176, 380));
        plan.Road(Lane, south.First, new(236, 502), new(180, 508), new(130, 494));
        plan.Road(Lane, new(128, 500), new(70, 508), new(30, 470), new(0, 462));
        plan.Square(162, 292, 34, 26);
        plan.Point(177, 300);
        plan.Point(262, 94);
        plan.Point(129, 494);
    }

    private static void BuildTown(LandPlan plan)
    {
        // The town hall looks over the market, warehouses stand on the quay.
        plan.House(181, 321, 20, 12, 7.5f, 0, -1);
        plan.House(220, 246, 9, 20, 6.5f, -1, 0);
        plan.House(220, 303, 9, 22, 6.5f, -1, 0);
        plan.Houses(new(178, 286), new(214, 286), (1, 3), (4, 5), 0.8f);
        plan.Houses(new(134, 287), new(174, 287), (1, 4), (4, 5), 0.7f);
        plan.Houses(new(176, 196), new(176, 282), (1, 4), (4, 6), 0.6f);
        plan.Houses(new(138, 242), new(210, 233), (2, 5), (4, 6), 0.45f);
        plan.Houses(new(135, 244), new(132, 340), (2, 7), (4, 7), 0.3f);
        plan.Houses(new(152, 346), new(214, 346), (1, 4), (4, 5), 0.5f);
        plan.Houses(new(214, 236), new(216, 370), (1, 4), (4, 5), 0.6f, sides: -1);
        plan.Houses(new(176, 350), new(176, 396), (3, 7), (5, 8), 0.2f);
        plan.Houses(new(84, 294), new(128, 294), (5, 10), (6, 10), 0.2f);
    }

    private static void BuildMill(LandPlan plan)
    {
        plan.House(276, 72, 12, 14, 7.5f, -1, 0);
        plan.House(246, 104, 18, 10, 4.5f, 0, -1);
        plan.Houses(new(196, 94), new(270, 94), (4, 9), (5, 9), 0.4f);
        plan.Houses(new(182, 70), new(182, 130), (8, 14), (6, 9), 0.2f, sides: -1);
    }

    private static void BuildFarm(LandPlan plan)
    {
        plan.House(142, 470, 10, 12, 6, -1, 0);
        plan.House(100, 482, 18, 9, 5, 0, 1);
        plan.House(104, 512, 9, 16, 5, 0, -1);
        plan.House(140, 508, 14, 8, 4.5f, -1, 0);
    }

    private static void BuildIsland(LandPlan plan)
    {
        // The church and the old monastery school face each other across the yard, everything else huddles around them.
        plan.Square(287, 291, 26, 18);
        plan.Twice(() => plan.House(296, 268, 10, 19, 9, 0, 1));
        plan.Twice(() =>
        {
            plan.Houses(new(258, 286), new(280, 286), (1, 2), (4, 5), 0.6f);
            plan.Houses(new(284, 304), new(284, 344), (1, 3), (4, 5), 0.6f);
            plan.Houses(new(262, 346), new(282, 346), (1, 2), (4, 5), 0.4f);
        });
    }

    private static void Enclose(LandPlan plan)
    {
        // The wall of the quay, and the one around the churchyard.
        plan.Fence(Terrain.LowWall, new(236, 236), new(234, 262), new(231, 280));
        plan.Fence(Terrain.LowWall, new(231, 292), new(233, 320), new(237, 340));
        plan.Fence(Terrain.LowWall, new(240, 352), new(247, 374), new(262, 396));
        plan.Fence(Terrain.LowWall, new(96, 466), new(156, 464), new(158, 530), new(98, 532), new(96, 466));
        plan.Fence(Terrain.LowWall, new(240, 118), new(268, 120), new(290, 112));
    }

    private static void Plant(LandPlan plan)
    {
        plan.Field(new(10, 200), new(112, 196), new(116, 280), new(12, 284));
        plan.Field(new(14, 312), new(84, 318), new(112, 370), new(106, 440), new(20, 446));
        plan.Field(new(20, 30), new(160, 24), new(166, 88), new(24, 100));
        plan.Field(new(200, 18), new(296, 16), new(290, 60), new(202, 74));
        plan.Field(new(154, 440), new(250, 412), new(262, 470), new(160, 474));
        plan.Field(new(160, 556), new(250, 548), new(250, 590), new(152, 592));

        plan.Wood(1, new(18, 108), new(96, 104), new(140, 128), new(150, 154), new(70, 160), new(10, 154));
        plan.Wood(1, new(4, 520), new(60, 526), new(100, 552), new(108, 598), new(2, 598));
        plan.Wood(0.8f, new(196, 130), new(236, 128), new(250, 150), new(200, 156));
        plan.Wood(0.9f, new(176, 520), new(240, 514), new(256, 536), new(180, 546));

        // Gardens and old trees at both ends of the island.
        plan.Wood(0.55f, new(272, 366), new(300, 360), new(322, 372), new(306, 408), new(292, 400));
        plan.Orchard(296, 326, 20, 22);
        plan.Fence(Terrain.LowWall, new(262, 358), new(318, 358));
        plan.Fence(Terrain.Hedge, new(292, 324), new(322, 324), new(322, 352));

        plan.Trees(9, false, new(4, 290), new(48, 294), new(84, 286));
        plan.Trees(10, false, new(171, 40), new(175, 96));
        plan.Trees(4.5f, true, new(14, 198), new(112, 192));
        plan.Trees(5, true, new(118, 372), new(112, 446));
        plan.Trees(5, true, new(158, 480), new(262, 474));
        plan.Trees(5, true, new(112, 30), new(116, 92));
        plan.Fence(Terrain.Hedge, new(14, 300), new(84, 312), new(116, 366));
        plan.Fence(Terrain.Hedge, new(200, 78), new(236, 76));
        plan.Fence(Terrain.Hedge, new(60, 200), new(62, 280));
        plan.Orchard(86, 206, 34, 56);
        plan.Orchard(188, 392, 30, 22);
    }
}
