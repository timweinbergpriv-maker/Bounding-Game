using System.Numerics;

namespace Bounding.Sim;

/// <summary>What the maps of the missions are drawn with.</summary>
internal static class Ground
{
    public static void Tree(GameMap map, Vector2 place)
    {
        var (x, z) = ((int)place.X, (int)place.Y);
        if (map.Contains(x, z) && map[x, z] is Terrain.Grass or Terrain.Field) map.Set(x, z, Terrain.Tree);
    }

    /// <summary>Roads and streams, as wide everywhere however they run.</summary>
    public static void Lay(GameMap map, Vector2[] way, float width, Terrain terrain)
    {
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                if (Distance(new Vector2(x + 0.5f, z + 0.5f), way) <= width / 2) map.Set(x, z, terrain);
    }

    public static void Row(GameMap map, int x, int z, int width, int depth, Terrain terrain)
    {
        for (var i = 0; i < Math.Max(width, depth); i++)
        {
            // Gates, so that nobody has to climb.
            if (i % 12 is 6 or 7) continue;
            var (cx, cz) = width > depth ? (x + i, z) : (x, z + i);
            if (map[cx, cz] is Terrain.Grass or Terrain.Field) map.Set(cx, cz, terrain);
        }
    }

    public static float Distance(Vector2 p, Vector2[] way)
    {
        var least = float.MaxValue;
        for (var i = 1; i < way.Length; i++)
        {
            var (from, along) = (way[i - 1], way[i] - way[i - 1]);
            var share = Math.Clamp(Vector2.Dot(p - from, along) / along.LengthSquared(), 0, 1);
            least = MathF.Min(least, Vector2.Distance(p, from + along * share));
        }
        return least;
    }

    public static float Smooth(float share)
    {
        share = Math.Clamp(share, 0, 1);
        return share * share * (3 - 2 * share);
    }
}
