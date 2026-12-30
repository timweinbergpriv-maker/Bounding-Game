namespace Bounding.Sim;

/// <summary>Draws up houses that can be entered: where the doors, windows and inner walls go.</summary>
public static class Houses
{
    private const float TwoStoreysFrom = 5.5f;
    private const int TwoRoomsFrom = 9;

    /// <summary>
    /// A house with its front door on the side that looks along (<paramref name="frontX"/>,
    /// <paramref name="frontZ"/>), a back door opposite, windows all round and, when it is long
    /// enough, a wall across the middle.
    /// </summary>
    /// <param name="isInRow">Whether its neighbours stand wall to wall with it, so that there are windows only in front and behind.</param>
    /// <param name="hasFlatRoof">
    /// Whether its roof is flat. A house of one storey then gets stairs up to it: the roof is its upper
    /// floor, and its walls end as a parapet above it, whatever height was asked for.
    /// </param>
    public static Building Plan(int x, int z, int width, int depth, float height, int frontX, int frontZ, bool isInRow = false, bool hasFlatRoof = false)
    {
        var openings = new List<Opening>();
        var innerWalls = new List<(int X, int Z)>();
        var hasTerrace = hasFlatRoof && height < TwoStoreysFrom;
        var storeys = hasTerrace || height >= TwoStoreysFrom ? 2 : 1;
        int right = x + width - 1, bottom = z + depth - 1;

        // The inner wall runs across the longer side, a little off the middle.
        var isWide = width >= depth;
        if (Math.Max(width, depth) >= TwoRoomsFrom)
        {
            var at = isWide ? x + width / 2 : z + depth / 2;
            var gap = isWide ? z + 1 + (depth - 2) / 3 : x + 1 + (width - 2) / 3;
            for (var i = 1; i < (isWide ? depth : width) - 1; i++)
            {
                var cell = isWide ? (at, z + i) : (x + i, at);
                innerWalls.Add(cell);
                if ((isWide ? cell.Item2 : cell.Item1) == gap) openings.Add(new Opening(cell.Item1, cell.Item2, OpeningKind.Door));
            }
        }

        var front = frontX != 0 ? (frontX > 0 ? right : x, z + depth / 2) : (x + width / 2, frontZ > 0 ? bottom : z);
        var back = frontX != 0 ? (frontX > 0 ? x : right, z + (depth - 1) / 2 - 1) : (x + (width - 1) / 2 - 1, frontZ > 0 ? z : bottom);
        var doors = new List<(int X, int Z)> { Clear(front), Clear(back) };
        foreach (var (doorX, doorZ) in doors) openings.Add(new Opening(doorX, doorZ, OpeningKind.Door));

        for (var i = 1; i < width - 1; i++)
        {
            Window(x + i, z, i);
            Window(x + i, bottom, i);
        }
        for (var i = 1; i < depth - 1; i++)
        {
            Window(x, z + i, i);
            Window(right, z + i, i);
        }
        var house = new Building(x, z, width, depth, hasTerrace ? Building.StoreyHeight + Building.ParapetHeight : height)
        {
            Storeys = storeys, HasTerrace = hasTerrace, Openings = [.. openings], InnerWalls = [.. innerWalls],
        };
        if (storeys == 1) return house;
        var stairs = Stairs.PlaceIn(house);
        // Too small for stairs, it stays a house with a roof nobody gets onto.
        return stairs is null && hasTerrace ? Plan(x, z, width, depth, height, frontX, frontZ, isInRow) : house with { Stairs = stairs };

        // A door never opens onto the end of the inner wall.
        (int X, int Z) Clear((int X, int Z) door)
        {
            var isBlocked = innerWalls.Any(wall => Math.Abs(wall.X - door.X) + Math.Abs(wall.Z - door.Z) == 1);
            if (!isBlocked) return door;
            return door.X == x || door.X == right ? (door.X, door.Z - 1) : (door.X - 1, door.Z);
        }

        // Every second cell of a wall, counted from its door where it has one.
        void Window(int cellX, int cellZ, int index)
        {
            var isAcross = cellZ == z || cellZ == bottom;
            if (isInRow && isAcross != (frontZ != 0)) return;
            var door = doors.Where(d => isAcross ? d.Z == cellZ : d.X == cellX).Select(d => (int?)(isAcross ? d.X - x : d.Z - z)).FirstOrDefault();
            if ((index - (door ?? 1)) % 2 != 0 || index == door) return;
            if (innerWalls.Any(wall => Math.Abs(wall.X - cellX) + Math.Abs(wall.Z - cellZ) == 1)) return;
            openings.Add(new Opening(cellX, cellZ, OpeningKind.Window));
            if (storeys > 1) openings.Add(new Opening(cellX, cellZ, OpeningKind.Window, 1));
        }
    }

    /// <summary>The same house on the other half of a map that is turned by 180 degrees.</summary>
    public static Building Turned(Building house, int mapWidth, int mapDepth) =>
        new(mapWidth - house.X - house.Width, mapDepth - house.Z - house.Depth, house.Width, house.Depth, house.Height)
        {
            Storeys = house.Storeys,
            HasTerrace = house.HasTerrace,
            Look = house.Look,
            Stairs = house.Stairs?.Turned(mapWidth, mapDepth),
            Openings = [.. house.Openings.Select(o => o with { X = mapWidth - 1 - o.X, Z = mapDepth - 1 - o.Z })],
            InnerWalls = [.. house.InnerWalls.Select(w => (mapWidth - 1 - w.X, mapDepth - 1 - w.Z))],
        };
}
