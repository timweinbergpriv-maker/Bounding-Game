using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Under shell fire a squad that holds a place goes under the roofs of a dugout close by. There
/// it sees and fights nothing, so it comes out again as soon as it has been quiet for a while,
/// or at once when the enemy closes in: whoever stays down then is caught in his hole.
/// </summary>
internal sealed partial class Tactics
{
    /// <summary>How far from its place a squad may be and still count as holding it.</summary>
    private const float HoldsWithin = 15;

    /// <summary>Fewer men than this all go under the roof: nobody is left over to keep watch.</summary>
    private const int MenForALookout = 3;

    /// <summary>How long after fire, a sighting or a shell the men still keep to the trenches on their ways.</summary>
    private const float WarySeconds = 30;

    private int _shelterUntil;

    /// <summary>When something heavy last came down close to the squad.</summary>
    [IfMissing(-100000)] private int _shelledTick = -100000;

    /// <summary>The man who stays up in the trench and calls when the enemy comes, or none.</summary>
    [IfMissing(-1)] private int _lookout = -1;

    /// <summary>Where every man stood before the squad went under the roofs, for a squad without an order to go back to.</summary>
    private Dictionary<int, Vector2>? _shelteredFrom;
    private float _shelteredFacing;

    /// <summary>Something heavy has come down or is about to come down at the place.</summary>
    public void TakeShelter(Vector2 burst)
    {
        var rules = Balance.Default.Works;
        if (squad.Leader is not { } leader || Vector2.Distance(leader.Position, burst) > rules.ShelterAlarmRange) return;
        _shelledTick = world.Tick;
        if (Drill == Drill.Shelter)
        {
            _shelterUntil = world.Tick + World.Ticks(rules.ShelterSeconds);
            return;
        }
        if (squad.Vehicle is not null || squad.Ride is not null || !HasLeader || IsOffOrder || Drill != Drill.March) return;
        // On its way somewhere the squad carries on: the order of the player counts for more.
        if (squad.HasDestination && Vector2.Distance(leader.Position, squad.OrderCentre) > HoldsWithin) return;
        if (IsEnemyClose(Certain(leader))) return;

        var men = squad.Fit.Where(IsAble).ToList();
        var roofs = world.Works.DugoutsNear(leader.Position, rules.ShelterRange, squad.Player);
        if (roofs.Count == 0 || men.Count == 0) return;
        // A place under the roof holds one man. What another squad has or is running for is taken.
        var taken = world.Soldiers.Where(other => other.Squad != squad && other.Condition.IsAlive)
            .SelectMany(other => other.OrderedPlace is { } wish ? new[] { world.Map.CellOf(wish), world.Map.CellOf(other.Position) } : [world.Map.CellOf(other.Position)]).ToHashSet();
        roofs.RemoveAll(roof => taken.Contains(world.Map.CellOf(roof)));
        // With room for only a few the squad stays together where it is.
        if (roofs.Count * 2 < men.Count) return;

        (_shelteredFrom, _shelteredFacing) = (squad.Fit.ToDictionary(man => man.Id, man => man.Destination), leader.Facing);
        Enter(Drill.Shelter);
        _shelterUntil = world.Tick + World.Ticks(rules.ShelterSeconds);
        // Under the roof nobody sees anything. One man stays up in the trench beside it, or where he is.
        _lookout = -1;
        if (men.Count >= MenForALookout && men.Where(man => man != leader && man.Weapon.Type != WeaponType.MachineGun)
            .MinBy(man => Vector2.DistanceSquared(man.Position, roofs[0])) is { } watcher)
        {
            _lookout = watcher.Id;
            men.Remove(watcher);
            if (world.Works.WatchPost(roofs, watcher) is { } post) watcher.Receive(post, squad.OrderFacing);
        }
        // The nearest roofs are taken, the farthest of them first and by the man nearest to it, so that
        // nobody has to squeeze past another. Whoever gets none stays down where he is.
        foreach (var roof in roofs.Take(men.Count).Reverse())
        {
            var man = men.OrderBy(one => Vector2.DistanceSquared(one.Position, roof)).ThenBy(one => one.Id).First();
            men.Remove(man);
            man.Receive(roof, man.Facing);
        }
        world.Say(leader, "In den Unterstand!");
    }

    /// <summary>
    /// True while the men have reason to keep their heads down on the way: shot at or shelled a
    /// moment ago, or with an enemy known who may see them. Then a trench is worth a few steps more.
    /// </summary>
    public bool WantsCoveredWays
    {
        get
        {
            var wary = World.Ticks(WarySeconds);
            return world.Tick - _shelledTick < wary || world.Tick - _lastContact < wary || squad.IsUnderFire(WarySeconds);
        }
    }

    private bool IsEnemyClose(List<Contact> threats) =>
        threats.Exists(threat => Vector2.Distance(threat.Position, squad.Centre) <= Balance.Default.Works.ShelterEnemyRange);

    private void ContinueShelter(List<Contact> threats)
    {
        var isClose = IsEnemyClose(threats);
        if (!isClose && world.Tick < _shelterUntil) return;
        if (squad.Leader is { } leader) world.Say(leader, isClose ? "Gegner kommt! Raus, an die Plätze!" : "Raus, an die Plätze!");
        _lookout = -1;
        var hadOrder = squad.HasDestination;
        Resume();
        if (!hadOrder && _shelteredFrom is { } places)
            foreach (var man in squad.Fit)
                if (places.TryGetValue(man.Id, out var place)) man.Receive(place, _shelteredFacing);
        _shelteredFrom = null;
    }
}
