using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Lays roads the way they come about: each takes the easiest way over the land, follows an
/// older road where there is one and shares its bridge.
/// </summary>
internal sealed class Roads
{
    /// <summary>Metres between the points a way is searched on.</summary>
    private const int Step = 2;

    private const float OnRoad = 0.35f;
    private const float NewBridge = 70;
    private const int Reach = 12;

    private readonly Draft _draft;
    private readonly int _columns;
    private readonly float[] _cost;

    /// <summary>The same number for all nodes that can be reached from each other without a bridge, 0 in the water.</summary>
    private readonly int[] _banks;

    private readonly Dictionary<int, (int Far, Bridge Bridge)> _crossings = [];

    public Roads(Draft draft, IEnumerable<Bridge> crossings)
    {
        _draft = draft;
        _columns = draft.Size / Step;
        _cost = new float[_columns * _columns];
        foreach (var bridge in crossings)
        {
            int near, far;
            if (bridge.RunsAlongX)
            {
                near = NodeOf(new Vector2(bridge.X - 2, bridge.Z + bridge.Depth / 2f));
                far = NodeOf(new Vector2(bridge.X + bridge.Width + 2, bridge.Z + bridge.Depth / 2f));
            }
            else
            {
                near = NodeOf(new Vector2(bridge.X + bridge.Width / 2f, bridge.Z - 2));
                far = NodeOf(new Vector2(bridge.X + bridge.Width / 2f, bridge.Z + bridge.Depth + 2));
            }
            _crossings[near] = (far, bridge);
            _crossings[far] = (near, bridge);
        }
        var whims = new Noise(draft.Seed ^ 0x71u);
        for (var node = 0; node < _cost.Length; node++) _cost[node] = CostOf(node, whims);
        _banks = FindBanks();
    }

    /// <summary>Connects two places. False when there is no way, or none without a bridge.</summary>
    public bool Connect(Vector2 from, Vector2 to, float width, bool staysAshore = false)
    {
        if (FindWay(NodeOf(from), NodeOf(to), staysAshore) is not { } nodes) return false;
        var points = new List<Vector2> { from };
        var isFixed = new List<bool> { true };
        for (var i = 0; i < nodes.Count; i++)
        {
            var isAtBridge = IsCrossing(i, i + 1) || IsCrossing(i - 1, i);
            points.Add(Centre(nodes[i]));
            isFixed.Add(isAtBridge || IsOnRoad(nodes[i]));
            if (IsCrossing(i, i + 1)) Build(_crossings[nodes[i]].Bridge);
        }
        points.Add(to);
        isFixed.Add(true);
        Smooth(points, isFixed);
        for (var i = 1; i < points.Count; i++) Pave(points[i - 1], points[i], width);
        return true;

        bool IsCrossing(int a, int b) => a >= 0 && b < nodes.Count
            && _crossings.TryGetValue(nodes[a], out var crossing) && crossing.Far == nodes[b];
    }

    /// <summary>
    /// Builds bridges over a river until it has as many as wanted, each as far as possible from the
    /// others, and connects both ends with the nearest of the places on their side. False when there
    /// is not even room for one.
    /// </summary>
    /// <param name="wish">Where the first further one belongs, if anywhere.</param>
    /// <param name="ways">Points at the border for a side without any of the places.</param>
    public bool AddBridges(List<Bridge> river, int wanted, Vector2? wish, Vector2[] places, Vector2[] ways, float width)
    {
        const float apart = 45;
        while (true)
        {
            var built = _draft.Bridges.Where(river.Contains).ToList();
            if (built.Count >= wanted) return true;
            var chosen = river.Where(site => built.TrueForAll(bridge => Vector2.Distance(bridge.Centre, site.Centre) > apart) && HasRoom(site))
                .OrderByDescending(site => wish is { } near ? -Vector2.Distance(site.Centre, near) : Room(site, built))
                .Select(site => (Bridge?)site).FirstOrDefault();
            if (chosen is not { } next) return built.Count > 0;
            wish = null;
            Build(next);
            var ends = _crossings.Where(crossing => crossing.Value.Bridge == next).Select(crossing => crossing.Key).Order().ToList();
            foreach (var end in ends) Connect(Centre(end), PlaceAshore(end)!.Value, width, staysAshore: true);
            Pave(Centre(ends[0]), Centre(ends[1]), width);
        }

        // Where two rivers meet, the bridge of the other one may have taken an end of this one.
        bool HasRoom(Bridge site) => _crossings.Where(crossing => crossing.Value.Bridge == site).Select(crossing => crossing.Key).ToList() is { Count: 2 } ends
            && ends.TrueForAll(end => PlaceAshore(end) is not null);

        // The border counts as well, so that the bridges spread over the whole river.
        float Room(Bridge site, List<Bridge> built)
        {
            var toBorder = MathF.Min(MathF.Min(site.Centre.X, site.Centre.Y), _draft.Size - MathF.Max(site.Centre.X, site.Centre.Y));
            return built.Select(bridge => Vector2.Distance(bridge.Centre, site.Centre)).Append(toBorder * 1.7f).Min();
        }

        Vector2? PlaceAshore(int end) => Nearest(places, end) ?? Nearest(ways, end);

        Vector2? Nearest(Vector2[] all, int end) => all.Where(place => _banks[NodeOf(place)] == _banks[end])
            .OrderBy(place => Vector2.Distance(place, Centre(end))).Select(place => (Vector2?)place).FirstOrDefault();
    }

    /// <summary>Paves a straight stretch and makes it attractive for the roads to come.</summary>
    public void Pave(Vector2 a, Vector2 b, float width)
    {
        var length = Vector2.Distance(a, b);
        var steps = Math.Max(1, (int)MathF.Ceiling(length));
        for (var i = 0; i <= steps; i++)
        {
            var p = Vector2.Lerp(a, b, (float)i / steps);
            int px = (int)p.X, pz = (int)p.Y;
            for (var z = Math.Max(0, pz - Reach - 2); z <= Math.Min(_draft.Size - 1, pz + Reach + 2); z++)
            {
                for (var x = Math.Max(0, px - Reach - 2); x <= Math.Min(_draft.Size - 1, px + Reach + 2); x++)
                {
                    var distance = MathF.Max(0, Vector2.Distance(p, new Vector2(x + 0.5f, z + 0.5f)) - width / 2);
                    ref var known = ref _draft.RoadDistance(x, z);
                    known = MathF.Min(known, distance);
                    if (distance > 0) continue;
                    if (_draft[x, z] == Terrain.Shallows) Culvert(x, z);
                    if (_draft[x, z] == Terrain.Grass) _draft[x, z] = Terrain.Road;
                }
            }
            var node = NodeOf(p);
            if (_cost[node] > 0) _cost[node] = OnRoad;
        }
    }

    /// <summary>Leads the stream under the road.</summary>
    private void Culvert(int x, int z)
    {
        _draft[x, z] = Terrain.Road;
        for (var cz = z; cz <= z + 1; cz++)
            for (var cx = x; cx <= x + 1; cx++)
                _draft.Height(cx, cz) = MathF.Max(_draft.Height(cx, cz), _draft.WaterLevel + Landform.Bank);
    }

    private void Build(Bridge bridge)
    {
        if (_draft.Bridges.Contains(bridge)) return;
        _draft.Bridges.Add(bridge);
        for (var z = bridge.Z; z < bridge.Z + bridge.Depth; z++)
        {
            for (var x = bridge.X; x < bridge.X + bridge.Width; x++)
            {
                var isEdge = bridge.RunsAlongX
                    ? z == bridge.Z || z == bridge.Z + bridge.Depth - 1
                    : x == bridge.X || x == bridge.X + bridge.Width - 1;
                _draft[x, z] = isEdge ? Terrain.LowWall : Terrain.Road;
            }
        }
        for (var z = bridge.Z; z <= bridge.Z + bridge.Depth; z++)
            for (var x = bridge.X; x <= bridge.X + bridge.Width; x++)
                _draft.Height(x, z) = _draft.WaterLevel + Bridge.DeckHeight;
        // Later roads use the same bridge gladly.
        foreach (var (node, crossing) in _crossings)
            if (crossing.Bridge == bridge) _cost[node] = OnRoad;
    }

    private float CostOf(int node, Noise whims)
    {
        var p = Centre(node);
        int x = (int)p.X, z = (int)p.Y;
        if (_draft[x, z] == Terrain.Water) return -1;
        var slopeX = _draft.HeightAt(p + Vector2.UnitX * 3) - _draft.HeightAt(p - Vector2.UnitX * 3);
        var slopeZ = _draft.HeightAt(p + Vector2.UnitY * 3) - _draft.HeightAt(p - Vector2.UnitY * 3);
        var cost = 1.2f + MathF.Sqrt(slopeX * slopeX + slopeZ * slopeZ) * 0.7f + 0.5f * whims.At(p.X / 25, p.Y / 25);
        if (_draft[x, z] == Terrain.Shallows) return cost + 4;
        // Nobody builds right on the bank or along the border of the map.
        if (_draft.WaterDistanceAt(p) < 14) cost += 1.5f;
        if (p.X < 8 || p.Y < 8 || p.X > _draft.Size - 8 || p.Y > _draft.Size - 8) cost += 1;
        return cost;
    }

    private int[] FindBanks()
    {
        var banks = new int[_cost.Length];
        var open = new Queue<int>();
        var number = 0;
        for (var start = 0; start < banks.Length; start++)
        {
            if (banks[start] != 0 || _cost[start] <= 0) continue;
            banks[start] = ++number;
            open.Enqueue(start);
            while (open.TryDequeue(out var node))
            {
                int x = node % _columns, z = node / _columns;
                for (var nz = Math.Max(0, z - 1); nz <= Math.Min(_columns - 1, z + 1); nz++)
                {
                    for (var nx = Math.Max(0, x - 1); nx <= Math.Min(_columns - 1, x + 1); nx++)
                    {
                        var next = nz * _columns + nx;
                        if (banks[next] != 0 || _cost[next] <= 0) continue;
                        banks[next] = number;
                        open.Enqueue(next);
                    }
                }
            }
        }
        return banks;
    }

    private List<int>? FindWay(int from, int to, bool staysAshore)
    {
        var distance = new float[_cost.Length];
        var cameFrom = new int[_cost.Length];
        Array.Fill(distance, float.MaxValue);
        var open = new PriorityQueue<int, float>();
        distance[from] = 0;
        cameFrom[from] = from;
        open.Enqueue(from, 0);
        while (open.TryDequeue(out var node, out var priority))
        {
            if (node == to) break;
            if (priority > distance[node] + Estimate(node) + 0.01f) continue;
            int x = node % _columns, z = node / _columns;
            for (var nz = Math.Max(0, z - 1); nz <= Math.Min(_columns - 1, z + 1); nz++)
                for (var nx = Math.Max(0, x - 1); nx <= Math.Min(_columns - 1, x + 1); nx++)
                    Try(nz * _columns + nx, Vector2.Distance(new(x, z), new(nx, nz)) * Step);
            if (staysAshore || !_crossings.TryGetValue(node, out var crossing)) continue;
            Reach(crossing.Far, distance[node] + (_draft.Bridges.Contains(crossing.Bridge) ? 5 : NewBridge));

            void Try(int next, float length)
            {
                if (next != node && _cost[next] > 0) Reach(next, distance[node] + length * (_cost[node] + _cost[next]) / 2);
            }

            void Reach(int next, float cost)
            {
                if (cost >= distance[next]) return;
                distance[next] = cost;
                cameFrom[next] = node;
                open.Enqueue(next, cost + Estimate(next));
            }
        }
        if (distance[to] == float.MaxValue) return null;
        var way = new List<int>();
        for (var node = to; node != from; node = cameFrom[node]) way.Add(node);
        way.Add(from);
        way.Reverse();
        return way;

        float Estimate(int node) => Vector2.Distance(Centre(node), Centre(to)) * OnRoad * 0.7f;
    }

    /// <summary>Turns the way from point to point into gentle bends.</summary>
    private static void Smooth(List<Vector2> points, List<bool> isFixed)
    {
        for (var round = 0; round < 45; round++)
        {
            var before = points[0];
            for (var i = 1; i < points.Count - 1; i++)
            {
                var here = points[i];
                if (!isFixed[i]) points[i] = (before + 2 * here + points[i + 1]) / 4;
                before = here;
            }
        }
    }

    private bool IsOnRoad(int node)
    {
        var p = Centre(node);
        return _draft[(int)p.X, (int)p.Y] == Terrain.Road;
    }

    private Vector2 Centre(int node) => new Vector2(node % _columns + 0.5f, node / _columns + 0.5f) * Step;

    private int NodeOf(Vector2 p) =>
        Math.Clamp((int)p.Y / Step, 0, _columns - 1) * _columns + Math.Clamp((int)p.X / Step, 0, _columns - 1);
}
