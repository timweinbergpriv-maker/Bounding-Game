using System.Numerics;

namespace Bounding.Sim;

/// <summary>Straight lines through the battlefield, for eyes and bullets. Y is the height.</summary>
public static class Trace
{
    /// <summary>1 for a free view, 0 for none. Leaves and grass on the way take their share.</summary>
    public static float Visibility(GameMap map, Vector3 from, Vector3 to)
    {
        var visibility = 1f;
        foreach (var crossing in new GridWalk(map, from, to))
        {
            if (crossing.IsUnderground) return 0;
            if (!crossing.IsBelowObstacle) continue;
            var values = GameMap.Values(map[crossing.X, crossing.Z]);
            visibility *= 1 - values.Concealment;
            if (visibility < 0.02f) return 0;
        }
        return visibility;
    }

    /// <summary>
    /// How far a bullet gets, as a share of the way. <paramref name="passesWood"/> is asked at
    /// every trunk or wooden wall.
    /// </summary>
    public static float Reach(GameMap map, Vector3 from, Vector3 to, Func<bool> passesWood)
    {
        foreach (var crossing in new GridWalk(map, from, to))
        {
            if (crossing.IsUnderground) return crossing.Enter;
            if (!crossing.IsBelowObstacle) continue;
            var stops = GameMap.Values(map[crossing.X, crossing.Z]).Material switch
            {
                ObstacleMaterial.Stone or ObstacleMaterial.Brick => true,
                ObstacleMaterial.Wood => !passesWood(),
                _ => false,
            };
            if (stops) return crossing.Enter;
        }
        return 1;
    }

    private readonly record struct Crossing(int X, int Z, float Enter, bool IsUnderground, bool IsBelowObstacle);

    /// <summary>Visits the cells under a line, without the one it starts in.</summary>
    private struct GridWalk(GameMap map, Vector3 from, Vector3 to)
    {
        private readonly Vector3 _way = to - from;
        private int _x = (int)MathF.Floor(from.X);
        private int _z = (int)MathF.Floor(from.Z);
        private float _enter;

        public Crossing Current { get; private set; }

        public readonly GridWalk GetEnumerator() => this;

        public bool MoveNext()
        {
            _enter = ExitOfCell();
            if (_enter >= 1) return false;

            // Step just over the border and read the cell there; this also handles exact corners.
            var inside = from + _way * MathF.Min(1, _enter + 0.0001f / MathF.Max(0.0001f, _way.Length()));
            var x = (int)MathF.Floor(inside.X);
            var z = (int)MathF.Floor(inside.Z);
            if (x == _x && z == _z)
            {
                if (NextIsAlongX()) x += Math.Sign(_way.X);
                else z += Math.Sign(_way.Z);
            }
            (_x, _z) = (x, z);
            if (!map.Contains(_x, _z)) return false;

            var exit = MathF.Min(1, ExitOfCell());
            var middle = from + _way * ((_enter + exit) / 2);
            var ground = map.HeightAt(new Vector2(middle.X, middle.Z));
            var lowest = MathF.Min(from.Y + _way.Y * _enter, from.Y + _way.Y * exit);
            Current = new Crossing(_x, _z, _enter, middle.Y < ground, lowest < ground + map.ObstacleHeight(_x, _z));
            return true;
        }

        private readonly float ExitX() =>
            _way.X == 0 ? float.MaxValue : ((_way.X > 0 ? _x + 1 : _x) - from.X) / _way.X;

        private readonly float ExitZ() =>
            _way.Z == 0 ? float.MaxValue : ((_way.Z > 0 ? _z + 1 : _z) - from.Z) / _way.Z;

        private readonly bool NextIsAlongX() => ExitX() <= ExitZ();
        private readonly float ExitOfCell() => MathF.Max(_enter, MathF.Min(ExitX(), ExitZ()));
    }
}
