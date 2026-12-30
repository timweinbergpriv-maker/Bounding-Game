using System.Numerics;

namespace Bounding.Sim;

/// <summary>Straight lines through the battlefield, for eyes and bullets. Y is the height.</summary>
public static class Trace
{
    /// <summary>1 for a free view, 0 for none. Leaves and grass on the way take their share.</summary>
    public static float Visibility(GameMap map, Vector3 from, Vector3 to)
    {
        var visibility = 1f;
        if (SillInTheWay(map, from, to) is not null || FloorInTheWay(map, from, to) is not null) return 0;
        foreach (var crossing in new GridWalk(map, from, to))
        {
            if (crossing.IsUnderground || HitsFloor(map, crossing)) return 0;
            if (!crossing.IsBelowObstacle)
            {
                if (IsUnderRoof(map, crossing)) return 0;
                continue;
            }
            if (PassesOpening(map, crossing)) continue;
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
        if (SillInTheWay(map, from, to) is { } sill) return sill;
        if (FloorInTheWay(map, from, to) is { } floor) return floor;
        foreach (var crossing in new GridWalk(map, from, to))
        {
            if (crossing.IsUnderground || HitsFloor(map, crossing)) return crossing.Enter;
            if (!crossing.IsBelowObstacle)
            {
                if (IsUnderRoof(map, crossing)) return crossing.Enter;
                continue;
            }
            if (PassesOpening(map, crossing)) continue;
            var stops = GameMap.Values(map[crossing.X, crossing.Z]).Material switch
            {
                ObstacleMaterial.Stone or ObstacleMaterial.Brick or ObstacleMaterial.Earth => true,
                ObstacleMaterial.Wood => !passesWood(),
                _ => false,
            };
            if (stops) return crossing.Enter;
        }
        return 1;
    }

    /// <summary>
    /// For a line that starts at a window or door and goes out through it: where it hits the wall
    /// below or above the opening, as a share of the way, or null when it gets through.
    /// </summary>
    private static float? SillInTheWay(GameMap map, Vector3 from, Vector3 to)
    {
        int x = (int)MathF.Floor(from.X), z = (int)MathF.Floor(from.Z);
        if (!map.Contains(x, z) || map.GapsAt(x, z) is not { } gaps) return null;
        var (outX, outZ) = map.OutwardOf(x, z);
        var way = to - from;
        float share;
        if (outX != 0 && way.X * outX > 0) share = ((outX > 0 ? x + 1 : x) - from.X) / way.X;
        else if (outZ != 0 && way.Z * outZ > 0) share = ((outZ > 0 ? z + 1 : z) - from.Z) / way.Z;
        else return null;
        if (share >= 1) return null;
        // Out through the side of the cell: that is along the wall, not through it.
        var along = outX != 0 ? from.Z + way.Z * share - z : from.X + way.X * share - x;
        if (along is < 0 or > 1) return null;

        var height = from.Y + way.Y * share - map.HouseAt(x, z)!.Floor;
        foreach (var (bottom, top) in gaps)
            if (height >= bottom && height <= top) return null;
        return share;
    }

    /// <summary>
    /// The upper floor of a house stops everything that goes from one storey to the other, except
    /// in the hole for the stairs. This is for the cell in which the line starts.
    /// </summary>
    private static float? FloorInTheWay(GameMap map, Vector3 from, Vector3 to)
    {
        int x = (int)MathF.Floor(from.X), z = (int)MathF.Floor(from.Z);
        if (map.HouseAt(x, z) is not { Storeys: > 1 } house || map[x, z] == Terrain.Stairs) return null;
        var floor = house.Floor + Building.StoreyHeight;
        if ((from.Y < floor) == (to.Y < floor)) return null;
        var share = (floor - from.Y) / (to.Y - from.Y);
        var hole = from + (to - from) * share;
        return (int)MathF.Floor(hole.X) == x && (int)MathF.Floor(hole.Z) == z ? share : null;
    }

    /// <summary>The same for a cell the line comes through later.</summary>
    private static bool HitsFloor(GameMap map, in Crossing crossing) =>
        map.HouseAt(crossing.X, crossing.Z) is { Storeys: > 1 } house && map[crossing.X, crossing.Z] != Terrain.Stairs
        && (crossing.EnterHeight < house.Floor + Building.StoreyHeight) != (crossing.ExitHeight < house.Floor + Building.StoreyHeight);

    /// <summary>
    /// True for a line that comes down into a room from above the walls: the roof is in its way.
    /// A roof that men walk on is the floor of its upper storey, with nothing over it.
    /// </summary>
    private static bool IsUnderRoof(GameMap map, in Crossing crossing) =>
        map.HouseAt(crossing.X, crossing.Z) is { HasTerrace: false } house
        && MathF.Max(crossing.EnterHeight, crossing.ExitHeight) > house.Floor + house.Height;

    /// <summary>
    /// True for a line that goes through a door or window instead of the wall around it. The
    /// wall stands on the outer edge of its cell: a man at a window is behind it for everyone
    /// outside and in plain view for everyone in the room.
    /// </summary>
    private static bool PassesOpening(GameMap map, in Crossing crossing)
    {
        if (map.GapsAt(crossing.X, crossing.Z) is not { } gaps) return false;
        var (outX, outZ) = map.OutwardOf(crossing.X, crossing.Z);
        float height;
        if (outX == 0 && outZ == 0) height = (crossing.EnterHeight + crossing.ExitHeight) / 2;
        else if ((outX != 0 && crossing.StepX == -outX) || (outZ != 0 && crossing.StepZ == -outZ)) height = crossing.EnterHeight;
        else if (crossing.Leaves && ((outX != 0 && crossing.NextStepX == outX) || (outZ != 0 && crossing.NextStepZ == outZ))) height = crossing.ExitHeight;
        else return true;

        var house = map.HouseAt(crossing.X, crossing.Z)!;
        height -= house.Floor;
        // The doors between the rooms are the same on both floors.
        if (outX == 0 && outZ == 0 && house.Storeys > 1 && height >= Building.StoreyHeight) height -= Building.StoreyHeight;
        foreach (var (bottom, top) in gaps)
            if (height >= bottom && height <= top) return true;
        return false;
    }

    /// <summary>
    /// A cell under the line. The steps say through which edge the line came in and through
    /// which it goes on; the heights are those of the line at these edges.
    /// </summary>
    private readonly record struct Crossing(
        int X, int Z, float Enter, bool IsUnderground, bool IsBelowObstacle,
        int StepX, int StepZ, int NextStepX, int NextStepZ, bool Leaves, float EnterHeight, float ExitHeight);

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
                float enterHeight = _from.Y + _way.Y * enter, exitHeight = _from.Y + _way.Y * exit;
                var lowest = MathF.Min(enterHeight, exitHeight);
                // Most cells lie well below the line: nothing in them can be in its way.
                if (lowest >= _map.TopOf(_x, _z)) continue;

                var middle = _from + _way * ((enter + exit) / 2);
                var ground = _map.HeightAt(new Vector2(middle.X, middle.Z));
                Current = new Crossing(_x, _z, enter, middle.Y < ground, lowest < ground + _map.ObstacleHeight(_x, _z),
                    alongX ? _stepX : 0, alongZ ? _stepZ : 0,
                    _nextX <= _nextZ + _corner ? _stepX : 0, _nextZ <= _nextX + _corner ? _stepZ : 0,
                    MathF.Min(_nextX, _nextZ) < 1, enterHeight, exitHeight);
                return true;
            }
        }
    }
}
