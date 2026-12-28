using System.Numerics;

namespace Bounding.Sim;

public enum Formation : byte
{
    Wedge,
    Line,
    Column,
}

/// <summary>Pure geometry of formations, shared by the simulation and the order preview.</summary>
public static class Formations
{
    private static readonly FormationValues Values = Balance.Default.Formations;

    public static Vector2 Direction(float facing) => new(MathF.Cos(facing), MathF.Sin(facing));
    public static float Facing(Vector2 direction) => MathF.Atan2(direction.Y, direction.X);

    /// <summary>The direction to the right of someone looking along <paramref name="facing"/>.</summary>
    public static Vector2 Right(float facing) => new(-MathF.Sin(facing), MathF.Cos(facing));

    public static List<Vector2> Slots(Formation formation, int count, Vector2 centre, float facing)
    {
        Vector2 forward = Direction(facing), right = Right(facing);
        var slots = new List<Vector2>(count);
        for (var i = 0; i < count; i++)
        {
            float lateral, ahead;
            if (formation == Formation.Column)
            {
                lateral = i % 2 == 0 ? -1f : 1f;
                ahead = ((count - 1) / 2f - i) * Values.ColumnSpacing;
            }
            else
            {
                lateral = (i - (count - 1) / 2f) * Values.LineSpacing;
                ahead = formation == Formation.Wedge ? count * Values.LineSpacing / 8f - MathF.Abs(lateral) * 0.7f : 0f;
            }
            slots.Add(centre + right * lateral + forward * ahead);
        }
        return slots;
    }

    /// <summary>Places several squads side by side, keeping their order from left to right.</summary>
    public static List<Vector2> SquadCentres(
        Formation formation, IReadOnlyList<int> squadSizes, Vector2 centre, float facing)
    {
        var total = -Values.SquadGap;
        foreach (var size in squadSizes) total += Width(formation, size) + Values.SquadGap;

        var centres = new List<Vector2>(squadSizes.Count);
        var edge = -total / 2;
        foreach (var size in squadSizes)
        {
            var width = Width(formation, size);
            centres.Add(centre + Right(facing) * (edge + width / 2));
            edge += width + Values.SquadGap;
        }
        return centres;
    }

    private static float Width(Formation formation, int size) =>
        formation == Formation.Column ? 2f : (size - 1) * Values.LineSpacing;
}
