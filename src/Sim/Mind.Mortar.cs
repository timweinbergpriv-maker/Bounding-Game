using System.Numerics;

namespace Bounding.Sim;

internal sealed partial class Mind
{
    /// <summary>
    /// Fires at what other squads report over the radio: a machine gun, or several enemies close
    /// together who have stayed where they are. One man alone in the open is not worth the bombs.
    /// </summary>
    private void ConsiderMortar()
    {
        if (self.Gear is not { Type: GearType.Mortar, Left: > 0 } gear || world.Tick < gear.ReadyFrom) return;
        if (Condition.Pressure >= Pressure.Pinned || Condition.Spirit == Spirit.Broken || self.OrderedPlace is not null) return;
        // Other squads are in contact when the mortar is not, so only a strict order to hold fire counts.
        if (FireRule is FireRule.Hold or FireRule.OnSight || !world.Mortars.CanFireFrom(self.Position)) return;

        var rules = Balance.Default.Mortar;
        var known = self.Knowledge.Contacts.Where(contact => contact.Uncertainty <= rules.MostUncertain
            && world.Tick - contact.Tick < World.Ticks(rules.FreshSeconds)).ToList();
        Contact? best = null;
        var most = rules.LeastWorth;
        foreach (var contact in known)
        {
            if (!Mortars.IsInRange(self.Position, contact.Position)) continue;
            var worth = known.Where(other => Vector2.Distance(other.Position, contact.Position) <= rules.GroupRadius).Sum(BombWorth);
            if (worth < most || world.Mortars.EndangersOwnMen(self.Squad.Player, contact.Position)) continue;
            (best, most) = (contact, worth);
        }
        if (best is null) return;
        var place = best.Position;
        Offer(ActionKind.FireMission, 1, () => new FireMissionAction(world, place, rules.BombsPerMission), Rules.RoleBonus);
    }

    /// <summary>Under a roof bombs do little.</summary>
    private float BombWorth(Contact contact) =>
        (contact.Kind == ContactKind.MachineGun ? 2 : 1) * (world.Map.HouseAt(contact.Position) is null ? 1 : 0.4f);
}
