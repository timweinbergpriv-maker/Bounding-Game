using System.Numerics;

namespace Bounding.Sim;

/// <summary>A piece that is planned and not finished yet. Pieces with the same number of the plan belong together.</summary>
public readonly record struct PlannedWork(int X, int Z, WorkKind Kind, int Plan);

/// <summary>
/// A work as it was ordered. It does not belong to a squad: whoever is sent to it takes a piece after
/// the other, and when all leave it stays marked out until somebody goes on or the player gives it up.
/// </summary>
internal sealed class WorkPlan(int id, int player, WorkKind kind, List<int> cells, List<int> roofs, List<int>? front, Vector2 middle, float facing)
{
    public int Id { get; } = id;
    public int Player { get; } = player;

    /// <summary>What is being built now. A position begins as a trench and ends with the roofs behind it.</summary>
    public WorkKind Kind { get; private set; } = kind;
    public List<int> Cells { get; private set; } = cells;

    /// <summary>The roofs that follow once the trench in front of them is dug.</summary>
    public List<int> Roofs { get; private set; } = roofs;

    /// <summary>The trench of a position, along which the builders spread when all is done.</summary>
    public List<int>? Front { get; private set; } = front;
    public Vector2 Middle { get; } = middle;
    public float Facing { get; } = facing;

    /// <summary>On to the roofs. False when there are none left to do.</summary>
    public bool Advance()
    {
        if (Roofs.Count == 0) return false;
        (Front, Cells, Kind, Roofs) = (Cells, Roofs, WorkKind.Dugout, []);
        return true;
    }

    /// <summary>These pieces are part of another plan from now on.</summary>
    public void Yield(WorkKind work, IReadOnlyCollection<int> to)
    {
        if (work == Kind) Cells = [.. Cells.Where(cell => !to.Contains(cell))];
        if (work == WorkKind.Dugout) Roofs = [.. Roofs.Where(cell => !to.Contains(cell))];
    }
}
