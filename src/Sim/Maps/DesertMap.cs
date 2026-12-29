using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Ain Sahra: a town of clay around a square, with a wall, gardens under palms and two dry river beds. Wide sand lies
/// around it, where one sees far and is seen from afar. The river beds and the hollows between the dunes are the
/// covered ways, the table mountains the places to watch from.
/// </summary>
internal static class DesertMap
{
    private const int Size = 800;
    private const float MainRoad = 5;
    private const float Lane = 3.6f;

    /// <summary>The dry river bed in the western half. The other one lies opposite.</summary>
    private static readonly Vector2[] Wadi = [new(330, -20), new(318, 60), new(284, 130), new(290, 210), new(264, 290), new(276, 370), new(258, 450), new(284, 530), new(270, 620), new(296, 710), new(280, 820)];
    private static readonly Vector2[] NorthStreet = [new(346, 372), new(372, 366), new(400, 370), new(430, 364), new(454, 368)];
    private static readonly Vector2[] WestStreet = [new(362, 330), new(366, 366), new(360, 400), new(364, 436), new(358, 470)];

    public static GameMap Create()
    {
        var plan = new LandPlan(Size, 307, Scenery.Desert);
        var hills = new Noise(1201);
        plan.Shape(p => HeightAt(p, hills));

        plan.Twice(() => LayRoads(plan));
        plan.Flatten(400, 400, 101, 11);
        plan.Square(378, 384, 44, 32);
        plan.Looks = [HouseLook.Adobe];
        plan.Twice(() => BuildTown(plan));
        plan.Twice(() => BuildPlaces(plan));
        plan.Settle();

        plan.Twice(() => Enclose(plan));
        plan.Twice(() => Plant(plan));
        plan.Tidy();
        plan.Mirror(fromWest: true);
        plan.Point(400, 400);
        return plan.ToMap();
    }

    private static float HeightAt(Vector2 p, Noise hills)
    {
        var turned = new Vector2(Size) - p;
        var rolling = (hills.Layered(p.X / 150, p.Y / 150, 3) + hills.Layered(turned.X / 150, turned.Y / 150, 3)) / 2;
        var land = 9 + 4 * rolling;
        // Dunes: long crests across the wind, steep on one side. They run out around everything that people have built.
        var dunes = MathF.Max(Dunes(p, hills) * DunesAt(p), Dunes(turned, hills) * DunesAt(turned));
        land += dunes;
        // Table mountains: steep rocks and a level top with a slope that can be climbed.
        land += MathF.Max(Table(p, hills), Table(turned, hills));
        // The town and the villages stand on level ground.
        land = Level(land, 11, Vector2.Distance(p, new(400)), 103, 135);
        foreach (var (place, height, size) in ((Vector2, float, float)[])[(new(160, 402), 10, 44), (new(196, 176), 10, 46), (new(396, 196), 8, 46)])
            land = Level(land, height, MathF.Min(Vector2.Distance(p, place), Vector2.Distance(turned, place)), size, size + 50);
        var toWadi = MathF.Min(LandPlan.Distance(p, Wadi), LandPlan.Distance(turned, Wadi)) + 5 * rolling;
        return land - 4.6f * (1 - LandPlan.Ease(toWadi, 7, 21));
    }

    private static float Dunes(Vector2 p, Noise hills)
    {
        var along = (p.X * 0.86f + p.Y * 0.5f + 22 * hills.Layered(p.X / 90 + 7, p.Y / 90, 2)) / 46;
        var share = along - MathF.Floor(along);
        // Up slowly over two thirds of the way, then down quickly.
        var crest = share < 0.68f ? LandPlan.Ease(share, 0, 0.68f) : 1 - LandPlan.Ease(share, 0.68f, 1);
        return 5.5f * crest * (0.65f + 0.7f * hills.Layered(p.X / 70, p.Y / 70 + 31, 2));
    }

    private static float DunesAt(Vector2 p) =>
        1 - LandPlan.Ease(MathF.Min(MathF.Min(Vector2.Distance(p, new(90, 290)) - 70, Vector2.Distance(p, new(80, 520)) - 60), Vector2.Distance(p, new(210, 730)) - 60), 0, 70);

    private static float Table(Vector2 p, Noise hills)
    {
        var ragged = 26 * hills.Layered(p.X / 52 + 3, p.Y / 52, 3);
        var fort = 21 * (1 - LandPlan.Ease(Vector2.Distance(p, new(196, 612)) + ragged, 46, 88));
        var watch = 26 * (1 - LandPlan.Ease(Vector2.Distance(p, new(70, 60)) + ragged, 30, 74));
        return MathF.Max(fort, watch);
    }

    private static float Level(float land, float height, float distance, float whole, float gone) =>
        height + (land - height) * LandPlan.Ease(distance, whole, gone);

    private static void LayRoads(LandPlan plan)
    {
        // From the border past the caravanserai into the town.
        plan.Road(MainRoad, new(0, 420), new(80, 410), new(160, 402), new(220, 404), new(268, 410), new(320, 404), new(360, 400), new(400, 400));
        plan.Road(Lane, NorthStreet);
        plan.Road(Lane, WestStreet);
        plan.Road(Lane, new(400, 400), new(398, 366), new(404, 326), new(400, 270), new(396, 196));
        // To the village in the north and the fort on its rock.
        plan.Road(Lane, new(160, 402), new(150, 320), new(172, 246), new(196, 176));
        plan.Road(Lane, new(196, 176), new(180, 100), new(196, 0));
        plan.Road(Lane, new(196, 176), new(286, 190), new(396, 196));
        plan.Road(Lane, new(160, 402), new(140, 470), new(134, 540), new(196, 612));
        plan.Road(Lane, new(196, 612), new(268, 640), new(330, 616), new(404, 604));
        plan.Point(160, 402);
        plan.Point(196, 177);
        plan.Point(196, 611);
        plan.Point(396, 197);
    }

    private static void BuildTown(LandPlan plan)
    {
        // The house of the governor on the square, higher than all others.
        plan.House(380, 340, 14, 22, 9, 1, 0);
        plan.Terrace([new(400, 370), new(400, 430)], 408, 421, -1, 15, (9, 10), (2, 3));
        plan.Terrace(NorthStreet, 344, 362, -1, 3, (8, 11), (2, 3));
        plan.Terrace(NorthStreet, 408, 454, -1, 3, (8, 11), (2, 3));
        plan.Terrace(NorthStreet, 410, 452, 1, 3, (8, 9), (2, 3));
        plan.Terrace(WestStreet, 328, 362, -1, 3, (8, 11), (2, 3));
        plan.Terrace(WestStreet, 374, 396, -1, 3, (8, 11), (2, 3));
        plan.Terrace(WestStreet, 406, 434, -1, 3, (8, 11), (2, 3));
        plan.Terrace(WestStreet, 440, 470, -1, 3, (8, 11), (2, 3));
        plan.Terrace(WestStreet, 376, 394, 1, 3, (8, 9), (2, 3));
        plan.Terrace([new(338, 400), new(338, 480)], 412, 462, -1, 1, (8, 10), (2, 3));
        plan.Terrace([new(338, 320), new(338, 396)], 336, 390, -1, 1, (8, 10), (2, 3));
    }

    private static void BuildPlaces(LandPlan plan)
    {
        // The caravanserai: four wings around a yard.
        plan.House(164, 376, 20, 10, 6, 0, 1);
        plan.House(124, 376, 18, 10, 6, 0, 1);
        plan.House(126, 412, 10, 26, 5, 1, 0);
        plan.House(158, 434, 26, 10, 5, 0, -1);
        plan.House(190, 412, 10, 24, 5, -1, 0);
        plan.House(188, 372, 10, 14, 7, 0, 1);
        // The village.
        plan.Houses(new(190, 128), new(195, 168), (4, 8), (6, 9), 0.4f);
        plan.Houses(new(160, 176), new(188, 176), (4, 8), (6, 9), 0.4f);
        plan.Houses(new(204, 178), new(250, 184), (4, 8), (6, 9), 0.4f);
        plan.Houses(new(180, 194), new(176, 236), (4, 8), (7, 9), 0.4f);
        // The fort on the rock.
        plan.House(148, 594, 16, 12, 7, 0, 1);
        plan.House(204, 586, 10, 20, 6, -1, 0);
        plan.House(170, 624, 18, 10, 5, 0, -1);
        plan.House(216, 640, 9, 9, 9, 0, -1);
        // The oasis with the pump house and the huts of the gardeners.
        plan.House(372, 172, 14, 10, 5, 0, 1);
        plan.House(410, 206, 12, 9, 5, 0, -1);
        plan.House(368, 206, 9, 12, 4.5f, 1, 0);
        plan.House(410, 174, 9, 10, 4.5f, 0, 1);
    }

    private static void Enclose(LandPlan plan)
    {
        plan.Basin(386, 390, 5);
        // The wall of the town, broken in many places.
        plan.Fence(Terrain.LowWall, new(400, 312), new(346, 314), new(318, 332), new(314, 400), new(318, 470), new(346, 488), new(400, 490));
        plan.Fence(Terrain.LowWall, new(118, 364), new(206, 364), new(208, 452), new(118, 452), new(118, 364));
        plan.Fence(Terrain.LowWall, new(156, 578), new(224, 576), new(232, 644), new(160, 648), new(156, 578));
        // Walls between the gardens of the oasis, against the sand.
        plan.Fence(Terrain.LowWall, new(330, 146), new(470, 142), new(474, 236), new(334, 242), new(330, 146));
        plan.Fence(Terrain.LowWall, new(350, 150), new(352, 188));
        plan.Fence(Terrain.LowWall, new(440, 150), new(442, 188));
        plan.Fence(Terrain.LowWall, new(350, 206), new(352, 238));
        plan.Fence(Terrain.LowWall, new(440, 206), new(442, 236));
        plan.Fence(Terrain.LowWall, new(140, 146), new(170, 144));
        plan.Fence(Terrain.LowWall, new(214, 216), new(250, 220), new(252, 200));
        // Low walls and stones out in the sand.
        plan.Fence(Terrain.LowWall, new(226, 330), new(232, 372));
        plan.Fence(Terrain.LowWall, new(228, 440), new(222, 482));
        plan.Fence(Terrain.LowWall, new(60, 440), new(98, 448));
        plan.Fence(Terrain.LowWall, new(250, 250), new(240, 280));
        plan.Fence(Terrain.LowWall, new(306, 540), new(312, 580));
        plan.Fence(Terrain.LowWall, new(300, 250), new(306, 286));
    }

    private static void Plant(LandPlan plan)
    {
        // The gardens: corn under palms.
        plan.Field(new(354, 146), new(436, 143), new(438, 168), new(354, 168));
        plan.Field(new(446, 146), new(468, 144), new(470, 232), new(446, 234));
        plan.Field(new(336, 150), new(346, 150), new(348, 238), new(338, 239));
        plan.Field(new(356, 222), new(436, 220), new(438, 234), new(356, 238));
        plan.Trees(6, false, new(328, 140), new(474, 136));
        plan.Trees(6, false, new(326, 160), new(330, 246));
        plan.Trees(6, false, new(478, 146), new(480, 236));
        plan.Trees(7, false, new(336, 247), new(388, 244));
        plan.Trees(7, false, new(412, 243), new(474, 240));
        plan.Orchard(424, 178, 14, 16);
        plan.Orchard(388, 212, 12, 8);
        // Palms in the town, at the wells and where water still runs below the river bed.
        plan.Trees(8, false, new(404, 330), new(406, 360));
        plan.Trees(9, false, new(322, 416), new(324, 466));
        plan.Trees(10, false, new(214, 392), new(256, 396));
        plan.Trees(11, true, new(300, 206), new(276, 288), new(290, 366));
        plan.Trees(12, true, new(268, 460), new(296, 530), new(284, 616));
        plan.Trees(9, false, new(212, 200), new(244, 206));
        plan.Trees(9, false, new(150, 190), new(166, 230));
        plan.Trees(14, true, new(72, 396), new(112, 390));
        plan.Trees(18, true, new(110, 480), new(116, 560), new(160, 662));
        plan.Trees(18, true, new(310, 690), new(330, 780));
        plan.Trees(20, true, new(60, 180), new(140, 220));
    }
}
