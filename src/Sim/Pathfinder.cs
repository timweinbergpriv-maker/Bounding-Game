using System.Numerics;

namespace Bounding.Sim;

/// <summary>A* on the map grid, followed by straightening the route where the way is clear.</summary>
public sealed class Pathfinder
{
    /// <summary>
    /// What a step is taken to cost when the rest of the way is estimated: open grass. A road is a
    /// little cheaper, so a way may miss a short cut along one by a tenth. In return the search
    /// heads for the goal instead of spreading over half the map.
    /// </summary>
    private static readonly int UsualStep = Balance.Default.Terrain[Terrain.Grass].PathCost;

    private const float BodyRadius = 0.35f;
    private const int Blocked = -1;

    /// <summary>What a step costs a vehicle where it has to push over a tree. It takes a long way round instead, but never gets stuck for good.</summary>
    private const int Felling = 400;

    /// <summary>The same where it scrapes along a house, and where it flattens a garden wall or a hedge.</summary>
    private const int Scraping = 30;
    private const int Flattening = 40;

    /// <summary>
    /// How many cells a search looks at before it stops weighing every way round against the
    /// others. From then on, and again each time it has looked at as many more, the rest of the
    /// way counts for more, so that it heads for the goal. The way it finds may be a little
    /// longer, but no search holds up the whole match.
    /// </summary>
    private const int PatientCells = 25_000;
    private const float Haste = 0.25f;

    /// <summary>What a step into a cell costs where one knows of a mine: worth a good way round.</summary>
    private const int MineOnFoot = 150;
    private const int MineForVehicle = 400;

    /// <summary>From this cost on a cell is one to go round, and not only slow ground.</summary>
    private const int Snagging = 150;

    /// <summary>In snow a step costs more, but whoever counted on that would never look for the road.</summary>
    private const int SnowyStep = 11;

    [NotSaved] private readonly int _usualStep;
    private readonly GameMap _map;
    private readonly int _clearance;
    private readonly bool[] _clear;
    [IfMissing(From = nameof(NoMines))] private readonly byte[] _mines;
    private readonly bool[] _isPost;
    private readonly bool[] _isRoom;

    /// <summary>What a search needs of a cell, side by side in memory: on large maps most of its time goes into fetching it.</summary>
    private readonly Node[] _nodes;
    private readonly OpenCells _open = new();
    private int _search;

    /// <summary>Which part of the map each cell belongs to, for vehicles. Null when it has to be worked out anew.</summary>
    [NotSaved] private int[]? _parts;
    private int _mineBit;
    private float _weight = 1;

    private struct Node
    {
        /// <summary>Of a step onto the cell, or <see cref="Blocked"/>. Stays between searches.</summary>
        public int Cost;
        public int Distance;
        public int CameFrom;

        /// <summary>Twice the number of the search that reached it last, and one more once it is closed.</summary>
        public int Seen;
    }

    /// <summary>Cells looked at since the start: the measure of how much work the searches were.</summary>
    public int Effort { get; private set; }

    /// <param name="map">The ground.</param>
    /// <param name="clearance">Cells to each side that a vehicle likes to have free besides the one its middle is on. 0 stands for a man on foot.</param>
    public Pathfinder(GameMap map, int clearance = 0)
    {
        _map = map;
        _clearance = clearance;
        _usualStep = clearance == 0 && map.HasSnow ? SnowyStep : UsualStep;
        var cells = map.Width * map.Depth;
        _clear = new bool[cells];
        _mines = new byte[cells];
        _isPost = new bool[cells];
        _isRoom = new bool[cells];
        _nodes = new Node[cells];
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                Measure(x, z);
        map.Changed += UpdateAround;
    }

    /// <summary>
    /// Waypoints from start (exclusive) to goal (inclusive), or null when unreachable.
    /// <paramref name="extraCost"/> makes cells more expensive, for example because an enemy
    /// covers them. Plain grass costs 10. The route is then not straightened across cells.
    /// With a <paramref name="player"/> it keeps away from the mines his men know of.
    /// </summary>
    public List<Vector2>? FindPath(Vector2 start, Vector2 goal, Func<int, int>? extraCost = null, int player = -1)
    {
        _mineBit = BitOf(player);
        int from = _map.CellOf(start), to = _map.CellOf(goal);
        // Something has been built or come down so close to it that it first has to get clear of that.
        if (_clearance > 0 && _nodes[from].Cost == Blocked)
        {
            if (Beside(from) is not (>= 0 and var clear)) return null;
            var first = _map.Centre(clear);
            return FindPath(first, goal, extraCost, player) is { } rest ? [first, .. rest] : [first];
        }
        if (from == to) return [goal];
        if (_clearance == 0 && !_map.AreConnected(from, to)) return null;

        // A vehicle that cannot get to the place goes as near to it as it can.
        if (_clearance > 0 && NearestReachable(from, to) is var end && end != to)
        {
            if (end == from) return null;
            (to, goal) = (end, _map.Centre(end));
        }

        _search++;
        _open.Clear();
        _weight = 1;
        var looked = 0;
        Reach(from, 0, from);
        while (_open.TryDequeue(out var cell))
        {
            if (_nodes[cell].Seen == 2 * _search + 1) continue;
            if (cell == to) return Route(start, goal, from, to, straighten: extraCost is null);
            _nodes[cell].Seen = 2 * _search + 1;
            Effort++;
            if (++looked % PatientCells == 0) Hurry(to);
            Expand(cell, to, extraCost);
        }
        return null;
    }

    /// <summary>
    /// The cell itself if a vehicle gets there, or else the nearest one that it does get to. Without this a search for a
    /// place in a wood or beyond a river would look at the whole map before it gave up.
    /// </summary>
    private int NearestReachable(int from, int to)
    {
        var parts = _parts ??= Divide();
        var part = PartAround(from);
        if (part == 0) return from;
        if (parts[to] == part) return to;
        int x = to % _map.Width, z = to / _map.Width;
        var (nearest, least) = (from, Estimate(from, to));
        for (var ring = 1; ring < Math.Max(_map.Width, _map.Depth) && UsualStep * 10 * ring < least; ring++)
        {
            for (var cz = Math.Max(0, z - ring); cz <= Math.Min(_map.Depth - 1, z + ring); cz++)
            {
                var isEdge = Math.Abs(cz - z) == ring;
                for (var cx = x - ring; cx <= x + ring; cx += isEdge ? 1 : 2 * ring)
                {
                    if (cx < 0 || cx >= _map.Width) continue;
                    var cell = cz * _map.Width + cx;
                    if (parts[cell] == part && Estimate(cell, to) < least) (nearest, least) = (cell, Estimate(cell, to));
                }
            }
        }
        return nearest;

        // Something may have come down on the very spot where the vehicle stands.
        int PartAround(int cell)
        {
            if (parts[cell] != 0) return parts[cell];
            return Beside(cell) is var beside and >= 0 ? parts[beside] : 0;
        }
    }

    /// <summary>The nearest cell a vehicle can drive on, a few steps around one it cannot, or -1.</summary>
    private int Beside(int cell)
    {
        const int widest = 5;
        int x = cell % _map.Width, z = cell / _map.Width;
        var (nearest, least) = (-1, int.MaxValue);
        for (var cz = Math.Max(0, z - widest); cz <= Math.Min(_map.Depth - 1, z + widest); cz++)
        {
            for (var cx = Math.Max(0, x - widest); cx <= Math.Min(_map.Width - 1, x + widest); cx++)
            {
                var distance = (cx - x) * (cx - x) + (cz - z) * (cz - z);
                if (distance < least && _nodes[cz * _map.Width + cx].Cost != Blocked) (nearest, least) = (cz * _map.Width + cx, distance);
            }
        }
        return nearest;
    }

    /// <summary>Numbers the parts of the map between which no way leads.</summary>
    private int[] Divide()
    {
        var parts = new int[_nodes.Length];
        var open = new Stack<int>();
        var count = 0;
        for (var start = 0; start < parts.Length; start++)
        {
            if (parts[start] != 0 || _nodes[start].Cost == Blocked) continue;
            count++;
            Visit(start);
            while (open.TryPop(out var cell))
            {
                var x = cell % _map.Width;
                if (x > 0) Visit(cell - 1);
                if (x < _map.Width - 1) Visit(cell + 1);
                if (cell >= _map.Width) Visit(cell - _map.Width);
                if (cell < parts.Length - _map.Width) Visit(cell + _map.Width);
            }
        }
        return parts;

        void Visit(int cell)
        {
            if (parts[cell] != 0 || _nodes[cell].Cost == Blocked) return;
            parts[cell] = count;
            open.Push(cell);
        }
    }

    private void Hurry(int goal)
    {
        _weight += Haste;
        _open.Reorder(cell => _nodes[cell].Distance + Weighed(cell, goal));
    }

    private int Weighed(int cell, int goal) => (int)(Estimate(cell, goal) * _weight);

    private int BitOf(int player) => player < 0 ? 0 : GameMap.MineBit(_clearance > 0 ? MineKind.Vehicles : MineKind.Men, player);

    private void UpdateAround(int x, int z)
    {
        var reach = Math.Max(1, _clearance);
        for (var cz = z - reach; cz <= z + reach; cz++)
            for (var cx = x - reach; cx <= x + reach; cx++)
                if (_map.Contains(cx, cz)) Measure(cx, cz);
    }

    private void Measure(int x, int z)
    {
        if (_clearance > 0)
        {
            MeasureForVehicle(x, z);
            return;
        }
        _mines[_map.Index(x, z)] = _map.MinesAt(x, z);
        _nodes[_map.Index(x, z)].Cost = _map.IsPassable(x, z) ? StepCost(x, z) : Blocked;
        // Nobody walks through a window: the way to one ends there.
        _clear[_map.Index(x, z)] = _map.IsPassable(x, z) && !_map.IsBarrier(x, z) && !_map.IsPost(x, z);
        _isPost[_map.Index(x, z)] = _map.IsPost(x, z);
        _isRoom[_map.Index(x, z)] = _map.IsRoom(x, z);
    }

    /// <summary>
    /// True where the middle of a vehicle can be at all: its hull reaches a cell further to both sides. It also stays out of
    /// alleys only just as wide as itself, for it would never get round the corner into one.
    /// </summary>
    public static bool IsDrivable(GameMap map, int x, int z)
    {
        if (!map.Contains(x, z)) return false;
        for (var cz = z - 1; cz <= z + 1; cz++)
            for (var cx = x - 1; cx <= x + 1; cx++)
                if (map.StopsVehicles(cx, cz)) return false;
        return !(map.StopsVehicles(x - 2, z) && map.StopsVehicles(x + 2, z)) && !(map.StopsVehicles(x, z - 2) && map.StopsVehicles(x, z + 2));
    }

    /// <summary>True where a vehicle drives without having to push over a tree.</summary>
    internal bool IsOpenForVehicle(Vector2 place)
    {
        int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
        return _map.Contains(x, z) && _nodes[_map.Index(x, z)].Cost is not Blocked and < Felling;
    }

    private void MeasureForVehicle(int x, int z)
    {
        var cell = _map.Index(x, z);
        var isRoomy = true;
        bool scrapes = false, flattens = false, fells = false;
        byte mines = 0;
        for (var dz = -_clearance; dz <= _clearance; dz++)
        {
            for (var dx = -_clearance; dx <= _clearance; dx++)
            {
                int cx = x + dx, cz = z + dz;
                var isUnder = Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1;
                if (isUnder) mines |= _map.MinesAt(cx, cz);
                if (!_map.Contains(cx, cz) || _map.StopsVehicles(cx, cz)) (isRoomy, scrapes) = (false, true);
                else if (_map[cx, cz] == Terrain.Tree) (isRoomy, fells) = (false, fells || isUnder);
                else if (_map.IsBarrier(cx, cz)) (isRoomy, flattens) = (false, flattens || isUnder);
            }
        }
        var isDrivable = IsDrivable(_map, x, z);
        if (isDrivable == (_nodes[cell].Cost == Blocked)) _parts = null;
        _nodes[cell].Cost = !isDrivable ? Blocked
            : GameMap.Values(_map[x, z]).PathCost + (scrapes ? Scraping : 0) + (flattens ? Flattening : 0) + (fells ? Felling : 0);
        _clear[cell] = isRoomy;
        _mines[cell] = mines;
    }

    private int StepCost(int x, int z)
    {
        var cost = GameMap.Values(_map[x, z]).PathCost;
        if (_map.IsSnowy(x, z)) cost = (int)(cost / Balance.Default.Movement.SnowSpeed);
        // Leave a little room to walls and trunks when there is space.
        for (var dz = -1; dz <= 1; dz++)
            for (var dx = -1; dx <= 1; dx++)
                if (_map.Contains(x + dx, z + dz) && !_map.IsPassable(x + dx, z + dz))
                    return cost + 5;
        return cost;
    }

    private void Expand(int cell, int goal, Func<int, int>? extraCost)
    {
        var nodes = _nodes;
        var width = _map.Width;
        int x = cell % width, z = cell / width;
        var here = nodes[cell].Distance;
        for (var dz = -1; dz <= 1; dz++)
        {
            if (z + dz < 0 || z + dz >= _map.Depth) continue;
            for (var dx = -1; dx <= 1; dx++)
            {
                if ((dx == 0 && dz == 0) || x + dx < 0 || x + dx >= width) continue;
                var next = cell + dz * width + dx;
                ref var node = ref nodes[next];
                if (node.Cost == Blocked) continue;
                var diagonal = dx != 0 && dz != 0;
                if (diagonal && (nodes[cell + dx].Cost == Blocked || nodes[cell + dz * width].Cost == Blocked)) continue;
                if ((_isPost[cell] && (diagonal || !_isRoom[next])) || (_isPost[next] && (diagonal || !_isRoom[cell]))) continue;

                var cost = node.Cost + (extraCost?.Invoke(next) ?? 0) + MineCost(next);
                // A row of wire at an angle has no gaps where its pieces meet at the corners.
                if (diagonal) cost += Math.Max(SnagCost(cell + dx), SnagCost(cell + dz * width));
                var distance = here + cost * (diagonal ? 14 : 10);
                // In a hurry nobody looks a second time at a cell that is done with, or the same ones would be gone over again and again.
                if (node.Seen >> 1 == _search && (distance >= node.Distance || (_weight > 1 && (node.Seen & 1) == 1))) continue;
                Reach(next, distance, cell, _weight == 1 ? Estimate(next, goal) : Weighed(next, goal));
            }
        }
    }

    private int SnagCost(int cell) => _clearance > 0 ? 0 : (_nodes[cell].Cost >= Snagging ? _nodes[cell].Cost : 0) + MineCost(cell);

    private byte[] NoMines() => new byte[_nodes.Length];

    private int MineCost(int cell) => (_mines[cell] & _mineBit) == 0 ? 0 : _clearance > 0 ? MineForVehicle : MineOnFoot;

    private void Reach(int cell, int distance, int cameFrom, int estimate = 0)
    {
        ref var node = ref _nodes[cell];
        (node.Seen, node.Distance, node.CameFrom) = (2 * _search, distance, cameFrom);
        _open.Enqueue(cell, distance + estimate);
    }

    private int Estimate(int cell, int goal)
    {
        var dx = Math.Abs(cell % _map.Width - goal % _map.Width);
        var dz = Math.Abs(cell / _map.Width - goal / _map.Width);
        return _usualStep * (10 * Math.Max(dx, dz) + 4 * Math.Min(dx, dz));
    }

    private List<Vector2> Route(Vector2 start, Vector2 goal, int from, int to, bool straighten)
    {
        var raw = new List<Vector2> { goal };
        for (var cell = _nodes[to].CameFrom; cell != from; cell = _nodes[cell].CameFrom) raw.Add(_map.Centre(cell));
        raw.Add(start);
        raw.Reverse();
        if (!straighten) return raw[1..];

        var path = new List<Vector2>();
        var anchor = 0;
        while (anchor < raw.Count - 1)
        {
            // The farthest point in a straight line. Looked for by halving, which can stop a
            // little short behind a narrow gap but spares most of the measuring on long ways.
            int reach = anchor + 1, blocked = raw.Count;
            if (IsLineClear(raw[anchor], raw[^1])) reach = raw.Count - 1;
            while (blocked - reach > 1)
            {
                var middle = (reach + blocked) / 2;
                if (IsLineClear(raw[anchor], raw[middle])) reach = middle;
                else blocked = middle;
            }
            path.Add(raw[reach]);
            anchor = reach;
        }
        return path;
    }

    /// <summary>True when a body fits along the straight line without climbing over anything.</summary>
    internal bool IsLineClear(Vector2 a, Vector2 b, int player)
    {
        _mineBit = BitOf(player);
        return IsLineClear(a, b);
    }

    private bool IsLineClear(Vector2 a, Vector2 b)
    {
        var length = Vector2.Distance(a, b);
        if (length < 0.001f) return IsClear(a);
        var direction = (b - a) / length;
        var side = new Vector2(-direction.Y, direction.X) * BodyRadius;
        var steps = (int)MathF.Ceiling(length / 0.25f);
        for (var i = 0; i <= steps; i++)
        {
            var p = a + direction * (length * i / steps);
            if (!IsClear(p + side) || !IsClear(p - side)) return false;
        }
        return true;
    }

    /// <summary>True where the body fits without touching or climbing over anything.</summary>
    internal bool IsRoomy(Vector2 p)
    {
        _mineBit = 0;
        return IsClear(p);
    }

    private bool IsClear(Vector2 p)
    {
        int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Y);
        return x >= 0 && z >= 0 && x < _map.Width && z < _map.Depth && _clear[z * _map.Width + x] && (_mines[z * _map.Width + x] & _mineBit) == 0;
    }

    /// <summary>
    /// The cells still to look at, the cheapest first. Works like a <see cref="PriorityQueue{TElement, TPriority}"/> down to the
    /// order of equals, but without the detours that one takes for comparers and versions.
    /// </summary>
    private sealed class OpenCells
    {
        private (int Cell, int Priority)[] _heap = new (int, int)[1024];
        private int _count;

        public void Clear() => _count = 0;

        /// <summary>Asks anew how much each cell costs.</summary>
        public void Reorder(Func<int, int> priority)
        {
            var count = _count;
            _count = 0;
            // Each entry goes in at or before the place it is read from.
            for (var i = 0; i < count; i++) Enqueue(_heap[i].Cell, priority(_heap[i].Cell));
        }

        public void Enqueue(int cell, int priority)
        {
            if (_count == _heap.Length) Array.Resize(ref _heap, 2 * _count);
            var heap = _heap;
            var at = _count++;
            while (at > 0)
            {
                var parent = (at - 1) >> 2;
                if (priority >= heap[parent].Priority) break;
                heap[at] = heap[parent];
                at = parent;
            }
            heap[at] = (cell, priority);
        }

        public bool TryDequeue(out int cell)
        {
            cell = -1;
            if (_count == 0) return false;
            var heap = _heap;
            cell = heap[0].Cell;
            var last = heap[--_count];
            var at = 0;
            while (true)
            {
                var child = (at << 2) + 1;
                if (child >= _count) break;
                var end = Math.Min(child + 4, _count);
                var least = child;
                var priority = heap[child].Priority;
                while (++child < end)
                {
                    if (heap[child].Priority >= priority) continue;
                    (least, priority) = (child, heap[child].Priority);
                }
                if (last.Priority <= priority) break;
                heap[at] = heap[least];
                at = least;
            }
            heap[at] = last;
            return true;
        }
    }
}
