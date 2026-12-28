using System.Numerics;

namespace Bounding.Sim;

public enum Formation : byte
{
    Wedge,
    Line,
    Column,
}

/// <summary>A squad as a whole: its middle and how many men can still act.</summary>
public readonly record struct SquadPlace(int Id, Vector2 Centre, int Size, Formation Formation = Formation.Wedge);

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

    /// <summary>Squads look the way they came. The fallback counts when they are already there.</summary>
    public static float TravelFacing(IReadOnlyCollection<SquadPlace> squads, Vector2 target, float fallback)
    {
        var travel = target - squads.Aggregate(Vector2.Zero, (sum, squad) => sum + squad.Centre) / squads.Count;
        return travel.LengthSquared() > 1 ? Facing(travel) : fallback;
    }

    /// <summary>
    /// Where each of several squads ends up when they share one order: side by side in the order from left to
    /// right that they have now. Without a formation each squad takes its own.
    /// </summary>
    public static List<SquadPlace> Spread(Formation? formation, IEnumerable<SquadPlace> squads, Vector2 target, float facing)
    {
        var right = Right(facing);
        var ordered = squads.Select(squad => squad with { Formation = formation ?? squad.Formation })
            .OrderBy(squad => Vector2.Dot(squad.Centre, right)).ThenBy(squad => squad.Id).ToList();
        var edge = -(ordered.Sum(WidthOf) + (ordered.Count - 1) * Values.SquadGap) / 2;
        for (var i = 0; i < ordered.Count; i++)
        {
            var width = WidthOf(ordered[i]);
            ordered[i] = ordered[i] with { Centre = target + right * (edge + width / 2) };
            edge += width + Values.SquadGap;
        }
        return ordered;

        static float WidthOf(SquadPlace squad) => Width(squad.Formation, squad.Size);
    }

    private static float Width(Formation formation, int size) =>
        formation == Formation.Column ? 2f : (size - 1) * Values.LineSpacing;
}
