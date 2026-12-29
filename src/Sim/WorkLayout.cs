using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Where the pieces of a work go: along the line that was drawn, bends and all. The simulation and
/// the preview of the player share these rules, so that what he sees is what gets built.
/// </summary>
public static class WorkLayout
{
    /// <summary>Shorter than this, a line is a mere point.</summary>
    public const float ShortestLine = 0.5f;

    /// <summary>How far the pole of a net steps back from a trench that it covers.</summary>
    private const int NetStepsBack = 2;

    private static readonly WorkValues Rules = Balance.Default.Works;

    /// <summary>How long one man without a special skill works on one piece.</summary>
    public static float Seconds(WorkKind kind) => kind switch
    {
        WorkKind.Trench => Rules.TrenchSeconds,
        WorkKind.Sandbags => Rules.SandbagSeconds,
        >= WorkKind.Wire => Rules.Engineering[kind].Seconds,
        _ => Rules.FoxholeSeconds,
    };

    public static float Depth(WorkKind kind) => kind is WorkKind.Trench or WorkKind.Dugout ? Rules.TrenchDepth : Rules.FoxholeDepth;

    /// <summary>True where this kind of work is possible and not there yet.</summary>
    /// <param name="done">What stands finished in the cell.</param>
    /// <param name="dug">How deep the cell is by now.</param>
    public static bool IsOpen(GameMap map, int x, int z, WorkKind kind, WorkKind? done, float dug)
    {
        if (done is { } there && (there >= kind || there.IsObstacle() || there == WorkKind.DroneNet
            || (there == WorkKind.GunNest && kind is WorkKind.DroneNet or WorkKind.Dugout))) return false;
        if (kind == WorkKind.Mine) return map.CanDig(x, z) && dug == 0;
        // The roof goes over a hole or a trench that is there already just as well.
        if (kind.IsRoofed()) return map.CanDig(x, z);
        return !kind.IsDug()
            ? map[x, z] is Terrain.Grass or Terrain.Field or Terrain.Road && dug == 0
            : map.CanDig(x, z) && dug < Depth(kind);
    }

    public static float Length(IReadOnlyList<Vector2> path)
    {
        var length = 0f;
        for (var i = 1; i < path.Count; i++) length += Vector2.Distance(path[i - 1], path[i]);
        return length;
    }

    /// <summary>The line as far as one order goes.</summary>
    public static Vector2[] Shorten(IReadOnlyList<Vector2> path)
    {
        var left = (float)Rules.LongestLine;
        var kept = new List<Vector2> { path[0] };
        for (var i = 1; i < path.Count; i++)
        {
            var stretch = Vector2.Distance(path[i - 1], path[i]);
            if (stretch >= left)
            {
                if (left > 0.01f) kept.Add(Vector2.Lerp(path[i - 1], path[i], left / stretch));
                break;
            }
            kept.Add(path[i]);
            left -= stretch;
        }
        return [.. kept];
    }

    /// <summary>The line that is built when nobody draws one: across the way it is to face, as long as is usual or as the men need.</summary>
    public static Vector2[] Usual(WorkKind kind, Vector2 middle, float facing, int men)
    {
        var length = kind.NeedsEngineers() ? Rules.Engineering[kind].Line
            : kind == WorkKind.Foxhole ? (men - 1) * Balance.Default.Formations.LineSpacing : men - 1;
        var half = Formations.Right(facing) * MathF.Max(length, 0.01f) / 2;
        return [middle - half, middle + half];
    }

    /// <summary>The way from one end to the other. A line that comes back to where it began goes by its first stretch.</summary>
    public static Vector2 Along(IReadOnlyList<Vector2> path)
    {
        var way = path[^1] - path[0];
        if (way.Length() < ShortestLine) way = path.Count > 1 ? path[1] - path[0] : Vector2.Zero;
        return way.Length() < 0.001f ? Vector2.UnitX : Vector2.Normalize(way);
    }

    /// <summary>The direction across the line that looks to that place.</summary>
    public static float FacingTowards(IReadOnlyList<Vector2> path, Vector2 place)
    {
        var along = Along(path);
        var normal = new Vector2(-along.Y, along.X);
        return Formations.Facing(Vector2.Dot(place - Middle(path), normal) < 0 ? -normal : normal);
    }

    /// <summary>The point halfway along the line.</summary>
    public static Vector2 Middle(IReadOnlyList<Vector2> path) => At(path, Length(path) / 2);

    /// <summary>
    /// The cells the work takes, in the order of the line, and those on it where the ground does not allow it.
    /// A trench, a wall or a wire fills the line, everything else is spread evenly along it.
    /// </summary>
    public static (List<int> Open, List<int> Blocked) Cells(GameMap map, WorkKind kind, IReadOnlyList<Vector2> path, float facing, int men, Func<int, bool> isOpen)
    {
        List<int> open = [], blocked = [];
        foreach (var place in Places(kind, path, men))
        {
            if (!map.Contains((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y))) continue;
            var cell = map.CellOf(place);
            // The pole of a net stands beside the trench that it covers.
            if (kind == WorkKind.DroneNet)
                for (var step = 1; step <= NetStepsBack && !isOpen(cell); step++)
                {
                    var beside = place - Formations.Direction(facing) * step;
                    if (map.Contains((int)MathF.Floor(beside.X), (int)MathF.Floor(beside.Y))) cell = map.CellOf(beside);
                }
            if (open.Contains(cell) || blocked.Contains(cell)) continue;
            (isOpen(cell) && map.HouseAt(place) is null ? open : blocked).Add(cell);
        }
        return (open, blocked);
    }

    /// <summary>The covered way of a position: from the middle of its trench back, away from the enemy.</summary>
    public static Vector2[] CoveredWay(IReadOnlyList<Vector2> path, float facing)
    {
        var (middle, back) = (Middle(path), -Formations.Direction(facing));
        return [middle + back, middle + back * (1 + Rules.Engineering[WorkKind.Dugout].Line)];
    }

    private static IEnumerable<Vector2> Places(WorkKind kind, IReadOnlyList<Vector2> path, int men)
    {
        var length = Length(path);
        if (kind == WorkKind.GunNest)
        {
            // Three cells in a row, straight or from corner to corner, whichever is closest to the line.
            var turn = MathF.Round(Formations.Facing(Along(path)) / (MathF.PI / 4)) * (MathF.PI / 4);
            var step = new Vector2(MathF.Round(MathF.Cos(turn)), MathF.Round(MathF.Sin(turn)));
            var middle = Middle(path);
            middle = new Vector2(MathF.Floor(middle.X) + 0.5f, MathF.Floor(middle.Y) + 0.5f);
            return [middle - step, middle, middle + step];
        }
        var spacing = kind.NeedsEngineers() ? Rules.Engineering[kind].Spacing : 1;
        // What is to be without a gap takes no step longer than a cell.
        var steps = kind == WorkKind.Foxhole ? men - 1
            : spacing > 1 ? (int)MathF.Round(length / spacing) : (int)MathF.Ceiling(length / spacing - 0.01f);
        return Enumerable.Range(0, Math.Max(0, steps) + 1).Select(i => At(path, steps <= 0 ? length / 2 : length * i / steps));
    }

    private static Vector2 At(IReadOnlyList<Vector2> path, float metres)
    {
        for (var i = 1; i < path.Count; i++)
        {
            var stretch = Vector2.Distance(path[i - 1], path[i]);
            if (metres <= stretch && stretch > 0) return Vector2.Lerp(path[i - 1], path[i], metres / stretch);
            metres -= stretch;
        }
        return path[^1];
    }
}
