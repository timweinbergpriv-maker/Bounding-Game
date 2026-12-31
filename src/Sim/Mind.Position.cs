using System.Numerics;

namespace Bounding.Sim;

/// <summary>Changing position: a man who knows where the enemy is but cannot fire there looks for a place from which he can.</summary>
internal sealed partial class Mind
{
    private const float SecondsOfPatience = 3;
    private const float SecondsBetweenPositionSearches = 3;
    private const float OpenPositionSpacing = 4;
    private const int OpenDirections = 12;
    private const int MostCoveredPlacesTried = 80;

    private int _blindSince = -1;
    private int _nextPositionSearch;

    /// <summary>Runs after <see cref="ConsiderFire"/>, which has found out whether he has a target.</summary>
    private void ConsiderFieldOfFire()
    {
        // Whoever waits for his bound while others move is there to cover them, and needs a field of fire for it.
        var isWaiting = self.OrderedPlace is null || self.Squad.Tactics.AdvanceOf(self) is null;
        // Ordered into a house, the squad fights from its windows. Nobody leaves it for a better view,
        // but whoever watches a side on which nothing happens goes over to where the enemy is.
        var home = self.Squad.HasDestination ? world.Map.HouseAt(self.Squad.OrderCentre) : null;
        if (home is not null && (world.Map.HouseAt(self.Position) != home || self.Climbed is not null || Floor > 0)) home = null;
        var isHoused = self.Squad.HasDestination && world.Map.HouseAt(self.Squad.OrderCentre) is not null;
        var isFree = isWaiting && (!isHoused || home is not null) && self.Duty is null && (Freedom != Freedom.Tight || home is not null) && FireRule != FireRule.Hold;
        var isAble = Condition is { Pressure: < Pressure.Pinned, Wound: < Wound.Severe, Spirit: not Spirit.Broken }
            && self.Weapon.Total > 0;
        if (!isFree || !isAble || _inSight is not null || !self.Squad.IsInCombat || self.Squad.Tactics.HoldsForGrenade(self) || BlockedTarget() is not { } target)
        {
            _blindSince = -1;
            return;
        }
        // A moment of patience: the enemy may show himself again, or a comrade may step out of the line.
        if (_blindSince < 0) _blindSince = world.Tick;
        if (world.Tick - _blindSince < World.Ticks(SecondsOfPatience) || world.Tick < _nextPositionSearch) return;
        _nextPositionSearch = world.Tick + World.Ticks(SecondsBetweenPositionSearches);
        if (FindFiringPosition(target, home) is not { } place) return;
        var floor = Floor;

        Offer(ActionKind.TakeCover, 0.5f, () =>
        {
            _blindSince = -1;
            if (home is not null) self.Squad.Tactics.NoteShift();
            world.Places.Reserve(self, place, storey: floor);
            return new MoveAction(world, ActionKind.TakeCover, Approach.Fast,
                Formations.Facing(target.Position - place), "Wechselt die Stellung");
        });
    }

    /// <summary>The most urgent enemy whose place he knows well, if he can fire at none of them from here.</summary>
    private Contact? BlockedTarget()
    {
        Contact? target = null;
        var most = 0f;
        foreach (var contact in self.Knowledge.All)
        {
            if (contact.Uncertainty > UncertainContactLimit) continue;
            if (!contact.IsVisible && (world.Tick - contact.Tick) * Simulation.TickSeconds > SuppressSeconds) continue;
            if (Vector2.Distance(contact.Position, self.Position) >= self.Weapon.Values.Range) continue;
            if (world.Combat.FiringHeight(self, contact.Position, contact.Lift + 1) is not null) return null;
            var urgency = Urgency(contact, self.Position);
            if (urgency <= most) continue;
            (target, most) = (contact, urgency);
        }
        return target;
    }

    /// <summary>
    /// The best place nearby from which a bullet reaches the enemy: behind cover, or, for a man
    /// who is not under fire, a few steps into the open.
    /// </summary>
    /// <param name="home">The house the squad holds: he stays inside it.</param>
    private Vector2? FindFiringPosition(Contact target, Building? home = null)
    {
        var radius = Rules.CoverRadius[Freedom];
        if (Condition.Pressure > Pressure.Calm) radius = MathF.Min(radius, Rules.CoverRadiusUnderFire);

        var here = world.Map.CellOf(self.WayOut);
        var covered = new List<(float Distance, int Cell)>();
        int cx = (int)self.Position.X, cz = (int)self.Position.Y, reach = (int)radius;
        for (var z = cz - reach; z <= cz + reach; z++)
        {
            for (var x = cx - reach; x <= cx + reach; x++)
            {
                if (!world.Map.Contains(x, z) || (home is not null && world.Map.HouseAt(x, z) != home)) continue;
                var cell = world.Map.Index(x, z);
                var distance = Vector2.Distance(world.Map.Centre(cell), self.Position);
                if (distance > radius || distance < 1.5f || ProtectionAt(world.Map.Centre(cell), target) < 50) continue;
                covered.Add((distance, cell));
            }
        }
        // Behind a house most covered places are as blind as his own: only those with a line count.
        var candidates = new List<(float Distance, int Cell)>();
        var promised = Floor == 0 ? PromisedToComrades() : [];
        var onlookers = Onlookers(target);
        var isBare = IsLaidBare(self.Position, onlookers);
        covered.Sort();
        foreach (var (distance, cell) in covered.Take(MostCoveredPlacesTried))
        {
            if (candidates.Count >= CoverCandidates) break;
            if (promised.Contains(cell) || IsBehindTheLine(cell % world.Map.Width, cell / world.Map.Width, target.Position - world.Map.Centre(cell))) continue;
            // In a house he fires over a sill: through the open door the enemy would see all of him, also on his way.
            if (IsOpenTo(cell, here) && CanFireFrom(world.Map.Centre(cell), target) && IsOutOfView(world.Map.Centre(cell), onlookers, isBare)) candidates.Add((distance, cell));
        }

        // Without fire on him he may also step into the open: a few places around him stand for all of them.
        if (Condition.Pressure == Pressure.Calm && home is null)
        {
            for (var distance = OpenPositionSpacing; distance <= radius; distance += OpenPositionSpacing)
            {
                for (var step = 0; step < OpenDirections; step++)
                {
                    var place = self.Position + Formations.Direction(step * MathF.Tau / OpenDirections) * distance;
                    if (!world.Map.Contains((int)place.X, (int)place.Y)) continue;
                    var cell = world.Map.CellOf(place);
                    if (promised.Contains(cell) || IsBehindTheLine((int)place.X, (int)place.Y, target.Position - place)) continue;
                    if (IsOpenTo(cell, here) && CanFireFrom(world.Map.Centre(cell), target)) candidates.Add((distance, cell));
                }
            }
        }

        var threats = self.Knowledge.Contacts.Where(c => c.Uncertainty <= UncertainContactLimit).ToList();
        var rated = new List<(float Points, Vector2 Place)>();
        foreach (var (distance, cell) in candidates)
        {
            var place = world.Map.Centre(cell);
            rated.Add((Rate(place, distance, radius, target, threats), place));
        }
        return NearestOfTheBest(rated);
    }

    private const int MostWaysMeasured = 3;
    private const float LongestWayRound = 1.5f;
    private const float WayRoundMetres = 4;

    /// <summary>
    /// The best of the places that is not a long way round. A place a few steps off behind a wall
    /// can mean a run round the whole house: then the next best one is taken, or none.
    /// </summary>
    private Vector2? NearestOfTheBest(List<(float Points, Vector2 Place)> rated)
    {
        // Of places worth the same the one found first stays first.
        foreach (var (_, place) in rated.OrderByDescending(r => r.Points).Take(MostWaysMeasured))
        {
            var straight = Vector2.Distance(self.Position, place);
            if (world.Navigation.WayLength(self, place, Floor) is { } way && way <= straight * LongestWayRound + WayRoundMetres) return place;
        }
        return null;
    }

    private bool IsOpenTo(int cell, int here) =>
        Floor > 0
            ? world.Map.HouseAt(world.Map.Centre(cell)) is { } house && house == world.Map.HouseAt(self.Position)
                && Places.CanStandUpstairs(house, cell % world.Map.Width, cell / world.Map.Width) && world.Places.IsFreeFor(cell, self, Floor)
            : world.Places.CanStandAt(cell % world.Map.Width, cell / world.Map.Width)
                && world.Places.IsFreeFor(cell, self) && world.Map.AreOnOneSide(here, cell);

    private bool CanFireFrom(Vector2 place, Contact target)
    {
        var aim = new Vector3(target.Position.X, world.Map.HeightAt(target.Position) + target.Lift + 1, target.Position.Y);
        var ground = world.Map.HeightAt(place) + Floor * Building.StoreyHeight;
        foreach (var height in Balance.Default.Postures.EyeHeights)
            if (Trace.Reach(world.Map, new Vector3(place.X, ground + height, place.Y), aim, () => true) > 0.97f) return true;
        return false;
    }
}
