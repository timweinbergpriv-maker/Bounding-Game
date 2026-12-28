using System.Numerics;

namespace Bounding.Sim;

/// <summary>The first steps of a map: hills, and the river or stream that has cut its valley into them.</summary>
internal static class Landform
{
    /// <summary>The bank stands this much above the water.</summary>
    public const float Bank = 0.6f;

    private const float ValleyWidth = 38;
    private const float FordLength = 11;

    public static void RaiseHills(Draft draft)
    {
        var (height, length) = draft.Settings.Relief switch
        {
            Relief.Flat => (2.5f, 120f),
            Relief.Hilly => (10f, 125f),
            _ => (24f, 150f),
        };
        var hills = new Noise(draft.Seed ^ 0x51u);
        var bumps = new Noise(draft.Seed ^ 0x52u);
        for (var z = 0; z <= draft.Size; z++)
            for (var x = 0; x <= draft.Size; x++)
                draft.Height(x, z) = height * hills.Layered(x / length, z / length, 3) + 0.25f * bumps.At(x / 11f, z / 11f);
    }

    /// <summary>Lays the river across the map and returns the places where a bridge would fit.</summary>
    public static List<Bridge> CutRiver(Draft draft)
    {
        if (draft.Settings.Waters == Waters.None) return [];
        var dice = new Dice(draft.Seed, 1);
        var isRiver = draft.Settings.Waters == Waters.River;
        var size = draft.Size;
        // Between the two sides, or lengthwise and then clear of the places where they start.
        var runsSouth = size <= 200 || dice.Chance(0.65f);
        var middle = runsSouth ? size * dice.Between(0.4f, 0.6f) : size * (dice.Chance(0.5f) ? 0.2f : 0.8f);
        var swing = MathF.Min(size * (runsSouth ? 0.13f : 0.07f), 45);
        var halfWidth = isRiver ? dice.Between(5, 7.5f) : dice.Between(1.4f, 2f);

        var bends = new Noise(draft.Seed ^ 0x61u);
        var course = new Vector2[size + 1];
        for (var along = 0; along <= size; along++)
        {
            var across = middle + swing * bends.At(along / 95f, 0.5f) + MathF.Min(7, swing / 3) * bends.At(along / 31f, 7.5f);
            course[along] = runsSouth ? new Vector2(across, along) : new Vector2(along, across);
        }
        MeasureDistance(draft, course);

        // The water stands level, a little below the lower parts of the way.
        var levels = course.Select(draft.HeightAt).Order().ToArray();
        draft.WaterLevel = levels[levels.Length / 4] - Bank;
        var fords = isRiver ? PlaceFords(size, dice) : [];

        for (var z = 0; z <= size; z++)
        {
            for (var x = 0; x <= size; x++)
            {
                var distance = draft.WaterDistance(x, z);
                if (distance > halfWidth + ValleyWidth) continue;
                ref var height = ref draft.Height(x, z);
                if (distance < halfWidth)
                {
                    var deep = isRiver && !IsFord(runsSouth ? z : x) ? 1.7f : 0.4f;
                    var share = distance / halfWidth;
                    height = draft.WaterLevel - deep * (1 - share * share);
                    continue;
                }
                var bank = draft.WaterLevel + Bank * MathF.Min(1, (distance - halfWidth) / 1.5f);
                var slope = Math.Clamp((distance - halfWidth) / ValleyWidth, 0, 1);
                height = bank + (height - bank) * slope * slope * (3 - 2 * slope);
            }
        }

        for (var z = 0; z < size; z++)
            for (var x = 0; x < size; x++)
                if (Middle(draft, x, z) < halfWidth) draft[x, z] = isRiver && !IsFord(runsSouth ? z : x) ? Terrain.Water : Terrain.Shallows;

        return isRiver ? FindCrossings(draft, runsSouth, halfWidth) : [];

        bool IsFord(int along) => fords.Exists(ford => Math.Abs(along - ford) <= FordLength / 2);
    }

    /// <summary>Distance from the middle of a cell to the middle of the water.</summary>
    public static float Middle(Draft draft, int x, int z) =>
        (draft.WaterDistance(x, z) + draft.WaterDistance(x + 1, z) + draft.WaterDistance(x, z + 1) + draft.WaterDistance(x + 1, z + 1)) / 4;

    private static void MeasureDistance(Draft draft, Vector2[] course)
    {
        const int reach = 48;
        foreach (var point in course)
        {
            int px = (int)point.X, pz = (int)point.Y;
            for (var z = Math.Max(0, pz - reach); z <= Math.Min(draft.Size, pz + reach); z++)
            {
                for (var x = Math.Max(0, px - reach); x <= Math.Min(draft.Size, px + reach); x++)
                {
                    ref var known = ref draft.WaterDistance(x, z);
                    known = MathF.Min(known, Vector2.Distance(point, new Vector2(x, z)));
                }
            }
        }
    }

    private static List<int> PlaceFords(int size, Dice dice)
    {
        var fords = new List<int>();
        for (var along = dice.Between(25, 70); along < size - 20; along += dice.Between(85, 140)) fords.Add((int)along);
        return fords;
    }

    /// <summary>Straight bridges square to the river, each long enough to reach from bank to bank.</summary>
    private static List<Bridge> FindCrossings(Draft draft, bool runsSouth, float halfWidth)
    {
        const int width = Bridge.DeckWidth + 2;
        const int landing = 2;
        var crossings = new List<Bridge>();
        for (var along = 10; along + width < draft.Size - 10; along += 6)
        {
            int from = draft.Size, to = -1;
            var isFord = false;
            for (var i = along; i < along + width; i++)
            {
                for (var across = 0; across < draft.Size; across++)
                {
                    var ground = runsSouth ? draft[across, i] : draft[i, across];
                    isFord |= ground == Terrain.Shallows;
                    if (ground is not (Terrain.Water or Terrain.Shallows)) continue;
                    from = Math.Min(from, across);
                    to = Math.Max(to, across);
                }
            }
            var length = to - from + 1 + 2 * landing;
            // Where one can wade nobody builds a bridge.
            if (isFord || to < 0 || length > 2 * halfWidth + 12 || from < 12 || to > draft.Size - 13) continue;
            crossings.Add(runsSouth
                ? new Bridge(from - landing, along, length, width)
                : new Bridge(along, from - landing, width, length));
        }
        return crossings;
    }
}
