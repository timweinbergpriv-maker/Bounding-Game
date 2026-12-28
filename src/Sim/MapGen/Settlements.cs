using System.Numerics;

namespace Bounding.Sim;

/// <summary>Finds places to live, and fills them with streets, houses and yards.</summary>
internal sealed class Settlements(Draft draft)
{
    /// <summary>Free ground around every house, for doors, windows and men who pass.</summary>
    private const int Gap = 2;

    private const float StoreyHeight = 3;
    private const float FarmRadius = 24;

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
        LevelBuildings();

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

    /// <summary>A few lanes that turn off the main road and end at the last house.</summary>
    private void LayLanes(Site site, Roads roads)
    {
        if (site.Radius > 45) Square(site.Centre, _dice.Whole(11, 15), _dice.Whole(10, 14), roads);
        for (var i = _dice.Whole(2, 3); i > 0; i--)
        {
            var turn = _dice.SlightTurn();
            var direction = _dice.Whole(0, 3) switch
            {
                0 => turn,
                1 => -turn,
                2 => new Vector2(-turn.Y, turn.X),
                _ => new Vector2(turn.Y, -turn.X),
            };
            var start = site.Centre + new Vector2(_dice.Between(-0.35f, 0.35f), _dice.Between(-0.35f, 0.35f)) * site.Radius;
            var end = start + direction * site.Radius * _dice.Between(0.6f, 0.95f);
            if (IsDry(site.Centre, start) && IsDry(start, end))
            {
                roads.Pave(site.Centre, start, 3.4f);
                roads.Pave(start, end, 3.4f);
            }
        }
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
            if (draft.WaterDistanceAt(new Vector2(left + width / 2f, top + across / 2f)) < 10 + MathF.Max(width, across) / 2f) continue;
            // The front door looks at the street.
            Put(Houses.Plan(left, top, width, across, height, -stepX, -stepZ));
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

    /// <summary>In the draft the whole house counts as built up; its rooms are laid out with the finished map.</summary>
    private void Put(Building building)
    {
        draft.Buildings.Add(building);
        for (var z = building.Z; z < building.Z + building.Depth; z++)
            for (var x = building.X; x < building.X + building.Width; x++)
                draft[x, z] = Terrain.Building;
    }

    /// <summary>Gives many houses a yard or garden with a wall or a hedge around it.</summary>
    private void Enclose(Building house, Site site)
    {
        if (!_dice.Chance(site.Kind == PlaceKind.Town ? 0.4f : 0.65f)) return;
        int west = _dice.Whole(3, 9), north = _dice.Whole(3, 9), east = _dice.Whole(3, 9), south = _dice.Whole(3, 9);
        int left = house.X - west, top = house.Z - north;
        int right = house.X + house.Width + east - 1, bottom = house.Z + house.Depth + south - 1;
        var border = _dice.Chance(0.65f) ? Terrain.LowWall : Terrain.Hedge;
        var gate = _dice.Whole(4, 9);
        for (var x = left; x <= right; x++)
        {
            Fence(x, top, x - left);
            Fence(x, bottom, x - left + 5);
        }
        for (var z = top + 1; z < bottom; z++)
        {
            Fence(left, z, z - top + 3);
            Fence(right, z, z - top + 8);
        }
        if (!_dice.Chance(0.45f)) return;
        // Fruit trees in the garden.
        for (var z = top + 2; z < bottom - 1; z += 5)
            for (var x = left + 2; x < right - 1; x += 5)
                if (draft.IsOpen(x, z) && !draft.IsNear(x, z, 2, Terrain.Building) && !draft.IsNear(x, z, 1, Terrain.Road) && _dice.Chance(0.6f)) draft[x, z] = Terrain.Tree;

        void Fence(int x, int z, int along)
        {
            if (along % 13 == gate || along % 13 == gate + 1) return;
            if (!draft.Contains(x, z) || draft[x, z] != Terrain.Grass || draft.WaterDistanceAt(new Vector2(x, z)) < 10) return;
            if (!draft.IsNear(x, z, 1, Terrain.Building) && !draft.IsNear(x, z, 1, Terrain.Road)) draft[x, z] = border;
        }
    }

    /// <summary>Every house stands on level ground that runs out into the slope around it.</summary>
    private void LevelBuildings()
    {
        const int fringe = 5;
        var levels = new List<float>();
        var isLevel = new bool[draft.Heights.Length];
        foreach (var house in draft.Buildings)
        {
            var sum = 0f;
            for (var z = house.Z; z <= house.Z + house.Depth; z++)
                for (var x = house.X; x <= house.X + house.Width; x++)
                    sum += draft.Height(x, z);
            levels.Add(sum / ((house.Width + 1) * (house.Depth + 1)));
        }
        for (var i = 0; i < levels.Count; i++)
        {
            var house = draft.Buildings[i];
            for (var z = house.Z; z <= house.Z + house.Depth; z++)
            {
                for (var x = house.X; x <= house.X + house.Width; x++)
                {
                    draft.Height(x, z) = levels[i];
                    isLevel[z * (draft.Size + 1) + x] = true;
                }
            }
        }
        for (var i = 0; i < levels.Count; i++)
        {
            var house = draft.Buildings[i];
            for (var z = Math.Max(0, house.Z - fringe); z <= Math.Min(draft.Size, house.Z + house.Depth + fringe); z++)
            {
                for (var x = Math.Max(0, house.X - fringe); x <= Math.Min(draft.Size, house.X + house.Width + fringe); x++)
                {
                    if (isLevel[z * (draft.Size + 1) + x]) continue;
                    var dx = Math.Max(Math.Max(house.X - x, x - house.X - house.Width), 0);
                    var dz = Math.Max(Math.Max(house.Z - z, z - house.Z - house.Depth), 0);
                    var share = MathF.Max(0, 1 - (Math.Max(dx, dz) - 1) / (float)fringe);
                    draft.Height(x, z) += (levels[i] - draft.Height(x, z)) * share;
                }
            }
        }
    }
}
