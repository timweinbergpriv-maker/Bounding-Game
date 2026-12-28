using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// How a leader turns his squad when it holds a place and the enemy shows up at its side or
/// behind it. A squad that lies lengthwise to the enemy is in each other's way and under the
/// same fire, so he has it form a line across.
/// </summary>
internal sealed class Front(World world, Squad squad)
{
    private const int SmallestSquad = 3;
    private const float LeastDepth = 8;
    private const float DepthToWidth = 1.5f;
    private const float SecondsToMakeSure = 2;
    private const float SecondsBetweenTurns = 30;
    private const float LongestTurnSeconds = 20;

    private int _lengthwiseSince = -1;
    private int _lastTurn = -100000;

    /// <summary>True while the men are on their way to the new line.</summary>
    public bool IsTurning =>
        world.Tick - _lastTurn < World.Ticks(LongestTurnSeconds) && squad.Fit.Any(m => m.OrderedPlace is not null);

    /// <summary>Looked at by the leader once a second while the squad holds. True when he has it turn.</summary>
    public bool Turn(List<Contact> threats, Freedom freedom)
    {
        // Whoever runs from the fight is not part of the line: one man gone to the rear does not make a column of it.
        var men = squad.Fit.Where(m => m.Condition.Wound < Wound.Severe && m.Condition.Spirit != Spirit.Broken
            && m.Action?.Kind != ActionKind.FallBack).ToList();
        if (freedom == Freedom.Tight || threats.Count == 0 || men.Count < SmallestSquad || !IsLengthwise(men, threats, out var towards))
        {
            _lengthwiseSince = -1;
            return false;
        }
        if (_lengthwiseSince < 0) _lengthwiseSince = world.Tick;
        if (world.Tick - _lengthwiseSince < World.Ticks(SecondsToMakeSure)) return false;
        if (world.Tick - _lastTurn < World.Ticks(SecondsBetweenTurns)) return false;

        _lastTurn = world.Tick;
        _lengthwiseSince = -1;
        var facing = Formations.Facing(towards);
        var side = Vector2.Dot(towards, Formations.Right(squad.Leader!.OrderedFacing));
        var ahead = Vector2.Dot(towards, Formations.Direction(squad.Leader.OrderedFacing));
        world.Say(squad.Leader, ahead < -0.7f ? "Kehrt, Front zum Feind!" : side > 0 ? "Front nach rechts!" : "Front nach links!");
        if (squad.HasDestination) squad.Head(squad.OrderCentre, facing);
        squad.Assign(men, squad.Centre, facing, Formation.Line);
        return true;
    }

    /// <summary>Seen from the enemy, the squad is much deeper than it is wide.</summary>
    private bool IsLengthwise(List<Soldier> men, List<Contact> threats, out Vector2 towards)
    {
        var centre = men.Aggregate(Vector2.Zero, (sum, m) => sum + m.Position) / men.Count;
        var weight = threats.Sum(c => c.Danger);
        var enemy = threats.Aggregate(Vector2.Zero, (sum, c) => sum + c.Position * c.Danger) / weight;
        towards = enemy - centre;
        if (towards.Length() < 5) return false;
        towards = Vector2.Normalize(towards);
        var across = new Vector2(-towards.Y, towards.X);

        float nearest = float.MaxValue, furthest = float.MinValue, left = float.MaxValue, right = float.MinValue;
        foreach (var man in men)
        {
            var along = Vector2.Dot(man.Position, towards);
            var beside = Vector2.Dot(man.Position, across);
            (nearest, furthest) = (MathF.Min(nearest, along), MathF.Max(furthest, along));
            (left, right) = (MathF.Min(left, beside), MathF.Max(right, beside));
        }
        var depth = furthest - nearest;
        return depth >= LeastDepth && depth > DepthToWidth * (right - left);
    }
}
