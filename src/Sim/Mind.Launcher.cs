using System.Numerics;

namespace Bounding.Sim;

internal sealed partial class Mind
{
    /// <summary>Half a vehicle: known as well as this, a rocket at the place still strikes it.</summary>
    private const float KnownArmourMetres = 3;

    /// <summary>
    /// A rocket is worth it most of all for an armoured vehicle in view, and for an enemy whom bullets do not reach: in a house, behind sandbags or
    /// a wall, or at a machine gun. Never where own men are near. A lorry of the enemy will do when
    /// there is nothing better.
    /// </summary>
    private void ConsiderRocket()
    {
        if (self.Gear is not { Type: GearType.Launcher, Left: > 0 } gear || world.Tick < gear.ReadyFrom) return;
        if (Condition.Pressure >= Pressure.Pinned || Condition.Spirit == Spirit.Broken) return;
        if (FireRule == FireRule.Hold || (FireRule == FireRule.ReturnFire && !self.Squad.IsUnderFire(10))) return;

        // On his way to a place he stops for armour only: that is what he carries the tube for.
        var isUnderWay = self.OrderedPlace is not null;
        var rules = Balance.Default.Launcher;
        foreach (var (contact, worth) in self.Knowledge.Contacts.Where(contact => contact.IsArmoured || !isUnderWay).Select(contact => (contact, RocketWorth(contact)))
            .Where(pair => pair.Item2 > 0 && Rockets.IsInRange(self, pair.contact.Position)).OrderByDescending(pair => pair.Item2).Take(3))
        {
            if (IsNearOwnMen(contact.Position, rules.OwnMenClearance) || world.Rockets.FiringHeight(self, contact.Position, contact.Lift) is null) continue;
            var (place, enemy, lift) = (contact.Position, contact.EnemyId, contact.Lift);
            Offer(ActionKind.LaunchRocket, worth, () => new LaunchAction(world, place, enemy, lift), Rules.RoleBonus);
            return;
        }
        if (isUnderWay || FireRule != FireRule.Free || self.Squad.IsUnderFire(10)) return;
        foreach (var place in world.Operation?.LorriesSeenBy(self.Squad.Player, 1 / rules.Speed, self.Position, rules.AimSeconds) ?? [])
        {
            if (IsNearOwnMen(place, rules.OwnMenClearance) || world.Rockets.FiringHeight(self, place) is null) continue;
            Offer(ActionKind.LaunchRocket, 0.7f, () => new LaunchAction(world, place), Rules.RoleBonus);
            return;
        }
    }

    private float RocketWorth(Contact contact)
    {
        if (contact.Uncertainty > Balance.Default.Launcher.MostUncertain || world.Tick - contact.Tick > World.Ticks(SuppressSeconds)) return 0;
        if (FireRule == FireRule.OnSight && !contact.IsVisible) return 0;
        // Something as big as that he also hits through leaves, as long as he knows well enough where it stands.
        if (contact.IsArmoured) return contact.IsVisible ? 1.5f : contact.Uncertainty <= KnownArmourMetres ? 1.2f : 0;
        var isGun = contact.Kind == ContactKind.MachineGun;
        if (world.Map.HouseAt(contact.Position) is not null) return isGun ? 1.2f : 1;
        var protection = world.Cover.Protection(world.Map.CellOf(contact.Position), self.Position - contact.Position, Stance.Kneeling);
        return isGun ? 1 : protection >= 60 ? 0.7f : 0;
    }
}
