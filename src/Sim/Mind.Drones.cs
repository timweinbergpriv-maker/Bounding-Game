using System.Numerics;

namespace Bounding.Sim;

internal sealed partial class Mind
{
    private const float ShelterMetres = 14;
    private const float ShelteredFromAbove = 0.4f;

    /// <summary>
    /// With a strike drone coming the man it is nearest to runs for a roof or trees, and the
    /// others fire at it. A drone that only watches is fired at when there is nothing better to do.
    /// </summary>
    private void ConsiderDrones(Contact? threat)
    {
        if (world.Drones.Flying.Count == 0) return;
        if (world.Drones.ThreatTo(self) is { } coming)
        {
            if (self.Action is EvadeDroneAction running)
            {
                Offer(ActionKind.EvadeDrone, 1, () => running);
                return;
            }
            var isNearest = self.Squad.Fit.All(other => Vector3.Distance(other.Top, coming.Position) >= Vector3.Distance(self.Top, coming.Position));
            var cannotFire = self.Weapon.Rounds == 0 || Condition.Spirit == Spirit.Broken || !world.Drones.CanFireAt(self, coming);
            if ((isNearest || cannotFire) && world.Drones.Openness(self.Position, self.Storey) > ShelteredFromAbove)
            {
                Offer(ActionKind.EvadeDrone, 1, () => new EvadeDroneAction(world, coming.Id, ShelterFromAbove()));
                return;
            }
        }
        if (self.Weapon.Rounds == 0 || Condition.Spirit == Spirit.Broken || Condition.Pressure >= Pressure.Pinned) return;
        if (world.Drones.TargetFor(self) is not { } target) return;
        var isDangerous = target.Kind == DroneKind.Strike;
        // Shots at a drone that only watches tell the enemy even more, so nobody fires who is to keep quiet.
        if (!isDangerous && (FireRule != FireRule.Free || threat is { IsVisible: true } || (Order?.Approach ?? self.Squad.Conduct.Approach) == Approach.Stealthy)) return;
        if (self.Duty is FlyDroneDuty) return;
        Offer(ActionKind.ShootDrone, 1,
            () => self.Action is ShootDroneAction shooting && shooting.DroneId == target.Id ? shooting : new ShootDroneAction(world, target.Id),
            isDangerous ? Rules.CloseFightBonus : 0);
    }

    /// <summary>The nearest place under a roof or thick branches, or null.</summary>
    private Vector2? ShelterFromAbove()
    {
        Vector2? best = null;
        var nearest = ShelterMetres;
        int cx = (int)self.Position.X, cz = (int)self.Position.Y, reach = (int)ShelterMetres;
        for (var z = cz - reach; z <= cz + reach; z++)
        {
            for (var x = cx - reach; x <= cx + reach; x++)
            {
                if (!world.Map.Contains(x, z) || !world.Places.CanStandAt(x, z)) continue;
                var place = new Vector2(x + 0.5f, z + 0.5f);
                var distance = Vector2.Distance(place, self.Position);
                if (distance >= nearest || world.Drones.Openness(place) > ShelteredFromAbove) continue;
                if (!world.Places.IsFreeFor(world.Map.Index(x, z), self) || !world.Map.AreOnOneSide(world.Map.CellOf(self.WayOut), world.Map.Index(x, z))) continue;
                (best, nearest) = (place, distance);
            }
        }
        return best;
    }
}
