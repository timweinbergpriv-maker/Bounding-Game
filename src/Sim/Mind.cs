using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Decides what a soldier does next: every possible action gets points, the best one wins.
/// It reads only what the soldier knows, never the true state of the enemy.
/// </summary>
internal sealed class Mind(World world, Soldier self)
{
    /// <summary>Everyone decides four times a second, a fifth of all soldiers per tick.</summary>
    private const int ThinkInterval = 5;

    private const int CoverCandidates = 24;
    private const float UncertainContactLimit = 12;
    private const float SuppressSeconds = 20;
    private const float SecondsBetweenSearches = 1.5f;
    private const float FallBackDistance = 35;

    /// <summary>Whoever is up is easy to hit and coming closer, so he is the first target.</summary>
    private const float UprightHeight = 1.3f;

    private static readonly DecisionValues Rules = Balance.Default.Decisions;

    private readonly List<Option> _options = [];
    private int _nextSearch;

    private readonly record struct Option(ActionKind Kind, float Score, Func<SoldierAction> Begin);

    /// <summary>Set to decide at the next tick instead of waiting for the regular turn.</summary>
    public bool IsUrgent { get; set; }

    private Condition Condition => self.Condition;
    private Order? Order => self.Squad.Order;
    private Freedom Freedom => Order?.Freedom ?? Freedom.Normal;
    private FireRule FireRule => Order?.FireRule ?? FireRule.Free;

    /// <summary>The machine gun is there to fire. Everything else comes second for its gunner.</summary>
    private bool IsGunner => self.Weapon.Type == WeaponType.MachineGun;

    /// <summary>Close and dangerous enemies first; old and vague knowledge counts less.</summary>
    public static Contact? MostUrgent(IEnumerable<Contact> contacts, Vector2 position) =>
        contacts.MaxBy(contact => Urgency(contact, position));

    public void Think()
    {
        if (!IsUrgent && (world.Tick + self.Id) % ThinkInterval != 0) return;
        IsUrgent = false;

        var isParalysed = Condition.Pressure == Pressure.Paralysed;
        if (isParalysed)
        {
            if (self.Action is not HugGroundAction) self.Begin(new HugGroundAction());
            return;
        }
        if (self.Action is { IsInterruptible: false }) return;

        _options.Clear();
        var threat = MostUrgent(self.Knowledge.Contacts, self.Position);
        ConsiderOrder(threat);
        ConsiderFallingBack(threat);
        ConsiderCover(threat);
        ConsiderSelfAid();
        ConsiderFire();
        ConsiderReload(threat);
        ConsiderWatching(threat);
        Choose();
    }

    private static float Urgency(Contact contact, Vector2 position)
    {
        var distance = Vector2.Distance(contact.Position, position);
        return contact.Danger * (contact.IsVisible ? 3 : 1) / (20 + distance + 3 * contact.Uncertainty);
    }

    private void Choose()
    {
        var best = _options[0];
        var second = best;
        foreach (var option in _options)
        {
            if (option.Score > best.Score) (second, best) = (best, option);
            else if (option.Score > second.Score || second.Kind == best.Kind) second = option;
        }
        // Between two good ideas nobody can say what he will do. Whatever is running goes on.
        var isRunning = self.Action?.Kind == best.Kind || self.Action?.Kind == second.Kind;
        if (!isRunning && second.Score > 0 && best.Score - second.Score < Rules.TieMargin && self.Random.Next() < 0.5f) best = second;

        var action = best.Begin();
        if (action != self.Action) self.Begin(action);
    }

    private void Offer(ActionKind kind, float factors, Func<SoldierAction> begin, bool isRole = false)
    {
        if (factors <= 0) return;
        var score = Rules.Scores[kind] * factors
            + (isRole ? Rules.RoleBonus : 0)
            // Watching is what he does without a better idea, so it holds nobody back.
            + (self.Action?.Kind == kind && kind is not (ActionKind.Guard or ActionKind.Rest) ? Rules.RunningBonus : 0);
        _options.Add(new Option(kind, score, begin));
    }

    private void ConsiderOrder(Contact? threat)
    {
        if (self.OrderedPlace is not { } place || Condition.Spirit == Spirit.Broken) return;
        if (Condition.Wound == Wound.Severe || Condition.Pressure >= Pressure.Pinned) return;
        var approach = Order?.Approach ?? Approach.Careful;
        if (approach != Approach.Fast && threat is { Uncertainty: <= UncertainContactLimit })
        {
            // In contact one part of the squad moves while the other one fires.
            if (!IsMyBound()) return;
            // Good cover close to the ordered place is as good as the place itself.
            if (Vector2.Distance(self.Position, place) < Rules.CoverRadius[Freedom] && ProtectionAt(self.Position, threat) >= 60)
            {
                self.OrderedPlace = null;
                return;
            }
        }

        var factor = Condition.Pressure == Pressure.Pressed ? 0.8f : 1f;
        if (Condition.Spirit == Spirit.Wavering) factor *= 0.5f;
        Offer(ActionKind.FollowOrder, factor, () =>
        {
            if (self.Action is MoveAction { Kind: ActionKind.FollowOrder } running) return running;
            world.Places.Reserve(self, place);
            return new MoveAction(world, ActionKind.FollowOrder, approach, self.OrderedFacing, "Befehl: Bewegen");
        }, isRole: true);
    }

    private bool IsMyBound()
    {
        var hasFireteams = self.Squad.Members[^1].Fireteam > 0;
        var group = hasFireteams ? self.Fireteam : self.Id % 2;
        return (world.Tick / World.Ticks(Rules.BoundSeconds) + group) % 2 == 0;
    }

    private void ConsiderFallingBack(Contact? threat)
    {
        if (Condition.Spirit != Spirit.Broken || threat is null) return;
        if (Condition.Wound == Wound.Severe || Condition.Pressure >= Pressure.Pinned) return;
        if (Condition.SecondsSinceFire > 10 || world.Tick < _nextSearch) return;
        Offer(ActionKind.FallBack, 1, () =>
        {
            _nextSearch = world.Tick + World.Ticks(SecondsBetweenSearches);
            self.OrderedPlace = null;
            var away = Vector2.Normalize(self.Position - threat.Position + new Vector2(0.01f, 0));
            var corner = new Vector2(world.Map.Width - 1, world.Map.Depth - 1);
            var place = Vector2.Clamp(self.Position + away * FallBackDistance, Vector2.One, corner);
            world.Places.Reserve(self, place);
            return new MoveAction(world, ActionKind.FallBack, Approach.Fast, Formations.Facing(-away), "Weicht aus");
        });
    }

    private void ConsiderCover(Contact? threat)
    {
        if (threat is null || Condition.Wound == Wound.Severe || world.Tick < _nextSearch) return;
        var danger = MathF.Max(Condition.Suppression / 60, threat.IsVisible ? 0.6f : threat.Uncertainty <= UncertainContactLimit ? 0.35f : 0);
        var factor = MathF.Min(1, danger) * (1 - ProtectionAt(self.Position, threat) / 100f);
        if (factor < 0.2f) return;

        _nextSearch = world.Tick + World.Ticks(SecondsBetweenSearches);
        if (FindCover(threat) is not { } place) return;
        Offer(ActionKind.TakeCover, factor, () =>
        {
            world.Places.Reserve(self, place);
            return new MoveAction(world, ActionKind.TakeCover, Approach.Fast,
                Formations.Facing(threat.Position - place), "Geht in Deckung");
        });
    }

    /// <summary>Protection in the lower stances, which he takes under fire.</summary>
    private int ProtectionAt(Vector2 position, Contact threat) =>
        world.Cover.Protection(world.Map.CellOf(position), threat.Position - position, Stance.Kneeling);

    private Vector2? FindCover(Contact threat)
    {
        var radius = Rules.CoverRadius[Freedom];
        if (Condition.Pressure > Pressure.Calm) radius = MathF.Min(radius, Rules.CoverRadiusUnderFire);
        if (Condition.Pressure >= Pressure.Pinned) radius = MathF.Min(radius, 4);

        var here = world.Map.CellOf(self.Position);
        var candidates = new List<(float Distance, int Cell)>();
        int cx = (int)self.Position.X, cz = (int)self.Position.Y, reach = (int)radius;
        for (var z = cz - reach; z <= cz + reach; z++)
        {
            for (var x = cx - reach; x <= cx + reach; x++)
            {
                if (!world.Map.Contains(x, z) || !world.Places.CanStandAt(x, z)) continue;
                var cell = world.Map.Index(x, z);
                var centre = world.Map.Centre(cell);
                var distance = Vector2.Distance(centre, self.Position);
                if (distance > radius || ProtectionAt(centre, threat) < 50) continue;
                if (world.Places.IsFreeFor(cell, self) && world.Map.AreConnected(here, cell)) candidates.Add((distance, cell));
            }
        }

        var threats = self.Knowledge.Contacts.Where(c => c.Uncertainty <= UncertainContactLimit).ToList();
        var best = Rate(self.Position, 0, radius, threat, threats) + Rules.CoverAdvantage;
        Vector2? choice = null;
        foreach (var (distance, cell) in candidates.Order().Take(CoverCandidates))
        {
            var place = world.Map.Centre(cell);
            var points = Rate(place, distance, radius, threat, threats);
            if (points <= best) continue;
            best = points;
            choice = place;
        }
        return choice;
    }

    private float Rate(Vector2 place, float distance, float radius, Contact mainThreat, List<Contact> threats)
    {
        // The most dangerous enemy counts twice.
        var protection = 2f * ProtectionAt(place, mainThreat);
        var weight = 2;
        foreach (var other in threats)
        {
            if (other == mainThreat) continue;
            protection += ProtectionAt(place, other);
            weight++;
        }
        var points = 0.4f * protection / weight;

        var eyes = new Vector3(place.X, world.Map.HeightAt(place) + Balance.Default.Postures.EyeHeights[^2], place.Y);
        var target = new Vector3(mainThreat.Position.X, world.Map.HeightAt(mainThreat.Position) + 1, mainThreat.Position.Y);
        if (Trace.Reach(world.Map, eyes, target, () => true) > 0.95f) points += 20;

        var nearest = 5f;
        foreach (var member in self.Squad.Fit)
            if (member != self) nearest = MathF.Min(nearest, Vector2.Distance(member.Destination, place));
        return points + 2 * nearest - 30 * distance / radius;
    }

    private void ConsiderSelfAid()
    {
        if (!Condition.IsBleeding) return;
        Offer(ActionKind.SelfAid, 1, () => new TimedAction(ActionKind.SelfAid, "Verbindet sich selbst",
            Balance.Default.Wounds.SelfAidSeconds, Stance.Prone, soldier => soldier.Condition.StopBleeding()));
    }

    private void ConsiderFire()
    {
        if (self.Weapon.Rounds == 0 || FireRule == FireRule.Hold) return;
        if (FireRule == FireRule.ReturnFire && !self.Squad.IsUnderFire(10)) return;
        if (Condition.Spirit == Spirit.Broken && Condition.SecondsSinceFire > 5) return;

        var calm = Condition.Pressure switch { Pressure.Calm => 1f, Pressure.Pressed => 0.9f, _ => 0.4f };
        var contacts = self.Knowledge.Contacts
            .Where(c => Vector2.Distance(c.Position, self.Position) < self.Weapon.Values.Range)
            .OrderByDescending(c => Urgency(c, self.Position) * (c.Height > UprightHeight ? 2 : 1)).Take(4).ToList();

        foreach (var contact in contacts.Where(c => c.IsVisible))
        {
            if (FindFiringHeight(contact, contact.Height - 0.12f) is not { } height) continue;
            Offer(ActionKind.AimedFire, HitChance(contact) * calm * OwnProtection(contact),
                () => Fire(contact, height, ActionKind.AimedFire, "Schießt gezielt"), IsGunner);
            break;
        }

        if (FireRule == FireRule.OnSight) return;
        foreach (var contact in contacts.Where(c => !c.IsVisible && c.Uncertainty <= UncertainContactLimit))
        {
            var age = (world.Tick - contact.Tick) * Simulation.TickSeconds;
            if (age > SuppressSeconds || FindFiringHeight(contact, 1) is not { } height) continue;
            var ammunition = self.Weapon.SpareMagazines > 1 ? 1 : 0.5f;
            Offer(ActionKind.SuppressiveFire, (1 - age / SuppressSeconds * 0.5f) * calm * ammunition * OwnProtection(contact),
                () => Fire(contact, height, ActionKind.SuppressiveFire, "Hält nieder"), IsGunner);
            break;
        }
    }

    private SoldierAction Fire(Contact contact, float height, ActionKind kind, string reason) =>
        self.Action is FireAction running && running.Kind == kind && running.Matches(contact.EnemyId, height)
            ? running
            : new FireAction(world, contact.EnemyId, height, kind, reason);

    /// <summary>The lowest eye height from which a bullet reaches the contact, or null.</summary>
    private float? FindFiringHeight(Contact contact, float targetHeight)
    {
        if (!world.Combat.IsLineFree(self, contact.Position)) return null;
        var target = new Vector3(contact.Position.X, world.Map.HeightAt(contact.Position) + targetHeight, contact.Position.Y);
        foreach (var height in Balance.Default.Postures.EyeHeights)
        {
            if (Condition.Wound == Wound.Severe && height > Balance.Default.Postures.StanceEyeHeights[Stance.Prone]) return null;
            if (Trace.Reach(world.Map, self.Above(height), target, () => true) > 0.97f) return height;
        }
        return null;
    }

    private float HitChance(Contact contact)
    {
        var spread = self.Weapon.Values.Dispersion / 1000 * Condition.Dispersion * Vector2.Distance(contact.Position, self.Position);
        const float halfWidth = 0.25f;
        var chance = halfWidth / (halfWidth + spread) * contact.Height / (contact.Height + spread);
        // Even a poor shot is worth more than doing nothing, because it keeps heads down.
        return MathF.Max(0.5f, chance);
    }

    private float OwnProtection(Contact contact) =>
        Condition.Pressure == Pressure.Calm || ProtectionAt(self.Position, contact) >= 50 || self.Stance == Stance.Prone ? 1 : 0.6f;

    private void ConsiderReload(Contact? threat)
    {
        var weapon = self.Weapon;
        if (weapon.SpareMagazines == 0) return;
        var used = 1 - (float)weapon.Rounds / weapon.Values.Magazine;
        if (used < 0.3f) return;
        var protection = threat is null ? 1 : MathF.Max(0.4f, ProtectionAt(self.Position, threat) / 100f);
        Offer(ActionKind.Reload, weapon.Rounds == 0 ? 1 : used * protection, () => new TimedAction(ActionKind.Reload,
            "Lädt nach", weapon.Values.ReloadSeconds, Stance.Kneeling, _ => weapon.Reload()));
    }

    private void ConsiderWatching(Contact? threat)
    {
        Offer(ActionKind.Guard, 1, () => self.Action is GuardAction { Kind: ActionKind.Guard } running
            ? running
            : new GuardAction(world, ActionKind.Guard, threat is null ? "Sichert" : "Beobachtet den Gegner"));
        if (Condition.Stamina < 50 && threat is not { IsVisible: true } && self.OrderedPlace is null)
            Offer(ActionKind.Rest, 1, () => self.Action is GuardAction { Kind: ActionKind.Rest } running
                ? running
                : new GuardAction(world, ActionKind.Rest, "Ruht sich aus"));
    }
}
