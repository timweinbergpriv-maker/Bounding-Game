using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The piece of a row that lies in one cell, on its way from the cell before to the one after it. So a roof
/// or a wall runs through at any angle, although it is built cell by cell.
/// </summary>
/// <param name="From">Where the piece begins, in metres on the map.</param>
/// <param name="GoesOnBefore">Whether the row has another cell there. Else it ends.</param>
public readonly record struct WorkRow(Vector2 From, Vector2 To, bool GoesOnBefore, bool GoesOnAfter)
{
    /// <summary>Nets stand five metres apart, seven from corner to corner of their cells.</summary>
    private const float NetsApart = 8;

    private static readonly (int X, int Z)[] Around = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, 1), (-1, -1), (1, -1)];

    /// <summary>The place in the row, or null for a cell that has no neighbours.</summary>
    public static WorkRow? Of(IReadOnlySet<(int X, int Z)> cells, int x, int z)
    {
        var middle = new Vector2(x + 0.5f, z + 0.5f);
        // Across a corner only where there is no way around it.
        Vector2[] ways = [.. Around.Where(step => cells.Contains((x + step.X, z + step.Z))
                && (step.X == 0 || step.Z == 0 || (!cells.Contains((x + step.X, z)) && !cells.Contains((x, z + step.Z)))))
            .Select(step => new Vector2(step.X, step.Z) / 2)];
        if (ways.Length == 0) return null;
        if (ways.Length == 1) return new WorkRow(middle + ways[0], middle - ways[0], true, false);
        // Where rows cross, the straightest way through.
        var (from, to) = ways.SelectMany((a, i) => ways.Skip(i + 1).Select(b => (a, b))).MinBy(pair => pair.a.Normalized().Dot(pair.b.Normalized()));
        return new WorkRow(middle + from, middle + to, true, true);
    }

    /// <summary>A model of one metre along X becomes this piece.</summary>
    public Transform3D Place(GameMap map)
    {
        var along = (To - From) is var way ? new Vector3(way.X, 0, way.Y) : default;
        return new Transform3D(new Basis(along, Vector3.Up, along.Normalized().Cross(Vector3.Up)), map.ToWorld(new System.Numerics.Vector2(From.X + To.X, From.Y + To.Y) / 2));
    }

    /// <summary>Which way a net is turned: along the row to the next one.</summary>
    public static float TurnOfNet(WorkState net, IReadOnlyList<WorkState> nets) => TurnOfNet((net.X, net.Z), nets.Select(other => (other.X, other.Z)));

    public static float TurnOfNet((int X, int Z) net, IEnumerable<(int X, int Z)> nets)
    {
        var way = nets.Select(other => new Vector2(other.X - net.X, other.Z - net.Z)).Where(way => way != Vector2.Zero && way.Length() < NetsApart)
            .OrderBy(way => way.LengthSquared()).FirstOrDefault(Vector2.Right);
        return way.Angle();
    }
}
