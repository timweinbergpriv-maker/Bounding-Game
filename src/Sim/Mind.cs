using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Decides what a soldier does next: every possible action gets points, the best one wins.
/// It reads only what the soldier knows, never the true state of the enemy.
/// </summary>
internal sealed partial class Mind(World world, Soldier self)
{
    /// <summary>Everyone decides four times a second, a fifth of all soldiers per tick.</summary>
    private const int ThinkInterval = 5;

    private const int CoverCandidates = 24;
    private const float UncertainContactLimit = 12;
    private const float SuppressSeconds = 20;
    private const float SecondsBetweenSearches = 1.5f;
    private const float SecondsWithoutSpade = 20;

    /// <summary>With an enemy in view this close nobody works on, whoever may be covering him.</summary>
    private const float NoSpadeMetres = 40;
    private const float FallBackDistance = 35;
    private const float SecondsBeforeBandage = 25;

    /// <summary>More than keeping watch, less than any order.</summary>
    private const float LightWoundUrgency = 0.45f;

    /// <summary>Nobody fires blindly at a place this close to his own side. Less at short range, where the shots lie closer together.</summary>
    private const float OwnMenClearance = 12;
    private const float LeastOwnMenClearance = 4;
    private const float ClearancePerMetre = 0.15f;

    /// <summary>Whoever is up is easy to hit and coming closer, so he is the first target.</summary>
    private const float UprightHeight = 1.3f;

    private static readonly DecisionValues Rules = Balance.Default.Decisions;

    /// <summary>Filled and used up within one decision.</summary>
    [NotSaved] private readonly List<Option> _options = [];
    [NotSaved] private readonly List<Contact> _targets = [];
    [NotSaved] private readonly List<float> _worths = [];
    private const int MostTargets = 4;

    /// <summary>The enemy he could shoot at right now, found anew in every decision.</summary>
    [NotSaved] private Contact? _inSight;
    private int _nextSearch;
    private int _restingSince;
    private int _nextCrawl;

    private readonly record struct Option(ActionKind Kind, float Score, Func<SoldierAction> Begin);

    /// <summary>Set to decide at the next tick instead of waiting for the regular turn.</summary>
    public bool IsUrgent { get; set; }

    private float FireBonus =>
        Condition.Spirit != Spirit.Broken && (IsGunner || self.Squad.Tactics.GivesCover(self)) ? Rules.RoleBonus : 0;

    private Condition Condition => self.Condition;
    private Order? Order => self.Squad.Order;
    private Freedom Freedom => Order?.Freedom ?? self.Squad.Conduct.Freedom;
    private FireRule FireRule => Order?.FireRule ?? self.Squad.Conduct.FireRule;

    /// <summary>The machine gun is there to fire. Everything else comes second for its gunner.</summary>
    private bool IsGunner => self.Weapon.Type == WeaponType.MachineGun;

    /// <summary>Close and dangerous enemies first; old and vague knowledge counts less.</summary>
    public static Contact? MostUrgent(IReadOnlyList<Contact> contacts, Vector2 position)
    {
        Contact? most = null;
        var urgency = 0f;
        for (var i = 0; i < contacts.Count; i++)
        {
            var one = Urgency(contacts[i], position);
            if (most is null || one > urgency) (most, urgency) = (contacts[i], one);
        }
        return most;
    }

    public void Think()
    {
        var isHisTurn = (world.Tick + self.Id) % ThinkInterval == 0;
        if (!isHisTurn && !(IsUrgent && world.TakeUrgentTurn())) return;
        IsUrgent = false;

        var isParalysed = Condition.Pressure == Pressure.Paralysed;
        if (isParalysed)
        {
            // He is past fighting, but not past getting out of the fire when he is told to: a smoke
            // grenade over the wall, and crawling to where the squad goes.
            if (self.Duty is { Kind: ActionKind.ThrowSmoke } smoke && Condition.Spirit != Spirit.Broken)
            {
                var toThrow = smoke.Action ?? smoke.Begin();
                if (toThrow != self.Action) self.Begin(toThrow);
                return;
            }
            _options.Clear();
            ConsiderOrder(MostUrgent(self.Knowledge.Contacts, self.Position));
            if (_options.Count > 0)
            {
                var crawl = _options[0].Begin();
                if (crawl != self.Action) self.Begin(crawl);
            }
            else if (self.Action is not HugGroundAction) self.Begin(new HugGroundAction());
            return;
        }
        // What cannot wait is finished first, except a run when an enemy stands a few steps away:
        // then he may stop, but only to fight.
        var isBusy = self.Action is { IsInterruptible: false };
        if (isBusy && !(self.Action is MoveAction && IsFaceToFace())) return;

        _options.Clear();
        _inSight = null;
        var threat = MostUrgent(self.Knowledge.Contacts, self.Position);
        ConsiderGrenadeNearby();
        ConsiderDrones(threat);
        ConsiderJoining();
        ConsiderOrder(threat);
        ConsiderWounded();
        SteadyComrade();
        ConsiderDuty();
        ConsiderFallingBack(threat);
        ConsiderCover(threat);
        ConsiderLeavingHouse(threat);
        ConsiderSelfAid();
        ConsiderFire();
        ConsiderGrenade();
        ConsiderRocket();
        ConsiderMortar();
        ConsiderDigging(threat);
        ConsiderFieldOfFire();
        ConsiderReload(threat);
        ConsiderAmmunition();
        ConsiderWatching(threat);
        Choose(onlyToFight: isBusy);
    }

    /// <summary>True when he sees an enemy so close that only the fight with him counts.</summary>
    private bool IsFaceToFace()
    {
        if (Condition.Spirit == Spirit.Broken) return false;
        foreach (var contact in self.Knowledge.All)
            if (contact.IsVisible && IsAtHand(contact)) return true;
        return false;
    }

    /// <summary>Within so many metres even a man who has lost his nerve fights for his life.</summary>
    private const float CorneredRange = 5;

    private bool IsAtHand(Contact contact) => Vector2.Distance(contact.Position, self.Position) <= Rules.CloseFightRange;

    internal static float Urgency(Contact contact, Vector2 position)
    {
        var distance = Vector2.Distance(contact.Position, position);
        return contact.Danger * (contact.IsVisible ? 3 : 1) / (20 + distance + 3 * contact.Uncertainty);
    }

    private void Choose(bool onlyToFight)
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

        if (onlyToFight && best.Kind != ActionKind.AimedFire) return;
        var action = best.Begin();
        if (action != self.Action) self.Begin(action);
        // Whoever goes on although he has an enemy before his rifle may shoot on the way.
        if (_inSight is not null && self.Action is MoveAction move) move.Engage(self, _inSight);
    }

    private void Offer(ActionKind kind, float factors, Func<SoldierAction> begin, float bonus = 0)
    {
        if (factors <= 0) return;
        var score = Rules.Scores[kind] * factors
            + bonus
            // Watching is what he does without a better idea, so it holds nobody back.
            + (self.Action?.Kind == kind && kind is not (ActionKind.Guard or ActionKind.Rest) ? Rules.RunningBonus : 0);
        _options.Add(new Option(kind, score, begin));
    }

    private const float SecondsBetweenCrawls = 6;

    /// <summary>The cosine of the angle to the enemy up to which a man in the open crawls on, and the one a man behind cover needs to leave it.</summary>
    private const float CrawlAcross = 0.5f;
    private const float CrawlAway = -0.3f;

    /// <summary>
    /// Held down by fire, a man crawls, but never towards it. Out of good cover he only crawls
    /// away from it: aside he would only leave what keeps him alive.
    /// </summary>
    internal bool CrawlsTo(Vector2 place, Vector2 next)
    {
        if (MostUrgent(self.Knowledge.Contacts, self.Position) is not { } threat) return true;
        var enemy = threat.Position - self.Position;
        if (enemy.Length() < 1) return true;
        var isCovered = world.IsSheltered(self.Position) || ProtectionAt(self.Position, threat) >= 60;
        // What keeps him alive he only gives up for a way that leads back, not for one along the front.
        var way = Vector2.Distance(self.Position, place);
        if (isCovered && Vector2.Distance(place, threat.Position) - enemy.Length() < BackShare * way) return false;
        var step = next - self.Position;
        if (step.Length() < 0.5f) return true;
        var towards = Vector2.Dot(Vector2.Normalize(step), Vector2.Normalize(enemy));
        // Inside a house the walls go with him. Its door towards the enemy he does not take, though.
        return towards <= (isCovered && world.Map.HouseAt(self.Position) is null ? CrawlAway : CrawlAcross);
    }

    private const float BackShare = 0.5f;

    internal void WaitToCrawl() => _nextCrawl = world.Tick + World.Ticks(SecondsBetweenCrawls);

    private void ConsiderOrder(Contact? threat)
    {
        // Badly wounded he lets himself down to their end: halfway up nobody could reach him.
        if (self is { Climbed: not null, IsCarried: false } && Condition.Wound == Wound.Severe && self.Action is not MoveAction) self.LeaveStairs();
        // Nobody stays on the stairs, where he blocks the way: without anywhere to go he takes a place at their nearer end.
        if (self is { OrderedPlace: null, Climbed: not null, Duty: null } && self.Action is not MoveAction)
            (self.OrderedPlace, self.OrderedStorey) = (self.Position, self.Storey);
        if (self.OrderedPlace is not { } place) return;
        // Nobody goes to a window a tank has under its gun.
        if (world.Map.HouseAt(place) is { } ordered && IsDeathTrap(ordered)) return;
        // Whoever is being bandaged holds still.
        if (self.Rescuer is not null) return;
        // Whoever has lost his nerve only follows when the squad falls back anyway.
        if (Condition.Spirit == Spirit.Broken && self.Squad.Tactics.Drill != Drill.BreakAway && self.Climbed is null) return;
        if (Condition.Wound == Wound.Severe) return;
        // Held down by fire, nobody goes towards it. To a place that is no nearer to the enemy he crawls.
        var isDown = Condition.Pressure >= Pressure.Pinned;
        if (isDown && (world.Tick < _nextCrawl || !CrawlsTo(place, place)
            || threat is not null && Vector2.Distance(place, threat.Position) < Vector2.Distance(self.Position, threat.Position))) return;
        var isReturning = self.IsAway;
        var permitted = isReturning ? new Advance(self.IsJoining ? "Schließt sich dem Nachbartrupp an" : "Geht zurück zu seinem Trupp")
            : isDown ? self.Squad.Tactics.CrawlOf(self) : self.Squad.Tactics.AdvanceOf(self);
        if (permitted is null && self.Climbed is not null) permitted = new Advance("Macht die Treppe frei");
        if (permitted is not { } advance) return;
        // Told to get in nobody stays outside, however good his cover near the vehicle is.
        if (self.Squad.Ride is not null) advance = advance with { IsExact = true };
        var approach = isReturning ? Approach.Careful : advance.Pace ?? Order?.Approach ?? self.Squad.Conduct.Approach;
        // Good cover close to the ordered place is as good as the place itself. No wall outside
        // is as good as a place in a house or in a trench, though: there he goes all the way.
        // That holds for the end of a way. A few steps the player asks for he wants taken, and they
        // are, unless they lead out of cover into the fire: then the squad says why it stays.
        if (!advance.IsExact && !world.IsSheltered(place) && approach != Approach.Fast && threat is { Uncertainty: <= UncertainContactLimit }
            && self.Lift == 0 && Vector2.Distance(self.Position, place) < Rules.CoverRadius[Freedom]
            && (ProtectionAt(self.Position, threat) >= 60 || world.Map.HouseAt(self.Position) is not null))
        {
            var isShort = self.Squad.Tactics.IsShortWay;
            if (!isShort || ProtectionAt(place, threat) < 60)
            {
                if (isShort) self.Squad.Reasons.Refuse("Bleibt in Deckung, der befohlene Platz liegt im Feuer");
                self.OrderedPlace = null;
                return;
            }
        }

        var factor = Condition.Pressure == Pressure.Pressed ? 0.8f : 1f;
        if (Condition.Spirit == Spirit.Wavering) factor *= 0.5f;
        Offer(ActionKind.FollowOrder, factor, () =>
        {
            if (self.Action is MoveAction { Kind: ActionKind.FollowOrder } running) return running;
            world.Places.Reserve(self, place, storey: self.OrderedStorey);
            if (self.OrderedStorey == 0) MakeRoom(place);
            return new MoveAction(world, ActionKind.FollowOrder, approach, self.OrderedFacing, advance.Reason, advance.Limit, advance.Route);
        }, isDown ? Rules.DirectBonus : Rules.RoleBonus);
    }

    /// <summary>
    /// His place at the sandbags or in the trench has been taken by somebody else. The next free one
    /// along it will do; otherwise he waits a few steps behind it, not in the back of the man who
    /// has his place and not beside the trench.
    /// </summary>
    private void MakeRoom(Vector2 place)
    {
        var map = world.Map;
        bool IsDug(Vector2 at) => map.DugAt((int)at.X, (int)at.Y) >= Balance.Default.Works.FoxholeDepth - 0.01f;
        var got = self.Destination;
        if (map.CellOf(got) == map.CellOf(place) || (!map.IsSnug(place) && !IsDug(place)) || Vector2.Distance(got, place) > CrowdedOutMetres) return;
        var towards = Formations.Direction(self.OrderedFacing);
        if (IsDug(got)) return;
        if (!IsDug(place) && world.IsBreastwork(got, towards)) world.Places.Reserve(self, world.Snug(got, towards));
        else world.Places.Reserve(self, place - towards * Tactics.BehindPosition);
    }

    /// <summary>So near to his place a man stands in the way of those who have theirs.</summary>
    private const float CrowdedOutMetres = 3;

    private void ConsiderDuty()
    {
        if (self.Duty is not { } duty) return;
        if (Condition.Spirit == Spirit.Broken)
        {
            // In panic he throws no smoke any more. Somebody else has to, and can only once the task is free.
            if (duty is { Kind: ActionKind.ThrowSmoke, Action: null }) self.Duty = null;
            return;
        }
        // Under heavy fire nobody sets out to fetch a man. Whoever is out there already crawls on.
        if (duty.Kind is ActionKind.Rescue or ActionKind.CarryStretcher && duty.Action is null && Condition.Pressure >= Pressure.Pinned) return;
        Offer(duty.Kind, 1, () => duty.Action ?? duty.Begin(),
            duty.IsDirect ? Rules.DirectBonus : Rules.RoleBonus);
    }

    private void ConsiderFallingBack(Contact? threat)
    {
        if (Condition.Spirit != Spirit.Broken || threat is null) return;
        if (Condition.Wound == Wound.Severe || Condition.Pressure >= Pressure.Pinned) return;
        // He runs from fire, and from an enemy he sees coming close.
        var isChased = threat.IsVisible && Vector2.Distance(threat.Position, self.Position) <= Rules.FleeRange;
        if ((Condition.SecondsSinceFire > 10 && !isChased) || world.Tick < _nextSearch) return;
        // Out of a house or a trench the way back leads across the open: he stays and keeps his head down.
        if (world.IsSheltered(self.Position)) return;
        // Behind something solid he keeps his head down as well, unless the enemy comes close.
        if (!isChased && ProtectionAt(self.Position, threat) >= 50) return;
        Offer(ActionKind.FallBack, 1, () =>
        {
            _nextSearch = world.Tick + World.Ticks(SecondsBetweenSearches);
            self.OrderedPlace = null;
            var away = Vector2.Normalize(self.Position - threat.Position + new Vector2(0.01f, 0));
            var corner = new Vector2(world.Map.Width - 1, world.Map.Depth - 1);
            var place = FindRefuge(threat) ?? Vector2.Clamp(self.Position + away * FallBackDistance, Vector2.One, corner);
            away = Vector2.Normalize(place - threat.Position + new Vector2(0.01f, 0));
            world.Places.Reserve(self, place, staysAshore: true);
            return new MoveAction(world, ActionKind.FallBack, Approach.Fast, Formations.Facing(-away), "Weicht zurück");
        });
    }

    /// <summary>The nearest place behind cover that lies further from the enemy than he does now, or null.</summary>
    private Vector2? FindRefuge(Contact threat)
    {
        var here = world.Map.CellOf(self.WayOut);
        var gap = Vector2.Distance(self.Position, threat.Position);
        Vector2? choice = null;
        var least = float.MaxValue;
        int cx = (int)self.Position.X, cz = (int)self.Position.Y, reach = (int)FallBackDistance;
        for (var z = cz - reach; z <= cz + reach; z++)
        {
            for (var x = cx - reach; x <= cx + reach; x++)
            {
                if (!world.Map.Contains(x, z) || !world.Places.CanStandAt(x, z)) continue;
                var cell = world.Map.Index(x, z);
                var centre = world.Map.Centre(cell);
                var distance = Vector2.Distance(centre, self.Position);
                if (distance >= least || distance > FallBackDistance || distance < 3) continue;
                if (Vector2.Distance(centre, threat.Position) < gap + 2 || ProtectionAt(centre, threat) < 60) continue;
                if (!world.Places.IsFreeFor(cell, self) || !world.Map.AreOnOneSide(here, cell)) continue;
                (choice, least) = (centre, distance);
            }
        }
        return choice;
    }

    /// <summary>So long after the last bullets close by he still counts himself as shot at.</summary>
    private const float ShotAtSeconds = 20;

    /// <summary>After so many seconds without a bullet close by the fire has slackened: the moment for a longer run.</summary>
    private const float LullSeconds = 2;

    /// <summary>Cover this close is better than any house further off.</summary>
    private const float CoverAtHandMetres = 4.5f;

    private void ConsiderCover(Contact? threat)
    {
        if (threat is null || Condition.Wound == Wound.Severe || world.Tick < _nextSearch || self.Squad.Tactics.HoldsForGrenade(self)) return;
        var danger = MathF.Max(Condition.Suppression / 60, threat.IsVisible ? 0.6f : threat.Uncertainty <= UncertainContactLimit ? 0.35f : 0);
        // Bullets close by are danger enough, also from someone he has not made out. Whoever is out
        // to fetch a man or carries one has other things on his mind, and in a house or a trench he
        // is where he wants to be.
        var wasShotAt = Condition.SecondsSinceFire < ShotAtSeconds && self.Duty is null && !world.IsSheltered(self.Position);
        // Who has not made out the shooter takes what is close by: he does not leave his place for it.
        var isBlind = wasShotAt && danger < 0.6f;
        if (wasShotAt) danger = MathF.Max(danger, 0.6f);
        var factor = MathF.Min(1, danger) * (1 - ProtectionAt(self.Position, threat) / 100f);
        if (factor < 0.2f) return;

        _nextSearch = world.Tick + World.Ticks(SecondsBetweenSearches);
        var found = FindCover(threat, isBlind ? Rules.CoverRadiusUnderFire : float.MaxValue);
        var facing = found is { } spot ? Formations.Facing(threat.Position - spot) : 0;
        // With nothing to get behind within a few steps, a house close by is the better choice. The way
        // there is long, so he waits for the fire to slacken.
        var isLull = Condition.SecondsSinceFire >= LullSeconds;
        if (wasShotAt && isLull && Condition.Pressure < Pressure.Pinned && (found is null || Vector2.Distance(found.Value, self.Position) > CoverAtHandMetres)
            && FindHouse(threat) is { } room)
            (found, facing) = (room.Place, room.Facing);
        if (found is not { } cover) return;
        // Behind sandbags or a wall he goes right up to them.
        var place = world.Snug(cover, threat.Position - cover);
        var floor = Floor;
        Offer(ActionKind.TakeCover, factor, () =>
        {
            world.Places.Reserve(self, place, storey: floor);
            return new MoveAction(world, ActionKind.TakeCover, Approach.Fast, facing, "Geht in Deckung");
        });
    }

    /// <summary>Protection in the lower stances, which he takes under fire.</summary>
    private int ProtectionAt(Vector2 position, Contact threat) =>
        world.Cover.Protection(world.Map.CellOf(position), threat.Position - position, Stance.Kneeling);

    /// <summary>
    /// Whether an enemy outside sees the floor of the house he is in at this place: through an open door or a
    /// hole in the wall. No sill covers a man there, lying or not, however solid the wall beside the gap is.
    /// For a man out in the open such a place is still better than none, so this counts only inside.
    /// </summary>
    private bool IsLaidBare(Vector2 place, List<Contact> onlookers)
    {
        if (Floor > 0 || world.Map.HouseAt(place) is not { } house || world.Map.HouseAt(self.Position) != house) return false;
        var lying = new Vector3(place.X, world.Map.HeightAt(place) + Balance.Default.Postures.EyeHeights[0], place.Y);
        foreach (var enemy in onlookers)
        {
            if (world.Map.HouseAt(enemy.Position) == house) continue;
            var eyes = new Vector3(enemy.Position.X, world.Map.HeightAt(enemy.Position) + enemy.Lift + 1, enemy.Position.Y);
            if (Trace.Reach(world.Map, lying, eyes, () => true) > 0.97f) return true;
        }
        return false;
    }

    /// <summary>
    /// In a house: a place the enemy does not see into, and one he reaches without crossing the enemy's view
    /// through a door. Who is in that view himself takes any way out of it.
    /// </summary>
    private bool IsOutOfView(Vector2 place, List<Contact> onlookers, bool isBare) =>
        !IsLaidBare(place, onlookers) && (isBare || !CrossesBareFloor(place, onlookers));

    /// <summary>Whether the straight way to a place leads through the enemy's view into the house.</summary>
    private bool CrossesBareFloor(Vector2 place, List<Contact> onlookers)
    {
        var way = place - self.Position;
        var length = way.Length();
        for (var step = 1f; step < length - 0.5f; step++)
            if (IsLaidBare(self.Position + way * (step / length), onlookers)) return true;
        return false;
    }

    /// <summary>
    /// The enemies whose view decides what lies open in a house: the one he deals with and, of those he is
    /// sure of, the outermost to either side. What none of the three sees, hardly one between them does.
    /// </summary>
    private List<Contact> Onlookers(Contact main)
    {
        var onlookers = new List<Contact> { main };
        if (Floor > 0 || world.Map.HouseAt(self.Position) is null) return onlookers;
        var ahead = main.Position - self.Position;
        (Contact? Left, float LeftMost, Contact? Right, float RightMost) = (null, 0f, null, 0f);
        foreach (var contact in self.Knowledge.Contacts)
        {
            if (contact == main || contact.Uncertainty > UncertainContactLimit) continue;
            var to = contact.Position - self.Position;
            var turn = MathF.Atan2(ahead.X * to.Y - ahead.Y * to.X, Vector2.Dot(ahead, to));
            if (turn < LeftMost) (Left, LeftMost) = (contact, turn);
            if (turn > RightMost) (Right, RightMost) = (contact, turn);
        }
        if (Left is not null) onlookers.Add(Left);
        if (Right is not null) onlookers.Add(Right);
        return onlookers;
    }

    /// <summary>The floor on which he looks for places nearby.</summary>
    private int Floor => self.Climbed is null ? self.Storey : 0;

    private bool CanStandAt(Building? house, int x, int z) => Floor > 0 && house is not null ? Places.CanStandUpstairs(house, x, z) : world.Places.CanStandAt(x, z);

    private Vector2? FindCover(Contact threat, float reach = float.MaxValue)
    {
        var radius = MathF.Min(Rules.CoverRadius[Freedom], reach);
        if (Condition.Pressure > Pressure.Calm) radius = MathF.Min(radius, Rules.CoverRadiusUnderFire);
        if (Condition.Pressure >= Pressure.Pinned) radius = MathF.Min(radius, 4);

        var here = world.Map.CellOf(self.WayOut);
        var house = world.Map.HouseAt(self.Position);
        // Upstairs he looks for it upstairs, and from the stairs he comes down first.
        var floor = Floor;
        var candidates = new List<(float Distance, int Cell)>();
        var promised = PromisedToComrades();
        int cx = (int)self.Position.X, cz = (int)self.Position.Y, cells = (int)radius;
        for (var z = cz - cells; z <= cz + cells; z++)
        {
            for (var x = cx - cells; x <= cx + cells; x++)
            {
                // Nobody runs round a house to its door, or out of it, just to get behind something.
                if (!world.Map.Contains(x, z) || world.Map.HouseAt(x, z) != house || !CanStandAt(house, x, z)) continue;
                var cell = world.Map.Index(x, z);
                var centre = world.Map.Centre(cell);
                var distance = Vector2.Distance(centre, self.Position);
                if (distance > radius || ProtectionAt(centre, threat) < 50) continue;
                // Not in a second row behind the men at the sandbags: from there he would fire past their heads.
                if (IsBehindTheLine(x, z, threat.Position - centre) || (floor == 0 && promised.Contains(cell))) continue;
                if (world.Places.IsFreeFor(cell, self, floor) && (floor > 0 || world.Map.AreOnOneSide(here, cell))) candidates.Add((distance, cell));
            }
        }

        var threats = self.Knowledge.Contacts.Where(c => c.Uncertainty <= UncertainContactLimit).ToList();
        // In a house no place in the enemy's view through a door is cover, and none he reaches only across that view.
        var onlookers = Onlookers(threat);
        var isBare = IsLaidBare(self.Position, onlookers);
        var best = Rate(self.Position, 0, radius, threat, threats) + Rules.CoverAdvantage;
        var rated = new List<(float Points, Vector2 Place)>();
        foreach (var (distance, cell) in candidates.Order().Where(candidate => IsOutOfView(world.Map.Centre(candidate.Cell), onlookers, isBare)).Take(CoverCandidates))
        {
            var place = world.Map.Centre(cell);
            var points = Rate(place, distance, radius, threat, threats);
            if (points > best) rated.Add((points, place));
        }
        return NearestOfTheBest(rated);
    }

    /// <summary>
    /// The places comrades of his squad have been sent to and are still on their way to. He leaves
    /// them alone: whoever finds his place taken ends up right behind the man who took it.
    /// </summary>
    private HashSet<int> PromisedToComrades()
    {
        var cells = new HashSet<int>();
        foreach (var man in self.Squad.Members)
            if (man != self && man is { OrderedPlace: { } place, OrderedStorey: 0, Condition.IsConscious: true }) cells.Add(world.Map.CellOf(place));
        return cells;
    }

    /// <summary>
    /// Whether the place lies in the back of the men at sandbags or a low wall, one or two steps
    /// behind the place right at them. From there he would fire through their heads.
    /// </summary>
    private bool IsBehindTheLine(int x, int z, Vector2 towards)
    {
        var (dx, dz) = MathF.Abs(towards.X) >= MathF.Abs(towards.Y) ? (MathF.Sign(towards.X), 0) : (0, MathF.Sign(towards.Y));
        for (var step = 1; step <= 2; step++)
        {
            int ax = x + dx * step, az = z + dz * step;
            if (!world.Map.Contains(ax, az) || world.Map[ax, az] is Terrain.Sandbags or Terrain.LowWall) return false;
            if (world.IsBreastwork(new Vector2(ax + 0.5f, az + 0.5f), new Vector2(dx, dz))) return true;
        }
        return false;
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

        var eyes = new Vector3(place.X, world.Map.HeightAt(place) + Floor * Building.StoreyHeight + Balance.Default.Postures.EyeHeights[^2], place.Y);
        var target = new Vector3(mainThreat.Position.X, world.Map.HeightAt(mainThreat.Position) + mainThreat.Lift + 1, mainThreat.Position.Y);
        if (Trace.Reach(world.Map, eyes, target, () => true) > 0.95f) points += 20;

        var nearest = 5f;
        foreach (var member in self.Squad.Fit)
            if (member != self && member.DestinationStorey == Floor) nearest = MathF.Min(nearest, Vector2.Distance(member.Destination, place));
        return points + 2 * nearest - 30 * distance / radius;
    }

    private void ConsiderGrenadeNearby()
    {
        if (world.Grenades.ThreatTo(self) is not { } threat) return;
        Offer(ActionKind.Dodge, 1, () => self.Action as DodgeAction ?? new DodgeAction(world, threat.Place));
    }

    /// <summary>
    /// A grenade for the enemy close by whom bullets do not reach: behind a wall, in a hole or in
    /// a house. One at a time per squad, and never where own men are near.
    /// </summary>
    private void ConsiderGrenade()
    {
        var rules = Balance.Default.Grenades;
        if (self.Grenades == 0 || FireRule == FireRule.Hold || Condition.Spirit == Spirit.Broken) return;
        if (world.Tick - self.Squad.LastGrenadeTick < World.Ticks(rules.FuseSeconds)) return;
        var target = self.Knowledge.Contacts
            .Where(c => !c.IsArmoured && c.Uncertainty <= 3 && world.Tick - c.Tick < World.Ticks(SuppressSeconds))
            .Where(c => Vector2.Distance(c.Position, self.Position) is var distance && distance < rules.ThrowRange
                && (distance > rules.SafeDistance || IsOnAnotherFloor(c) || IsAboveInAnotherHouse(c)))
            .Where(c => world.IsSheltered(c.Position) || world.Cover.Protection(world.Map.CellOf(c.Position), self.Position - c.Position, Stance.Kneeling) >= 50)
            .OrderBy(c => Vector2.Distance(c.Position, self.Position))
            .FirstOrDefault(c => (IsAboveInAnotherHouse(c) || !IsNearOwnMen(c.Position, rules.SafeDistance, c.Storey)) && world.Grenades.CanReach(self, c.Position, c.Storey)
                && !world.Grenades.EndangersOwnMen(self, c.Position, c.Storey));
        if (target is null || world.Grenades.IsLiveNear(target.Position, rules.HalfRadius)) return;
        var (place, storey) = (target.Position, target.Storey);
        Offer(ActionKind.ThrowGrenade, Condition.Pressure >= Pressure.Pinned ? 0.5f : 1, () => new ThrowGrenadeAction(world, place, storey, isCareful: true));
    }

    /// <summary>He stands in the open and the other on an upper floor: the wall below the window is between them.</summary>
    private bool IsAboveInAnotherHouse(Contact contact) => contact.Storey > 0 && self.Storey == 0 && world.Map.HouseAt(self.Position) is null;

    /// <summary>A floor lies between them: what goes off there does nothing to him.</summary>
    private bool IsOnAnotherFloor(Contact contact) =>
        contact.Storey != self.Storey && world.Map.HouseAt(contact.Position) is { } house && house == world.Map.HouseAt(self.Position);

    /// <summary>
    /// Digs when the leader has given him a piece of work, and on his own when he has been
    /// lying in the open for a while with nothing happening.
    /// </summary>
    private void ConsiderDigging(Contact? threat)
    {
        var isMoving = self.OrderedPlace is not null || self.Velocity.Length() > 0.2f;
        if (isMoving || self.Squad.IsInCombat) _restingSince = world.Tick;
        if (Condition.Wound >= Wound.Severe) return;

        if (self.Squad.Tactics.WorkOf(self) is { } work)
        {
            // His piece of the work the squad was ordered to do. Whether he can stay at it is for him to judge:
            // not with his head pressed to the ground, not with an enemy a few steps away, and with an enemy in
            // view only while others of the squad keep that one busy. Under fire he goes on only with what
            // takes him into the ground.
            if (Condition.Pressure >= Pressure.Pinned || Condition.Spirit == Spirit.Broken) return;
            if (Condition.Pressure > Pressure.Calm && !(work.Kind.IsDug() && !work.Clears)) return;
            if (threat is { IsVisible: true } && (IsAtHand(threat) || Vector2.Distance(threat.Position, self.Position) < NoSpadeMetres || !self.Squad.Tactics.IsWorkCovered)) return;
            if (Vector2.Distance(self.Position, self.Squad.Tactics.WorkPlaceOf(self, work.Cell)) > self.Squad.Tactics.ReachOf(self, work.Cell)) return;
            Offer(ActionKind.Dig, 1, () => self.Action is DigAction running && running.Cell == work.Cell
                ? running
                : new DigAction(world, work.Cell, work.Kind, work.Clears), Rules.RoleBonus);
            return;
        }

        if (Condition.Pressure > Pressure.Calm || threat is { IsVisible: true }) return;
        // Nobody kneels over a spade of his own accord while the squad is shot at.
        if (self.Squad.IsUnderFire(SecondsWithoutSpade)) return;
        var rules = Balance.Default.Works;
        var cell = world.Map.CellOf(self.Position);
        if (self.Action is not DigAction && (self.Squad.Order is null || Freedom == Freedom.Tight
            || world.Tick - _restingSince < World.Ticks(rules.RestSeconds))) return;
        if (world.IsSheltered(self.Position) || !world.Works.IsOpen(cell, WorkKind.Foxhole) || world.Works.IsMeantForOther(self.Squad.Player, cell, WorkKind.Foxhole)) return;
        if (world.Cover.Protection(cell, Formations.Direction(self.OrderedFacing), Stance.Kneeling) >= 50) return;
        Offer(ActionKind.Dig, 1, () => self.Action as DigAction ?? new DigAction(world, cell, WorkKind.Foxhole));
    }

    private void ConsiderSelfAid()
    {
        if (Condition.IsBleeding)
        {
            Offer(ActionKind.SelfAid, 1, () => new SelfAidAction(isLight: false));
            return;
        }
        // A light wound waits until things have quietened down and nobody else has seen to it.
        if (Condition is not { Wound: Wound.Light, IsTended: false, Pressure: Pressure.Calm } || self.Rescuer is not null) return;
        if (Condition.SecondsSinceFire < SecondsBeforeBandage || self.Squad.IsInCombat) return;
        Offer(ActionKind.SelfAid, LightWoundUrgency, () => new SelfAidAction(isLight: true));
    }

    private void ConsiderFire()
    {
        if (self.Weapon.Rounds == 0) return;
        // Whoever has lost his nerve and is left alone does not pick a fight, but he defends himself against an enemy next to him.
        var isCowed = Condition.Spirit == Spirit.Broken && Condition.SecondsSinceFire > 5;
        var isUnderFire = self.Squad.IsUnderFire(10);
        var mayFire = FireRule != FireRule.Hold && (FireRule != FireRule.ReturnFire || isUnderFire);
        // An enemy a few steps away is fought in any case, except where fire is forbidden and he has not shot yet.
        var mayDefend = FireRule != FireRule.Hold || isUnderFire;

        var calm = Condition.Pressure switch { Pressure.Calm => 1f, Pressure.Pressed => 0.9f, _ => 0.4f };
        var contacts = FindTargets();
        // Under the roof of a dugout nobody fights anything but what comes in at the entrance.
        if (world.Works.IsDugout(self.Position)) contacts.RemoveAll(contact => Vector2.Distance(contact.Position, self.Position) > Balance.Default.Works.DugoutReach);
        // Whoever has taken aim fires first. Looking from one enemy to the next and back, no shot
        // would ever fall. Only an enemy a few steps away is reason enough to swing round.
        if (self.Action is FireAction { IsTakingAim: true } aiming && self.Knowledge.About(aiming.TargetId) is { } aimedAt
            && (mayFire || aiming.Kind == ActionKind.AimedFire) && !isCowed
            && !contacts.Exists(c => c != aimedAt && c.IsVisible && IsAtHand(c)))
        {
            var worth = aiming.Kind == ActionKind.AimedFire ? HitChance(aimedAt)
                : 1 - (world.Tick - aimedAt.Tick) * Simulation.TickSeconds / SuppressSeconds * 0.5f;
            // An enemy a few steps away counts as much while aiming as it did when he took aim.
            var isClose = aiming.Kind == ActionKind.AimedFire && IsAtHand(aimedAt);
            Offer(aiming.Kind, worth * calm * OwnProtection(aimedAt), () => aiming, FireBonus + (isClose ? Rules.CloseFightBonus : 0));
            return;
        }

        Func<SoldierAction>? aimed = null;
        foreach (var contact in contacts.Where(c => c.IsVisible))
        {
            var isAtHand = IsAtHand(contact);
            if (isCowed && Vector2.Distance(contact.Position, self.Position) > CorneredRange) continue;
            if (!mayFire && !(isAtHand && mayDefend)) continue;
            if (world.Combat.FiringHeight(self, contact.Position, contact.Lift + contact.Height - 0.12f, mustSee: true) is not { } height) continue;
            _inSight = contact;
            aimed = () => Fire(contact, height, ActionKind.AimedFire, isAtHand ? "Schießt auf nächste Entfernung" : "Schießt gezielt");
            Offer(ActionKind.AimedFire, HitChance(contact) * calm * OwnProtection(contact), aimed,
                FireBonus + (isAtHand ? Rules.CloseFightBonus : 0));
            break;
        }
        if (!mayFire || isCowed) return;

        // The last quarter of the ammunition is kept for enemies in plain view.
        var weapon = self.Weapon;
        var isLow = weapon.Share < 0.25f;
        // A marksman waits until he sees his man.
        if (FireRule == FireRule.OnSight || isLow || weapon.Type == WeaponType.Marksman) return;
        foreach (var contact in contacts.Where(c => !c.IsVisible && c.Uncertainty <= UncertainContactLimit))
        {
            var age = (world.Tick - contact.Tick) * Simulation.TickSeconds;
            if (age > SuppressSeconds || world.Combat.FiringHeight(self, contact.Position, contact.Lift + 1) is not { } height) continue;
            if (IsNearOwnMen(contact.Position)) continue;
            var worth = (1 - age / SuppressSeconds * 0.5f) * calm * OwnProtection(contact);
            // An enemy in plain view comes before one who is only suspected somewhere: the fire
            // that would have gone over there goes at the man he sees.
            if (aimed is not null) Offer(ActionKind.AimedFire, worth * Rules.Scores[ActionKind.SuppressiveFire] / Rules.Scores[ActionKind.AimedFire], aimed, FireBonus);
            else Offer(ActionKind.SuppressiveFire, worth, () => Fire(contact, height, ActionKind.SuppressiveFire, "Hält den Gegner nieder"), FireBonus);
            break;
        }
    }

    /// <summary>
    /// How much a contact is worth shooting at. The squad spreads its rifles over the enemies;
    /// the machine gun always takes the most dangerous one.
    /// </summary>
    /// <summary>The few enemies in range most worth a shot, the best first. Of equals the one with the lower number comes first.</summary>
    private List<Contact> FindTargets()
    {
        _targets.Clear();
        _worths.Clear();
        foreach (var contact in self.Knowledge.All)
        {
            if (contact.IsArmoured || Vector2.Distance(contact.Position, self.Position) >= self.Weapon.Values.Range) continue;
            var worth = Worth(contact);
            var at = _worths.Count;
            while (at > 0 && worth > _worths[at - 1]) at--;
            if (at == MostTargets) continue;
            if (_worths.Count == MostTargets)
            {
                _targets.RemoveAt(MostTargets - 1);
                _worths.RemoveAt(MostTargets - 1);
            }
            _targets.Insert(at, contact);
            _worths.Insert(at, worth);
        }
        return _targets;
    }

    private float Worth(Contact contact)
    {
        var worth = Urgency(contact, self.Position) * (contact.Height > UprightHeight ? 2 : 1)
            * (contact.IsVisible && IsAtHand(contact) ? 3 : 1);
        if (self.Action is FireAction mine && mine.TargetId == contact.EnemyId) return worth * 1.3f;
        if (IsGunner) return worth;
        var others = 0;
        foreach (var member in self.Squad.Members)
            if (member != self && member.Action is FireAction theirs && theirs.TargetId == contact.EnemyId) others++;
        return worth / (1 + 0.5f * others);
    }

    /// <param name="place">Where it is to hit.</param>
    /// <param name="within">The clearance, or none for the usual one of rifle fire.</param>
    /// <param name="storey">When it stays on one floor of a house, those on the other are in no danger.</param>
    private bool IsNearOwnMen(Vector2 place, float? within = null, int? storey = null)
    {
        var house = storey is null ? null : world.Map.HouseAt(place);
        var clearance = within ?? MathF.Min(OwnMenClearance, LeastOwnMenClearance + ClearancePerMetre * Vector2.Distance(place, self.Position));
        foreach (var other in world.Soldiers)
        {
            if (other == self || other.Squad.Player != self.Squad.Player || !other.Condition.IsAlive) continue;
            if (house is not null && other.Storey != storey && world.Map.HouseAt(other.Position) == house) continue;
            if (Vector2.Distance(other.Position, place) < clearance) return true;
        }
        return false;
    }

    private SoldierAction Fire(Contact contact, float height, ActionKind kind, string reason)
    {
        // The same enemy in the same way: he goes on and only rises as far as it takes now.
        // Starting afresh would mean aiming afresh.
        if (self.Action is not FireAction running || running.Kind != kind || running.Reason != reason || !running.IsAt(contact))
            return new FireAction(world, contact, height, kind, reason);
        running.FireFrom(height);
        return running;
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
        if (weapon.NextMagazine <= weapon.Rounds) return;
        var used = 1 - (float)weapon.Rounds / weapon.Values.Magazine;
        if (used < 0.3f) return;
        var protection = threat is null ? 1 : MathF.Max(0.4f, ProtectionAt(self.Position, threat) / 100f);
        // Neighbours do not reload at the same time, so that the fire never stops.
        var isNeighbourLoading = self.Squad.Fit.Any(m => m != self && m.Action?.Kind == ActionKind.Reload
            && Vector2.Distance(m.Position, self.Position) < 10);
        Offer(ActionKind.Reload, weapon.Rounds == 0 ? 1 : used * protection * (isNeighbourLoading ? 0.3f : 1), () =>
        {
            if (self.Squad.IsUnderFire(10)) world.Say(self, "Lade nach!");
            return new ReloadAction(weapon.Values.ReloadSeconds);
        });
    }

    private void ConsiderWatching(Contact? threat)
    {
        Offer(ActionKind.Guard, 1, () => self.Action is GuardAction { Kind: ActionKind.Guard } running
            ? running
            : new GuardAction(world, ActionKind.Guard, threat is null ? "Beobachtet die Umgebung" : "Beobachtet den Gegner"));
        if (Condition.Stamina < 50 && threat is not { IsVisible: true } && self.OrderedPlace is null)
            Offer(ActionKind.Rest, 1, () => self.Action is GuardAction { Kind: ActionKind.Rest } running
                ? running
                : new GuardAction(world, ActionKind.Rest, "Ruht sich aus"));
    }
}
