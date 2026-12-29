using System.Numerics;

namespace Bounding.Sim;

/// <summary>Why a building may not stand at a place.</summary>
public enum BuildProblem : byte
{
    None,

    /// <summary>Further from the own base than buildings may stand.</summary>
    TooFar,

    /// <summary>Road, water, trees, a house, another building or soldiers are in the way.</summary>
    Blocked,

    /// <summary>The ground rises too much from one end to the other.</summary>
    Steep,

    /// <summary>An outpost has to stand at a road, or no lorry reaches it.</summary>
    NoRoad,

    /// <summary>Too close to the main base or to another outpost of the side.</summary>
    TooClose,

    /// <summary>The side has as many outposts as it may have.</summary>
    TooMany,
}

/// <summary>Where the buildings of a base may stand. The simulation and the player's preview share these rules.</summary>
public static class BuildRules
{
    /// <summary>Cells that stay free around a building, so that men can walk past it.</summary>
    public const int Margin = 1;

    /// <summary>The most the ground may rise under a building and its margin, in metres.</summary>
    public const float MostSlope = 1.5f;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameMap, SupplyRoads> Roads = [];

    /// <summary>
    /// Whether a building of the kind may have its middle there, by what the side has built so far.
    /// The buildings of a base stand around it, an aid station may also stand at a finished outpost,
    /// and an outpost stands at a road, away from the base and the other outposts.
    /// </summary>
    public static BuildProblem CheckReach(StructureKind kind, Vector2 middle, SupplyRoads roads, IReadOnlyList<(StructureKind Kind, Vector2 Middle, bool IsDone)> own)
    {
        var rules = Balance.Default.Operation;
        if (kind != StructureKind.Outpost)
        {
            foreach (var (other, place, isDone) in own)
            {
                var reach = other == StructureKind.Base ? rules.BuildRadius : other == StructureKind.Outpost && isDone && kind == StructureKind.AidStation ? rules.Outpost.Range : 0;
                if (Vector2.Distance(place, middle) <= reach) return BuildProblem.None;
            }
            return BuildProblem.TooFar;
        }
        if (own.Count(one => one.Kind == StructureKind.Outpost) >= rules.Outpost.Most) return BuildProblem.TooMany;
        if (own.Any(one => (one.Kind is StructureKind.Base or StructureKind.Outpost) && Vector2.Distance(one.Middle, middle) < rules.Outpost.Spacing)) return BuildProblem.TooClose;
        var point = roads.NearestTo(middle);
        return point < 0 || Vector2.Distance(roads.Points[point], middle) > rules.Outpost.RoadRange ? BuildProblem.NoRoad : BuildProblem.None;
    }

    /// <summary>The cells a building takes when its middle is put at a place. Turned, width and depth change places.</summary>
    public static (int X, int Z, int Width, int Depth) Footprint(StructureKind kind, Vector2 centre, bool isTurned)
    {
        var values = Balance.Default.Operation.Structures[kind];
        var (width, depth) = isTurned ? (values.Depth, values.Width) : (values.Width, values.Depth);
        return ((int)MathF.Round(centre.X - width / 2f), (int)MathF.Round(centre.Y - depth / 2f), width, depth);
    }

    /// <summary>Open ground that is level enough, with the margin around it.</summary>
    public static BuildProblem CheckGround(GameMap map, int x, int z, int width, int depth)
    {
        float lowest = float.MaxValue, highest = float.MinValue;
        for (var cz = z - Margin; cz < z + depth + Margin; cz++)
        {
            for (var cx = x - Margin; cx < x + width + Margin; cx++)
            {
                if (!map.Contains(cx, cz) || map[cx, cz] is not (Terrain.Grass or Terrain.Field)) return BuildProblem.Blocked;
                lowest = MathF.Min(lowest, map.VertexHeight(cx, cz));
                highest = MathF.Max(highest, map.VertexHeight(cx, cz));
            }
        }
        return highest - lowest > MostSlope ? BuildProblem.Steep : BuildProblem.None;
    }

    /// <summary>True when the place lies within the building with its margin.</summary>
    public static bool IsWithin(Vector2 place, int x, int z, int width, int depth) =>
        place == Vector2.Clamp(place, new Vector2(x - Margin, z - Margin), new Vector2(x + width + Margin, z + depth + Margin));

    /// <summary>
    /// What a player can tell beforehand from his map and his snapshot. The simulation has the last word:
    /// it also knows where men are about to stand.
    /// </summary>
    public static BuildProblem Check(GameMap map, Snapshot snapshot, int player, StructureKind kind, Vector2 centre, bool isTurned)
    {
        if (snapshot.Operation is not { } operation || kind == StructureKind.Base) return BuildProblem.Blocked;
        var (x, z, width, depth) = Footprint(kind, centre, isTurned);
        var middle = new Vector2(x + width / 2f, z + depth / 2f);
        var own = operation.Structures.Where(structure => structure.Player == player)
            .Select(structure => (structure.Kind, new Vector2(structure.X + structure.Width / 2f, structure.Z + structure.Depth / 2f), structure.Built >= 1)).ToList();
        if (CheckReach(kind, middle, Roads.GetValue(map, SupplyRoads.Of), own) is not BuildProblem.None and var reach) return reach;
        if (CheckGround(map, x, z, width, depth) is not BuildProblem.None and var problem) return problem;
        // Who joined a match over the network has the map without the buildings of the bases.
        foreach (var structure in operation.Structures)
        {
            if (structure.X < x + width + Margin && x < structure.X + structure.Width + Margin
                && structure.Z < z + depth + Margin && z < structure.Z + structure.Depth + Margin) return BuildProblem.Blocked;
        }
        foreach (var soldier in snapshot.Soldiers)
            if (soldier.Wound < Wound.Dead && IsWithin(soldier.Position, x, z, width, depth)) return BuildProblem.Blocked;
        return BuildProblem.None;
    }
}
