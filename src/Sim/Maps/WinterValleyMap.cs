using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Kaltenkar: a high valley in the snow between two steep mountains. A dam carries the road over a frozen lake to the
/// island in its middle. The lake can be crossed anywhere, but out there nothing hides a man. Whoever climbs to the
/// sawmill or the mountain hut on the slopes looks down on it.
/// </summary>
internal static class WinterValleyMap
{
    private const int Size = 600;
    private const float MainRoad = 5;
    private const float Lane = 3.6f;
    private const float Lake = 5;

    /// <summary>The lake: circles that run into each other, on one half. The other ones lie opposite.</summary>
    private static readonly (Vector2 Centre, float Radius)[] Ice = [(new(300, 300), 74), (new(262, 262), 52), (new(262, 336), 46), (new(228, 232), 36)];

    public static GameMap Create()
    {
        var plan = new LandPlan(Size, 211, Scenery.Winter);
        var hills = new Noise(919);
        plan.Shape(p => HeightAt(p, hills));

        plan.Twice(() => LayRoads(plan));
        plan.Square(284, 291, 32, 18);
        plan.Twice(() => BuildPlaces(plan));
        plan.Looks = [HouseLook.Church];
        plan.House(290, 274, 20, 11, 7, 0, 1);
        plan.Looks = [HouseLook.Cabin];
        plan.House(290, 315, 20, 11, 7, 0, -1);
        plan.Gardens(0.3f, 7);
        plan.Settle();
        plan.Twice(() =>
        {
            foreach (var (centre, radius) in Ice) plan.Cover(Covering.Ice, centre.X, centre.Y, radius - 3);
        });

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
        var rolling = (hills.Layered(p.X / 90, p.Y / 90, 4) + hills.Layered(turned.X / 90, turned.Y / 90, 4)) / 2;
        // The valley winds a little on its way from west to east.
        var axis = 300 + 34 * Bend(p.X);
        var away = MathF.Abs(p.Y - axis);
        var land = 7 + 3.5f * rolling + LandPlan.Ease(away, 95, 290) * (52 + 16 * rolling);
        // Benches on both slopes, where the sawmill and the hut stand.
        land = Level(land, 19, MathF.Min(Vector2.Distance(p, new(168, 146)), Vector2.Distance(turned, new(168, 146))), 40, 88);
        land = Level(land, 15, MathF.Min(Vector2.Distance(p, new(156, 468)), Vector2.Distance(turned, new(156, 468))), 36, 80);
        land = Level(land, 8.5f, MathF.Min(Vector2.Distance(p, new(96, 316)), Vector2.Distance(turned, new(96, 316))), 40, 90);
        // The lake is as flat as only water can be, the island rises from it.
        var shore = float.MaxValue;
        foreach (var (centre, radius) in Ice) shore = MathF.Min(shore, MathF.Min(Vector2.Distance(p, centre), Vector2.Distance(turned, centre)) - radius);
        land = Level(land, Lake, shore + 7 * rolling, 0, 34);
        return Level(land, Lake + 2.6f, Vector2.Distance(p, new(300)), 27, 37);
    }

    /// <summary>From -1 over 0 in the middle to 1, the same way around for whoever comes from the other side.</summary>
    private static float Bend(float x)
    {
        var share = Math.Clamp((x - 300) / 220, -1, 1);
        return share * (1.5f - 0.5f * share * share);
    }

    private static float Level(float land, float height, float distance, float whole, float gone) =>
        height + (land - height) * LandPlan.Ease(distance, whole, gone);

    private static void LayRoads(LandPlan plan)
    {
        // Through the village and over the dam to the island.
        plan.Road(MainRoad, new(0, 296), new(44, 306), new(96, 316), new(150, 320), new(200, 312), new(248, 304), new(300, 300));
        // Up to the sawmill and on through the woods above the lake.
        plan.Road(Lane, new(96, 316), new(92, 262), new(112, 206), new(168, 146));
        plan.Road(Lane, new(168, 146), new(232, 150), new(300, 158), new(372, 150), new(444, 132));
        plan.Road(Lane, new(168, 146), new(142, 88), new(150, 0));
        // To the hut, and around the southern shore.
        plan.Road(Lane, new(96, 316), new(88, 372), new(110, 424), new(156, 468));
        plan.Road(Lane, new(156, 468), new(80, 492), new(0, 484));
        plan.Point(96, 316);
        plan.Point(168, 147);
        plan.Point(156, 467);
    }

    private static void BuildPlaces(LandPlan plan)
    {
        plan.Looks = [HouseLook.Cabin, HouseLook.Cabin, HouseLook.Farmhouse];
        plan.Houses(new(52, 306), new(90, 314), (4, 8), (7, 9), 0.6f);
        plan.Houses(new(104, 318), new(176, 318), (4, 8), (7, 10), 0.6f);
        plan.Houses(new(92, 262), new(95, 304), (5, 9), (7, 9), 0.4f);
        plan.Houses(new(90, 330), new(88, 372), (5, 9), (7, 9), 0.4f);
        // The sawmill.
        plan.Looks = [HouseLook.Cabin];
        plan.House(178, 158, 28, 13, 6, 0, -1);
        plan.House(116, 144, 12, 18, 5, 1, 0);
        plan.House(176, 122, 18, 11, 5, 0, 1);
        plan.House(140, 116, 10, 14, 4.5f, 1, 0);
        // The hut above the lake with its stables.
        plan.House(164, 440, 22, 12, 7, 0, 1);
        plan.House(104, 450, 12, 18, 5, 1, 0);
        plan.House(160, 480, 16, 10, 5, 0, -1);
        plan.House(130, 484, 12, 9, 4.5f, 0, -1);
    }

    private static void Enclose(LandPlan plan)
    {
        plan.Fence(Terrain.LowWall, new(114, 104), new(206, 104), new(210, 188), new(118, 184), new(114, 104));
        plan.Fence(Terrain.LowWall, new(110, 434), new(196, 430), new(200, 500), new(114, 504), new(110, 434));
        // The bank of the island and stacked timber on the shore give the last cover before the ice.
        plan.Fence(Terrain.LowWall, new(276, 310), new(274, 322), new(284, 332), new(300, 334));
        plan.Fence(Terrain.LowWall, new(276, 290), new(274, 280), new(284, 268), new(300, 266));
        for (var step = 0; step < 5; step++) plan.Fence(Terrain.LowWall, new(196 - step * 4, 262 + step * 9), new(202 - step * 4, 267 + step * 9));
        plan.Fence(Terrain.LowWall, new(214, 338), new(206, 352), new(208, 372));
        plan.Fence(Terrain.Hedge, new(118, 236), new(180, 224), new(184, 200));
        plan.Fence(Terrain.Hedge, new(20, 340), new(66, 346));
        plan.Fence(Terrain.LowWall, new(30, 262), new(80, 270));
    }

    private static void Plant(LandPlan plan)
    {
        // Spruces climb the slopes and thin out towards the rocks.
        plan.Wood(0.9f, new(4, 130), new(80, 110), new(104, 196), new(82, 250), new(4, 262));
        plan.Wood(0.9f, new(180, 172), new(290, 168), new(292, 208), new(240, 206), new(196, 214), new(186, 194));
        plan.Wood(0.8f, new(160, 60), new(296, 66), new(296, 144), new(212, 140), new(196, 100), new(160, 96));
        plan.Wood(0.45f, new(4, 30), new(130, 24), new(132, 92), new(4, 118));
        plan.Wood(0.4f, new(166, 10), new(296, 14), new(296, 60), new(166, 54));
        plan.Wood(0.9f, new(4, 376), new(72, 366), new(100, 430), new(98, 470), new(4, 468));
        plan.Wood(0.9f, new(204, 396), new(296, 392), new(296, 462), new(206, 470));
        plan.Wood(0.45f, new(4, 502), new(296, 484), new(296, 580), new(4, 586));
        plan.Wood(0.6f, new(132, 344), new(190, 340), new(196, 392), new(140, 410));
        plan.Trees(9, false, new(106, 306), new(196, 302));
        plan.Trees(8, false, new(20, 292), new(84, 306));
        plan.Trees(10, true, new(180, 244), new(196, 216));
        plan.Trees(7, true, new(206, 380), new(252, 388), new(292, 382));
        plan.Trees(12, false, new(281, 266), new(276, 330));
    }
}
