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
    private struct GridWalk
    {
        private readonly GameMap _map;
        private readonly Vector3 _from;
        private readonly Vector3 _way;
        private readonly int _stepX;
        private readonly int _stepZ;
        private readonly float _acrossX;
        private readonly float _acrossZ;
        private readonly float _corner;
        private int _x;
        private int _z;
        private float _nextX;
        private float _nextZ;

        public GridWalk(GameMap map, Vector3 from, Vector3 to)
        {
            _map = map;
            _from = from;
            _way = to - from;
            _x = (int)MathF.Floor(from.X);
            _z = (int)MathF.Floor(from.Z);
            _stepX = Math.Sign(_way.X);
            _stepZ = Math.Sign(_way.Z);
            // All along the line is measured as a share of it, from 0 at the start to 1 at the end.
            _acrossX = _stepX == 0 ? float.MaxValue : 1 / MathF.Abs(_way.X);
            _acrossZ = _stepZ == 0 ? float.MaxValue : 1 / MathF.Abs(_way.Z);
            _nextX = _stepX == 0 ? float.MaxValue : ((_stepX > 0 ? _x + 1 : _x) - from.X) / _way.X;
            _nextZ = _stepZ == 0 ? float.MaxValue : ((_stepZ > 0 ? _z + 1 : _z) - from.Z) / _way.Z;
            _corner = 0.0001f / MathF.Max(0.0001f, _way.Length());
        }

        public Crossing Current { get; private set; }

        public readonly GridWalk GetEnumerator() => this;

        public bool MoveNext()
        {
            while (true)
            {
                var enter = MathF.Min(_nextX, _nextZ);
                if (enter >= 1) return false;

                // Through an exact corner the line goes on diagonally and touches neither neighbour.
                var alongX = _nextX <= _nextZ + _corner;
                var alongZ = _nextZ <= _nextX + _corner;
                if (alongX)
                {
                    _x += _stepX;
                    _nextX += _acrossX;
                }
                if (alongZ)
                {
                    _z += _stepZ;
                    _nextZ += _acrossZ;
                }
                if (!_map.Contains(_x, _z)) return false;

                var exit = MathF.Min(1, MathF.Min(_nextX, _nextZ));
                var lowest = MathF.Min(_from.Y + _way.Y * enter, _from.Y + _way.Y * exit);
                // Most cells lie well below the line: nothing in them can be in its way.
                if (lowest >= _map.TopOf(_x, _z)) continue;

                var middle = _from + _way * ((enter + exit) / 2);
                var ground = _map.HeightAt(new Vector2(middle.X, middle.Z));
                Current = new Crossing(_x, _z, enter, middle.Y < ground, lowest < ground + _map.ObstacleHeight(_x, _z));
                return true;
            }
        }
    }
}
