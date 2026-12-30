using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Hunting armour: a squad with a launcher that holds a place, or attacks towards an armoured vehicle, and has
/// no line to it sends its gunner to a place nearby from which a rocket gets there and does harm, behind cover.
/// The others wait. The order of the player stands, and the gunner comes back afterwards.
/// </summary>
internal sealed partial class Tactics
{
    /// <summary>Armour this far from the squad is worth a change of position.</summary>
    private const float HuntRange = 300;
    private const float SecondsArmourStaysKnown = 30;
    private const float LongestHuntSeconds = 180;
    private const float SecondsBetweenAmbushSearches = 5;
    private const float SecondsAfterHunt = 45;

    private static readonly Dictionary<Freedom, float> AmbushRadius = new() { [Freedom.Tight] = 0, [Freedom.Normal] = 85, [Freedom.Free] = 120 };

    /// <summary>The place the gunner goes to for a shot at armour, while the squad is at that.</summary>
    private Vector2? _ambush;

    /// <summary>Where the squad was when it set out, so that it does not creep across the map after a vehicle on the move.</summary>
    private Vector2 _ambushAnchor;
    private Vector2 _ambushTarget;
    private int _ambushFor;
    private int _ambushGunner;
    private int _ambushFrom;
    private int _nextAmbushSearch;

    /// <summary>True while the squad is at it, or sets out now. Then the leader has nothing else to decide.</summary>
    private bool Hunt(List<Soldier> fit)
    {
        if (_ambush is not null) return ContinueHunt(fit);
        if (world.Tick < _nextAmbushSearch || Freedom == Freedom.Tight || _hasGivenUp || squad.Leader is not { } leader) return false;
        if (fit.FirstOrDefault(Ambush.HasRocket) is not { } gunner) return false;
        _nextAmbushSearch = world.Tick + World.Ticks(SecondsBetweenAmbushSearches);
        var rule = squad.Order?.FireRule ?? squad.Conduct.FireRule;
        if (rule is FireRule.Hold or FireRule.ReturnFire || fit.Exists(man => man.Duty is not null)) return false;
        // Ordered into a house it stays in it.
        var isAtItsPlace = !squad.HasDestination || IsOffOrder || Vector2.Distance(squad.Centre, squad.OrderCentre) < HoldingMetres;
        if (isAtItsPlace && squad.HasDestination && world.Map.HouseAt(squad.OrderCentre) is not null) return false;
        if (Armour(leader, squad.Centre) is not { } target || (!isAtItsPlace && !IsInTheWay(target)) || world.Rockets.FiringHeight(gunner, target.Position) is not null) return false;
        if (FindAmbush(squad.Centre, target, gunner) is not { } place) return false;

        Enter(Drill.March);
        (_ambush, _ambushAnchor, _ambushTarget, _ambushFor, _ambushFrom) = (place, squad.Centre, target.Position, target.EnemyId, world.Tick);
        TakeAmbush(gunner, place, target);
        return true;
    }

    /// <summary>
    /// True for armour the order leads the squad towards: it has to be dealt with before the squad gets there.
    /// Past armour, or away from it, the squad goes on, and so it does when it is told to hurry.
    /// </summary>
    private bool IsInTheWay(Contact armour) =>
        (squad.Order?.Approach ?? squad.Conduct.Approach) != Approach.Fast
        && Vector2.Distance(squad.Centre, armour.Position) <= Balance.Default.Launcher.Range
        && Vector2.Distance(squad.OrderCentre, armour.Position) < Vector2.Distance(squad.Centre, armour.Position);

    private bool ContinueHunt(List<Soldier> fit)
    {
        var target = squad.Leader is { } leader ? Armour(leader, _ambushAnchor, _ambushFor) : null;
        // Pinned for a moment he is still the one the squad is here for. With him down nobody goes after him.
        var gunner = fit.FirstOrDefault(man => man.Id == _ambushGunner && IsAble(man) && man.Gear is { Type: GearType.Launcher, Left: > 0 });
        if (target is null || gunner is null || Freedom == Freedom.Tight || (world.Tick - _ambushFrom) * Simulation.TickSeconds > LongestHuntSeconds)
        {
            EndHunt();
            return false;
        }
        Report = "Geht in Stellung gegen ein Panzerfahrzeug";
        _ambushTarget = target.Position;
        // The vehicle has moved on, or the place was not what it promised: he looks for the next one.
        if (HasWayToGo(gunner) || world.Tick < _nextAmbushSearch || world.Rockets.FiringHeight(gunner, target.Position) is not null) return true;
        _nextAmbushSearch = world.Tick + World.Ticks(SecondsBetweenAmbushSearches);
        if (FindAmbush(_ambushAnchor, target, gunner) is not { } place || Vector2.Distance(place, _ambush!.Value) < 3) return true;
        _ambush = place;
        TakeAmbush(gunner, place, target);
        return true;
    }

    /// <summary>Back to the order of the player, or to where the squad stood if it has none to take up.</summary>
    private void EndHunt()
    {
        var (anchor, towards) = (_ambushAnchor, _ambushTarget);
        _nextAmbushSearch = world.Tick + World.Ticks(SecondsAfterHunt);
        Resume();
        if (!squad.HasDestination || IsOffOrder)
            squad.Assign([.. squad.Fit], anchor, Formations.Facing(towards - anchor + new Vector2(0.01f, 0)), squad.Formation);
    }

    private void TakeAmbush(Soldier gunner, Vector2 place, Contact target)
    {
        _ambushGunner = gunner.Id;
        var facing = Formations.Facing(target.Position - place + new Vector2(0.01f, 0));
        // He goes alone: the fewer step out, the less the vehicle sees and hits. The others wait where they are.
        gunner.Receive(place, facing);
        Report = "Geht in Stellung gegen ein Panzerfahrzeug";
    }

    /// <summary>The nearest armoured vehicle the leader knows well enough, or the given one.</summary>
    private Contact? Armour(Soldier leader, Vector2 from, int id = -1)
    {
        Contact? nearest = null;
        foreach (var contact in leader.Knowledge.Contacts)
        {
            if (!contact.IsArmoured || (id >= 0 && contact.EnemyId != id) || contact.Uncertainty > Rules.CertainContact) continue;
            if (!contact.IsVisible && world.Tick - contact.Tick > World.Ticks(SecondsArmourStaysKnown)) continue;
            var distance = Vector2.Distance(contact.Position, from);
            if (distance > HuntRange || (nearest is not null && distance >= Vector2.Distance(nearest.Position, from))) continue;
            nearest = contact;
        }
        return nearest;
    }

    /// <summary>The best place around the given one from which a rocket gets to the vehicle, as far off as the squad may go on its own.</summary>
    private Vector2? FindAmbush(Vector2 around, Contact target, Soldier gunner)
    {
        var others = Certain(squad.Leader).Where(contact => !contact.IsArmoured).Select(contact => contact.Position).ToList();
        var radius = AmbushRadius[Freedom];
        return Ambush.Find(world, gunner, target.Position, world.Soldiers[target.EnemyId].Vehicle,
            Ambush.Around(around, radius), around, radius, others);
    }
}
