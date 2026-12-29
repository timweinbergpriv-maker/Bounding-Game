using System.Numerics;

namespace Bounding.Sim;

/// <summary>When the squad is done with what the player told it, so that it can take up his next order.</summary>
internal sealed partial class Tactics
{
    /// <summary>On the way to somewhere else, a squad this near to a place has been there.</summary>
    private const float PassingMetres = 6;

    /// <summary>The place of the enemy the player told it to attack, as long as the squad is after him.</summary>
    public Vector2? Prey => _pursuit.Enemy;

    /// <summary>Near enough to where it was sent, or nobody can get any nearer.</summary>
    public bool HasArrived => !squad.Fit.Any(HasWayToGo) || squad.HasDestination && Vector2.Distance(DrawnMission.CentreOf(squad), squad.OrderCentre) <= PassingMetres;

    /// <summary>
    /// True when nothing is left to do of what the player ordered. A squad that was thrown back is not done: it
    /// takes up its order again. Nor is one that is helping another just now.
    /// </summary>
    /// <param name="isPassing">The squad only goes on from here, so nobody has to take up his place first.</param>
    public bool IsDoneWithOrder(bool isPassing)
    {
        if (!HasLeader || _isSetBack || _hasWork || _awaited is not null || _supported is not null || _pursuit.Enemy is not null) return false;
        if (Drill is not (Drill.March or Drill.Bounding or Drill.Support)) return false;
        if (squad.Fit.Any(man => man.Duty is { IsDirect: true } and not FlyDroneDuty)) return false;
        return isPassing ? HasArrived : !squad.Fit.Any(HasWayToGo);
    }
}
