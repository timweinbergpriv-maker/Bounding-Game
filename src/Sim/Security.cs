using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// All-round security at a halt: who of a squad watches which way while nothing is known of
/// the enemy. The men on the wings look outwards, one man looks back, the rest to the front.
/// </summary>
internal static class Security
{
    private const float WingDegrees = 75;
    private const float FanDegrees = 30;
    private const int SmallestSquadWithRearGuard = 4;

    /// <summary>The direction this man is to watch, seen from his place in the squad.</summary>
    public static float FacingOf(Soldier soldier)
    {
        var front = soldier.OrderedFacing;
        var right = Formations.Right(front);
        var forward = Formations.Direction(front);
        // Only men who have reached their places count, so that nobody's sector jumps while others arrive.
        var men = soldier.Squad.Members
            .Where(m => m.Condition.IsConscious && (m == soldier || m.OrderedPlace is null))
            .OrderBy(m => Vector2.Dot(m.Position, right)).ThenBy(m => m.Id).ToList();
        if (men.Count == 1) return front;

        var index = men.IndexOf(soldier);
        if (men.Count == 2) return index == 0 ? front : front + MathF.PI;
        if (index == 0) return front - float.DegreesToRadians(WingDegrees);
        if (index == men.Count - 1) return front + float.DegreesToRadians(WingDegrees);
        if (men.Count >= SmallestSquadWithRearGuard && soldier == RearGuard(men, forward)) return front + MathF.PI;

        var share = (index - (men.Count - 1) / 2f) / ((men.Count - 1) / 2f);
        return front + share * float.DegreesToRadians(FanDegrees);
    }

    /// <summary>The rearmost man who is neither on a wing, nor the leader, nor behind the machine gun.</summary>
    private static Soldier? RearGuard(List<Soldier> men, Vector2 forward) => men
        .Skip(1).Take(men.Count - 2)
        .Where(m => m != m.Squad.Leader && m.Weapon.Type != WeaponType.MachineGun)
        .OrderBy(m => MathF.Round(Vector2.Dot(m.Position, forward))).ThenByDescending(m => m.Id)
        .FirstOrDefault();
}
