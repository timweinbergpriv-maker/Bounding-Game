using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Finstergrund: a dense wood with a sawmill in the middle and small clearings around it, joined by narrow tracks and
/// cut by a stream. One hardly sees further than the next clearing.
/// </summary>
internal static class ForestMap
{
    private const int Size = 400;
    private const float MainRoad = 4.4f;
    private const float Track = 3.2f;

    public static GameMap Create()
    {
        var plan = new LandPlan(Size, 29);
        var hills = new Noise(313);
        plan.Shape(p =>
        {
            var turned = new Vector2(Size) - p;
            return 4 + 7 * (hills.Layered(p.X / 70, p.Y / 70, 3) + hills.Layered(turned.X / 70, turned.Y / 70, 3)) / 2;
        });
        plan.Fill(1, plan.Water(false, true, 4, new(232, 0), new(214, 60), new(236, 120), new(222, 165), new(200, 200), new(178, 235), new(164, 280), new(186, 340), new(168, 400)));

        plan.Twice(() => LayRoads(plan));
        plan.Twice(() => Build(plan));
        plan.Gardens(0.4f, 7);
        // What both sides fight for is the same for both, so chance has no part in it.
        plan.Twice(() => BuildMill(plan));
        plan.Settle();
        plan.Twice(() => Enclose(plan));
        plan.Twice(() => Plant(plan));
        plan.Banks();
        // In so dense a wood every trunk and every house decides who sees whom first.
        plan.Tidy();
        plan.Mirror();
        plan.Point(200, 200);
        return plan.ToMap();
    }

    private static void LayRoads(LandPlan plan)
    {
        plan.Road(MainRoad, new(0, 196), new(40, 200), new(84, 188), new(130, 206), new(168, 194), new(200, 200));
        plan.Road(Track, new(84, 188), new(92, 144), new(112, 104), new(118, 52), new(108, 0));
        plan.Road(Track, new(84, 188), new(82, 240), new(102, 290), new(92, 344), new(100, 400));
        plan.Road(Track, new(112, 104), new(160, 92), new(206, 104), new(250, 92), new(298, 110));
        plan.Road(Track, new(130, 206), new(142, 150), new(160, 92));
        plan.Point(112, 104);
        plan.Point(102, 291);
    }

    private static void Build(LandPlan plan)
    {
        // A hamlet of foresters in the north, a farm on the southern clearing.
        plan.House(120, 110, 9, 9, 6, 0, -1);
        plan.House(92, 112, 11, 8, 4, 1, 0);
        plan.House(122, 82, 10, 8, 4, -1, 0);
        plan.House(96, 84, 9, 9, 6, 1, 0);
        plan.House(110, 278, 10, 11, 6, -1, 0);
        plan.House(80, 284, 9, 16, 5, 1, 0);
        plan.House(106, 312, 15, 8, 4.5f, -1, 0);
    }

    private static void BuildMill(LandPlan plan)
    {
        // Long sheds on either side of the yard.
        plan.House(174, 168, 22, 10, 5, 0, 1);
        plan.House(156, 208, 10, 18, 5, 1, 0);
        plan.Fence(Terrain.LowWall, new(166, 160), new(204, 160), new(206, 176));
    }

    private static void Enclose(LandPlan plan)
    {
        // Stacks of timber in the yard of the mill, chest high.
        plan.Fence(Terrain.LowWall, new(176, 184), new(188, 184));
        plan.Fence(Terrain.LowWall, new(176, 187), new(188, 187));
        plan.Fence(Terrain.LowWall, new(170, 208), new(170, 222));
        plan.Fence(Terrain.LowWall, new(173, 208), new(173, 222));
        // Piles beside the tracks, waiting to be fetched.
        plan.Fence(Terrain.LowWall, new(48, 206), new(58, 205));
        plan.Fence(Terrain.LowWall, new(136, 170), new(134, 180));
        plan.Fence(Terrain.LowWall, new(182, 88), new(192, 90));
        plan.Fence(Terrain.LowWall, new(72, 236), new(75, 248));
        plan.Fence(Terrain.LowWall, new(76, 272), new(134, 272), new(134, 326), new(76, 326), new(76, 272));
    }

    private static void Plant(LandPlan plan)
    {
        plan.Field(new(60, 324), new(86, 322), new(86, 358), new(50, 360));
        plan.Field(new(128, 118), new(140, 116), new(136, 140), new(108, 142), new(106, 128));

        // Tall timber everywhere, thinned out where it was felled some years ago, and open around the houses.
        plan.Wood(1, new(-6, -6), new(98, -6), new(108, 50), new(82, 74), new(78, 124), new(82, 170), new(60, 186), new(-6, 184));
        plan.Wood(1, new(-6, 214), new(70, 212), new(66, 262), new(62, 316), new(40, 330), new(38, 406), new(-6, 406));
        plan.Wood(1, new(128, -6), new(222, -6), new(206, 60), new(214, 92), new(160, 80), new(140, 76), new(128, 50));
        plan.Wood(0.95f, new(152, 104), new(206, 116), new(222, 126), new(212, 158), new(150, 158));
        plan.Wood(0.9f, new(98, 150), new(134, 148), new(124, 194), new(94, 180));
        plan.Wood(1, new(96, 208), new(126, 218), new(146, 232), new(156, 270), new(140, 268), new(96, 262));
        plan.Wood(0.5f, new(144, 290), new(156, 288), new(176, 340), new(160, 406), new(112, 406), new(104, 346), new(140, 326));
        plan.Trees(12, true, new(24, 190), new(76, 182));
        plan.Trees(7, true, new(146, 166), new(166, 166), new(166, 184));
        plan.Orchard(116, 332, 18, 14);
    }
}
