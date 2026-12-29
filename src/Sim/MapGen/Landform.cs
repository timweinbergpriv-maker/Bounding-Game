using System.Numerics;

namespace Bounding.Sim;

/// <summary>The first steps of a map: hills, and the rivers and streams that have cut their valleys into them.</summary>
internal static class Landform
{
    /// <summary>The bank stands this much above the water.</summary>
    public const float Bank = 0.6f;

    public const float WidestValley = 66;
    private const float ValleyWidth = 38;

    public static void RaiseHills(Draft draft)
    {
        var (height, length) = draft.Settings.Relief switch
        {
            Relief.Flat => (2.5f, 120f),
            Relief.Hilly => (10f, 125f),
            // On a small map the bases would look at each other across a valley, whatever stands in it.
            _ => (draft.Size > 200 ? 24f : 13f, 150f),
        };
        var hills = new Noise(draft.Seed ^ 0x51u);
        var bumps = new Noise(draft.Seed ^ 0x52u);
        for (var z = 0; z <= draft.Size; z++)
            for (var x = 0; x <= draft.Size; x++)
                draft.Height(x, z) = height * hills.Layered(x / length, z / length, 3) + 0.25f * bumps.At(x / 11f, z / 11f);
    }

    /// <summary>
    /// On a small map the two bases lie within sight of each other wherever the land is open. A rise of the ground
    /// between them, just as high as it has to be, hides each from the other. It leaves the waters alone.
    /// Returns the share of the lines of sight that are still open after that.
    /// </summary>
    public static float HideBases(Draft draft)
    {
        const int step = 4;
        const float eyes = 1.7f;
        const float spare = 1.4f;
        const float highest = 18;
        var size = draft.Size;
        if (size > 200) return 0;

        // Everywhere in the two strips where a base with its first squads may stand.
        List<Vector3> west = [], east = [];
        for (var z = (int)(size * 0.2f); z <= size * 0.8f; z += step)
        {
            for (var x = 6; x <= size * 0.34f; x += step)
            {
                west.Add(new Vector3(x, draft.Height(x, z) + eyes, z));
                east.Add(new Vector3(size - x, draft.Height(size - x, z) + eyes, z));
            }
        }
        var open = new List<(Vector3 From, Vector3 To)>();
        foreach (var from in west)
            foreach (var to in east)
                if (!IsHidden(from, to)) open.Add((from, to));
        if (open.Count == 0) return 0;

        // Where the least earth is needed and no water cuts through.
        float[]? rises = null;
        var middle = 0f;
        var least = float.MaxValue;
        for (var share = 0.38f; share < 0.63f; share += 0.04f)
        {
            var tried = RisesAt(size * share, out var effort);
            if (effort >= least) continue;
            (rises, middle, least) = (tried, size * share, effort);
        }
        var bends = new Noise(draft.Seed ^ 0x53u);
        for (var z = 0; z <= size; z++)
        {
            // It swells and sinks gently along its crest too.
            var rise = 0f;
            for (var other = Math.Max(0, z - 28); other <= Math.Min(size, z + 28); other++) rise = MathF.Max(rise, rises![other] * Ease(1.4f - MathF.Abs(other - z) / 20f));
            if (rise <= 0) continue;
            var crest = middle + 5 * bends.At(z / 45f, 0.5f);
            var width = MathF.Max(24, rise * 5);
            for (var x = 0; x <= size; x++) draft.Height(x, z) += rise * Ease(1.15f - MathF.Abs(x - crest) / width) * Dry(x, z);
        }
        return open.Count(line => !IsHidden(line.From, line.To)) / (float)(west.Count * east.Count);

        bool IsHidden(Vector3 from, Vector3 to)
        {
            for (var i = 1; i < 24; i++)
            {
                var p = Vector3.Lerp(from, to, i / 24f);
                if (draft.HeightAt(new Vector2(p.X, p.Z)) > p.Y + 0.3f) return true;
            }
            return false;
        }

        float[] RisesAt(float x, out float effort)
        {
            var needed = new float[size + 1];
            foreach (var (from, to) in open)
            {
                var p = Vector3.Lerp(from, to, (x - from.X) / (to.X - from.X));
                ref var here = ref needed[(int)p.Z];
                here = MathF.Max(here, MathF.Min(highest, p.Y + spare - draft.HeightAt(new Vector2(p.X, p.Z))));
            }
            effort = 0;
            for (var z = 0; z <= size; z++) effort += needed[z] + 60 * (needed[z] > 0 ? 1 - Dry((int)x, z) : 0);
            return needed;
        }

        float Dry(int x, int z) => Ease((draft.WaterDistance(x, z) - 12) / 14);

        static float Ease(float t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }

    /// <summary>
    /// Lays the waters into the land and returns for every river the places where a bridge would fit. The first one
    /// crosses the whole map, the others come from the borders and flow into it. So all share one level.
    /// </summary>
    public static List<List<Bridge>> CutWaters(Draft draft)
    {
        var (rivers, count) = (draft.Settings.Rivers, draft.Settings.Rivers + draft.Settings.Streams);
        if (count == 0) return [];
        var dice = new Dice(draft.Seed, 1);
        var size = draft.Size;
        // Between the two sides, or lengthwise and then clear of the places where they start.
        var runsSouth = size <= 200 || dice.Chance(0.65f);
        var isLow = dice.Chance(0.5f);
        var middle = runsSouth ? size * dice.Between(0.4f, 0.6f) : size * (isLow ? 0.2f : 0.8f);
        var main = new Watercourse(draft, dice, isRiver: rivers > 0, runsSouth, middle, MathF.Min(size * (runsSouth ? 0.13f : 0.07f), 45), number: 0);
        List<Watercourse> waters = [main];
        foreach (var (at, fromStart) in Mouths(runsSouth, isLow, dice).Take(count - 1))
            waters.Add(new Watercourse(draft, dice, isRiver: waters.Count < rivers, !runsSouth, size * at, MathF.Min(size * 0.04f, 22), waters.Count, main, fromStart));

        // The water stands level, a little below the lower parts of the way.
        var levels = main.Course.Select(draft.HeightAt).Order().ToArray();
        draft.WaterLevel = levels[levels.Length / 4] - Bank;
        Fill(draft, waters);
        return [.. waters.Where(water => water.IsRiver).Select(river => river.Crossings(draft).ToList())];
    }

    /// <summary>Fills the waters up to their level and cuts their valleys into the land around them.</summary>
    public static void Fill(Draft draft, IReadOnlyList<Watercourse> waters)
    {
        // Metres to the edge of the nearest water, and how deep it is there.
        var edges = new float[draft.Heights.Length];
        var depths = new float[draft.Heights.Length];
        Array.Fill(edges, float.MaxValue);
        foreach (var water in waters) water.Fill(draft, edges, depths);
        for (var i = 0; i < edges.Length; i++)
        {
            ref var height = ref draft.Heights[i];
            if (edges[i] < 0)
            {
                height = draft.WaterLevel - depths[i];
                continue;
            }
            // High ground needs a wider valley, or the water would run through a gorge.
            var width = Math.Clamp((height - draft.WaterLevel) * 2.2f, ValleyWidth, WidestValley);
            if (edges[i] >= width) continue;
            var bank = draft.WaterLevel + Bank * MathF.Min(1, edges[i] / 1.5f);
            var slope = edges[i] / width;
            height = bank + (height - bank) * slope * slope * (3 - 2 * slope);
        }
    }

    /// <summary>
    /// Where the further waters come from: their place along the border, and which of the two borders.
    /// They take turns between the sides and stay away from the places where the armies start.
    /// </summary>
    private static List<(float At, bool FromStart)> Mouths(bool runsSouth, bool isLow, Dice dice)
    {
        var shift = dice.Between(-0.03f, 0.03f);
        var side = dice.Chance(0.5f);
        var turned = dice.Chance(0.5f);
        List<(float, bool)> mouths = runsSouth
            ? [(0.17f, side), (0.83f, !side), (0.83f, side), (0.17f, !side), (0.33f, side), (0.67f, !side), (0.67f, side), (0.33f, !side)]
            : [(0.4f, !isLow), (0.72f, !isLow), (0.3f, isLow), (0.7f, isLow), (0.2f, !isLow), (0.5f, isLow), (0.56f, !isLow), (0.86f, isLow)];
        return [.. mouths.Select(mouth => ((turned ? 1 - mouth.Item1 : mouth.Item1) + shift, mouth.Item2))];
    }
}

/// <summary>One river or stream: its winding way across the map, or from a border to the water it flows into.</summary>
internal sealed class Watercourse
{
    /// <summary>Up to here the distance is measured closely, because it shapes the bed and the banks.</summary>
    private const int Near = 14;

    private readonly bool _runsSouth;
    private readonly float _halfWidth;
    private readonly float[] _distance;

    /// <param name="runsSouth">Along the map from north to south, otherwise from west to east.</param>
    /// <param name="middle">Where it runs, measured across its direction.</param>
    /// <param name="swing">How far it wanders to both sides.</param>
    /// <param name="into">The water it ends in.</param>
    /// <param name="fromStart">For one that ends in another: comes from the north or west border.</param>
    public Watercourse(Draft draft, Dice dice, bool isRiver, bool runsSouth, float middle, float swing, int number, Watercourse? into = null, bool fromStart = true)
    {
        IsRiver = isRiver;
        _runsSouth = runsSouth;
        _halfWidth = isRiver ? dice.Between(5, 7.5f) * (into is null ? 1 : 0.8f) : dice.Between(1.4f, 2f);
        var size = draft.Size;
        var bends = new Noise(draft.Seed ^ (0x61u + (uint)number * 0x100u));
        for (var step = 0; step <= size; step++)
        {
            var along = fromStart ? step : size - step;
            var across = middle + swing * bends.At(along / 95f, 0.5f) + MathF.Min(7, swing / 3) * bends.At(along / 31f, 7.5f);
            var place = runsSouth ? new Vector2(across, along) : new Vector2(along, across);
            Course.Add(place);
            if (into is not null && into._distance[Corner(size, place)] < 1.5f) break;
        }
        _distance = Measure(size);
    }

    /// <param name="points">Where a water drawn by hand runs, in order along the map. It passes them in gentle bends.</param>
    /// <param name="width">Of the water from bank to bank.</param>
    public Watercourse(Draft draft, bool isRiver, bool runsSouth, float width, Vector2[] points)
    {
        IsRiver = isRiver;
        _runsSouth = runsSouth;
        _halfWidth = width / 2;
        Vector2[] ways = [.. points.Select(point => runsSouth ? point : new Vector2(point.Y, point.X))];
        for (var part = 1; part < ways.Length; part++)
        {
            Vector2 from = ways[part - 1], to = ways[part];
            var length = to.Y - from.Y;
            float leaving = Lean(part - 1), arriving = Lean(part);
            for (var along = part == 1 ? 0 : 1; along <= length; along++)
            {
                float t = along / length, u = 1 - t;
                var across = from.X * u * u * (1 + 2 * t) + to.X * t * t * (1 + 2 * u) + length * t * u * (leaving * u - arriving * t);
                Course.Add(runsSouth ? new Vector2(across, from.Y + along) : new Vector2(from.Y + along, across));
            }
        }
        _distance = Measure(draft.Size);

        // Metres across for every metre along, as the neighbours of the point have it.
        float Lean(int point)
        {
            Vector2 before = ways[Math.Max(0, point - 1)], after = ways[Math.Min(ways.Length - 1, point + 1)];
            return (after.X - before.X) / (after.Y - before.Y);
        }
    }

    public bool IsRiver { get; }
    public List<Vector2> Course { get; } = [];

    /// <summary>Marks the wet cells, and notes the depth and the distance to the bank.</summary>
    public void Fill(Draft draft, float[] edges, float[] depths)
    {
        var size = draft.Size;
        for (var z = 0; z <= size; z++)
        {
            for (var x = 0; x <= size; x++)
            {
                var corner = z * (size + 1) + x;
                var distance = _distance[corner];
                draft.WaterDistance(x, z) = MathF.Min(draft.WaterDistance(x, z), distance);
                edges[corner] = MathF.Min(edges[corner], distance - _halfWidth);
                if (distance < _halfWidth)
                {
                    var share = distance / _halfWidth;
                    depths[corner] = MathF.Max(depths[corner], (IsRiver ? 1.7f : 0.4f) * (1 - share * share));
                }
                if (x == size || z == size || (distance + _distance[corner + 1] + _distance[corner + size + 1] + _distance[corner + size + 2]) / 4 >= _halfWidth) continue;
                if (IsRiver) draft[x, z] = Terrain.Water;
                else if (draft[x, z] != Terrain.Water) draft[x, z] = Terrain.Shallows;
            }
        }
    }

    /// <summary>Straight bridges square to the river, each long enough to reach from bank to bank.</summary>
    public IEnumerable<Bridge> Crossings(Draft draft)
    {
        const int width = Bridge.DeckWidth + 2;
        const int landing = 2;
        var reach = (int)_halfWidth + 8;
        var first = _runsSouth ? Course.Min(place => place.Y) : Course.Min(place => place.X);
        for (var i = 0; i + width < Course.Count; i += 6)
        {
            var along = (int)first + i;
            if (along < 10 || along + width > draft.Size - 10) continue;
            var middle = Course.Where(place => MathF.Abs((_runsSouth ? place.Y : place.X) - along - width / 2f) < 1).Select(place => (int)(_runsSouth ? place.X : place.Y)).First();
            int from = draft.Size, to = -1;
            for (var line = along; line < along + width; line++)
            {
                for (var across = Math.Max(0, middle - reach); across <= Math.Min(draft.Size - 1, middle + reach); across++)
                {
                    var ground = GroundAt(line, across);
                    if (ground is not (Terrain.Water or Terrain.Shallows)) continue;
                    from = Math.Min(from, across);
                    to = Math.Max(to, across);
                }
            }
            var length = to - from + 1 + 2 * landing;
            if (to < 0 || length > 2 * _halfWidth + 12 || from < 12 || to > draft.Size - 13) continue;
            // Where another river joins, the other end would stand in the water.
            var isDry = true;
            for (var line = along; line < along + width; line++)
                for (var step = 1; step <= landing + 5; step++)
                    isDry &= GroundAt(line, from - step) == Terrain.Grass && GroundAt(line, to + step) == Terrain.Grass;
            if (!isDry) continue;
            yield return _runsSouth
                ? new Bridge(from - landing, along, length, width)
                : new Bridge(along, from - landing, width, length);
        }

        Terrain GroundAt(int line, int across) => _runsSouth ? draft[across, line] : draft[line, across];
    }

    private static int Corner(int size, Vector2 place) =>
        Math.Clamp((int)(place.Y + 0.5f), 0, size) * (size + 1) + Math.Clamp((int)(place.X + 0.5f), 0, size);

    /// <summary>Metres from the corners of the cells to the course: exact nearby, good enough further off.</summary>
    private float[] Measure(int size)
    {
        const int far = (int)Landform.WidestValley + 10;
        var distances = new float[(size + 1) * (size + 1)];
        Array.Fill(distances, 1000);
        for (var i = 0; i < Course.Count; i++)
        {
            var place = Course[i];
            var reach = i % 4 == 0 || i == Course.Count - 1 ? far : Near;
            int px = (int)place.X, pz = (int)place.Y;
            for (var z = Math.Max(0, pz - reach); z <= Math.Min(size, pz + reach); z++)
            {
                for (var x = Math.Max(0, px - reach); x <= Math.Min(size, px + reach); x++)
                {
                    ref var known = ref distances[z * (size + 1) + x];
                    known = MathF.Min(known, Vector2.Distance(place, new Vector2(x, z)));
                }
            }
        }
        return distances;
    }
}
