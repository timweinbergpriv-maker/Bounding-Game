using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Finds what nobody would build or plant like that: things that stand in each other's way.</summary>
internal static class MapFaults
{
    private const int LeastBetweenHouses = 3;

    public static List<string> Of(GameMap map)
    {
        var faults = new List<string>();
        for (var z = 0; z < map.Depth; z++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                if (map[x, z] == Terrain.Tree && IsNear(x, z, 2, Terrain.Field)) faults.Add($"tree in the crops at {x}, {z}");
                if (IsFence(x, z) && IsNear(x, z, 1, Terrain.Field)) faults.Add($"fence in the crops at {x}, {z}");
                if (IsCrossing(x, z)) faults.Add($"fences cross at {x}, {z}");
            }
        }
        for (var i = 0; i < map.Buildings.Count; i++)
        {
            var house = map.Buildings[i];
            int right = house.X + house.Width, bottom = house.Z + house.Depth;
            for (var z = house.Z - 3; z < bottom + 3; z++)
            {
                for (var x = house.X - 3; x < right + 3; x++)
                {
                    if (!map.Contains(x, z)) continue;
                    var away = Math.Max(Math.Max(house.X - x, x - right + 1), Math.Max(house.Z - z, z - bottom + 1));
                    if (map[x, z] == Terrain.Tree && away <= 2) faults.Add($"tree at the wall of the house at {house.X}, {house.Z}");
                    if (IsFence(x, z) && away <= 1) faults.Add($"fence at the wall of the house at {house.X}, {house.Z}");
                    if (map[x, z] == Terrain.Field && away <= 2) faults.Add($"crops at the wall of the house at {house.X}, {house.Z}");
                }
            }
            for (var z = house.Z; z < bottom; z++)
                if (Runs(house.X - 1, z, -1, 0) && Runs(right, z, 1, 0)) faults.Add($"fence through the house at {house.X}, {house.Z}");
            for (var x = house.X; x < right; x++)
                if (Runs(x, house.Z - 1, 0, -1) && Runs(x, bottom, 0, 1)) faults.Add($"fence through the house at {house.X}, {house.Z}");
            for (var j = i + 1; j < map.Buildings.Count; j++)
            {
                var other = map.Buildings[j];
                var apart = Math.Max(Math.Max(other.X - right, house.X - other.X - other.Width), Math.Max(other.Z - bottom, house.Z - other.Z - other.Depth));
                if (apart < LeastBetweenHouses) faults.Add($"houses {apart} m apart at {house.X}, {house.Z}");
            }
        }
        return faults;

        bool Is(int x, int z, Terrain terrain) => map.Contains(x, z) && map[x, z] == terrain;
        bool IsFence(int x, int z) => Is(x, z, Terrain.LowWall) || Is(x, z, Terrain.Hedge);

        bool IsNear(int x, int z, int reach, Terrain terrain)
        {
            for (var cz = z - reach; cz <= z + reach; cz++)
                for (var cx = x - reach; cx <= x + reach; cx++)
                    if (Is(cx, cz, terrain)) return true;
            return false;
        }

        // A fence that heads straight for the house, unless it only comes up to the fence around it.
        bool Runs(int x, int z, int stepX, int stepZ) =>
            Enumerable.Range(2, 3).All(i => IsFence(x + stepX * i, z + stepZ * i))
            && !Enumerable.Range(1, 3).Any(i => IsFence(x + stepX * i + stepZ, z + stepZ * i + stepX) || IsFence(x + stepX * i - stepZ, z + stepZ * i - stepX));

        // Bushes grow as they like, so a wall has to be part of it.
        bool IsCrossing(int x, int z)
        {
            if (!IsFence(x, z)) return false;
            var hasWall = false;
            foreach (var (stepX, stepZ) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                for (var i = 1; i <= 2; i++)
                {
                    if (!IsFence(x + stepX * i, z + stepZ * i)) return false;
                    hasWall |= Is(x + stepX * i, z + stepZ * i, Terrain.LowWall);
                }
            }
            return hasWall;
        }
    }
}
