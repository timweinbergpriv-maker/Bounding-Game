using System.Numerics;
using static Bounding.Sim.Ground;

namespace Bounding.Sim;

/// <summary>
/// A bare hill above the valley. The enemy comes up its long slope in the east. Behind the top the ground falls away
/// at once, so that nobody down in the east can see what lies there. In the north a wood reaches up to the top,
/// in the south the road crosses the ridge.
/// </summary>
internal static class HoeheGround
{
    public const int Size = 400;

    /// <summary>Haze over the valley in the morning. The far end of the slope cannot be seen from the top.</summary>
    private const float Sight = 230;

    private const float RoadWidth = 5;
    private const float TrackWidth = 3;
    private const float Foot = 3;
    private const float TopHeight = 21;

    /// <summary>From here the ground falls to both sides.</summary>
    private const float EastEdge = 192;
    private const float WestEdge = 158;

    public static readonly Vector2 Top = new(176, 205);

    /// <summary>Whoever stands so close to it holds the hill.</summary>
    public const float TopReach = 40;

    /// <summary>The slope behind the top, which cannot be seen from the east.</summary>
    public static readonly Vector2 BackSlope = new(132, 205);
    public const float BackReach = 26;

    /// <summary>The hut of the foresters, where the wounded are taken.</summary>
    public static readonly Vector2 Hut = new(70, 208);

    /// <summary>Where the wood comes up to the ridge. The First Platoon lies here, as far as there still is one.</summary>
    public static readonly Vector2 WoodEdge = new(182, 118);

    public static readonly Vector2[] Road =
        [new(401, 252), new(350, 256), new(306, 274), new(262, 296), new(214, 304), new(170, 300), new(120, 282), new(74, 240), new(36, 226), new(-1, 224)];

    /// <summary>Where the road comes over the last rise below the ridge.</summary>
    public static readonly Vector2 RoadBend = new(240, 300);

    private static readonly Vector2[] Track = [new(74, 240), new(70, 220), new(98, 206), new(140, 208), new(164, 206)];

    /// <param name="sight">How far one can see through the haze.</param>
    public static GameMap Create(float sight = Sight)
    {
        var map = new GameMap(Size, Size) { Sight = sight };
        for (var z = 0; z <= Size; z++)
            for (var x = 0; x <= Size; x++)
                map.SetVertexHeight(x, z, Height(new Vector2(x, z)));

        map.Fill(282, 150, 78, 60, Terrain.Field);
        map.Fill(318, 288, 70, 74, Terrain.Field);
        map.Fill(24, 262, 60, 70, Terrain.Field);
        Lay(map, Track, TrackWidth, Terrain.Road);
        Lay(map, Road, RoadWidth, Terrain.Road);

        // A farm at the foot of the slope, and the hut behind the hill.
        map.AddBuilding(Houses.Plan(334, 220, 13, 10, 6, 0, 1));
        map.AddBuilding(Houses.Plan(352, 224, 10, 15, 5.5f, -1, 0));
        map.AddBuilding(Houses.Plan(56, 200, 9, 7, 4, 1, 0));

        // Old walls of the pastures run across the slope. They are the only cover on it.
        Row(map, 281, 150, 1, 60, Terrain.Hedge);
        Row(map, 256, 168, 1, 30, Terrain.LowWall);
        Row(map, 262, 214, 1, 34, Terrain.LowWall);
        Row(map, 234, 226, 1, 26, Terrain.LowWall);
        Row(map, 232, 150, 1, 24, Terrain.LowWall);
        Row(map, 282, 212, 44, 1, Terrain.LowWall);
        Row(map, 317, 288, 1, 74, Terrain.Hedge);
        Row(map, 85, 262, 1, 70, Terrain.Hedge);
        Plant(map);
        return map;
    }

    private static float Height(Vector2 p)
    {
        // The ridge bends a little, and its slopes are not equally long everywhere.
        var x = p.X - 10 * MathF.Sin((p.Y - Top.Y) * 0.02f);
        var length = 1 + 0.13f * MathF.Sin(p.Y * 0.031f + 1.2f);
        var rise = x > EastEdge ? Slope((x - EastEdge) / (158 * length)) : x < WestEdge ? Slope((WestEdge - x) / (104 * length)) : 1;
        // The ridge is lower where the road crosses it, and in the north where the wood stands.
        var ridge = TopHeight - 8 * Smooth(1 - MathF.Abs(p.Y - 300) / 62) - 4 * Smooth((140 - p.Y) / 90) - 3 * Smooth((p.Y - 340) / 60);
        var land = Foot + (ridge - Foot) * rise;
        return land + 0.35f * MathF.Sin(p.X * 0.047f) * MathF.Cos(p.Y * 0.039f + 0.6f) + 0.12f * MathF.Sin(p.X * 0.13f + p.Y * 0.1f);
    }

    /// <summary>Falls evenly from the edge on, so that the men on top can see all of the slope, and levels out only at its foot.</summary>
    private static float Slope(float share)
    {
        const float even = 0.7f;
        share = Math.Clamp(share, 0, 1);
        var steepness = 1 / (even + (1 - even) / 2);
        if (share < even) return 1 - steepness * share;
        var left = (1 - share) / (1 - even);
        return steepness * (1 - even) / 2 * left * left;
    }

    private static void Plant(GameMap map)
    {
        var random = new RandomStream(214, 0);
        for (var z = 2; z < Size - 3; z += 4)
            for (var x = 2; x < Size - 3; x += 4)
            {
                var place = new Vector2(x + random.Next() * 3, z + random.Next() * 3);
                var edge = 100 + 8 * MathF.Sin(place.X * 0.045f) + 4 * MathF.Sin(place.X * 0.15f);
                var isWood = place.Y < edge && place.X is > 60 and < 330
                    || place.X < 30 + 7 * MathF.Sin(place.Y * 0.05f)
                    || Vector2.Distance(place, new Vector2(150, 392)) < 52
                    || Vector2.Distance(place, new Vector2(388, 30)) < 46;
                if (!isWood || Distance(place, Road) < 7 || Distance(place, Track) < 5 || random.Next() < 0.2f) continue;
                Tree(map, place);
            }
        // Single thorn bushes and birches on the open ground.
        Vector2[] single = [new(214, 178), new(222, 236), new(246, 262), new(266, 142), new(298, 232), new(208, 270), new(150, 178), new(144, 236), new(112, 188), new(104, 232), new(326, 206), new(344, 244), new(48, 192), new(64, 190)];
        foreach (var place in single) Tree(map, place);
        for (var x = 96; x < 370; x += 17) Tree(map, new Vector2(x, NorthOfRoad(x)));
    }

    private static float NorthOfRoad(float x)
    {
        for (var i = 1; i < Road.Length; i++)
            if (x <= Road[i - 1].X && x >= Road[i].X) return Vector2.Lerp(Road[i - 1], Road[i], (Road[i - 1].X - x) / (Road[i - 1].X - Road[i].X)).Y - 6;
        return Road[^1].Y;
    }
}
