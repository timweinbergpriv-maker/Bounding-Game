using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// For every cell, eight directions and three stances: how well a soldier is protected, from 0
/// to 100. It serves thinking; whether a bullet hits is always decided by its real line.
/// </summary>
public sealed class CoverMap
{
    private const int Directions = 8;
    private const int Reach = 2;

    private static readonly Stance[] Stances = Enum.GetValues<Stance>();
    private static readonly (int X, int Z)[] Steps = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)];
    private static readonly float[] BodyHeights =
        [.. Stances.Select(s => Balance.Default.Postures.StanceEyeHeights[s] + Balance.Default.Postures.Headroom)];

    private readonly GameMap _map;
    private readonly byte[] _values;

    public CoverMap(GameMap map)
    {
        _map = map;
        _values = new byte[map.Width * map.Depth * Directions * Stances.Length];
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                Measure(x, z);
        map.Changed += MeasureAround;
    }

    /// <summary>Protection of a cell against fire that comes from the given direction.</summary>
    public int Protection(int cell, Vector2 towardsThreat, Stance stance)
    {
        var eighth = (int)MathF.Round(Formations.Facing(towardsThreat) / (MathF.Tau / Directions));
        return _values[Slot(cell, (eighth + Directions) % Directions, stance)];
    }

    private static int Slot(int cell, int direction, Stance stance) =>
        (cell * Directions + direction) * Stances.Length + (int)stance;

    private void MeasureAround(int x, int z)
    {
        for (var cz = z - Reach; cz <= z + Reach; cz++)
            for (var cx = x - Reach; cx <= x + Reach; cx++)
                if (_map.Contains(cx, cz)) Measure(cx, cz);
    }

    private void Measure(int x, int z)
    {
        var cell = _map.Index(x, z);
        var ground = _map.HeightAt(_map.Centre(cell));
        for (var direction = 0; direction < Directions; direction++)
        {
            foreach (var stance in Stances)
            {
                var best = 0f;
                // At a window the sill of the own cell is the cover against everything outside.
                var (outX, outZ) = _map.OutwardOf(x, z);
                if (Steps[direction].X * outX + Steps[direction].Z * outZ > 0)
                    best = Math.Clamp(_map.CoverHeight(x, z) / BodyHeights[(int)stance], 0, 1);
                for (var step = 1; step <= Reach; step++)
                {
                    int cx = x + Steps[direction].X * step, cz = z + Steps[direction].Z * step;
                    if (!_map.Contains(cx, cz)) break;
                    var strength = GameMap.Values(_map[cx, cz]).Material switch
                    {
                        ObstacleMaterial.Stone or ObstacleMaterial.Brick or ObstacleMaterial.Earth => 1f,
                        ObstacleMaterial.Wood => 0.5f,
                        _ => 0f,
                    };
                    var height = _map.HeightAt(_map.Centre(_map.Index(cx, cz))) - ground;
                    var share = MathF.Max(height, (height + _map.CoverHeight(cx, cz)) * strength) / BodyHeights[(int)stance];
                    best = MathF.Max(best, Math.Clamp(share, 0, 1) * (step == 1 ? 1 : 0.7f));
                }
                _values[Slot(cell, direction, stance)] = (byte)(best * 100);
            }
        }
    }
}
