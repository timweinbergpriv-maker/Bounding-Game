using System.Numerics;

namespace Bounding.Sim;

/// <summary>Finds places to live, and fills them with streets, houses and yards.</summary>
internal sealed class Settlements(Draft draft)
{
    /// <summary>Free ground around every house, for doors, windows and men who pass.</summary>
    private const int Gap = 2;

    private const float StoreyHeight = 3;
    private const float FarmRadius = 24;
    private const float ShortestLane = 24;

    /// <summary>Metres between a lane and the next street, no more than <see cref="Draft.RoadDistance"/> knows.</summary>
    private const float LaneRoom = 11;

    private readonly Dice _dice = new(draft.Seed, 2);

    /// <summary>
    /// Spreads the places that are worth fighting for. They lie opposite each other around the
    /// middle, so that neither side has the shorter way to more of them.
    /// </summary>
    public void ChooseSites()
    {
        var skew = _dice.Between(-0.08f, 0.08f);
        var tilt = _dice.Chance(0.5f) ? 1 : -1;
        List<(Vector2 At, PlaceSide Side)> places =
        [
            (new(0.5f, 0.5f), PlaceSide.Elsewhere), (new(0.5f + skew, 0.18f), PlaceSide.North), (new(0.5f - skew, 0.82f), PlaceSide.South),
            .. Pair(0.29f, -0.15f), .. Pair(0.31f, 0.22f), .. Pair(0.17f, -0.34f), .. Pair(0.17f, 0.36f),
        ];
        var count = draft.Settings.Places;
        // An even number leaves one out on the line between the two sides, where nobody misses it.
        if (count % 2 == 0) places.RemoveAt(count == 2 || _dice.Chance(0.5f) ? 2 : 1);

        for (var i = 0; i < count; i++)
        {
            var (kind, radius) = KindOf(i);
            var wish = (places[i].At + new Vector2(_dice.Between(-0.025f, 0.025f), _dice.Between(-0.025f, 0.025f))) * draft.Size;
            draft.Sites.Add(new Site(FindBuildingGround(wish, kind == PlaceKind.Farm ? 24 : 18), radius, kind, places[i].Side));
        }

        (Vector2, PlaceSide)[] Pair(float x, float z) =>
            [(new(x, 0.5f + tilt * z), PlaceSide.Elsewhere), (new(1 - x, 0.5f - tilt * z), PlaceSide.Elsewhere)];
    }

    /// <summary>Takes the edge off the hills where people build.</summary>
    public void LevelGround()
    {
        foreach (var site in draft.Sites)
        {
            var level = draft.HeightAt(site.Centre);
            var reach = site.Radius * 1.5f;
            for (var z = Math.Max(0, (int)(site.Centre.Y - reach)); z <= Math.Min(draft.Size, (int)(site.Centre.Y + reach)); z++)
            {
                for (var x = Math.Max(0, (int)(site.Centre.X - reach)); x <= Math.Min(draft.Size, (int)(site.Centre.X + reach)); x++)
                {
                    var share = 1 - Vector2.Distance(site.Centre, new Vector2(x, z)) / reach;
                    // The banks stay as the water has made them.
                    var bank = Math.Clamp((draft.WaterDistance(x, z) - 14) / 12, 0, 1);
                    if (share > 0) draft.Height(x, z) += (level - draft.Height(x, z)) * MathF.Min(1, share * 2) * 0.65f * bank;
                }
            }
        }
    }

    /// <summary>The streets that belong to a place itself, besides the roads that pass through.</summary>
    public void LayStreets(Roads roads)
    {
        foreach (var site in draft.Sites)
        {
            if (site.Kind == PlaceKind.Town) LayTown(site, roads);
            else if (site.Kind != PlaceKind.Farm) LayLanes(site, roads);
        }
    }

    public void BuildHouses()
    {
        foreach (var site in draft.Sites)
        {
            var first = draft.Buildings.Count;
            var streets = StreetsOf(site);
            if (site.Kind is PlaceKind.Town or PlaceKind.Village && site.Radius > 30) PlaceAlong(site, streets, 1, _ => (9, _dice.Whole(16, 18), 8, 5));
            switch (site.Kind)
            {
                case PlaceKind.Farm:
                    PlaceAlong(site, streets, 1, _ => (_dice.Whole(9, 12), _dice.Whole(7, 9), 2 * StoreyHeight, _dice.Whole(3, 5)));
                    PlaceAlong(site, streets, _dice.Whole(2, 3), _ => (_dice.Whole(10, 16), _dice.Whole(7, 9), 4.5f, _dice.Whole(3, 7)));
                    break;
                case PlaceKind.Town:
                    PlaceAlong(site, streets, (int)(site.Radius * site.Radius * 3.14f / 300), TownHouse);
                    break;
                default:
                    PlaceAlong(site, streets, (int)(site.Radius * site.Radius / 105) + _dice.Whole(0, 4), VillageHouse);
                    break;
            }
            foreach (var building in draft.Buildings[first..]) Enclose(building, site);
        }
        draft.LevelBuildings();

        (int, int, float, int) TownHouse(float outwards) =>
            (_dice.Whole(9, 15), _dice.Whole(8, 11), outwards < 0.7f || _dice.Chance(0.5f) ? 2 * StoreyHeight : 4.5f, _dice.Whole(1, 2));

        (int, int, float, int) VillageHouse(float outwards) => _dice.Chance(0.25f)
            ? (_dice.Whole(10, 15), _dice.Whole(7, 9), 4.5f, _dice.Whole(4, 8))
            : (_dice.Whole(7, 11), _dice.Whole(7, 9), _dice.Chance(0.4f) ? 2 * StoreyHeight : 4, _dice.Whole(2, 5));
    }

    /// <summary>The largest places come first: in the middle and on the line between the two sides.</summary>
    private (PlaceKind Kind, float Radius) KindOf(int number)
    {
        var (size, settings) = (draft.Size, draft.Settings);
        if (number < settings.Towns)
            return (PlaceKind.Town, number == 0 ? size switch { <= 200 => 50, <= 400 => 90, <= 600 => 125, _ => 160 } : size <= 600 ? 65 : 85);
        if (number >= settings.Towns + settings.Villages) return (PlaceKind.Farm, FarmRadius);
        if (number > 0) return (PlaceKind.Village, size <= 200 ? 26 : 40);
        return (PlaceKind.Village, settings.Villages == 1 ? size <= 200 ? 40 : 55 : size <= 200 ? 31 : 50);
    }

    /// <summary>The flattest dry place near the wish.</summary>
    private Vector2 FindBuildingGround(Vector2 wish, float fromWater)
    {
        var best = wish;
        var bestScore = float.MaxValue;
        for (var dz = -10; dz <= 10; dz++)
        {
            for (var dx = -10; dx <= 10; dx++)
            {
                var place = wish + new Vector2(dx, dz) * 4;
                if (place.X < 22 || place.Y < 22 || place.X > draft.Size - 22 || place.Y > draft.Size - 22) continue;
                float lowest = float.MaxValue, highest = float.MinValue;
                foreach (var offset in (ReadOnlySpan<Vector2>)[new(-12, 0), new(12, 0), new(0, -12), new(0, 12), new(0, 0)])
                {
                    var height = draft.HeightAt(place + offset);
                    lowest = MathF.Min(lowest, height);
                    highest = MathF.Max(highest, height);
                }
                var score = Vector2.Distance(place, wish) * 0.12f + (highest - lowest) + MathF.Max(0, fromWater - draft.WaterDistanceAt(place)) * 5;
                if (score >= bestScore) continue;
                (best, bestScore) = (place, score);
            }
        }
        return best;
    }

    /// <summary>Blocks of uneven size around a market square, fraying out at the edge of the town.</summary>
    private void LayTown(Site site, Roads roads)
    {
        var columns = Lines(site.Centre.X);
        var rows = Lines(site.Centre.Y);
        var planned = new List<(Vector2 A, Vector2 B)>();
        for (var i = 0; i < columns.Count; i++)
        {
            for (var j = 0; j < rows.Count; j++)
            {
                if (i + 1 < columns.Count) Street(new(columns[i], rows[j]), new(columns[i + 1], rows[j]));
                if (j + 1 < rows.Count) Street(new(columns[i], rows[j]), new(columns[i], rows[j + 1]));
            }
        }
        // Outwards from the roads that are there: a street that nobody can drive to is left out.
        while (planned.FindIndex(street => IsRoad(street.A) || IsRoad(street.B)) is var next and >= 0)
        {
            roads.Pave(planned[next].A, planned[next].B, 5);
            planned.RemoveAt(next);
        }
        int width = _dice.Whole(18, 26), depth = _dice.Whole(16, 22);
        Square(site.Centre, width, depth, roads);

        List<float> Lines(float middle)
        {
            var lines = new List<float> { middle };
            for (var at = middle; at < middle + site.Radius;) lines.Add(at += _dice.Between(32, 46));
            for (var at = middle; at > middle - site.Radius;) lines.Insert(0, at -= _dice.Between(32, 46));
            return lines;
        }

        void Street(Vector2 a, Vector2 b)
        {
            var share = Vector2.Distance((a + b) / 2, site.Centre) / site.Radius;
            if (share > _dice.Between(0.8f, 1.1f) || _dice.Chance(0.1f)) return;
            if (IsDry(a, b)) planned.Add((a, b));
        }

        bool IsRoad(Vector2 p) => draft[(int)p.X, (int)p.Y] == Terrain.Road;
    }

    /// <summary>
    /// A few lanes that turn off a street. Each keeps so far from the others that houses with their yards
    /// find room between them, and either leads through to another street or ends at the last house.
    /// </summary>
    private void LayLanes(Site site, Roads roads)
    {
        if (site.Radius > 45) Square(site.Centre, _dice.Whole(11, 15), _dice.Whole(10, 14), roads);
        var turn = _dice.SlightTurn();
        for (var wanted = _dice.Whole(2, 4); wanted > 0; wanted--)
        {
            foreach (var (x, z) in StreetsOf(site).Take(40))
            {
                var direction = _dice.Whole(0, 3) switch
                {
                    0 => turn,
                    1 => -turn,
                    2 => new Vector2(-turn.Y, turn.X),
                    _ => new Vector2(turn.Y, -turn.X),
                };
                var start = new Vector2(x + 0.5f, z + 0.5f);
                var length = LaneFrom(site, start, direction);
                if (length < ShortestLane || !IsDry(start, start + direction * length)) continue;
                roads.Pave(start, start + direction * length, 3.4f);
                break;
            }
        }
    }

    /// <summary>How far a lane can go in the direction, 0 when it would run alongside a street.</summary>
    private float LaneFrom(Site site, Vector2 start, Vector2 direction)
    {
        var wish = site.Radius * _dice.Between(0.6f, 1.1f);
        for (var length = 5f; ; length++)
        {
            var place = start + direction * length;
            if (length >= wish || Vector2.Distance(place, site.Centre) > site.Radius) return length;
            if (IsApart(place, length)) continue;
            // Another street comes close. If it lies ahead the lane leads there, otherwise it ends in good time.
            for (var ahead = 0; ahead < 2 * LaneRoom; ahead++)
                if (RoadDistanceAt(place + direction * ahead) == 0) return length > LaneRoom ? length + ahead : 0;
            return length - 5;
        }

        // To both sides as well, since a street that runs alongside needs room for two rows of houses.
        bool IsApart(Vector2 place, float length)
        {
            var least = MathF.Min(LaneRoom, length * 0.6f - 2);
            var side = new Vector2(-direction.Y, direction.X) * LaneRoom;
            return RoadDistanceAt(place) >= least && RoadDistanceAt(place + side) >= least && RoadDistanceAt(place - side) >= least;
        }

        float RoadDistanceAt(Vector2 p) => draft.Contains((int)p.X, (int)p.Y) ? draft.RoadDistance((int)p.X, (int)p.Y) : float.MaxValue;
    }

    private void Square(Vector2 centre, int width, int depth, Roads roads)
    {
        for (var line = -depth / 2f + 2; line <= depth / 2f - 2; line += 2)
        {
            Vector2 west = centre + new Vector2(-width / 2f + 2, line), east = centre + new Vector2(width / 2f - 2, line);
            if (IsDry(west, east)) roads.Pave(west, east, 4);
        }
    }

    private bool IsDry(Vector2 a, Vector2 b)
    {
        for (var i = 0; i <= 10; i++)
        {
            var p = Vector2.Lerp(a, b, i / 10f);
            if (p.X < 6 || p.Y < 6 || p.X > draft.Size - 6 || p.Y > draft.Size - 6 || draft.WaterDistanceAt(p) < 13) return false;
        }
        return true;
    }

    private List<(int X, int Z)> StreetsOf(Site site)
    {
        var cells = new List<(int, int)>();
        for (var z = 1; z < draft.Size - 1; z++)
            for (var x = 1; x < draft.Size - 1; x++)
                if (draft[x, z] == Terrain.Road && Vector2.Distance(site.Centre, new Vector2(x, z)) < site.Radius) cells.Add((x, z));
        _dice.Shuffle(cells);
        return cells;
    }

    /// <summary>
    /// Puts up to so many houses along the streets. The plan gives length along the street, depth,
    /// height and distance to the street for a place, from 0 in the middle to 1 at the edge.
    /// </summary>
    private void PlaceAlong(Site site, List<(int X, int Z)> streets, int count, Func<float, (int Length, int Depth, float Height, int Setback)> plan)
    {
        foreach (var (x, z) in streets)
        {
            if (count <= 0) return;
            var outwards = Vector2.Distance(site.Centre, new Vector2(x, z)) / site.Radius;
            if (_dice.Chance(outwards * 0.5f)) continue;
            var (stepX, stepZ) = _dice.Whole(0, 3) switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), _ => (0, -1) };
            var edge = 1;
            while (edge < 8 && draft.Contains(x + stepX * edge, z + stepZ * edge) && draft[x + stepX * edge, z + stepZ * edge] == Terrain.Road) edge++;
            if (edge == 8) continue;

            var (length, depth, height, setback) = plan(outwards);
            var near = edge + setback;
            var (width, across) = stepX != 0 ? (depth, length) : (length, depth);
            var left = stepX switch { 1 => x + near, -1 => x - near - width + 1, _ => x - width / 2 };
            var top = stepZ switch { 1 => z + near, -1 => z - near - across + 1, _ => z - across / 2 };
            // Closer to the street than to a neighbour is fine, but never on it.
            if (!draft.IsFree(left - Gap, top - Gap, width + 2 * Gap, across + 2 * Gap) && !(setback < Gap && FitsAtStreet(left, top, width, across))) continue;
            if (HasNeighbour(left, top, width, across, site.Kind == PlaceKind.Town ? 3 : 4)) continue;
            if (draft.WaterDistanceAt(new Vector2(left + width / 2f, top + across / 2f)) < 10 + MathF.Max(width, across) / 2f) continue;
            // The front door looks at the street.
            draft.Put(Houses.Plan(left, top, width, across, height, -stepX, -stepZ));
            count--;
        }
    }

    /// <summary>Like a free place, but the pavement in front may be part of the street.</summary>
    private bool FitsAtStreet(int x, int z, int width, int depth)
    {
        if (!draft.IsFree(x, z, width, depth) || !draft.Contains(x - Gap, z - Gap) || !draft.Contains(x + width + Gap - 1, z + depth + Gap - 1)) return false;
        for (var cz = z - Gap; cz < z + depth + Gap; cz++)
            for (var cx = x - Gap; cx < x + width + Gap; cx++)
                if (draft[cx, cz] is not (Terrain.Grass or Terrain.Road)) return false;
        return true;
    }

    /// <summary>True when another house stands closer than so many metres, or has its yard there.</summary>
    private bool HasNeighbour(int x, int z, int width, int depth, int apart)
    {
        for (var cz = Math.Max(0, z - apart); cz < Math.Min(draft.Size, z + depth + apart); cz++)
            for (var cx = Math.Max(0, x - apart); cx < Math.Min(draft.Size, x + width + apart); cx++)
                if (draft[cx, cz] == Terrain.Building || draft.IsYard(cx, cz)) return true;
        return false;
    }

    /// <summary>
    /// Gives many houses a yard or garden with a wall or a hedge around it. It grows from the house to all
    /// sides until it comes to a street, to a neighbour or to his fence, which both of them then share.
    /// </summary>
    private void Enclose(Building house, Site site)
    {
        if (!_dice.Chance(site.Kind == PlaceKind.Town ? 0.45f : 0.75f)) return;
        var most = site.Kind == PlaceKind.Town ? 9 : 13;
        // West, north, east and south, each with the metres it is to go beyond the least.
        int[] wishes = [_dice.Whole(1, most - 2), _dice.Whole(1, most - 2), _dice.Whole(1, most - 2), _dice.Whole(1, most - 2)];
        int[] sides = [house.X - Gap, house.Z - Gap, house.X + house.Width + Gap - 1, house.Z + house.Depth + Gap - 1];
        var isOpen = new bool[4];
        for (var side = 0; side < 4; side++) isOpen[side] = !Border(side, sides).Any(cell => IsFence(cell.X, cell.Z));
        while (isOpen.Contains(true))
        {
            for (var side = 0; side < 4; side++)
            {
                if (!isOpen[side]) continue;
                int[] wider = [.. sides];
                wider[side] += side < 2 ? -1 : 1;
                var line = Border(side, wider).ToList();
                // Rather up to the fence of the neighbour than beside it.
                isOpen[side] = (--wishes[side] >= 0 || LeadsToFence(side)) && line.TrueForAll(cell => IsFree(cell.X, cell.Z));
                if (!isOpen[side]) continue;
                sides = wider;
                isOpen[side] = !line.Exists(cell => IsFence(cell.X, cell.Z));
            }
        }

        var gates = Gates(house, sides);
        var border = _dice.Chance(0.65f) ? Terrain.LowWall : Terrain.Hedge;
        for (var side = 0; side < 4; side++)
        {
            var beside = Border(side, sides).Where(cell => RunsBeside(cell.X, cell.Z, side)).ToHashSet();
            foreach (var (x, z) in Border(side, sides))
            {
                if (beside.Contains((x, z))) continue;
                if (gates.Contains((x, z)) || !draft.Contains(x, z) || draft[x, z] != Terrain.Grass || draft.WaterDistance(x, z) < 10) continue;
                if (!draft.IsNear(x, z, 1, Terrain.Building) && !draft.IsNear(x, z, 1, Terrain.Road)) draft[x, z] = border;
            }
        }
        var hasTrees = _dice.Chance(0.5f);
        for (var z = Math.Max(0, sides[1] + 1); z < Math.Min(draft.Size, sides[3]); z++)
        {
            for (var x = Math.Max(0, sides[0] + 1); x < Math.Min(draft.Size, sides[2]); x++)
            {
                draft.IsYard(x, z) = true;
                // Fruit trees in rows, with room to walk along the fence.
                if (!hasTrees || (x - sides[0]) % 5 != 3 || (z - sides[1]) % 5 != 3 || x > sides[2] - 2 || z > sides[3] - 2) continue;
                if (draft[x, z] == Terrain.Grass && !draft.IsNear(x, z, 3, Terrain.Building) && !draft.IsNear(x, z, 2, Terrain.Road) && _dice.Chance(0.75f)) draft[x, z] = Terrain.Tree;
            }
        }

        // One or two steps further out.
        bool LeadsToFence(int side)
        {
            for (var step = 1; step <= 2; step++)
            {
                int[] further = [.. sides];
                further[side] += side < 2 ? -step : step;
                if (Border(side, further).Count(cell => IsFence(cell.X, cell.Z)) > 2) return true;
            }
            return false;
        }

        // The fence of the neighbour does for both.
        bool RunsBeside(int x, int z, int side)
        {
            for (var step = 1; step <= 2; step++)
            {
                var (outX, outZ) = side % 2 == 0 ? (side == 0 ? -step : step, 0) : (0, side == 1 ? -step : step);
                var (alongX, alongZ) = side % 2 == 0 ? (0, 1) : (1, 0);
                if (IsFence(x + outX, z + outZ) && (IsFence(x + outX + alongX, z + outZ + alongZ) || IsFence(x + outX - alongX, z + outZ - alongZ))) return true;
            }
            return false;
        }

        bool IsFence(int x, int z) => draft.Contains(x, z) && draft[x, z] is Terrain.LowWall or Terrain.Hedge;

        bool IsFree(int x, int z) => draft.Contains(x, z) && (draft[x, z] == Terrain.Grass || IsFence(x, z)) && !draft.IsYard(x, z)
            && draft.WaterDistance(x, z) >= 10 && !draft.IsNear(x, z, 1, Terrain.Building) && !draft.IsNear(x, z, 1, Terrain.Road);
    }

    /// <summary>The cells along one side of a yard, both corners included.</summary>
    private static IEnumerable<(int X, int Z)> Border(int side, int[] sides) => side % 2 == 0
        ? Enumerable.Range(sides[1], sides[3] - sides[1] + 1).Select(z => (sides[side], z))
        : Enumerable.Range(sides[0], sides[2] - sides[0] + 1).Select(x => (x, sides[side]));

    /// <summary>A gap in the fence ahead of every door of the house.</summary>
    private static HashSet<(int X, int Z)> Gates(Building house, int[] sides)
    {
        var gates = new HashSet<(int, int)>();
        foreach (var door in house.Openings)
        {
            if (door is not { Kind: OpeningKind.Door, Storey: 0 }) continue;
            var (outX, outZ) = house.Outward(door.X, door.Z);
            for (var aside = -1; aside <= 1; aside++)
            {
                if (outX != 0) gates.Add((sides[outX < 0 ? 0 : 2], door.Z + aside));
                else if (outZ != 0) gates.Add((door.X + aside, sides[outZ < 0 ? 1 : 3]));
            }
        }
        return gates;
    }
}
