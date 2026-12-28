using System.Numerics;

namespace Bounding.Sim;

/// <summary>A crossing, the end of a road, or the place where a road leaves the map.</summary>
public sealed record RoadNode(Vector2 Position, bool IsAtBorder);

/// <summary>A stretch of road between two nodes, given by their numbers, with its course from one to the other.</summary>
public sealed record RoadLink(int From, int To, IReadOnlyList<Vector2> Course, float Length);

/// <summary>
/// The roads of a map as crossings and the stretches between them. It is read off the ground, so
/// every map has it, however it was made.
/// </summary>
public sealed class RoadNetwork
{
    /// <summary>Crossings closer together than this are one, and shorter dead ends are only bulges of the road.</summary>
    private const float Merge = 7;

    /// <summary>Metres between the points of a course.</summary>
    private const int CourseStep = 4;

    private static readonly (int X, int Z)[] Around = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    private readonly GameMap _map;
    private readonly bool[] _middle;

    private RoadNetwork(GameMap map)
    {
        _map = map;
        _middle = new bool[map.Width * map.Depth];
        for (var cell = 0; cell < _middle.Length; cell++) _middle[cell] = map[cell % map.Width, cell / map.Width] == Terrain.Road;
        Thin();
        (Nodes, Links) = Trace();
    }

    public IReadOnlyList<RoadNode> Nodes { get; }
    public IReadOnlyList<RoadLink> Links { get; }

    public static RoadNetwork Of(GameMap map) => new(map);

    /// <summary>Numbers of the nodes that can be reached from the given one, itself included.</summary>
    public HashSet<int> ReachableFrom(int node)
    {
        HashSet<int> reached = [node];
        var open = new Queue<int>(reached);
        while (open.TryDequeue(out var here))
        {
            foreach (var link in Links)
            {
                if (link.From == here && reached.Add(link.To)) open.Enqueue(link.To);
                if (link.To == here && reached.Add(link.From)) open.Enqueue(link.From);
            }
        }
        return reached;
    }

    /// <summary>Beyond the border the road is taken to go on, so that its middle reaches the border.</summary>
    private bool IsMiddle(int x, int z) =>
        _middle[_map.Index(Math.Clamp(x, 0, _map.Width - 1), Math.Clamp(z, 0, _map.Depth - 1))];

    /// <summary>Wears the roads away from both sides until a line of single cells is left (Zhang and Suen).</summary>
    private void Thin()
    {
        var left = Enumerable.Range(0, _middle.Length).Where(cell => _middle[cell]).ToList();
        var worn = new List<int>();
        var idle = 0;
        for (var round = 0; idle < 2; round++)
        {
            worn.Clear();
            foreach (var cell in left)
                if (CanGo(cell % _map.Width, cell / _map.Width, round % 2 == 0)) worn.Add(cell);
            foreach (var cell in worn) _middle[cell] = false;
            left.RemoveAll(cell => !_middle[cell]);
            idle = worn.Count == 0 ? idle + 1 : 0;
        }

        bool CanGo(int x, int z, bool isFirst)
        {
            int neighbours = 0, changes = 0;
            Span<bool> ring = stackalloc bool[8];
            for (var i = 0; i < 8; i++) ring[i] = IsMiddle(x + Around[i].X, z + Around[i].Z);
            for (var i = 0; i < 8; i++)
            {
                if (ring[i]) neighbours++;
                if (!ring[i] && ring[(i + 1) % 8]) changes++;
            }
            if (neighbours is < 2 or > 6 || changes != 1) return false;
            return isFirst
                ? !(ring[0] && ring[2] && ring[4]) && !(ring[2] && ring[4] && ring[6])
                : !(ring[0] && ring[2] && ring[6]) && !(ring[0] && ring[4] && ring[6]);
        }
    }

    private (List<RoadNode>, List<RoadLink>) Trace()
    {
        var cells = Enumerable.Range(0, _middle.Length).Where(cell => _middle[cell]).ToList();
        var isNode = cells.ToDictionary(cell => cell, cell => Next(cell).Count != 2 || IsBorder(cell));

        // Every line of cells from one node to the next is a piece of road.
        var pieces = new List<List<int>>();
        foreach (var start in cells.Where(cell => isNode[cell]))
        {
            foreach (var first in Next(start))
            {
                List<int> way = [start, first];
                while (!isNode[way[^1]] && Next(way[^1]).Find(cell => cell != way[^2] && cell != start) is var next and > 0) way.Add(next);
                // Each piece is found from both ends; the one from the smaller number counts.
                if (isNode[way[^1]] && (way[0] < way[^1] || (way[0] == way[^1] && way[1] < way[^2]))) pieces.Add(way);
            }
        }

        // Drop the bulges, then let crossings that lie close together become one.
        var degree = new Dictionary<int, int>();
        foreach (var piece in pieces)
            foreach (var end in (int[])[piece[0], piece[^1]]) degree[end] = degree.GetValueOrDefault(end) + 1;
        pieces.RemoveAll(piece => LengthOf(piece) < Merge && (IsBulge(piece[0]) || IsBulge(piece[^1])));
        var parent = new Dictionary<int, int>();
        foreach (var piece in pieces)
            if (LengthOf(piece) < Merge && !IsBorder(piece[0]) && !IsBorder(piece[^1])) parent[Root(piece[0])] = Root(piece[^1]);

        var nodes = new List<RoadNode>();
        var numbers = new Dictionary<int, int>();
        foreach (var end in pieces.SelectMany(piece => (int[])[piece[0], piece[^1]]).Distinct().Order())
        {
            var root = Root(end);
            if (!numbers.TryAdd(root, nodes.Count)) continue;
            nodes.Add(new RoadNode(_map.Centre(root), IsBorder(root)));
        }
        var links = new List<RoadLink>();
        foreach (var piece in pieces)
        {
            int from = numbers[Root(piece[0])], to = numbers[Root(piece[^1])];
            if (from == to && LengthOf(piece) < 3 * Merge) continue;
            List<Vector2> course = [nodes[from].Position];
            for (var i = CourseStep; i < piece.Count - CourseStep / 2; i += CourseStep) course.Add(_map.Centre(piece[i]));
            course.Add(nodes[to].Position);
            links.Add(new RoadLink(from, to, course, course.Zip(course.Skip(1), Vector2.Distance).Sum()));
        }
        return (nodes, links);

        bool IsBulge(int end) => degree[end] == 1 && !IsBorder(end);

        int Root(int cell)
        {
            while (parent.TryGetValue(cell, out var next) && next != cell) cell = next;
            return cell;
        }
    }

    private float LengthOf(List<int> cells) => cells.Zip(cells.Skip(1), (a, b) => Vector2.Distance(_map.Centre(a), _map.Centre(b))).Sum();

    private bool IsBorder(int cell) =>
        cell % _map.Width is var x && cell / _map.Width is var z && (x == 0 || z == 0 || x == _map.Width - 1 || z == _map.Depth - 1);

    /// <summary>The cells the line goes on to. A diagonal step does not count where a straight one leads round the same corner.</summary>
    private List<int> Next(int cell)
    {
        int x = cell % _map.Width, z = cell / _map.Width;
        var next = new List<int>();
        for (var i = 0; i < 8; i++)
        {
            int nx = x + Around[i].X, nz = z + Around[i].Z;
            if (!Has(nx, nz)) continue;
            if (i % 2 == 1 && (Has(nx, z) || Has(x, nz))) continue;
            next.Add(_map.Index(nx, nz));
        }
        return next;

        bool Has(int cx, int cz) => _map.Contains(cx, cz) && _middle[_map.Index(cx, cz)];
    }
}
