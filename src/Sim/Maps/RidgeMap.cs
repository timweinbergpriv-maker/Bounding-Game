using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Klosterberg: a long bare ridge between two valleys, with an old monastery on its highest point. Two roads cross it
/// on the passes north and south of the monastery, a steep track leads up to it from either side. Who stands up there
/// sees far, but the woods and vineyards on the slopes hide those who come up.
/// </summary>
internal static class RidgeMap
{
    private const int Size = 800;
    private const float MainRoad = 5;
    private const float Lane = 3.6f;

    private static readonly Vector2 Middle = new(Size / 2f);
    private static readonly Vector2 NorthPass = new(418, 245);
    private static readonly Vector2 SouthPass = new Vector2(Size) - NorthPass;
    private static readonly Vector2[] Ridge = [new(470, -20), new(440, 130), new(418, 245), new(400, 400), new(382, 555), new(360, 670), new(330, 820)];

    public static GameMap Create()
    {
        var plan = new LandPlan(Size, 83);
        var hills = new Noise(577);
        plan.Shape(p => HeightAt(p, hills));
        Vector2[] west = [new(300, 0), new(282, 110), new(290, 220), new(300, 340), new(262, 470), new(268, 600), new(246, 700), new(260, 800)];
        plan.Fill(1, plan.Water(false, true, 3.6f, west), plan.Water(false, true, 3.6f, [.. west.Reverse().Select(point => new Vector2(Size) - point)]));

        plan.Twice(() => LayRoads(plan));
        plan.Twice(() => BuildPlaces(plan));
        plan.Gardens(0.45f, 9);
        // What both sides fight for is the same for both, so chance has no part in it.
        plan.Square(384, 390, 32, 20);
        plan.Twice(() => BuildHeights(plan));
        plan.Settle();

        plan.Twice(() => Enclose(plan));
        plan.Twice(() => Plant(plan));
        plan.Banks();
        // On so open a map a hedge or a garden wall more on one side already decides matches.
        plan.Tidy();
        plan.Mirror();
        plan.Point(400, 400);
        return plan.ToMap();
    }

    private static float HeightAt(Vector2 p, Noise hills)
    {
        var turned = new Vector2(Size) - p;
        var rolling = (hills.Layered(p.X / 120, p.Y / 120, 3) + hills.Layered(turned.X / 120, turned.Y / 120, 3)) / 2;
        var toPass = MathF.Min(Vector2.Distance(p, NorthPass), Vector2.Distance(p, SouthPass));
        var crest = 25 - 9 * (1 - LandPlan.Ease(toPass, 10, 95)) + 4 * rolling;
        var height = 4 + 2.5f * rolling + crest * (1 - LandPlan.Ease(LandPlan.Distance(p, Ridge), 14, 155));
        // Knolls in front of the ridge, one for each side to watch the slope from.
        var toKnoll = MathF.Min(Vector2.Distance(p, new(212, 212)), Vector2.Distance(turned, new(212, 212)));
        height += 8 * (1 - LandPlan.Ease(toKnoll, 8, 85));
        // The monks have levelled the top.
        var plateau = 1 - LandPlan.Ease(Vector2.Distance(p, Middle), 34, 80);
        return height + (29 - height) * plateau;
    }

    private static void LayRoads(LandPlan plan)
    {
        // From the border through the village and over the northern pass into the village of the other valley.
        plan.Road(MainRoad, new(0, 404), new(80, 400), new(140, 362), new(190, 330));
        plan.Road(MainRoad, new(190, 330), new(260, 302), new(320, 262), new(370, 254), new(418, 245), new(470, 262), new(520, 300), new(556, 350), new(590, 400), new(610, 470));
        // Up to the monastery.
        plan.Road(Lane, new(210, 400), new(270, 408), new(318, 440), new(352, 436), new(366, 412), new(400, 400));
        // To the farms and along the valley.
        plan.Road(Lane, new(190, 330), new(158, 240), new(124, 140), new(112, 60), new(118, 0));
        plan.Road(Lane, new(244, 450), new(226, 500), new(222, 560), new(230, 625), new(214, 710), new(226, 800));
        plan.Road(Lane, new(230, 625), new(140, 610), new(70, 560), new(0, 566));
        plan.Road(Lane, new(124, 140), new(200, 122), new(290, 138), new(350, 190), new(370, 254));
        plan.Road(Lane, new(160, 312), new(192, 292), new(228, 314));
        plan.Point(190, 331);
        plan.Point(125, 141);
        plan.Point(230, 625);
        plan.Point(418, 245);
    }

    private static void BuildHeights(LandPlan plan)
    {
        // The wings of the monastery around its yard.
        plan.House(378, 362, 24, 11, 8, 0, 1);
        plan.House(361, 370, 9, 16, 6, 1, 0);
        plan.House(410, 354, 12, 20, 6, 0, 1);
        // The inn on the pass.
        plan.House(424, 226, 14, 10, 6, 0, 1);
        plan.House(398, 226, 10, 9, 4.5f, 0, 1);
        plan.House(408, 262, 12, 8, 4.5f, 0, -1);
        plan.Fence(Terrain.LowWall, new(392, 218), new(444, 218), new(446, 240));
        plan.Fence(Terrain.Hedge, new(400, 276), new(428, 276));
    }

    private static void BuildPlaces(LandPlan plan)
    {
        plan.House(196, 305, 10, 16, 8, 0, 1);
        plan.Houses(new(146, 350), new(188, 331), (3, 7), (6, 8), 0.4f);
        plan.Houses(new(194, 331), new(254, 304), (3, 7), (6, 8), 0.4f);
        plan.Houses(new(196, 340), new(210, 400), (4, 9), (6, 9), 0.3f);
        // Farms with their barns around a yard.
        plan.House(134, 108, 10, 11, 6, -1, 0);
        plan.House(100, 122, 9, 18, 5, 1, 0);
        plan.House(136, 146, 18, 9, 5, 0, -1);
        plan.House(240, 604, 11, 10, 6, -1, 0);
        plan.House(238, 630, 17, 9, 5, 0, -1);
        plan.House(208, 632, 10, 18, 5, 1, 0);
    }

    private static void Enclose(LandPlan plan)
    {
        plan.Fence(Terrain.LowWall, new(356, 400), new(356, 354), new(400, 350), new(444, 354), new(444, 400));
        plan.Fence(Terrain.LowWall, new(94, 102), new(158, 102), new(162, 164), new(96, 164), new(94, 102));
        plan.Fence(Terrain.LowWall, new(202, 594), new(262, 594), new(264, 656), new(202, 658), new(202, 594));
        // Terraces of the vineyard: one wall above the other along the slope below the monastery.
        for (var step = 0; step < 6; step++)
            plan.Fence(step % 2 == 0 ? Terrain.LowWall : Terrain.Hedge, new(336 - step * 8, 336 + step * 2), new(330 - step * 8, 380), new(326 - step * 6, 410));
        // Dry walls across the crest between the passes and the monastery.
        plan.Fence(Terrain.LowWall, new(380, 306), new(404, 312), new(436, 304));
        plan.Fence(Terrain.LowWall, new(396, 338), new(430, 332));
        plan.Fence(Terrain.LowWall, new(410, 186), new(440, 178), new(462, 186));
    }

    private static void Plant(LandPlan plan)
    {
        plan.Field(new(20, 180), new(108, 176), new(136, 250), new(128, 340), new(24, 380));
        plan.Field(new(24, 424), new(180, 408), new(186, 540), new(100, 560), new(30, 540));
        plan.Field(new(140, 20), new(270, 14), new(262, 108), new(136, 104));
        plan.Field(new(20, 20), new(96, 16), new(100, 110), new(20, 130));
        plan.Field(new(30, 590), new(190, 640), new(196, 780), new(24, 784));

        plan.Wood(1, new(176, 170), new(256, 160), new(262, 226), new(240, 270), new(184, 262), new(168, 214));
        plan.Wood(1, new(310, 10), new(420, 8), new(412, 100), new(360, 150), new(306, 116));
        plan.Wood(1, new(286, 470), new(330, 462), new(350, 500), new(330, 528), new(280, 520));
        plan.Wood(1, new(282, 560), new(340, 572), new(338, 660), new(300, 740), new(262, 720), new(276, 640));
        plan.Wood(0.8f, new(322, 282), new(372, 276), new(378, 318), new(330, 322));
        plan.Wood(0.9f, new(2, 130), new(50, 140), new(60, 172), new(2, 180));

        // Single bushes and boulders on the bare crest, so that nobody there is quite without cover.
        plan.Trees(16, true, new(388, 292), new(420, 322), new(400, 344));
        plan.Trees(18, true, new(438, 150), new(430, 200));
        plan.Trees(9, false, new(6, 396), new(80, 392), new(136, 356));
        plan.Trees(5, true, new(20, 420), new(178, 404));
        plan.Trees(5, true, new(24, 176), new(108, 172));
        plan.Trees(5, true, new(106, 420), new(104, 552));
        plan.Trees(5, true, new(66, 184), new(72, 350));
        plan.Trees(5, true, new(196, 650), new(200, 780));
        plan.Fence(Terrain.Hedge, new(200, 26), new(204, 100));
        plan.Fence(Terrain.Hedge, new(30, 684), new(192, 700));
        plan.Fence(Terrain.Hedge, new(244, 340), new(258, 392));
        plan.Orchard(206, 344, 30, 44);
        plan.Orchard(150, 270, 28, 24);
    }
}
