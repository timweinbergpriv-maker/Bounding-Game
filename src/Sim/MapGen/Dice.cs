using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The chance of the map generator. Only basic arithmetic is used here and in the whole generator,
/// no sines or powers: those may differ in the last digit between computers, and with them the map.
/// </summary>
internal sealed class Dice(uint seed, int purpose)
{
    private readonly RandomStream _stream = new(seed, purpose);

    public float Next() => _stream.Next();
    public float Between(float least, float most) => least + (most - least) * Next();

    /// <summary>A whole number, both limits included.</summary>
    public int Whole(int least, int most) => Math.Min(most, least + (int)(Next() * (most - least + 1)));

    public bool Chance(float share) => Next() < share;

    public void Shuffle<T>(List<T> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var other = Whole(0, i);
            (items[i], items[other]) = (items[other], items[i]);
        }
    }

    /// <summary>A direction up to about 25 degrees away from the axes.</summary>
    public Vector2 SlightTurn()
    {
        var t = Between(-0.22f, 0.22f);
        return new Vector2(1 - t * t, 2 * t) / (1 + t * t);
    }
}

/// <summary>Smooth random hills between about -1 and 1.</summary>
internal sealed class Noise(uint seed)
{
    public float At(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = Ease(x - ix), fy = Ease(y - iy);
        var north = Corner(ix, iy) * (1 - fx) + Corner(ix + 1, iy) * fx;
        var south = Corner(ix, iy + 1) * (1 - fx) + Corner(ix + 1, iy + 1) * fx;
        return north * (1 - fy) + south * fy;
    }

    /// <summary>Several layers, each finer and weaker than the one before.</summary>
    public float Layered(float x, float y, int layers)
    {
        float sum = 0, strength = 1, total = 0;
        for (var i = 0; i < layers; i++)
        {
            sum += At(x, y) * strength;
            total += strength;
            strength *= 0.45f;
            // Shifted, so that the grids of the layers do not lie on top of each other.
            (x, y) = (x * 2.1f + 17.3f, y * 2.1f + 5.7f);
        }
        return sum / total;
    }

    private static float Ease(float t) => t * t * t * (t * (t * 6 - 15) + 10);

    private float Corner(int x, int y)
    {
        var mixed = seed ^ ((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u);
        mixed = (mixed ^ (mixed >> 15)) * 0x2C1B3C6Du;
        mixed = (mixed ^ (mixed >> 12)) * 0x297A2D39u;
        mixed ^= mixed >> 15;
        return (mixed >> 8) / (float)(1 << 23) - 1;
    }
}
