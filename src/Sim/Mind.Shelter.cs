using System.Numerics;

namespace Bounding.Sim;

/// <summary>A house as shelter: a man shot at in the open with no cover at hand runs into the next house and fights from there.</summary>
internal sealed partial class Mind
{
    /// <summary>So far he runs for a door.</summary>
    private const float HouseReach = 14;

    /// <summary>The longest way to a place inside he takes under fire.</summary>
    private const float HouseWay = 20;

    /// <summary>
    /// A place in a house close by in which he knows no enemy: a window towards the enemy if one
    /// is free, otherwise a spot in a room.
    /// </summary>
    private (Vector2 Place, float Facing)? FindHouse(Contact threat)
    {
        if (world.Map.HouseAt(self.Position) is not null || Floor > 0 || self.Climbed is not null) return null;
        // As far as he may stray from his place for cover, and no further.
        var reach = MathF.Min(HouseReach, Rules.CoverRadius[Freedom]);
        var map = world.Map;
        var here = self.Position;
        (Vector2 Place, float Facing)? choice = null;
        var least = float.MaxValue;
        foreach (var house in map.Buildings)
        {
            if (!house.IsEnterable) continue;
            var gapX = MathF.Max(0, MathF.Max(house.X - here.X, here.X - (house.X + house.Width)));
            var gapZ = MathF.Max(0, MathF.Max(house.Z - here.Y, here.Y - (house.Z + house.Depth)));
            if (gapX * gapX + gapZ * gapZ > reach * reach) continue;

            var hasDoor = false;
            foreach (var opening in house.Openings)
            {
                if (opening.Storey != 0 || opening.Kind == OpeningKind.Window) continue;
                if (Vector2.Distance(new Vector2(opening.X + 0.5f, opening.Z + 0.5f), here) <= reach) hasDoor = true;
            }
            if (!hasDoor) continue;
            // Never into a house with the enemy in it.
            var isHeld = false;
            foreach (var contact in self.Knowledge.All)
                if (map.HouseAt(contact.Position) == house) isHeld = true;
            if (isHeld) continue;

            foreach (var (place, facing) in PlacesIn(house, threat))
            {
                if (world.Navigation.WayLength(self, place, 0) is not { } way || way > HouseWay || way >= least) continue;
                (choice, least) = ((place, facing), way);
                break;
            }
        }
        return choice;
    }

    /// <summary>Free places on the ground floor, the best first: windows that look at the enemy, then room behind the walls.</summary>
    private IEnumerable<(Vector2 Place, float Facing)> PlacesIn(Building house, Contact threat)
    {
        var map = world.Map;
        var towards = threat.Position - new Vector2(house.X + house.Width / 2f, house.Z + house.Depth / 2f);
        var windows = new List<(float Distance, Vector2 Place, float Facing)>();
        foreach (var opening in house.Openings)
        {
            if (opening.Storey != 0 || opening.Kind != OpeningKind.Window) continue;
            var (outX, outZ) = house.Outward(opening.X, opening.Z);
            if ((outX, outZ) == (0, 0) || Vector2.Dot(new Vector2(outX, outZ), towards) <= 0) continue;
            if (house.Stairs?.Covers(opening.X - outX, opening.Z - outZ) == true) continue;
            if (!world.Places.IsFreeFor(map.Index(opening.X, opening.Z), self)) continue;
            var place = new Vector2(opening.X + 0.5f, opening.Z + 0.5f);
            windows.Add((Vector2.Distance(place, self.Position), place, Formations.Facing(new Vector2(outX, outZ))));
        }
        windows.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        foreach (var (_, place, facing) in windows.Take(2)) yield return (place, facing);

        var rooms = new List<(float Distance, Vector2 Place)>();
        for (var z = house.Z + 1; z < house.Z + house.Depth - 1; z++)
        {
            for (var x = house.X + 1; x < house.X + house.Width - 1; x++)
            {
                if (!map.IsRoom(x, z) || !world.Places.CanStandAt(x, z) || !world.Places.IsFreeFor(map.Index(x, z), self)) continue;
                var place = new Vector2(x + 0.5f, z + 0.5f);
                rooms.Add((Vector2.Distance(place, self.Position), place));
            }
        }
        rooms.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        foreach (var (_, place) in rooms.Take(2)) yield return (place, Formations.Facing(threat.Position - place));
    }

    /// <summary>So long after a shell he counts the house as the gun's target.</summary>
    private const float ShelledSeconds = 30;

    /// <summary>So long the house stays unsafe while he knows of a tank about.</summary>
    private const float ShelledWhileTankSeconds = 300;

    private const float TankKnownSeconds = 60;
    private const float LeaveReach = 18;
    private const float LongestWayOut = 30;

    /// <summary>
    /// True for a house a gun has found: walls stop no shell, and a room keeps all of its blast.
    /// It stays so while he knows of a tank about that could fire again.
    /// </summary>
    internal bool IsDeathTrap(Building house)
    {
        if (world.Destruction.IsShelled(house, ShelledSeconds)) return true;
        if (!world.Destruction.IsShelled(house, ShelledWhileTankSeconds)) return false;
        foreach (var contact in self.Knowledge.All)
            if (contact.IsArmoured && world.Tick - contact.Tick < World.Ticks(TankKnownSeconds)) return true;
        return false;
    }

    /// <summary>Out of a house a tank fires at, to a place behind it or behind something else nearby.</summary>
    private void ConsiderLeavingHouse(Contact? threat)
    {
        if (world.Map.HouseAt(self.Position) is not { } house || self.Climbed is not null || !IsDeathTrap(house)) return;
        if (Condition.Wound >= Wound.Severe) return;
        if (self.Action is MoveAction { Kind: ActionKind.TakeCover } running)
        {
            Offer(ActionKind.TakeCover, 1, () => running, Rules.DirectBonus);
            return;
        }
        if (world.Tick < _nextCoverSearch) return;
        _nextCoverSearch = world.Tick + World.Ticks(SecondsBetweenSearches);

        Contact? gun = null;
        foreach (var contact in self.Knowledge.All)
            if (contact.IsArmoured && (gun is null || contact.Tick > gun.Tick)) gun = contact;
        gun ??= threat;
        if (gun is null) return;

        var map = world.Map;
        var places = new List<(float Distance, Vector2 Place)>();
        int cx = (int)self.Position.X, cz = (int)self.Position.Y, reach = (int)LeaveReach;
        for (var z = cz - reach; z <= cz + reach; z++)
        {
            for (var x = cx - reach; x <= cx + reach; x++)
            {
                if (!map.Contains(x, z) || map.HouseAt(x, z) is not null || !world.Places.CanStandAt(x, z)) continue;
                var cell = map.Index(x, z);
                var centre = map.Centre(cell);
                var distance = Vector2.Distance(centre, self.Position);
                if (distance > LeaveReach || ProtectionAt(centre, gun) < 60 || !world.Places.IsFreeFor(cell, self)) continue;
                places.Add((distance, centre));
            }
        }
        places.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        Vector2? choice = null;
        var least = LongestWayOut;
        foreach (var (_, place) in places.Take(MostWaysMeasured + 1))
        {
            if (world.Navigation.WayLength(self, place, 0) is not { } way || way >= least) continue;
            (choice, least) = (place, way);
        }
        if (choice is not { } refuge) return;
        Offer(ActionKind.TakeCover, 1, () =>
        {
            world.Places.Reserve(self, refuge, storey: 0);
            self.Squad.Tactics.LeaveHouse(self);
            return new MoveAction(world, ActionKind.TakeCover, Approach.Fast, Formations.Facing(gun.Position - refuge), "Verlässt das Haus unter Beschuss") { IsHasty = true };
        }, Rules.DirectBonus);
    }
}
