using System.Numerics;

namespace Bounding.Sim;

/// <summary>A way round the enemy: where it leads, how long it is and how much of it he sees.</summary>
internal sealed record Detour(List<Vector2>? Route, float Length, float Seen);

/// <summary>
/// Finds ways round an enemy on a coarse grid. Good enough for the plan of a squad leader; every
/// man finds his own steps along it. One leader thinks at a time, and his search is spread over
/// several ticks, because it may have to look at half the map.
/// </summary>
internal sealed class Detours
{
    private const int Step = 4;
    private const float Sample = 0.5f;

    /// <summary>Ground in view of the enemy costs this many times more than hidden ground.</summary>
    private const float SeenCost = 5;
    private const float Leeway = 1.1f;

    /// <summary>Nodes looked at per tick while a search is running.</summary>
    private const int NodesPerTick = 120;

    /// <summary>An answer nobody fetched is thrown away after this time.</summary>
    private const float KeepSeconds = 3;

    private const float Unknown = 0;
    private const float Blocked = -1;

    private static readonly (int X, int Z)[] Neighbours = [(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)];

    private readonly World _world;
    private readonly int _columns;
    private readonly int _rows;
    private readonly float[] _cost;
    private readonly int[] _cameFrom;
    private readonly int[] _reachedIn;
    private readonly float[] _seen;
    private readonly int[] _seenIn;
    [NotSaved] private readonly float[] _efforts;

    /// <summary>Whether anything stands in <see cref="_efforts"/> at all.</summary>
    [NotSaved] private bool _knowsEfforts;
    private readonly PriorityQueue<int, float> _open = new();
    private int _search;

    private Squad? _asker;
    private Vector2 _start;
    private Vector2 _goal;
    private List<Vector2> _spots = [];
    private float _longest;
    private Detour? _answer;
    private int _answeredAt;

    public Detours(World world)
    {
        _world = world;
        _columns = (world.Map.Width + Step - 1) / Step;
        _rows = (world.Map.Depth + Step - 1) / Step;
        var nodes = _columns * _rows;
        _cost = new float[nodes];
        _cameFrom = new int[nodes];
        _reachedIn = new int[nodes];
        _seen = new float[nodes];
        _seenIn = new int[nodes];
        _efforts = new float[nodes * Neighbours.Length];
        // A building changes many cells at once, and clearing takes long on a large map.
        world.Map.Changed += (_, _) =>
        {
            if (!_knowsEfforts) return;
            Array.Clear(_efforts);
            _knowsEfforts = false;
        };
    }

    /// <summary>
    /// Starts looking for the way from start to goal that the enemies at the given spots see least
    /// of, no longer than allowed. False while another leader is still thinking.
    /// </summary>
    public bool Begin(Squad asker, Vector2 start, Vector2 goal, List<Vector2> spots, float longest)
    {
        if (_asker is not null && _asker != asker) return false;
        (_asker, _start, _goal, _spots, _longest, _answer) = (asker, start, goal, spots, longest, null);
        _search++;
        _open.Clear();
        Reach(NodeOf(start), 0, NodeOf(start), 0);
        return true;
    }

    public bool IsThinkingFor(Squad asker) => _asker == asker;

    /// <summary>The answer for the squad that asked, once there is one. It can be fetched once.</summary>
    public Detour? Take(Squad asker)
    {
        if (_asker != asker || _answer is not { } answer) return null;
        _asker = null;
        return answer;
    }

    /// <summary>Carries the running search a little further.</summary>
    public void Update()
    {
        if (_asker is null) return;
        if (_answer is not null)
        {
            if (_world.Tick - _answeredAt > World.Ticks(KeepSeconds)) _asker = null;
            return;
        }

        var to = NodeOf(_goal);
        for (var looked = 0; looked < NodesPerTick;)
        {
            if (!_open.TryDequeue(out var node, out var priority))
            {
                Answer(new Detour(null, 0, 0));
                return;
            }
            if (node == to)
            {
                Answer(Describe(NodeOf(_start), to));
                return;
            }
            // An entry that has been overtaken by a cheaper one for the same node.
            if (priority > _cost[node] + Vector2.Distance(Centre(node), _goal) + 0.01f) continue;
            Expand(node);
            looked++;
        }
    }

    private void Answer(Detour answer) => (_answer, _answeredAt) = (answer, _world.Tick);

    private void Expand(int node)
    {
        int x = node % _columns, z = node / _columns;
        for (var i = 0; i < Neighbours.Length; i++)
        {
            int nx = x + Neighbours[i].X, nz = z + Neighbours[i].Z;
            if (nx < 0 || nz < 0 || nx >= _columns || nz >= _rows) continue;
            var next = nz * _columns + nx;
            var there = Centre(next);
            if (Vector2.Distance(_start, there) + Vector2.Distance(there, _goal) > _longest) continue;
            var effort = Effort(node, i, there);
            if (effort == Blocked) continue;
            var cost = _cost[node] + effort * (1 + (SeenCost - 1) * MathF.Max(Seen(node), Seen(next)));
            if (_reachedIn[next] == _search && cost >= _cost[next]) continue;
            Reach(next, cost, node, Vector2.Distance(there, _goal));
        }
    }

    /// <summary>
    /// Seconds-like cost of the straight stretch to a neighbour, or <see cref="Blocked"/>. It
    /// depends on the ground alone, so it is measured once and kept until the map changes.
    /// </summary>
    private float Effort(int node, int neighbour, Vector2 there)
    {
        ref var kept = ref _efforts[node * Neighbours.Length + neighbour];
        if (kept != Unknown) return kept;
        _knowsEfforts = true;

        var map = _world.Map;
        var here = Centre(node);
        var length = Vector2.Distance(here, there);
        var effort = 0f;
        for (var walked = Sample / 2; walked < length; walked += Sample)
        {
            var point = Vector2.Lerp(here, there, walked / length);
            if (!map.IsPassable(point)) return kept = Blocked;
            effort += Sample / GameMap.Values(map.TerrainAt(point)).Speed;
        }
        return kept = effort;
    }

    /// <summary>How well the enemy sees the node, looked up once per search.</summary>
    private float Seen(int node)
    {
        if (_seenIn[node] == _search) return _seen[node];
        _seenIn[node] = _search;
        return _seen[node] = _world.Exposure.At(Centre(node), _spots);
    }

    private void Reach(int node, float cost, int cameFrom, float estimate)
    {
        _reachedIn[node] = _search;
        _cost[node] = cost;
        _cameFrom[node] = cameFrom;
        _open.Enqueue(node, cost + estimate);
    }

    private Detour Describe(int from, int to)
    {
        List<Vector2> route = [_goal];
        for (var node = _cameFrom[to]; node != from; node = _cameFrom[node]) route.Add(Centre(node));
        route.Reverse();
        route = Straighten(route);

        float length = 0, seen = 0;
        var last = _start;
        foreach (var point in route)
        {
            var stretch = Vector2.Distance(last, point);
            var parts = Math.Max(1, (int)MathF.Ceiling(stretch / Step));
            for (var part = 1; part <= parts; part++)
                seen += stretch / parts * _world.Exposure.At(Vector2.Lerp(last, point, (float)part / parts), _spots);
            length += stretch;
            last = point;
        }
        return new Detour(route, length, seen);
    }

    /// <summary>
    /// The search goes from block to block and so knows eight directions only: its ways run in
    /// steps and right angles even across an open field. Where a man can just as well walk
    /// straight across, without being seen more for it, the corners in between are left out.
    /// </summary>
    private List<Vector2> Straighten(List<Vector2> route)
    {
        List<Vector2> straight = [];
        var from = _start;
        for (var i = 0; i < route.Count;)
        {
            var reach = i;
            var round = Weigh(from, route[i]) ?? default;
            for (var next = i + 1; next < route.Count; next++)
            {
                var stretch = Weigh(route[next - 1], route[next]) ?? default;
                round = (round.Weight + stretch.Weight, round.Seen + stretch.Seen);
                if (Weigh(from, route[next]) is not { } across || across.Weight > round.Weight * Leeway || across.Seen > round.Seen + 0.1f) break;
                reach = next;
            }
            straight.Add(route[reach]);
            from = route[reach];
            i = reach + 1;
        }
        return straight;
    }

    /// <summary>
    /// What a straight stretch costs as the search counts it, and how many metres of it the enemy
    /// sees, or null where something stands in it.
    /// </summary>
    private (float Weight, float Seen)? Weigh(Vector2 from, Vector2 to)
    {
        var map = _world.Map;
        var length = Vector2.Distance(from, to);
        var parts = Math.Max(1, (int)MathF.Ceiling(length / Step));
        float weight = 0, seen = 0, effort = 0;
        var part = 1;
        for (var walked = Sample / 2; walked < length; walked += Sample)
        {
            var point = Vector2.Lerp(from, to, walked / length);
            if (!map.IsPassable(point)) return null;
            if (walked > length * part / parts)
            {
                Count(Vector2.Lerp(from, to, (float)part / parts));
                (effort, part) = (0, part + 1);
            }
            effort += Sample / GameMap.Values(map.TerrainAt(point)).Speed;
        }
        Count(to);
        return (weight, seen);

        void Count(Vector2 end)
        {
            var exposure = _world.Exposure.At(end, _spots);
            weight += effort * (1 + (SeenCost - 1) * exposure);
            seen += length / parts * exposure;
        }
    }

    private int NodeOf(Vector2 p) =>
        Math.Clamp((int)p.Y / Step, 0, _rows - 1) * _columns + Math.Clamp((int)p.X / Step, 0, _columns - 1);

    /// <summary>The middle of a node, moved to a place a man can stand on where the middle is blocked.</summary>
    private Vector2 Centre(int node)
    {
        var map = _world.Map;
        var middle = new Vector2(
            MathF.Min((node % _columns + 0.5f) * Step, map.Width - 0.5f),
            MathF.Min((node / _columns + 0.5f) * Step, map.Depth - 0.5f));
        if (_world.Places.CanStandAt((int)middle.X, (int)middle.Y)) return middle;
        foreach (var offset in (ReadOnlySpan<Vector2>)[new(-1, 0), new(1, 0), new(0, -1), new(0, 1), new(-1, -1), new(1, 1), new(-1, 1), new(1, -1)])
        {
            var place = middle + offset;
            if (map.Contains((int)place.X, (int)place.Y) && _world.Places.CanStandAt((int)place.X, (int)place.Y)) return place;
        }
        return middle;
    }
}
