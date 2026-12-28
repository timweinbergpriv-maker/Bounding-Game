using System.Numerics;

namespace Bounding.Sim;

/// <summary>What a squad does as a whole.</summary>
public enum Drill : byte
{
    March,
    Bounding,
    Support,
    Flank,
    Assault,
    BreakAway,
    Regroup,
}

/// <summary>Leave of the leader to move: how far, along which way, and what to call it.</summary>
internal sealed record Advance(string Reason, float Limit = float.MaxValue, IReadOnlyList<Vector2>? Route = null);

/// <summary>
/// The head of the squad leader. He looks at what he knows, picks a drill and hands out roles;
/// how a man fulfils his role is decided by that man. He never reads the true enemy.
/// </summary>
internal sealed class Tactics(World world, Squad squad)
{
    private const float ContactSeconds = 15;
    private const float BoundMetres = 18;
    private const float ShortestTurnSeconds = 1;
    private const float LongestTurnSeconds = 7;
    private const float SecondsBetweenPlans = 8;
    private const float SecondsAfterFailedFlank = 60;
    private const float LongestFlankSeconds = 150;
    private const float LongestAssaultSeconds = 90;
    private const float RallySeconds = 15;
    private const float RegroupSeconds = 6;
    private const float MissionRadius = 30;
    private const float PartnerRange = 80;
    private const float FallBackMetres = 40;
    private const float SecondsOfSameHit = 15;
    private const float SecondsBetweenDistress = 45;
    private const int ThreatsPlannedFor = 4;
    private const float NearlyThereMetres = 12;
    private const int ThreatsToAimAt = 4;
    private const float AssaultFrontMetres = 40;
    private const int CoverBehindMetres = 30;

    private static readonly TacticsValues Rules = Balance.Default.Tactics;

    private readonly Casualties _casualties = new(world, squad);
    private readonly Front _front = new(world, squad);
    private readonly HashSet<int> _doneThisTurn = [];
    private List<Soldier> _movers = [];
    private List<List<Soldier>> _groups = [];
    private List<Vector2>? _route;
    private Squad? _supported;
    private Vector2 _objective;
    private int _turn;
    private int _turnStart;
    private int _drillStart;
    private int _goFrom;
    private int _nextPlan;
    private int _noFlankUntil;
    private int _sideTried;
    private bool _awaitsRoute;
    private float _longestDetour;
    private int _lastContact = -100000;
    private int _lastRally = -100000;
    private int _moversAtStart;
    private bool _hasGivenUp;
    private bool _hasConfirmed;
    private bool _isUrgent;
    private bool _isWithoutLeader;
    private bool _isUnderWay;
    private bool _isLowOnAmmunition;
    private bool _hasReportedSeveral;
    private int _lastWounded = -100000;
    private int _lastDistress = -100000;

    public Drill Drill { get; private set; }

    /// <summary>What the squad is about to do, for its player.</summary>
    public SquadPlan Plan
    {
        get
        {
            var isUnderWay = squad.Fit.Any(HasWayToGo);
            var (deed, aim) = Purpose;
            var hasGoal = squad.HasDestination && !_hasGivenUp && (isUnderWay || Drill != Drill.March);
            return new SquadPlan(isUnderWay ? [.. squad.Way ?? []] : [], deed, aim, hasGoal ? squad.OrderCentre : null,
                squad.OrderFacing, squad.Order?.Approach ?? Approach.Careful);
        }
    }

    /// <summary>The deed the squad as a whole is at, or else the most telling one of its men.</summary>
    private (Deed? Deed, Vector2? Aim) Purpose
    {
        get
        {
            if (Drill is Drill.Flank or Drill.Assault) return (Deed.Storm, _objective);
            if (Drill == Drill.BreakAway) return (Deed.BreakAway, null);
            var purposes = squad.Fit.Select(man => man.Duty?.Purpose).OfType<(Deed Deed, Vector2 Place)>().ToList();
            if (purposes.Count == 0) return (null, null);
            var (deed, place) = purposes.MinBy(purpose => purpose.Deed);
            return (deed, place);
        }
    }

    /// <summary>What the player should know, such as why the squad does not get on.</summary>
    public string? Report { get; private set; }

    /// <summary>True after the squad broke off what it was ordered to do, until it gets a new order.</summary>
    public bool HasGivenUp => _hasGivenUp;

    /// <summary>From this tick on the squad has a leader again.</summary>
    public int LeadsFrom { get; set; }

    private bool HasLeader => squad.Leader is not null && world.Tick >= LeadsFrom;
    private Freedom Freedom => squad.Order?.Freedom ?? Freedom.Normal;
    private float DrillSeconds => (world.Tick - _drillStart) * Simulation.TickSeconds;

    /// <summary>A new order of the player ends whatever the squad was up to.</summary>
    public void Reset()
    {
        Report = null;
        _hasGivenUp = false;
        _noFlankUntil = 0;
        _isUnderWay = false;
        Enter(Drill.March);
        foreach (var member in squad.Members) member.Duty = null;
    }

    /// <summary>Makes the leader think again at once, for example because a man went down.</summary>
    public void Reconsider() => _isUrgent = true;

    public void Update()
    {
        if (!HasLeader)
        {
            _isWithoutLeader = true;
            return;
        }
        if (_isWithoutLeader)
        {
            world.Say(squad.Leader!, "Ich übernehme den Trupp!");
            world.Report(squad, "Truppführer ausgefallen, übernehme.");
        }
        _isWithoutLeader = false;
        if (_groups.Count > 0) TakeTurns();
        if (!_isUrgent && (world.Tick + squad.Id * 3) % Simulation.TicksPerSecond != 0) return;
        _isUrgent = false;

        var leader = squad.Leader!;
        // Pinned down, a leader hardly gets to lead.
        var isSlow = leader.Condition.Pressure >= Pressure.Pinned && world.Tick / Simulation.TicksPerSecond % 3 != 0;
        if (leader.Condition.Pressure == Pressure.Paralysed || isSlow) return;

        var threats = Certain(leader);
        if (threats.Count > 0) _lastContact = world.Tick;
        ConfirmSupport();
        ReportState(threats);
        Rally(leader);
        _casualties.Care(threats, Freedom);
        TakeOverMachineGun(threats);
        Decide(threats);
    }

    /// <summary>May this man move towards his ordered place now, and how?</summary>
    public Advance? AdvanceOf(Soldier soldier)
    {
        switch (Drill)
        {
            case Drill.March:
                return new Advance(_front.IsTurning ? "Wendet die Front zum Gegner" : "Rückt vor");
            case Drill.Flank when HasLeader && world.Tick >= _goFrom && _movers.Contains(soldier):
                return new Advance("Umgeht den Gegner", Route: _route);
            case Drill.Bounding or Drill.Assault or Drill.BreakAway when HasLeader && _groups.Count > 0:
                if (_doneThisTurn.Contains(soldier.Id) || !_groups[_turn].Contains(soldier)) return null;
                return new Advance(Drill switch
                {
                    Drill.Assault => "Stürmt",
                    Drill.BreakAway => "Zieht sich zurück",
                    _ => "Rennt ein Stück vor",
                }, BoundMetres);
            default:
                return null;
        }
    }

    /// <summary>Whoever stops has had his bound. The next one is up when the turn comes round.</summary>
    public void FinishBound(Soldier soldier) => _doneThisTurn.Add(soldier.Id);

    /// <summary>True for men whose task it is to fire while others move.</summary>
    public bool GivesCover(Soldier soldier) => Drill switch
    {
        Drill.Support => _supported is null || _hasConfirmed,
        Drill.Flank => !_movers.Contains(soldier),
        Drill.Bounding or Drill.Assault or Drill.BreakAway => AdvanceOf(soldier) is null,
        _ => false,
    };

    /// <summary>Gives up the order and falls back, one half covering the other. Without a reason the player wants it.</summary>
    public void BreakAway(string? reason = null)
    {
        var fit = squad.Fit.ToList();
        if (fit.Count == 0) return;
        Enter(Drill.BreakAway);
        Report = reason;
        _hasGivenUp = true;
        _groups = [.. fit.Select((man, index) => (man, index)).GroupBy(p => p.index % 2, p => p.man).Select(g => g.ToList())];

        var threats = Certain(squad.Leader);
        var enemy = Nearest(threats);
        var goal = FallBackPlace(threats);
        var facing = enemy is null ? squad.OrderFacing : Formations.Facing(enemy.Position - goal);
        squad.Assign(fit, goal, facing, Formation.Line);
        if (enemy is not null && Freedom != Freedom.Tight) _casualties.LaySmoke(squad.Centre, enemy.Position);
        if (squad.Leader is { } leader) world.Say(leader, "Zurück, sprungweise!");
        world.Report(squad, "Weichen aus.");
    }

    /// <summary>Storms a place by order of the player and stays there.</summary>
    public void Storm(Vector2 objective)
    {
        var fit = squad.Fit.ToList();
        if (fit.Count == 0) return;
        Reset();
        squad.Head(objective, Formations.Facing(objective - squad.Centre + new Vector2(0.01f, 0)));
        BeginAssault(fit, objective);
    }

    /// <summary>Everyone who can fires at a place named by the player.</summary>
    public void Suppress(Vector2 target)
    {
        var shooters = squad.Fit.Where(m => m.Weapon.Rounds + m.Weapon.SpareMagazines > 0
            && world.Combat.FiringHeight(m, target, 1) is not null).ToList();
        foreach (var man in shooters)
        {
            man.Duty = new SuppressDuty(world, man, target);
            man.Reconsider();
        }
        if (shooters.Count == 0) world.Report(squad, "Kein Schussfeld. Brauchen neue Stellung.");
        else world.Acknowledge(squad, "Verstanden.");
    }

    /// <summary>Ends fire that was ordered on a place, for example because own men are about to get there.</summary>
    public void CeaseFire()
    {
        foreach (var man in squad.Members)
        {
            if (man.Duty is not SuppressDuty) continue;
            man.Duty = null;
            man.Reconsider();
        }
    }

    public void LaySmoke(Vector2 target)
    {
        if (_casualties.LaySmoke(target, target, isDirect: true)) world.Acknowledge(squad, "Verstanden.");
        else world.Report(squad, squad.Fit.Any(m => m.SmokeGrenades > 0) ? "Rauch nicht möglich, zu weit." : "Kein Rauch mehr.");
    }

    public void Recover()
    {
        if (squad.Leader is not { } leader) return;
        var threats = Certain(leader);
        if (_casualties.Care(threats, Freedom, isDirect: true)) world.Acknowledge(squad, "Verstanden.");
        else world.Report(squad, "Niemand zu bergen.");
    }

    /// <summary>One man at a time is reported by himself, but after the second it is simply several.</summary>
    public void ReportWounded()
    {
        var isAnother = world.Tick - _lastWounded < World.Ticks(SecondsOfSameHit);
        if (!isAnother) world.Report(squad, "Ein Mann verwundet.");
        else if (!_hasReportedSeveral) world.Report(squad, "Mehrere Verwundete.");
        _hasReportedSeveral = isAnother;
        _lastWounded = world.Tick;
    }

    /// <summary>What the leader tells about the state of his squad without being asked.</summary>
    private void ReportState(List<Contact> threats)
    {
        var fit = squad.Fit.ToList();
        var isPinned = fit.Count(m => m.Condition.Pressure >= Pressure.Pinned) * 2 >= fit.Count;
        if ((isPinned || (threats.Count == 0 && squad.IsUnderFire(2)))
            && world.Tick - _lastDistress > World.Ticks(SecondsBetweenDistress))
        {
            _lastDistress = world.Tick;
            world.Report(squad, isPinned ? "Liegen fest." : "Stehen unter Feuer.");
        }

        var isLow = fit.Sum(m => m.Weapon.SpareMagazines) < fit.Count;
        if (isLow && !_isLowOnAmmunition) world.Report(squad, "Munition knapp.");
        _isLowOnAmmunition = isLow;

        if (Drill != Drill.March || !squad.HasDestination || _hasGivenUp) return;
        var isUnderWay = fit.Any(HasWayToGo);
        if (_isUnderWay && !isUnderWay)
            world.Report(squad, threats.Count > 0 || squad.IsInCombat ? "Stellung erreicht." : "Stellung erreicht. Kein Feind in Sicht.");
        _isUnderWay = isUnderWay;
    }

    /// <summary>The enemies the leader knows well enough to plan against.</summary>
    private List<Contact> Certain(Soldier? leader) => leader is null ? [] : [.. leader.Knowledge.Contacts
        .Where(c => c.Uncertainty <= Rules.CertainContact && Vector2.Distance(c.Position, squad.Centre) < Rules.ContactRange)];

    private Contact? Nearest(List<Contact> threats) => threats.MinBy(c => Vector2.Distance(c.Position, squad.Centre));

    private void Enter(Drill drill)
    {
        Drill = drill;
        _drillStart = _turnStart = world.Tick;
        _turn = 0;
        _doneThisTurn.Clear();
        _movers = [];
        _groups = [];
        _route = null;
        _supported = null;
        _hasConfirmed = false;
    }

    private void Decide(List<Contact> threats)
    {
        var fit = squad.Fit.ToList();
        var hasContact = world.Tick - _lastContact < World.Ticks(ContactSeconds) || squad.IsUnderFire(ContactSeconds);

        switch (Drill)
        {
            case Drill.BreakAway:
                if (!fit.Any(HasWayToGo) || DrillSeconds > LongestAssaultSeconds) Enter(Drill.Regroup);
                return;
            case Drill.Regroup:
                if (DrillSeconds < RegroupSeconds) return;
                ShareAmmunition(fit);
                squad.ForgetFight();
                Resume();
                var next = fit.Any(HasWayToGo) ? "Rücken vor." : "Halten Stellung.";
                world.Report(squad, hasContact ? next : "Kein Feind in Sicht. " + next);
                return;
            case Drill.Support when _supported is { } supported:
                if (supported.Leader is null || supported.Tactics.Drill is not (Drill.Flank or Drill.Assault)) Resume();
                return;
        }

        if (!_hasGivenUp && WantsToBreakAway(fit, threats, hasContact))
        {
            BreakAway("Zieht sich zurück, der Druck ist zu groß");
            return;
        }

        switch (Drill)
        {
            case Drill.Flank:
                ContinueFlank(threats);
                return;
            case Drill.Assault:
                ContinueAssault(hasContact);
                return;
        }

        if (!hasContact)
        {
            if (Drill != Drill.March) Enter(Drill.Regroup);
            return;
        }
        // Holding a place, the squad turns to an enemy at its side. That is no attack to plan.
        var isHolding = Drill is Drill.March or Drill.Bounding or Drill.Support && _supported is null && fit.TrueForAll(IsNearlyThere);
        if (isHolding && _front.Turn(threats, Freedom)) Enter(Drill.March);
        var isOnTheWay = squad.HasDestination && !_hasGivenUp && !_front.IsTurning && fit.Any(HasWayToGo);
        // Ordered to hurry, the squad runs on as long as nobody shoots at it. Under fire it fights
        // its way forward like any other, unless it was told to do exactly as ordered.
        var runsOn = squad.Order?.Approach == Approach.Fast && (Freedom == Freedom.Tight || !squad.IsUnderFire(ContactSeconds));
        if (isOnTheWay && !runsOn) PlanAttack(fit, threats);
        else if (Drill != Drill.March) Enter(Drill.March);
        if (!isOnTheWay && !_hasGivenUp) Report = null;
    }

    private bool WantsToBreakAway(List<Soldier> fit, List<Contact> threats, bool hasContact)
    {
        if (!hasContact || fit.Count == 0 || squad.Members.Count < 2) return false;
        var broken = fit.Count(m => m.Condition.Spirit == Spirit.Broken);
        var isShaken = Freedom == Freedom.Tight ? broken == fit.Count
            : broken * 2 > fit.Count || fit.Average(m => m.Condition.Morale) < Rules.BreakAwayMorale;
        if (!isShaken) return false;
        // Behind good cover nobody gets up to run across the open.
        return Nearest(threats) is not { } enemy || fit.Count(m => IsCovered(m.Position, enemy.Position)) * 2 < fit.Count;
    }

    private bool IsCovered(Vector2 place, Vector2 enemy) =>
        world.Cover.Protection(world.Map.CellOf(place), enemy - place, Stance.Kneeling) >= 50;

    private void PlanAttack(List<Soldier> fit, List<Contact> threats)
    {
        if (threats.Count == 0)
        {
            // Fire from somewhere: nobody walks on before the enemy is found.
            if (squad.IsUnderFire(5)) Hold("Unter Beschuss, Gegner nicht zu sehen");
            return;
        }

        var mayChoose = Freedom != Freedom.Tight;
        var friends = Partners().ToList();
        var enemy = threats.Sum(c => (c.Kind == ContactKind.MachineGun ? 4 : 1) * (IsInCover(c) ? 2 : 1));
        var own = Strength(fit) + friends.Sum(friend => Strength(friend.Fit));

        // A covered way round is worth taking unless the enemy is hardly worth the detour.
        if (mayChoose && enemy * 4 > own && (world.Tick >= _nextPlan || _awaitsRoute))
        {
            _nextPlan = world.Tick + World.Ticks(SecondsBetweenPlans);
            if (TryFlank(fit, friends, threats)) return;
        }

        if (!mayChoose || enemy <= own || HasFireSuperiority(friends))
        {
            if (Drill != Drill.Bounding)
            {
                Enter(Drill.Bounding);
                _groups = Pairs(fit);
            }
            Report = null;
            return;
        }

        // Out of sight of the enemy there is nothing to hold for: the squad closes up until it can fire.
        if (!squad.IsUnderFire(5) && !CanEngage(fit, threats))
        {
            if (Drill != Drill.Bounding)
            {
                Enter(Drill.Bounding);
                _groups = Pairs(fit);
            }
            Report = null;
            return;
        }

        Hold(threats.Any(c => c.Kind == ContactKind.MachineGun)
            ? "Kommt nicht weiter, ein MG sperrt den Weg"
            : "Kommt nicht weiter, Gegner zu stark");
        var down = squad.Members.Count(m => !m.Condition.IsConscious);
        var isHopeless = Freedom == Freedom.Free ? DrillSeconds > Rules.StalledSeconds / 2
            : DrillSeconds > Rules.StalledSeconds && down * 4 >= squad.Members.Count;
        if (isHopeless) BreakAway("Zieht sich zurück, kein Weg mit Deckung");
    }


    /// <summary>True when at least half of the men could fire at an enemy from where they are.</summary>
    private bool CanEngage(List<Soldier> fit, List<Contact> threats)
    {
        var nearest = threats.OrderBy(c => Vector2.DistanceSquared(c.Position, squad.Centre)).Take(ThreatsToAimAt).ToList();
        var able = fit.Count(man => nearest.Exists(c =>
            Vector2.Distance(c.Position, man.Position) < man.Weapon.Values.Range
            && world.Combat.FiringHeight(man, c.Position, 1) is not null));
        return able * 2 >= fit.Count;
    }

    private void Hold(string report)
    {
        if (Drill != Drill.Support) Enter(Drill.Support);
        Report = report;
    }

    private static int Strength(IEnumerable<Soldier> men) => men
        .Where(m => m.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken })
        .Sum(m => m.Weapon.Type == WeaponType.MachineGun ? 4 : 1);

    private bool IsInCover(Contact contact) => IsCovered(contact.Position, squad.Centre);

    /// <summary>
    /// The enemy's fire has slackened while the own side keeps firing. Whoever has it and
    /// advances keeps going a little longer than it takes to get started.
    /// </summary>
    private bool HasFireSuperiority(List<Squad> friends)
    {
        var shooters = squad.Members.Concat(friends.SelectMany(friend => friend.Members))
            .Count(m => m.Condition.IsConscious && world.Tick - m.LastShotTick < World.Ticks(5));
        var share = Drill == Drill.Bounding ? 2 / 3f : 1 / 3f;
        return shooters >= 2 && squad.IncomingLately <= squad.IncomingPeak * share;
    }

    /// <summary>Squads close by with the same destination or the same mission. They talk over the radio.</summary>
    private IEnumerable<Squad> Partners() => world.Squads.Where(other =>
        other != squad && other.Player == squad.Player && other.Type != SquadType.Medic
        && other.Leader is not null && other.Order is not null
        && ((squad.Mission is not null && other.Mission == squad.Mission)
            || (squad.Order is { } own && Vector2.Distance(other.Order.Target, own.Target) < MissionRadius))
        && Vector2.Distance(other.Centre, squad.Centre) < PartnerRange);

    private bool CanSupport => HasLeader && !_hasGivenUp && Drill is Drill.March or Drill.Bounding or Drill.Support && _supported is null;

    private bool TryFlank(List<Soldier> fit, List<Squad> friends, List<Contact> threats)
    {
        if (world.Tick < _noFlankUntil || squad.Type == SquadType.Medic) return false;
        // The machine gun is the base of fire, and one squad on its way round is enough.
        if (fit.Any(m => m.Weapon.Type == WeaponType.MachineGun)) return false;
        if (friends.Any(friend => friend.Tactics.Drill is Drill.Flank or Drill.Assault)) return false;

        var helpers = friends.Where(friend => friend.Tactics.CanSupport).ToList();
        var able = fit.Where(m => m.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken }).ToList();
        // With help the whole squad goes, alone one fireteam stays behind to fire.
        var movers = helpers.Count > 0 ? able : able.Where(m => m.Fireteam > 0).ToList();
        if (movers.Count < 2 || (helpers.Count == 0 && fit.Count - movers.Count < 2)) return false;

        var target = Mind.MostUrgent(threats, squad.Centre)!;
        // Round the flank and in among more enemies than men who go: that is no plan.
        var defenders = threats.Count(c => Vector2.Distance(c.Position, target.Position) < AssaultFrontMetres);
        if (defenders > movers.Count) return false;
        if (FindFlank(movers, target.Position, threats) is not { } route) return false;

        foreach (var helper in helpers) helper.Tactics.SupportFor(squad);
        Enter(Drill.Flank);
        Report = null;
        _route = route;
        _movers = movers;
        _moversAtStart = movers.Count;
        _objective = target.Position;
        // Wait for the others to answer on the radio before setting off.
        _goFrom = world.Tick + World.Ticks(helpers.Count > 0 ? Balance.Default.Perception.RadioSeconds : 1);
        squad.Assign(movers, route[^1], Formations.Facing(_objective - route[^1]), Formation.Line);
        squad.NoteWay([squad.Centre, .. route]);
        if (helpers.Count > 0) world.Report(squad, "Umgehen jetzt, erbitten Feuerschutz.");
        else world.Say(squad.Leader!, "Zweiter Halbtrupp umgeht!");
        return true;
    }

    /// <summary>Asked by another squad over the radio to keep the enemy down.</summary>
    private void SupportFor(Squad other)
    {
        Enter(Drill.Support);
        Report = null;
        _supported = other;
    }

    private void ConfirmSupport()
    {
        if (_supported is null || _hasConfirmed || DrillSeconds < Balance.Default.Perception.RadioSeconds) return;
        _hasConfirmed = true;
        world.ReportOnce(squad, "Feuerschutz steht.");
    }

    /// <summary>A way to a place beside the enemy that he can hardly see, or null.</summary>
    /// <remarks>
    /// Looking for the way takes a moment of thought, and only one leader does it at a time. The
    /// first call asks, a later one brings the answer.
    /// </remarks>
    private List<Vector2>? FindFlank(List<Soldier> movers, Vector2 objective, List<Contact> threats)
    {
        if (_awaitsRoute && !world.Detours.IsThinkingFor(squad)) _awaitsRoute = false;
        if (_awaitsRoute)
        {
            if (world.Detours.Take(squad) is not { } detour) return null;
            _awaitsRoute = false;
            return detour.Length <= _longestDetour && detour.Seen <= Rules.SeenMetres ? detour.Route : null;
        }

        var middle = movers.Aggregate(Vector2.Zero, (sum, m) => sum + m.Position) / movers.Count;
        var start = movers.MinBy(m => Vector2.Distance(m.Position, middle))!.Position;
        // The enemy at the objective and the one furthest from him stand for all of them.
        List<Vector2> spots = [objective];
        var other = threats.MaxBy(c => Vector2.Distance(c.Position, objective))!.Position;
        if (Vector2.Distance(other, objective) > 4) spots.Add(other);
        var longest = Vector2.Distance(start, objective) * Rules.DetourShare[Freedom] + 15;
        var back = Formations.Facing(squad.Centre - objective);

        // One side is thought through at a time, the more promising one first.
        var places = new[] { -1, 1 }
            .Select(side => (Side: side, Place: AssaultPosition(objective, back, side, spots)))
            .Where(p => p.Place is not null)
            .OrderBy(p => p.Side == _sideTried).ThenBy(p => p.Place!.Value.Rating).ToList();
        if (places.Count == 0) return null;
        _sideTried = places[0].Side;
        if (places.Count > 1) _nextPlan = world.Tick + World.Ticks(SecondsBetweenPlans / 2);

        // Ground in view of the enemy costs five times as much as hidden ground.
        _awaitsRoute = world.Detours.Begin(squad, start, places[0].Place!.Value.Place, spots, longest);
        _longestDetour = longest;
        // While another leader is thinking, ask again in a moment.
        if (!_awaitsRoute) _nextPlan = world.Tick + World.Ticks(1);
        return null;
    }

    /// <summary>The best hidden place to the given side of the enemy to storm from.</summary>
    private (Vector2 Place, float Rating)? AssaultPosition(Vector2 objective, float back, int side, List<Vector2> spots)
    {
        Vector2? best = null;
        var least = float.MaxValue;
        foreach (var degrees in (ReadOnlySpan<int>)[60, 80, 100])
        {
            foreach (var distance in (ReadOnlySpan<int>)[20, 28, 36])
            {
                var place = objective + Formations.Direction(back + side * float.DegreesToRadians(degrees)) * distance;
                if (place.X < 2 || place.Y < 2 || place.X > world.Map.Width - 2 || place.Y > world.Map.Depth - 2) continue;
                if (!world.Places.CanStandAt((int)place.X, (int)place.Y) || spots.Any(spot => Vector2.Distance(spot, place) < 15)) continue;
                var rating = world.Exposure.At(place, spots) * 100 + distance;
                if (rating >= least) continue;
                (best, least) = (place, rating);
            }
        }
        return best is null ? null : (best.Value, least);
    }

    private void ContinueFlank(List<Contact> threats)
    {
        var able = _movers.Where(IsAble).ToList();
        var arrived = able.Count(m => m.OrderedPlace is null || Vector2.Distance(m.Position, _route![^1]) < 10);
        if (able.Count == 0 || LostTooMany() || (DrillSeconds > LongestFlankSeconds && arrived == 0))
        {
            CallOff();
            return;
        }
        if (arrived * 3 < able.Count * 2 && DrillSeconds < LongestFlankSeconds) return;

        // Storm where the enemy is believed to be by now.
        var enemy = threats.MinBy(c => Vector2.Distance(c.Position, _objective));
        BeginAssault(able, enemy is not null && Vector2.Distance(enemy.Position, _objective) < 25 ? enemy.Position : _objective);
    }

    private void ContinueAssault(bool hasContact)
    {
        if (LostTooMany())
        {
            CallOff();
            return;
        }
        var isOver = !_movers.Any(HasWayToGo) || (DrillSeconds > 10 && !hasContact);
        if (isOver || DrillSeconds > LongestAssaultSeconds) Enter(Drill.Regroup);
    }

    private void CallOff()
    {
        _noFlankUntil = world.Tick + World.Ticks(SecondsAfterFailedFlank);
        world.Say(squad.Leader!, "Abbrechen, zurück!");
        world.Report(squad, "Angriff abgebrochen.");
        Resume();
    }

    private void BeginAssault(List<Soldier> movers, Vector2 objective)
    {
        Enter(Drill.Assault);
        _movers = movers;
        _moversAtStart = movers.Count;
        _objective = objective;
        _groups = Pairs(movers);
        var middle = movers.Aggregate(Vector2.Zero, (sum, m) => sum + m.Position) / movers.Count;
        squad.Assign(movers, objective, Formations.Facing(objective - middle + new Vector2(0.01f, 0)), Formation.Line);
        if (squad.Leader is { } leader) world.Say(leader, "Sturm!");
        world.Report(squad, "Stürmen jetzt.");
    }

    private bool LostTooMany() => _movers.Count(m => !IsAble(m)) * 3 > _moversAtStart;

    /// <summary>Takes up the order of the player again, from wherever the men are now.</summary>
    private void Resume()
    {
        Enter(Drill.March);
        if (_hasGivenUp || !squad.HasDestination) return;
        Report = null;
        squad.Assign([.. squad.Fit], squad.OrderCentre, squad.OrderFacing, squad.Formation);
    }

    /// <summary>
    /// Where to fall back to: the nearest place out of the enemy's sight that is not closer to him,
    /// else where the squad came from, else simply away.
    /// </summary>
    private Vector2 FallBackPlace(List<Contact> threats)
    {
        var centre = squad.Centre;
        var isFarFromStart = Vector2.Distance(centre, squad.Start) > FallBackMetres / 2;
        if (Nearest(threats) is not { } enemy) return isFarFromStart ? squad.Start : centre;

        var map = world.Map;
        var spots = threats.OrderBy(c => Vector2.DistanceSquared(c.Position, centre))
            .Take(ThreatsPlannedFor).Select(c => c.Position).ToList();
        var here = map.CellOf((squad.Leader ?? squad.Fit.First()).Position);
        var gap = Vector2.Distance(centre, enemy.Position);
        var cover = CoverBehind(centre, enemy.Position, here);
        for (var radius = 10; radius <= 50; radius += 8)
        {
            // A wall close behind beats a hollow far across the open.
            if (cover is { } wall && Vector2.Distance(wall, centre) <= radius) return wall;
            Vector2? best = null;
            for (var step = 0; step < 16; step++)
            {
                var place = centre + Formations.Direction(step * MathF.Tau / 16) * radius;
                if (!map.Contains((int)place.X, (int)place.Y) || !world.Places.CanStandAt((int)place.X, (int)place.Y)) continue;
                var distance = Vector2.Distance(place, enemy.Position);
                if (distance < gap - 5 || !map.AreOnOneSide(here, map.CellOf(place)) || world.Exposure.At(place, spots) >= 0.2f) continue;
                if (best is null || distance > Vector2.Distance(best.Value, enemy.Position)) best = place;
            }
            if (best is not null) return best.Value;
        }

        if (cover is not null) return cover.Value;
        if (isFarFromStart && Vector2.Distance(squad.Start, enemy.Position) > gap + 10) return squad.Start;
        var away = Vector2.Normalize(centre - enemy.Position + new Vector2(0.01f, 0));
        return Vector2.Clamp(centre + away * FallBackMetres, Vector2.One, new Vector2(map.Width - 1, map.Depth - 1));
    }

    /// <summary>The nearest place further from the enemy than the squad that has something solid in front of it, or null.</summary>
    private Vector2? CoverBehind(Vector2 centre, Vector2 enemy, int here)
    {
        var map = world.Map;
        var gap = Vector2.Distance(centre, enemy);
        Vector2? choice = null;
        var least = float.MaxValue;
        for (var z = (int)centre.Y - CoverBehindMetres; z <= (int)centre.Y + CoverBehindMetres; z++)
        {
            for (var x = (int)centre.X - CoverBehindMetres; x <= (int)centre.X + CoverBehindMetres; x++)
            {
                if (!map.Contains(x, z) || !world.Places.CanStandAt(x, z)) continue;
                var place = map.Centre(map.Index(x, z));
                var distance = Vector2.Distance(place, centre);
                if (distance >= least || distance < 3 || Vector2.Distance(place, enemy) < gap + 3) continue;
                if (!IsCovered(place, enemy) || !map.AreOnOneSide(here, map.CellOf(place))) continue;
                (choice, least) = (place, distance);
            }
        }
        return choice;
    }

    /// <summary>Never more than two men are up at the same time.</summary>
    private static List<List<Soldier>> Pairs(List<Soldier> men) =>
        [.. men.OrderBy(m => m.Fireteam).ThenBy(m => m.Id).Chunk(2).Select(pair => pair.ToList())];

    private void TakeTurns()
    {
        var seconds = (world.Tick - _turnStart) * Simulation.TickSeconds;
        if (seconds < ShortestTurnSeconds) return;
        var isOver = _groups[_turn].All(m => _doneThisTurn.Contains(m.Id) || !CanBound(m));
        if (!isOver && seconds < LongestTurnSeconds) return;

        // The turn goes to the next men who can get up at all. If nobody can, everyone stays down.
        _turnStart = world.Tick;
        for (var i = 1; i <= _groups.Count; i++)
        {
            var next = (_turn + i) % _groups.Count;
            if (_groups[next].Find(CanBound) is not { } first) continue;
            _turn = next;
            _doneThisTurn.Clear();
            world.Say(first, "Sprung!");
            foreach (var man in _groups[next]) man.Reconsider();
            return;
        }
    }

    /// <summary>Whoever is badly wounded stays where he is and is not waited for.</summary>
    private static bool IsAble(Soldier man) => man.Condition.Wound < Wound.Severe;

    /// <summary>At his place or a few steps from it: the squad no longer advances, it holds.</summary>
    private static bool IsNearlyThere(Soldier man) =>
        !IsAble(man) || man.OrderedPlace is not { } place || Vector2.Distance(man.Position, place) < NearlyThereMetres;

    private static bool HasWayToGo(Soldier man) => IsAble(man) && man.OrderedPlace is not null;
    private static bool CanBound(Soldier man) => HasWayToGo(man) && man.Condition.Pressure < Pressure.Pinned;

    /// <summary>The leader steadies men who waver, if they can hear him.</summary>
    private void Rally(Soldier leader)
    {
        if (leader.Condition.Pressure >= Pressure.Pinned || world.Tick - _lastRally < World.Ticks(RallySeconds)) return;
        var shaken = squad.Fit.Where(m => m != leader && m.Condition.Spirit != Spirit.Steady
            && Vector2.Distance(m.Position, leader.Position) < Balance.Default.Perception.CallRangeInCombat).ToList();
        if (shaken.Count == 0) return;
        _lastRally = world.Tick;
        world.Say(leader, "Reißt euch zusammen!");
        foreach (var man in shaken) man.Condition.ChangeMorale(Balance.Default.Morale.Rallied);
    }

    private void TakeOverMachineGun(List<Contact> threats)
    {
        if (squad.Members.Any(m => m.Duty?.Kind == ActionKind.TakeWeapon)) return;
        var fallen = squad.Members.FirstOrDefault(m => !m.Condition.IsConscious && m.Weapon.Type == WeaponType.MachineGun);
        if (fallen is null) return;
        var heir = squad.Fit
            .Where(m => m.Duty is null && m.Weapon.Type != WeaponType.MachineGun && m.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken })
            .MinBy(m => Vector2.Distance(m.Position, fallen.Position));
        if (heir is null) return;
        // Across open ground under the eyes of the enemy the gun stays where it is.
        var distance = Vector2.Distance(heir.Position, fallen.Position);
        if (distance > 40 || (distance > 6 && world.IsSeenByAny(fallen.Position, threats))) return;
        heir.Duty = new TakeWeaponDuty(world, fallen);
        world.Say(heir, "Übernehme das MG!");
    }

    private static void ShareAmmunition(List<Soldier> fit)
    {
        foreach (var sameWeapon in fit.GroupBy(m => m.Weapon.Type))
        {
            var men = sameWeapon.ToList();
            var magazines = men.Sum(m => m.Weapon.SpareMagazines);
            for (var i = 0; i < men.Count; i++)
                men[i].Weapon.SpareMagazines = magazines / men.Count + (i < magazines % men.Count ? 1 : 0);
        }
    }
}
