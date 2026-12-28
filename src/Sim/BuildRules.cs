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
}

/// <summary>Where the buildings of a base may stand. The simulation and the player's preview share these rules.</summary>
public static class BuildRules
{
    /// <summary>Cells that stay free around a building, so that men can walk past it.</summary>
    public const int Margin = 1;

    /// <summary>The most the ground may rise under a building and its margin, in metres.</summary>
    public const float MostSlope = 1.5f;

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
        foreach (var structure in operation.Structures)
        {
            if (structure.Player == player && structure.Kind == StructureKind.Base
                && Vector2.Distance(middle, new Vector2(structure.X + structure.Width / 2f, structure.Z + structure.Depth / 2f)) > Balance.Default.Operation.BuildRadius)
                return BuildProblem.TooFar;
        }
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
