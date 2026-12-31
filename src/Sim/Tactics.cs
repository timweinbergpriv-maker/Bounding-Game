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
    Clear,
    Build,

    /// <summary>Under the roofs of a dugout until the shelling is over.</summary>
    Shelter,
}

/// <summary>Leave of the leader to move: how far, along which way, and what to call it.</summary>
/// <remarks>Exact means the very place: cover on the way there does not do instead.</remarks>
/// <param name="Pace">How he goes, where the drill and not the order of the player says so.</param>
internal sealed record Advance(string Reason, float Limit = float.MaxValue, IReadOnlyList<Vector2>? Route = null, bool IsExact = false, Approach? Pace = null);

/// <summary>An enemy in the way of a squad: where he was and how much he counts, a machine gun and cover for more.</summary>
internal readonly record struct Barrier(int EnemyId, Vector2 Place, float Weight);

/// <summary>
/// The head of the squad leader. He looks at what he knows, picks a drill and hands out roles;
/// how a man fulfils his role is decided by that man. He never reads the true enemy.
/// </summary>
internal sealed partial class Tactics(World world, Squad squad)
{
    private const float ContactSeconds = 15;
    /// <summary>So long after the last shot at the squad half of it still covers the work of the others.</summary>
    private const float CoverWorkSeconds = 15;

    /// <summary>After so much quiet a squad that a fight drove from its work goes back to it.</summary>
    private const float ResumeWorkSeconds = 20;

    /// <summary>So long nobody of the squad has had bullets close around him: the enemy is still there, but the squad has the upper hand.</summary>
    private const float UpperHandSeconds = 12;
    /// <summary>How near to his piece of work a man has to stand to work on it, in metres.</summary>
    internal const float WorkReach = 0.8f;
    private const float WorkReachBeside = 2;
    private const float BehindObstacle = 6;
    private const float ComesFromAfar = 5;
    private const float BoundMetres = 18;
    private const float ShortestTurnSeconds = 1;
    private const float LongestTurnSeconds = 7;
    private const float SecondsBetweenPlans = 8;
    private const float SecondsAfterFailedFlank = 60;
    private const float LongestFlankSeconds = 150;
    private const float LongestAssaultSeconds = 90;
    private const float RallySeconds = 15;
    private const float RegroupSeconds = 6;

    /// <summary>So long a squad that was thrown back stays down before it tries again, for each time it was thrown back.</summary>
    private const float SecondsAfterSetback = 40;
    private const int LongestSetbackWait = 3;

    /// <summary>So far above the morale at which it fell back a squad has to be before it goes on.</summary>
    private const float SteadierBy = 10;
    private const float QuietBeforeGoingOn = 10;

    /// <summary>Thrown back this often, a squad no longer tries on its own.</summary>
    private const int MostSetbacksAlone = 3;

    /// <summary>An enemy last known this close to where own men stand now is taken for gone.</summary>
    private const float TakenMetres = 12;

    /// <summary>So long without a shot at it, a squad that was beaten off again and again tries once more on its own.</summary>
    private const float SpentSeconds = 180;

    /// <summary>The way leads towards an enemy when it brings the squad this much nearer to him than it is now.</summary>
    private const float NearerShare = 0.75f;
    /// <summary>So far beside the straight way to where it was sent a squad goes after an enemy on its own.</summary>
    private const float StrayMetres = 60;

    /// <summary>An enemy this much further to walk to than the ordered place lies behind it. The place comes first.</summary>
    private const float BeyondMetres = 30;

    /// <summary>So much further than the straight way a squad walks to go round an enemy and on to where it was sent.</summary>
    private const float ExtraMetres = 80;

    /// <summary>A way round to the ordered place may be this much longer than its share of the straight way.</summary>
    private const float BypassSlack = 40;
    private const float SecondsBetweenBypasses = 20;
    private const float MissionRadius = 30;
    private const float PartnerRange = 80;
    private const float FallBackMetres = 40;
    private const int SmallestSquadToSpare = 4;
    private const float SecondsInUnseenFire = 8;
    private const float SecondsOfSameHit = 15;
    private const float SecondsBetweenDistress = 45;
    private const int ThreatsPlannedFor = 4;
    private const float ClearFromMetres = 30;
    private const float NearlyThereMetres = 12;
    private const int ThreatsToAimAt = 4;
    private const int MostEnemyGroups = 6;
    private const float EnemyGroupMetres = 12;
    private const int CoverBehindMetres = 30;
    private const float RescueFromMetres = 12;

    private static readonly TacticsValues Rules = Balance.Default.Tactics;

    private readonly Casualties _casualties = new(world, squad);

    /// <summary>Where a man of the squad who fetches a wounded man on his own drags him to before he bandages him.</summary>
    internal Vector2 SafePlaceFor(Soldier victim, Soldier rescuer, List<Contact> threats) => _casualties.SafePlace(victim, rescuer, threats);
    private readonly Clearing _clearing = new(world, squad);
    private readonly Pursuit _pursuit = new(world, squad);

    /// <summary>The man the player wants fetched, until nobody can do more for him.</summary>
    private Soldier? _awaited;
    private Building? _taken;
    private int _noStairsUntil;
    private const float SureOfFloor = 3;
    private const float SecondsBetweenStairs = 25;
    private readonly Dictionary<int, int> _work = [];
    private List<int> _sites = [];
    private Vector2 _workMiddle;
    private WorkKind _workKind;

    /// <summary>True from the order to build something until it is finished or the player orders something else.</summary>
    private bool _hasWork;

    /// <summary>Men of the squad have left their windows for a place on the side of the house where the enemy is.</summary>
    private bool _hasShifted;

    /// <summary>True from a fight until everybody is back together.</summary>
    private bool _hasFought;

    /// <summary>So long after the last shot they go back to them.</summary>
    private const float BackToPostsSeconds = 20;

    internal void NoteShift() => _hasShifted = true;

    /// <summary>The tick at which a man last called the others out of a house under a tank's gun, or zero.</summary>
    private int _houseAlarm;

    private const float SecondsBetweenHouseAlarms = 30;

    /// <summary>The first man to leave a house a tank fires at tells the others and the player.</summary>
    internal void LeaveHouse(Soldier man)
    {
        if (_houseAlarm != 0 && world.Tick - _houseAlarm < World.Ticks(SecondsBetweenHouseAlarms)) return;
        _houseAlarm = world.Tick;
        world.Say(man, "Raus aus dem Haus!");
        world.Report(squad, "Stehen unter Feuer. Weichen aus.");
    }

    /// <summary>The men who keep the enemy busy while the others work on.</summary>
    private List<int> _coverers = [];

    /// <summary>How many could work when the shooting began: one fewer, and the fire is too much to work under.</summary>
    private int _ableAtWork;

    /// <summary>Since this tick nobody of the squad has had bullets close around him.</summary>
    private int _calmSince;

    /// <summary>True while the squad works on with an enemy about, because that one cannot get at it.</summary>
    private bool _hasUpperHand;
    private bool _clears;
    private float _workFacing;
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

    /// <summary>True from when the squad falls back on its own until it takes up its order again. The order stands meanwhile.</summary>
    private bool _isSetBack;

    /// <summary>True after the squad fell back out of the house it was sent to, until it is sent or goes there again.</summary>
    private bool _hasLeftHouse;
    private int _setBackAt;

    /// <summary>True while the squad storms because the player told it to. That is one deed, not a place to get to.</summary>
    private bool _isToldToStorm;

    /// <summary>True from when a storm the player ordered was beaten off until his next order.</summary>
    public bool HasFailedToStorm { get; private set; }

    /// <summary>How often the squad fell back on its own since it got its order.</summary>
    private int _setbacks;

    /// <summary>The enemy who last threw the squad back, as its leader knew him then.</summary>
    private List<Barrier> _barrier = [];

    /// <summary>The way to the ordered place that leads round whoever threw the squad back, while it takes it.</summary>
    private List<Vector2>? _bypass;
    private bool _awaitsBypass;
    private int _nextBypass;
    private bool _isSteady;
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
            var hasGoal = squad.HasDestination && !_hasGivenUp && (isUnderWay || Drill != Drill.March || _isSetBack);
            return new SquadPlan(isUnderWay ? [.. squad.Way ?? []] : [], deed, aim, hasGoal ? squad.OrderCentre : null,
                squad.OrderFacing, squad.Order?.Approach ?? squad.Conduct.Approach);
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

    /// <summary>
    /// True while the squad is not at what it was ordered to do: for good after the player told it to
    /// fall back, and for a while after it fell back on its own.
    /// </summary>
    public bool HasGivenUp => _hasGivenUp || _isSetBack;

    /// <summary>The same, in the words of this class: the squad is not at its order now.</summary>
    private bool IsOffOrder => _hasGivenUp || _isSetBack;

    /// <summary>From this tick on the squad has a leader again.</summary>
    public int LeadsFrom { get; set; }

    private bool HasLeader => squad.Leader is not null && world.Tick >= LeadsFrom;
    private Freedom Freedom => squad.Order?.Freedom ?? squad.Conduct.Freedom;
    private float DrillSeconds => (world.Tick - _drillStart) * Simulation.TickSeconds;

    /// <summary>A new order of the player ends whatever the squad was up to.</summary>
    public void Reset()
    {
        Report = null;
        squad.Reasons.Forget();
        _hasGivenUp = false;
        _isSetBack = false;
        _hasLeftHouse = false;
        (_isToldToStorm, HasFailedToStorm) = (false, false);
        _setbacks = 0;
        _barrier = [];
        (_bypass, _awaitsBypass, _nextBypass) = (null, false, 0);
        _pursuit.End();
        _awaited = null;
        _taken = null;
        _noFlankUntil = 0;
        _isUnderWay = false;
        _helping = null;
        (_hasWork, _coverers, _ableAtWork, _hasUpperHand, _plan) = (false, [], 0, false, null);
        Enter(Drill.March);
        foreach (var member in squad.Members) member.Duty = null;
    }

    /// <summary>Tells the player why the order he just gave is not carried out. It stands until the next one.</summary>
    public void Explain(string reason) => Report = reason;

    /// <summary>Makes the leader think again at once, for example because a man went down.</summary>
    public void Reconsider() => _isUrgent = true;

    public void Update()
    {
        // A crew in its vehicle has nothing to lead: that is up to Vehicles.
        if (squad.Vehicle is not null || squad.Ride is not null) return;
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
        if (leader.Condition.Pressure == Pressure.Paralysed || isSlow)
        {
            PassOnWayBack(leader);
            return;
        }

        var threats = Certain(leader);
        if (threats.Count > 0) _lastContact = world.Tick;
        Liaise();
        ReportState(threats);
        Rally(leader);
        _casualties.Care(threats, Freedom);
        FetchAwaited(threats);
        TakeOverMachineGun(threats);
        TakeOverGear(threats);
        Decide(threats);
        _pursuit.Update(isFree: _ambush is null && (Drill is Drill.March or Drill.Bounding || Drill == Drill.Support && _supported is null));
    }

    /// <summary>May this man move towards his ordered place now, and how?</summary>
    public Advance? AdvanceOf(Soldier soldier)
    {
        switch (Drill)
        {
            case Drill.March:
                if (_ambush is not null) return new Advance("Geht in Stellung gegen ein Panzerfahrzeug", IsExact: soldier.Gear is { Type: GearType.Launcher });
                if (_front.IsTurning) return new Advance("Wendet die Front zum Gegner");
                return OnBypass ? new Advance("Geht auf einem Umweg zum Ziel", Route: _bypass) : new Advance("Rückt vor");
            case Drill.Clear when HasLeader:
                return _clearing.AdvanceOf(soldier);
            case Drill.Build:
                return new Advance("Geht an die Arbeit", IsExact: true);
            case Drill.Shelter:
                return new Advance(soldier.Id == _lookout ? "Hält Ausschau" : "Läuft in den Unterstand", IsExact: true, Pace: Approach.Fast);
            case Drill.Flank when HasLeader && world.Tick >= _goFrom && _movers.Contains(soldier):
                return new Advance("Umgeht den Gegner", Route: _route);
            case Drill.Bounding or Drill.Assault or Drill.BreakAway when HasLeader && _groups.Count > 0:
                if (Drill == Drill.BreakAway && world.Tick < _goFrom) return null;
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

    /// <summary>
    /// Fire that holds a man down does not hold him where he is: nobody gets up for a bound under
    /// it, but to a place that is no nearer to the enemy he crawls, whoever's turn it is.
    /// </summary>
    public Advance? CrawlOf(Soldier soldier) => Drill switch
    {
        Drill.BreakAway => world.Tick < _goFrom ? null : new Advance("Kriecht zurück"),
        Drill.March or Drill.Bounding => new Advance("Kriecht aus dem Feuer"),
        Drill.Support when _supported is null => new Advance("Kriecht aus dem Feuer"),
        _ => null,
    };

    /// <summary>Whoever stops has had his bound. The next one is up when the turn comes round.</summary>
    public void FinishBound(Soldier soldier) => _doneThisTurn.Add(soldier.Id);

    /// <summary>True for men whose task it is to fire while others move.</summary>
    public bool GivesCover(Soldier soldier) => Drill switch
    {
        Drill.Support => _supported is null || _hasConfirmed,
        Drill.Flank or Drill.Clear => !_movers.Contains(soldier),
        Drill.Bounding or Drill.Assault or Drill.BreakAway => AdvanceOf(soldier) is null,
        _ => false,
    };

    /// <summary>
    /// Falls back, one half covering the other. Without a reason the player wants it, and the squad
    /// gives up its order. With one the leader decided it: the order stands, and the squad takes it
    /// up again when it has pulled itself together.
    /// </summary>
    public void BreakAway(string? reason = null)
    {
        var fit = squad.Fit.ToList();
        if (fit.Count == 0) return;
        // Beaten off in the close fight, the squad does not go in a second time on its own.
        var wasStorming = Drill is Drill.Assault or Drill.Clear;
        Enter(Drill.BreakAway);
        Report = reason;
        // Nobody sits down to fly a drone while the others wait for him to run.
        foreach (var pilot in fit.Where(man => man.Duty is FlyDroneDuty)) pilot.Duty = null;
        // Without a place to go to there is nothing to take up again. A storm the player ordered
        // is over when it fails: whether to try again is his to decide.
        _isSetBack = reason is not null && squad.HasDestination && !_isToldToStorm;
        _hasGivenUp = !_isSetBack;
        HasFailedToStorm = reason is not null && _isToldToStorm;
        if (!_isSetBack) _pursuit.End();
        else (_setbacks, _setBackAt) = (wasStorming ? MostSetbacksAlone : _setbacks + 1, world.Tick);
        if (_isSetBack && squad.Leader is { } head && head.Knowledge.Contacts.Count > 0)
        {
            // Whoever barred the way before and is out of mind by now has not gone for that.
            var known = head.Knowledge.Contacts.Select(c => new Barrier(c.EnemyId, c.Position, c.Danger * (IsInCover(c) ? 2 : 1))).ToList();
            _barrier = [.. known, .. _barrier.Where(old => !known.Exists(enemy => enemy.EnemyId == old.EnemyId))];
        }
        _bypass = null;
        _awaited = null;
        _groups = [.. fit.Select((man, index) => (man, index)).GroupBy(p => p.index % 2, p => p.man).Select(g => g.ToList())];

        var threats = Certain(squad.Leader);
        // Nobody stays behind to cover the others against an enemy none of them has found: all go at once.
        if (threats.Count == 0) _groups = [fit];
        // Without an enemy he has found, the leader goes by where the shots seem to come from.
        if (threats.Count == 0) threats = Suspected(squad.Leader);
        var enemy = Nearest(threats);
        var goal = FallBackPlace(threats);
        var facing = enemy is null ? squad.OrderFacing : Formations.Facing(enemy.Position - goal);
        // Behind a house there is no room for a line: its ends would stand out past the corners.
        var isBehindHouse = world.Map.HouseAt(squad.Centre) is not null && world.Map.HouseAt(goal) is null;
        _hasLeftHouse = isBehindHouse;
        squad.Assign(fit, goal, facing, isBehindHouse ? Formation.Column : Formation.Line);
        if (enemy is not null && Freedom != Freedom.Tight && !_casualties.LaySmoke(squad.Centre, enemy.Position))
            world.Net.Ask(squad, Need.Smoke, Occasion.Hidden, squad.Centre, "Erbitten Rauch.", towards: enemy.Position);
        if (squad.Leader is { } leader) world.Say(leader, "Zurück, sprungweise!");
        if (!AskForCover(Occasion.BreakAway, "Weichen aus. Erbitten Feuerschutz.")) world.Report(squad, "Weichen aus.");
    }

    /// <summary>Storms a place by order of the player and stays there.</summary>
    public void Storm(Vector2 objective)
    {
        var fit = squad.Fit.ToList();
        if (fit.Count == 0) return;
        Reset();
        squad.Head(objective, Formations.Facing(objective - squad.Centre + new Vector2(0.01f, 0)));
        _isToldToStorm = true;
        BeginAssault(fit.Where(IsAble).ToList() is { Count: > 0 } able ? able : fit, objective);
    }

    /// <summary>Everyone who can fires at a place named by the player.</summary>
    public void Suppress(Vector2 target)
    {
        var shooters = squad.Fit.Where(m => m.Weapon.Total > 0
            && Reasons.IsInWeaponRange(m, target) && world.Combat.FiringHeight(m, target, 1) is not null).ToList();
        foreach (var man in shooters)
        {
            man.Duty = new SuppressDuty(world, man, target);
            man.Reconsider();
        }
        if (shooters.Count == 0) RefuseFire(squad.Reasons.WhyNoFire(target));
        else world.Acknowledge(squad, "Verstanden.");
    }

    private void RefuseFire(string reason)
    {
        squad.Reasons.Refuse(reason);
        world.Report(squad, "Kein Schussfeld. Brauchen neue Stellung.");
    }

    /// <summary>True while the squad clears a house and he waits at the door to the next room: he stays behind his piece of wall.</summary>
    public bool HoldsForGrenade(Soldier soldier) => Drill == Drill.Clear && _clearing.HoldsStill(soldier);

    /// <summary>An enemy this near to the place the player named is the one the grenade is meant for.</summary>
    private const float GrenadeMeantFor = 3;

    /// <summary>A hand grenade at a place named by the player, thrown by the nearest man who can get it there.</summary>
    public void ThrowGrenade(Vector2 target)
    {
        // In a house with two floors the one he is on himself counts, and only then the other. From
        // outside it is the floor on which the squad knows somebody at that place.
        var house = world.Map.HouseAt(target);
        var hasFloors = house?.Stairs is not null;
        var known = hasFloors ? squad.Fit.SelectMany(man => man.Knowledge.Contacts).Where(contact => Vector2.Distance(contact.Position, target) < GrenadeMeantFor).ToList() : [];
        var isMeantUpstairs = known.Count > 0 && known.TrueForAll(contact => contact.Storey > 0);
        int? FloorOf(Soldier man)
        {
            var first = !hasFloors ? 0 : world.Map.HouseAt(man.Position) == house ? man.Storey : isMeantUpstairs ? 1 : 0;
            return world.Grenades.CanReach(man, target, first) ? first : hasFloors && world.Grenades.CanReach(man, target, 1 - first) ? 1 - first : null;
        }
        var thrower = squad.Fit
            .Where(m => m.Grenades > 0 && m.Condition.Pressure < Pressure.Paralysed && FloorOf(m) is not null)
            .MinBy(m => Vector2.Distance(m.Position, target));
        if (thrower is null)
        {
            var holders = squad.Fit.Where(m => m.Grenades > 0).ToList();
            squad.Reasons.Refuse(holders.Count == 0 ? "Keine Handgranaten mehr"
                : holders.All(m => Vector2.Distance(m.Position, target) > Balance.Default.Grenades.ThrowRange) ? "Zu weit für eine Handgranate"
                : "Kein freier Wurf dorthin");
            if (squad.Leader is { } leader) world.Say(leader, holders.Count > 0 ? "Handgranate: kein Wurf möglich!" : "Keine Handgranaten mehr!");
            return;
        }
        thrower.Duty = new ThrowGrenadeDuty(world, target, FloorOf(thrower)!.Value, isDirect: true);
        thrower.Reconsider();
    }

    private void Shell(Soldier gunner, Vector2 target)
    {
        var rules = Balance.Default.Mortar;
        if (gunner.Gear!.Left == 0)
        {
            squad.Reasons.Refuse("Keine Granaten mehr");
            world.Say(gunner, "Keine Granaten mehr!");
        }
        else if (!world.Mortars.CanFireFrom(gunner.Position)) RefuseFire("Der Mörser braucht freien Himmel");
        else if (!Mortars.IsInRange(gunner.Position, target))
            RefuseFire(Reasons.TooFarOrNear(Vector2.Distance(gunner.Position, target), rules.ShortestRange, rules.Range));
        else if (world.Mortars.EndangersOwnMen(squad.Player, target))
        {
            squad.Reasons.Refuse(Reasons.OwnMen);
            world.Say(gunner, "Da sind eigene Leute!");
        }
        else
        {
            gunner.Duty = new FireMissionDuty(world, target);
            gunner.Reconsider();
            world.Acknowledge(squad, "Verstanden.");
        }
    }

    /// <summary>With the heavy weapon of the squad at a place named by the player. Squads without one do nothing.</summary>
    public void Bombard(Vector2 target)
    {
        if (squad.Fit.FirstOrDefault(m => m.Gear?.Type == GearType.Mortar) is { } mortar)
        {
            Shell(mortar, target);
            return;
        }
        var gunners = squad.Fit.Where(m => m.Gear?.Type == GearType.Launcher).ToList();
        if (gunners.Count == 0)
        {
            squad.Reasons.Refuse("Niemand da für die schwere Waffe");
            return;
        }
        if (gunners.All(m => m.Gear!.Left == 0))
        {
            squad.Reasons.Refuse("Keine Raketen mehr");
            world.Say(gunners[0], "Keine Raketen mehr!");
            return;
        }
        var gunner = gunners.FirstOrDefault(m => m.Gear!.Left > 0 && world.Rockets.FiringHeight(m, target) is not null);
        if (gunner is null)
        {
            var distance = gunners.Where(m => m.Gear!.Left > 0).Min(m => Vector2.Distance(m.Position, target));
            RefuseFire(Reasons.TooFarOrNear(distance, Balance.Default.Launcher.ShortestRange, Balance.Default.Launcher.Range));
            return;
        }
        gunner.Duty = new LaunchDuty(world, target);
        gunner.Reconsider();
        world.Acknowledge(squad, "Verstanden.");
    }

    /// <summary>
    /// Has the squad dig or build along a line. Every man gets a piece of it and goes on to the
    /// next open one until the line is finished.
    /// </summary>
    /// <param name="wanted">Which way the work is to look, if the player has said so.</param>
    /// <param name="share">Which of all the men who build along the line are those of this squad.</param>
    /// <param name="shared">The plan that other squads have just made of the same line.</param>
    /// <returns>What is built now, or null.</returns>
    public WorkPlan? Build(WorkKind kind, Vector2[] path, float? wanted, bool hasCoveredWay, (int First, int End, int All) share, WorkPlan? shared = null)
    {
        if (LayOut(kind, path, wanted, hasCoveredWay, share, shared) is not { } work) return shared;
        Join(work.Plan, work.Own);
        return work.Plan;
    }

    /// <summary>Marks out what the squad is to build along a line, now or later. Null when nothing can be built there.</summary>
    /// <returns>The work and the pieces of it that are for this squad.</returns>
    public (WorkPlan Plan, List<int> Own)? LayOut(WorkKind kind, Vector2[] path, float? wanted, bool hasCoveredWay, (int First, int End, int All) share, WorkPlan? shared = null)
    {
        var fit = squad.Fit.Where(IsAble).ToList();
        if (fit.Count == 0) return null;
        if (shared is not null)
        {
            var whole = shared.Cells;
            return (shared, whole[(whole.Count * share.First / share.All)..(whole.Count * share.End / share.All)]);
        }
        path = WorkLayout.Shorten(path);
        var (men, isPoint) = (share.All, WorkLayout.Length(path) < WorkLayout.ShortestLine);
        // An obstacle goes across the way the squad comes, everything else across the way it looks.
        var facing = wanted ?? (kind.NeedsEngineers() && Vector2.Distance(path[0], squad.Centre) > ComesFromAfar ? Formations.Facing(path[0] - squad.Centre) : squad.OrderFacing);
        if (isPoint)
        {
            // Left to itself, a squad lays its roofs straight.
            if (wanted is null && kind.IsRoofed()) facing = Formations.Facing(Straight(Formations.Direction(facing)));
            path = WorkLayout.Usual(kind, path[0], facing, men = fit.Count);
        }

        List<int> Fitting(WorkKind work, Vector2[] line) => WorkLayout.Cells(world.Map, work, line, facing, men, cell => world.Works.IsOpen(cell, work)).Open;
        var line = Fitting(kind, path);
        var roofs = hasCoveredWay ? Fitting(WorkKind.Dugout, WorkLayout.CoveredWay(path, facing)) : [];
        // Its share of the line, or all of it where there is not enough for everybody.
        var cells = line[(line.Count * share.First / share.All)..(line.Count * share.End / share.All)];
        if (cells.Count == 0) cells = line;
        if (cells.Count == 0 && roofs.Count == 0)
        {
            squad.Reasons.Refuse("Hier lässt sich nichts bauen");
            if (squad.Leader is { } leader) world.Say(leader, "Hier lässt sich nichts bauen!");
            return null;
        }

        // The work faces the enemy if one is known, else away from where the squad came from.
        var middle = world.Map.Centre((cells.Count > 0 ? cells : roofs) is var all ? all[all.Count / 2] : 0);
        if (wanted is null)
        {
            var away = middle - squad.Centre;
            var threat = Nearest(Certain(squad.Leader))?.Position
                ?? middle + (away.Length() > 3 ? away : Formations.Direction(squad.Leader?.Facing ?? squad.OrderFacing));
            var along = WorkLayout.Along(path);
            var normal = new Vector2(-along.Y, along.X);
            facing = Formations.Facing(Vector2.Dot(threat - middle, normal) < 0 ? -normal : normal);
        }
        if (line.Count == 0) (cells, line, roofs, kind) = (roofs, roofs, [], WorkKind.Dugout);
        var plan = (roofs.Count == 0 ? world.Works.PlanOfOthers(squad, kind, line) : null)
            ?? world.Works.Plan(squad.Player, kind, line, roofs, null, middle, facing);
        return (plan, cells);
    }

    /// <summary>Sends the squad to a work, whoever else is at it.</summary>
    /// <param name="own">The pieces it takes before it helps the others with theirs.</param>
    public void Join(WorkPlan plan, List<int> own)
    {
        if (!squad.Fit.Any(IsAble) || (own.Count == 0 && IsAtWorkOn(plan))) return;
        Set(own, plan.Kind, clears: false, plan.Middle, plan.Facing, plan);
        if (squad.Leader is { } speaker)
        {
            world.Say(speaker, plan.Kind switch
            {
                WorkKind.Sandbags => "Sandsäcke stapeln!",
                WorkKind.Wire => "Draht ziehen!",
                WorkKind.TankTrap => "Sperren aufstellen!",
                WorkKind.Mine or WorkKind.TankMine => "Minen legen!",
                WorkKind.GunNest => "MG-Stellung bauen!",
                WorkKind.DroneNet => "Netz spannen!",
                WorkKind.Dugout => "Unterstand bauen!",
                _ => "Eingraben!",
            });
        }
    }

    /// <summary>Has engineers take away the obstacles they know of around the place, beginning with those next to them.</summary>
    public void ClearObstacles(Vector2 place)
    {
        var cells = world.Works.ObstaclesNear(place, Balance.Default.Works.ClearRadius, squad.Player);
        if (!squad.Fit.Any(IsAble)) return;
        if (cells.Count == 0)
        {
            squad.Reasons.Refuse("Hier gibt es nichts zu räumen");
            world.Report(squad, "Hier gibt es nichts zu räumen.");
            return;
        }
        var ahead = place - squad.Centre;
        Set(cells, WorkKind.Wire, clears: true, place, ahead.Length() > 1 ? Formations.Facing(ahead) : squad.OrderFacing);
        if (squad.Leader is { } speaker) world.Say(speaker, "Hindernis räumen!");
    }

    /// <summary>What the squad builds. Null while it clears.</summary>
    private WorkPlan? _plan;

    /// <summary>Those who lend a hand with the piece of another man, and where they stand.</summary>
    private readonly Dictionary<int, Vector2> _beside = [];

    public bool IsAtWorkOn(WorkPlan plan) => HasWork && _plan == plan;

    private void Set(List<int> cells, WorkKind kind, bool clears, Vector2 middle, float facing, WorkPlan? plan = null)
    {
        Reset();
        Enter(Drill.Build);
        _hasWork = true;
        (_sites, _workKind, _clears, _workFacing, _workMiddle) = (cells, kind, clears, facing, middle);
        (_frontTrench, _roofsNext, _plan) = (null, null, plan);
        squad.Head(middle, facing);
        _work.Clear();
        _beside.Clear();
        foreach (var man in squad.Fit.Where(IsAble).OrderBy(m => Vector2.Dot(m.Position, Formations.Right(facing)))) GiveWork(man);
    }

    /// <summary>There is no supply left for the next piece. What stands so far stays.</summary>
    public void RunShort()
    {
        if (Drill != Drill.Build) return;
        _work.Clear();
        _beside.Clear();
        (_hasWork, _coverers, _plan) = (false, [], null);
        world.Report(squad, "Nachschub reicht nicht zum Bauen.");
        Report = "Bau abgebrochen: zu wenig Nachschub";
        Enter(Drill.March);
    }

    /// <summary>The piece of work this man is to do now, or null.</summary>
    public (int Cell, WorkKind Kind, bool Clears)? WorkOf(Soldier soldier) =>
        Drill == Drill.Build && _work.TryGetValue(soldier.Id, out var cell) ? (cell, _workKind, _clears) : null;

    /// <summary>Where this man stands while he works on a cell.</summary>
    public Vector2 WorkPlaceOf(Soldier soldier, int cell) => _beside.TryGetValue(soldier.Id, out var place) ? place : WorkPlace(cell);

    /// <summary>Where a man stands while he works on a cell: in his hole, or behind what he puts up or takes away.</summary>
    private Vector2 WorkPlace(int cell) => WorkPlace(cell, _workKind.IsDug() ? 0 : 1);

    private Vector2 WorkPlace(int cell, float behind)
    {
        var usual = world.Map.Centre(cell) - Formations.Direction(_workFacing) * behind;
        if (behind != 1 || HasRoom(usual)) return usual;
        // Where the line bends, the next piece may be behind this one. Then the nearest free side of it will do.
        foreach (var turn in Aside)
        {
            var place = world.Map.Centre(cell) - Formations.Direction(_workFacing + turn);
            if (HasRoom(place)) return place;
        }
        return usual;

        bool HasRoom(Vector2 place)
        {
            int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
            return world.Map.Contains(x, z) && !(_plan?.Cells ?? _sites).Contains(world.Map.Index(x, z)) && world.Places.CanStandAt(x, z);
        }
    }

    private static readonly float[] Aside = [MathF.PI / 4, -MathF.PI / 4, MathF.PI / 2, -MathF.PI / 2, 3 * MathF.PI / 4, -3 * MathF.PI / 4, MathF.PI];

    private bool IsToDo(int cell) => _clears ? world.Works.IsObstacle(cell) : world.Works.IsOpen(cell, _workKind);

    /// <summary>His piece is done: on to the next one, or to his place in the finished work.</summary>
    public void FinishWork(Soldier soldier)
    {
        if (Drill != Drill.Build) return;
        _work.Remove(soldier.Id);
        _beside.Remove(soldier.Id);
        GiveWork(soldier);
    }

    /// <summary>Whether somebody of the squad works on this piece or is on his way to it.</summary>
    public int HandsOn(int cell) => _work.Values.Count(taken => taken == cell);

    private void GiveWork(Soldier man)
    {
        // With the piece of the man before him all was done.
        if (!_hasWork) return;
        _beside.Remove(man.Id);
        // What they come across while they clear goes with the rest.
        if (_clears) _sites = [.. _sites.Union(world.Works.ObstaclesNear(_workMiddle, Balance.Default.Works.ClearRadius, squad.Player))];
        // A match that was saved before there were plans.
        else if (_plan is null) (_plan, _frontTrench, _roofsNext) = (world.Works.Plan(squad.Player, _workKind, _sites, _roofsNext ?? [], _frontTrench, _workMiddle, _workFacing), null, null);

        if (_plan is { } plan)
        {
            if (world.Works.IsFinished(plan))
            {
                world.Works.Complete(plan);
                return;
            }
            if (plan.Kind != _workKind)
            {
                // The trench of a position is dug: now the roofs behind it.
                _work.Clear();
                _beside.Clear();
                if (!plan.Kind.CanBeBuiltBy(squad.Type))
                {
                    Settle(plan, 0, 1);
                    return;
                }
                (_workKind, _sites) = (plan.Kind, []);
                if (squad.Leader is { } foreman) world.Say(foreman, "Unterstand bauen!");
            }
        }

        var others = _plan is { } shared ? world.Works.BuildersOf(shared).Select(builder => builder.Tactics).ToList() : [this];
        int Hands(int cell) => others.Sum(builder => builder.HandsOn(cell));
        var open = (_plan?.Cells ?? _sites).Where(IsToDo).Select(cell => (Cell: cell, Hands: Hands(cell))).ToList();
        var free = open.Where(piece => piece.Hands == 0).Select(piece => piece.Cell).ToList();
        if (free.Count > 0)
        {
            // Its own share first, then what others have not come to yet.
            if (_plan is not null && free.Where(_sites.Contains).ToList() is { Count: > 0 } own) free = own;
            var cell = free.MinBy(c => Vector2.DistanceSquared(world.Map.Centre(c), man.Position));
            _work[man.Id] = cell;
            man.Receive(WorkPlace(cell), _workFacing);
            return;
        }
        if (_plan is not null)
        {
            // Every piece has its man. Two get done with one sooner, if there is room beside it.
            foreach (var cell in open.Where(piece => piece.Hands == 1).Select(piece => piece.Cell).OrderBy(c => Vector2.DistanceSquared(world.Map.Centre(c), man.Position)))
            {
                if (Beside(cell, others) is not { } place) continue;
                (_work[man.Id], _beside[man.Id]) = (cell, place);
                man.Receive(place, _workFacing);
                return;
            }
            return;
        }
        if (_work.Count > 0) return;
        SpreadAlong(_sites, "Weg ist frei!");
    }

    /// <summary>A free place at the edge of a piece on which somebody works already.</summary>
    private Vector2? Beside(int cell, List<Tactics> others)
    {
        var taken = others.SelectMany(builder => builder._beside.Values.Concat(builder._work.Values.Select(taken => builder.WorkPlace(taken)))).ToList();
        int cx = cell % world.Map.Width, cz = cell / world.Map.Width;
        foreach (var turn in Aside.Prepend(0))
        {
            var way = -Formations.Direction(_workFacing + turn);
            int x = cx + (int)MathF.Round(way.X), z = cz + (int)MathF.Round(way.Y);
            if (!world.Map.Contains(x, z) || _plan!.Cells.Contains(world.Map.Index(x, z)) || !world.Places.CanStandAt(x, z)) continue;
            var place = new Vector2(x + 0.5f, z + 0.5f);
            if (taken.TrueForAll(other => Vector2.Distance(other, place) > 0.8f)) return place;
        }
        return null;
    }

    /// <summary>The work is done: the squad takes its share of the places in it. One that is fighting just now has nothing left to come back to.</summary>
    public void Settle(WorkPlan plan, int part, int parts)
    {
        _plan = null;
        if (Drill != Drill.Build)
        {
            (_hasWork, _coverers) = (false, []);
            return;
        }
        var sites = (plan.Front ?? plan.Cells).OrderBy(cell => Vector2.Dot(world.Map.Centre(cell), Formations.Right(_workFacing))).ToList();
        var share = sites[(sites.Count * part / parts)..(sites.Count * (part + 1) / parts)];
        SpreadAlong(share.Count > 0 ? share : sites, part > 0 || sites.Count == 0 ? null : _workKind.IsObstacle() ? "Sperre steht!" : "Stellung fertig!");
    }

    /// <summary>
    /// The squad spreads out along what it has built. Nobody stays right behind an obstacle, and
    /// a nest is left to the gun it was built for.
    /// </summary>
    private void SpreadAlong(List<int> along, string? call)
    {
        var behind = _workKind.IsObstacle() || _workKind == WorkKind.GunNest ? BehindObstacle : _workKind.IsDug() ? 0 : 1;
        // Behind sandbags everybody stands right at them, so that his rifle reaches over.
        Vector2 Place(int cell) => behind == 1 ? world.Snug(WorkPlace(cell, behind), Formations.Direction(_workFacing)) : WorkPlace(cell, behind);
        var fit = squad.Fit.Where(IsAble).OrderBy(m => Vector2.Dot(m.Position, Formations.Right(_workFacing))).ToList();
        var sites = along.OrderBy(cell => Vector2.Dot(world.Map.Centre(cell), Formations.Right(_workFacing))).ToList();
        // They change places, so nobody keeps the one where he has worked from the man who gets it now.
        if (sites.Count > 0) foreach (var man in fit) world.Places.Release(man);
        // Whoever was sent here while it was still being built takes his place in it first: he has the order to hold it.
        var hasGuests = false;
        if (call is not null && behind <= 1)
            foreach (var other in world.Squads)
                if (other != squad && other.Player == squad.Player && other.Vehicle is null && other.HasDestination
                    && sites.Exists(cell => Vector2.Distance(world.Map.Centre(cell), other.OrderCentre) < NeighbourMetres)) hasGuests |= other.Tactics.RetakePlaces(_workFacing);
        if ((hasGuests || fit.Count > sites.Count) && sites.Count > 0 && behind <= 1)
            TakePosts(fit, [.. new[] { sites.Count / 2, 0, sites.Count - 1 }.Select(at => Place(sites[at]))], behind == 0);
        else
            for (var i = 0; i < fit.Count && sites.Count > 0; i++)
                fit[i].Receive(Place(sites[fit.Count == 1 ? 0 : i * (sites.Count - 1) / (fit.Count - 1)]), _workFacing);
        if (call is not null && squad.Leader is { } leader) world.Say(leader, call);
        _work.Clear();
        _beside.Clear();
        Report = null;
        (_hasWork, _coverers) = (false, []);
        Enter(Drill.March);
    }

    /// <summary>So close to a finished position a squad stands that was sent to it.</summary>
    private const float NeighbourMetres = 4;

    /// <summary>So far behind the position those wait for whom it has no room.</summary>
    internal const float BehindPosition = 4;

    /// <summary>
    /// More men than the position has room for: one to a place along it, also beyond the stretch
    /// the squad has built itself, and the others lie down a few steps behind. Nobody stands
    /// right behind another man's back or beside the trench.
    /// </summary>
    private void TakePosts(List<Soldier> men, List<Vector2> around, bool isDug)
    {
        // Where another squad holds the middle, the free places are at an end.
        var (posts, centre) = around
            .Select(spot => (Posts: isDug ? world.Works.PostsAt(spot, men.Count, squad) : world.Works.BreastworkAt(spot, men.Count, _workFacing, squad), Spot: spot))
            .MaxBy(found => found.Posts.Count);
        var right = Formations.Right(_workFacing);
        var left = men.ToList();
        foreach (var post in posts.OrderBy(post => Vector2.Dot(post, right)).ThenBy(post => post.Y).ThenBy(post => post.X))
        {
            var man = left.OrderBy(one => Vector2.Dot(one.Position, right)).ThenBy(one => one.Id).First();
            left.Remove(man);
            man.Receive(post, _workFacing);
        }
        // Behind the middle of the position, wherever the free places were.
        var back = around[0] - Formations.Direction(_workFacing) * BehindPosition;
        foreach (var (man, slot) in left.Zip(Formations.Slots(Formation.Line, left.Count, back, _workFacing).OrderBy(slot => Vector2.Dot(slot, right))))
            man.Receive(world.Places.KeepAshore(world.Map.Outside(slot), back), _workFacing);
    }

    /// <summary>The position it was sent to has just been finished: it takes its places there afresh, unless it is busy with something else.</summary>
    /// <param name="facing">Which way the position looks. It counts when the player has not said where the squad is to look.</param>
    internal bool RetakePlaces(float facing)
    {
        if (IsOffOrder || _hasWork || Drill is not (Drill.March or Drill.Bounding) || !squad.HasDestination) return false;
        if (squad.Order is { Facing: null }) squad.Head(squad.OrderCentre, facing);
        foreach (var man in squad.Fit) world.Places.Release(man);
        squad.Assign([.. squad.Fit], squad.OrderCentre, squad.OrderFacing, squad.Formation);
        return true;
    }

    /// <summary>
    /// The work goes on under fire. Half of the squad, the machine gun first, turns to the enemy
    /// and keeps him busy; the others stay at their spades for as long as each of them can bear it.
    /// When it is quiet again, everybody works.
    /// </summary>
    private void ContinueWork(List<Soldier> fit, List<Contact> threats)
    {
        _hasWork = true;
        var able = fit.Where(CanWork).ToList();
        // Shots from before the order do not count: whoever gives it right after a fight means it.
        var isShotAt = squad.IsUnderFire(CoverWorkSeconds) && squad.LastUnderFireTick >= _drillStart;
        var isFoughtOver = isShotAt || threats.Count > 0;
        if (!isFoughtOver)
        {
            _ableAtWork = 0;
            // Back at work with bullets still about now and then, the next one does not surprise anybody.
            _hasUpperHand &= squad.IsUnderFire(CoverWorkSeconds);
            if (_coverers.Count > 0)
            {
                _coverers = [];
                Report = null;
                if (squad.Leader is { } leader) world.Say(leader, "Weiterbauen!");
            }
        }
        // An enemy who turns up, or fire the covering half cannot keep off the others, is a fight for the
        // whole squad. The spades are dropped, the order stands: when the squad has the upper hand
        // or it is over, the work goes on.
        else if (!_hasUpperHand || IsHardPressed(able))
        {
            _work.Clear();
            _beside.Clear();
            (_coverers, _hasUpperHand) = ([], false);
            _calmSince = world.Tick;
            if (squad.Leader is { } leader) world.Say(leader, "Feuer! Schanzen einstellen!");
            world.Report(squad, "Stehen unter Feuer. Bauen danach weiter.");
            Enter(Drill.March);
            foreach (var man in fit.Where(man => man.OrderedPlace is not null && man.Climbed is null))
            {
                man.OrderedPlace = null;
                man.Reconsider();
            }
            return;
        }
        else if (able.Count > 1)
        {
            _ableAtWork = Math.Max(_ableAtWork, able.Count);
            var wanted = able.Count / 2;
            var enemy = Nearest(threats)?.Position;
            _coverers.RemoveAll(id => !able.Exists(man => man.Id == id));
            var isNew = _coverers.Count == 0;
            foreach (var man in able.Where(man => !_coverers.Contains(man.Id))
                .OrderByDescending(man => man.Weapon.Type == WeaponType.MachineGun)
                .ThenByDescending(man => man.Knowledge.Contacts.Any(contact => contact.IsVisible))
                .ThenByDescending(man => man == squad.Leader)
                .ThenBy(man => enemy is { } place ? Vector2.Distance(man.Position, place) : 0)
                .ThenBy(man => man.Id))
            {
                if (_coverers.Count >= wanted) break;
                _coverers.Add(man.Id);
                // His piece goes to whoever is free next. He fights from where he is.
                _work.Remove(man.Id);
                _beside.Remove(man.Id);
                if (man.OrderedPlace is not null && man.Climbed is null) man.OrderedPlace = null;
                man.Reconsider();
            }
            if (isNew && squad.Leader is { } leader)
            {
                world.Say(leader, "Feuerschutz! Der Rest baut weiter!");
                world.Report(squad, "Bauen unter Feuerschutz weiter.");
            }
            Report = "Baut unter Feuerschutz weiter";
        }

        // Whoever lost his piece of work to a wound or a fight leaves it to the others.
        foreach (var id in _work.Keys.Where(id => !CanWork(world.Soldiers[id])).ToList())
        {
            _work.Remove(id);
            _beside.Remove(id);
        }
        foreach (var man in fit.Where(m => CanWork(m) && !_coverers.Contains(m.Id) && !_work.ContainsKey(m.Id) && m.OrderedPlace is null))
        {
            GiveWork(man);
            if (Drill != Drill.Build) return;
        }
        // Whoever took cover on the way or was called off for something else goes back to his piece.
        foreach (var man in fit.Where(m => IsAble(m) && m.OrderedPlace is null && m.Condition.Pressure == Pressure.Calm && _work.TryGetValue(m.Id, out var cell)
            && Vector2.Distance(m.Position, WorkPlaceOf(m, cell)) > ReachOf(m, cell)).ToList())
            man.Receive(WorkPlaceOf(man, _work[man.Id]), _workFacing);
    }

    /// <summary>
    /// How close a man has to be to his piece to work on it: right at it, or next to it where a
    /// man lies who cannot get out of the way.
    /// </summary>
    public float ReachOf(Soldier worker, int cell)
    {
        var place = WorkPlaceOf(worker, cell);
        foreach (var man in world.Soldiers)
            if (!(man.Condition.IsConscious && IsAble(man)) && man.Vehicle is null && !man.Condition.IsEvacuated && Vector2.Distance(man.Position, place) < 1) return WorkReachBeside;
        return WorkReach;
    }

    /// <summary>
    /// Fire that half of the squad cannot keep off the other half: a man has been hit since the
    /// shooting began, or one of them has the bullets close around him.
    /// </summary>
    private bool IsHardPressed(List<Soldier> able) =>
        able.Count < _ableAtWork || able.Exists(man => man.Condition.Pressure >= Pressure.Pressed);

    /// <summary>After a fight that drove the squad from its work, it takes up the spades again.</summary>
    private void ResumeWork(List<Soldier> fit, bool hasUpperHand)
    {
        Enter(Drill.Build);
        _hasUpperHand = hasUpperHand;
        Report = null;
        _isSetBack = false;
        _work.Clear();
        _beside.Clear();
        (_coverers, _ableAtWork) = ([], 0);
        if (squad.Leader is { } leader && Certain(leader).Count == 0) world.Say(leader, "Weiterbauen!");
        ContinueWork(fit, Certain(squad.Leader));
    }

    /// <summary>True while the squad has a position to dig or obstacles to put up or to clear, also when a fight keeps it from that.</summary>
    public bool HasWork => _hasWork && !_hasGivenUp;

    /// <summary>True while a fight keeps the squad from the work it was ordered to do.</summary>
    public bool HasWorkWaiting => _hasWork && Drill != Drill.Build;

    /// <summary>True while this man keeps the enemy busy so that the others can work on.</summary>
    public bool CoversWork(Soldier soldier) => Drill == Drill.Build && _coverers.Contains(soldier.Id);

    /// <summary>True while part of the squad covers those at work.</summary>
    public bool IsWorkCovered => Drill == Drill.Build && _coverers.Count > 0;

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
        else
        {
            // What the squad cannot do itself, a neighbour may.
            var words = _casualties.HasSmoke ? "Rauch nicht möglich, zu weit." : "Kein Rauch mehr.";
            if (world.Net.Ask(squad, Need.Smoke, Occasion.Hidden, target, words + " Erbitten Rauch.") is not null) return;
            squad.Reasons.Refuse(_casualties.HasSmoke ? "Zu weit für eine Rauchgranate" : "Keine Rauchgranaten mehr");
            world.Report(squad, words);
        }
    }

    /// <summary>The enemy the order just given is meant for. The squad follows him when he moves.</summary>
    /// <param name="keepsOff">True for a squad that is to fight him by fire from where it can see him, and not to close in.</param>
    public void Pursue(Vector2 enemy, bool keepsOff = false) => _pursuit.Begin(enemy, keepsOff);

    /// <summary>Fetches the man of the own side who lies at that place, of whatever squad he is, or else the nearest of the own men.</summary>
    public void Recover(Vector2 target)
    {
        if (squad.Leader is not { } leader) return;
        if (_casualties.Urge(target) is { } known)
        {
            _awaited = known;
            world.Acknowledge(squad, "Verstanden.");
            return;
        }
        var threats = Certain(leader);
        if (_casualties.LyingAt(target) is { } wanted)
        {
            if (_casualties.IsInReach(wanted))
            {
                _awaited = wanted;
                if (_casualties.Care(threats, Freedom, isDirect: true, wanted)) world.Acknowledge(squad, "Verstanden.");
                else NobodyToRecover();
                return;
            }
            // Too far for one man on his own: the squad goes there first, but not right up to him.
            world.Missions.Release(squad);
            Reset();
            _awaited = wanted;
            var way = wanted.Position - squad.Centre;
            var place = wanted.Position - Vector2.Normalize(way) * RescueFromMetres;
            squad.Start = squad.Centre;
            squad.Head(place, Formations.Facing(way));
            squad.Assign([.. squad.Fit], place, Formations.Facing(way), squad.Formation);
            world.Acknowledge(squad, "Verstanden. Rücken vor.");
            return;
        }
        if (_casualties.Care(threats, Freedom, isDirect: true)) world.Acknowledge(squad, "Verstanden.");
        else NobodyToRecover();
    }

    private void NobodyToRecover()
    {
        squad.Reasons.Refuse("Niemand zu bergen");
        world.Report(squad, "Niemand zu bergen.");
    }

    private void FetchAwaited(List<Contact> threats)
    {
        if (_awaited is not { } wanted) return;
        // Somebody is with him already. When that is done he may still have to be brought to the aid station.
        if (Medical.IsSeenTo(wanted, world) && Medical.NeedsCare(wanted)) return;
        if (_casualties.CareFor(wanted) == Care.None) _awaited = null;
        else if (_casualties.IsInReach(wanted)) _casualties.Care(threats, Freedom, isDirect: true, wanted);
    }

    /// <summary>One man at a time is reported by himself, but after the second it is simply several.</summary>
    public void ReportWounded()
    {
        var isAnother = world.Tick - _lastWounded < World.Ticks(SecondsOfSameHit);
        var words = !isAnother ? "Ein Mann verwundet." : !_hasReportedSeveral ? "Mehrere Verwundete." : null;
        if (words is not null && !AskForMedic(words + " Erbitten Sanitäter.")) world.Report(squad, words);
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
            if (!isPinned || !AskForCover(Occasion.Pinned, "Liegen fest. Erbitten Feuerschutz."))
                world.Report(squad, isPinned ? "Liegen fest." : "Stehen unter Feuer.");
        }

        ReportAmmunition(fit);
        SendForAmmunition(fit);

        if (Drill != Drill.March || !squad.HasDestination || IsOffOrder || _ambush is not null) return;
        var isUnderWay = fit.Any(HasWayToGo);
        if (_isUnderWay && !isUnderWay)
            world.Report(squad, squad.Reasons.IsCutOff ? "Kommen nicht weiter." : threats.Count > 0 || squad.IsInCombat ? "Stellung erreicht." : "Stellung erreicht. Kein Feind in Sicht.");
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
        _ambush = null;
    }

    private const float IntoTheHouseMetres = 40;
    private const float HoldingMetres = 30;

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
            case Drill.Shelter:
                ContinueShelter(threats);
                return;
            case Drill.Support when _supported is not null:
                // The radio net ends the help when the other squad no longer needs it.
                if (_helping is null) Resume();
                else KeepCovering();
                return;
        }

        // Thrown back on the way, the order stands. The squad takes it up again when it is fit to.
        if (_isSetBack && Drill == Drill.March && (CanGoOn(fit) || CanGoRound(fit)))
        {
            (_isSetBack, _hasLeftHouse) = (false, false);
            Resume();
            world.Report(squad, "Rücken vor.");
            return;
        }

        // Told to go where it is no nearer to the enemy, the squad needs no place of its own to fall back to.
        var isOrderedAway = IsOrderedAway(fit, threats);
        if (!IsOffOrder && !isOrderedAway && WantsToBreakAway(fit, threats, hasContact))
        {
            BreakAway("Zieht sich zurück, der Druck ist zu groß");
            return;
        }

        if ((Drill is Drill.March or Drill.Bounding || (Drill == Drill.Support && _supported is null)) && Hunt(fit)) return;

        switch (Drill)
        {
            case Drill.Flank:
                ContinueFlank(threats);
                return;
            case Drill.Assault:
                ContinueAssault(hasContact);
                return;
            case Drill.Clear:
                ContinueClearing();
                return;
            case Drill.Build:
                ContinueWork(fit, threats);
                return;
        }

        // The work the player ordered is not forgotten over a fight: once it is quiet again, the squad goes back to it.
        if (_hasWork && Drill == Drill.March && !_hasGivenUp && fit.Any(CanWork) && fit.Count(CanWork) * 2 >= fit.Count(IsAble))
        {
            // A few who have lost their nerve do not keep the others from it. They come after when they have pulled themselves together.
            if (fit.Any(man => CanWork(man) && man.Condition.Pressure > Pressure.Calm)) _calmSince = world.Tick;
            // With no enemy left that the leader knows of, all go back to work after a while. A squad that
            // was thrown back waits longer, but it needs nobody's help to pick up a spade.
            var isOver = threats.Count == 0 && !squad.IsUnderFire(_isSetBack ? ResumeWorkSeconds * 3 : ResumeWorkSeconds);
            // With the enemy still there, seen or not, but no longer able to get at the squad, half of it goes back to work under the rifles of the other half.
            var hasUpperHand = !isOver && !_isSetBack && fit.Count(CanWork) > 1 && world.Tick - _calmSince >= World.Ticks(UpperHandSeconds);
            if (isOver || hasUpperHand)
            {
                ResumeWork(fit, hasUpperHand);
                return;
            }
        }

        // Thrown back from a house, nobody is sent to its windows. Into a house the enemy holds
        // nobody goes alone either: that is for the whole squad to clear.
        var isHeld = squad.HasDestination && world.Map.HouseAt(squad.OrderCentre) is { } aim
            && threats.Any(c => world.Map.HouseAt(c.Position) == aim);
        // Nor after the squad fell back out of the house: it mans the windows again when it goes back as a whole.
        if (Drill == Drill.March && !isHeld && !_hasLeftHouse) squad.Reman();
        // Whoever lost his place in the ordered house, to a wound or to his nerves, is sent in again.
        var isItsHouse = squad.HasDestination && !_hasGivenUp && world.Map.HouseAt(squad.OrderCentre) is { } own
            && !threats.Any(c => world.Map.HouseAt(c.Position) == own);
        if (isItsHouse && Drill is Drill.March or Drill.Bounding) squad.CallIn();
        // The fight is over: whoever went over to the side where the enemy was takes his window again, so that the house is watched all round.
        if (_hasShifted && Drill == Drill.March && !squad.IsInCombat && !squad.IsUnderFire(BackToPostsSeconds))
        {
            _hasShifted = false;
            if (isItsHouse && !IsOffOrder) squad.Assign([.. squad.Fit], squad.OrderCentre, squad.OrderFacing, squad.Formation);
        }

        // Whoever ran far for cover or in fear comes back to the others once it is quiet, once after each fight.
        if (squad.IsInCombat) _hasFought = true;
        else if (_hasFought && Drill == Drill.March && !_hasWork && !squad.IsUnderFire(BackToPostsSeconds) && !threats.Any(c => c.IsVisible))
            _hasFought = !squad.CallTogether();

        // Ordered into a house the enemy holds, the squad does not walk in through the door.
        if (squad.HasDestination && !IsOffOrder && world.Map.HouseAt(squad.OrderCentre) is { } house && house != _taken
            && threats.Any(c => world.Map.HouseAt(c.Position) == house)
            && Vector2.Distance(squad.Centre, squad.OrderCentre) < ClearFromMetres
            && fit.Count(m => world.Map.HouseAt(m.Position) == house) * 2 < fit.Count
            && fit.Where(IsAble).ToList() is { Count: >= 2 } team)
        {
            BeginClearing(house, team);
            return;
        }

        // The upper floor is the squad's, and the enemy is below: it comes down on him over the stairs.
        if (Drill is Drill.March or Drill.Bounding && world.Tick >= _noStairsUntil && HouseToTakeFromAbove(fit, threats) is { } shared)
        {
            Enter(Drill.Clear);
            Report = null;
            _movers = [.. fit.Where(IsAble)];
            _clearing.BeginInside(shared, _movers, 0);
            if (squad.Leader is { } leader) world.Say(leader, "Wir nehmen das Haus!");
            return;
        }

        if (!hasContact)
        {
            if (Drill != Drill.March) Enter(Drill.Regroup);
            return;
        }
        // Holding a place, the squad turns to an enemy at its side. That is no attack to plan.
        // A squad strung out on its way is no line to turn, even when nobody has a place to go to just now.
        var isAtItsPlace = !squad.HasDestination || IsOffOrder || Vector2.Distance(squad.Centre, squad.OrderCentre) < HoldingMetres;
        var isHolding = Drill is Drill.March or Drill.Bounding or Drill.Support && _supported is null && isAtItsPlace && fit.TrueForAll(IsNearlyThere);
        if (isHolding && _front.Turn(threats, Freedom)) Enter(Drill.March);
        var isOnTheWay = squad.HasDestination && !IsOffOrder && !_front.IsTurning && fit.Any(HasWayToGo);
        // Ordered to hurry, the squad runs on as long as nobody shoots at it. Under fire it fights
        // its way forward like any other, unless it was told to do exactly as ordered.
        var runsOn = squad.Order?.Approach == Approach.Fast && (Freedom == Freedom.Tight || !squad.IsUnderFire(ContactSeconds));
        // The last steps to its house the squad does not fight for in the open: inside is the better place for that.
        runsOn |= isItsHouse && Vector2.Distance(squad.Centre, squad.OrderCentre) < IntoTheHouseMetres;
        // A way that leads no nearer to the enemy is no attack to plan, and no enemy is too strong for it.
        if (isOnTheWay && !runsOn && isOrderedAway) FallBackAsOrdered(fit, threats);
        // A few steps are no attack either: the squad takes them in bounds, whoever stands against it.
        // Once it stands there, a man on his way to a free window is no reason for that.
        else if (isOnTheWay && !runsOn && IsShortWay && threats.Count > 0 && Vector2.Distance(squad.Centre, squad.OrderCentre) >= LeastWayBack)
        {
            if (Drill != Drill.Bounding)
            {
                Enter(Drill.Bounding);
                _groups = Pairs(fit);
            }
            Report = null;
        }
        else if (isOnTheWay && !runsOn) PlanAttack(fit, threats);
        else if (Drill != Drill.March) Enter(Drill.March);
        if (!isOnTheWay && !IsOffOrder) Report = null;
    }

    /// <summary>
    /// True for an order that takes the squad back: with every two steps it gets at least one
    /// further from the nearest enemy. Out of the fire a squad can always go, however weak it is.
    /// A way aside along the front is none: across his line of fire the enemy still bars it.
    /// </summary>
    private bool IsOrderedAway(List<Soldier> fit, List<Contact> threats)
    {
        if (!squad.HasDestination || IsOffOrder || !fit.Any(HasWayToGo)) return false;
        var known = threats.Count > 0 ? threats : Suspected(squad.Leader);
        if (known.Count == 0) return false;
        // A squad that stands where it was sent has no way back to go: a step or two between it and its place are none.
        var way = Vector2.Distance(squad.Centre, squad.OrderCentre);
        if (way < LeastWayBack || _front.IsTurning) return false;
        var now = known.Min(c => Vector2.Distance(c.Position, squad.Centre));
        var gained = known.Min(c => Vector2.Distance(c.Position, squad.OrderCentre)) - now;
        if (gained < AwayShare * way) return false;
        // Past the enemy is not back: a way that first leads towards any of them is an attack.
        var step = (squad.OrderCentre - squad.Centre) / way;
        if (known.Exists(c => Vector2.Dot(c.Position - squad.Centre, step) > 0 && Vector2.Distance(c.Position, squad.Centre) < Rules.ContactRange)) return false;
        // A few steps back out of cover into the open are no way out of the fire: for those nobody calls the squad up.
        var enemy = Nearest(known)!.Position;
        return !IsShortWay || IsCovered(squad.OrderCentre, enemy) || fit.Count(m => IsCovered(m.Position, enemy)) * 2 < fit.Count;
    }

    private const float AwayShare = 0.5f;
    private const float LeastWayBack = 6;

    /// <summary>
    /// Goes where the player sent it the way a squad breaks away: one half runs while the other
    /// fires, behind smoke where there is some. The order stands, and nobody is asked whether he feels up to it.
    /// </summary>
    private void FallBackAsOrdered(List<Soldier> fit, List<Contact> threats)
    {
        Enter(Drill.BreakAway);
        Report = null;
        var certain = Certain(squad.Leader);
        _groups = certain.Count == 0 ? [fit]
            : [.. fit.Select((man, index) => (man, index)).GroupBy(p => p.index % 2, p => p.man).Select(g => g.ToList())];
        var enemy = Nearest(threats.Count > 0 ? threats : Suspected(squad.Leader));
        if (world.Tick < _nextFallBackCall) return;
        _nextFallBackCall = world.Tick + World.Ticks(SecondsBetweenFallBackCalls);
        // Smoke first, where there is some: nobody sets off before it stands between the squad and the enemy.
        if (enemy is not null && Freedom != Freedom.Tight && _casualties.HasSmoke && _casualties.LaySmoke(squad.Centre, enemy.Position, evenFlat: true))
            _goFrom = world.Tick + World.Ticks(SmokeStandsSeconds);
        if (squad.Leader is { } leader) world.Say(leader, "Zurück, sprungweise!");
        if (!AskForCover(Occasion.BreakAway, "Weichen aus. Erbitten Feuerschutz.")) world.Report(squad, "Weichen aus.");
    }

    /// <summary>
    /// Flat on the ground a leader leads nothing. But told to get his squad out of there, he
    /// passes that on at once: it is the one order everybody around him is waiting for.
    /// </summary>
    private void PassOnWayBack(Soldier leader)
    {
        if (Drill is not (Drill.March or Drill.Bounding) && !(Drill == Drill.Support && _supported is null)) return;
        var fit = squad.Fit.ToList();
        var threats = Certain(leader);
        if (IsOrderedAway(fit, threats)) FallBackAsOrdered(fit, threats);
    }

    private const float SecondsBetweenFallBackCalls = 30;
    private const float SmokeStandsSeconds = 5;
    private const float ShortWayMetres = 30;

    /// <summary>
    /// True when the player sent the squad only a few steps from where it was. Such an order is
    /// taken at its word: to the very place, and without asking whether the enemy is too strong.
    /// </summary>
    internal bool IsShortWay => squad.HasDestination && !IsOffOrder && Vector2.Distance(squad.Start, squad.OrderCentre) < ShortWayMetres;
    private int _nextFallBackCall;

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

    /// <summary>
    /// Thrown back on the way, the squad keeps its order and goes on with it when it is fit to:
    /// rested, steady again, and a match for the enemy who threw it back. It does not walk into
    /// him again to find out whether he is still there.
    /// </summary>
    private bool CanGoOn(List<Soldier> fit)
    {
        var able = fit.Where(m => m.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken }).ToList();
        var isWeak = able.Count * 2 < squad.Members.Count;
        // An enemy one of the squad saw go down is out of the way. So is one where own men stand
        // by now, of this squad or of another: that much the leader hears over the radio.
        var own = world.Soldiers.Where(m => m.Squad.Player == squad.Player && m.Condition is { IsConscious: true, Wound: < Wound.Severe })
            .Select(m => m.Position).ToList();
        _barrier.RemoveAll(enemy => fit.Exists(m => m.Knowledge.HasSeenDown(enemy.EnemyId))
            || own.Exists(place => Vector2.Distance(place, enemy.Place) < TakenMetres && world.Map.HouseAt(place) == world.Map.HouseAt(enemy.Place)));
        var friends = Partners().ToList();
        var strength = Strength(fit) + friends.Sum(friend => Strength(friend.Fit));
        // Only who stands where the way leads bars it: an enemy far off to one side is no nearer at the ordered place than here.
        var ahead = _barrier.Where(enemy => IsAhead(enemy, fit)).ToList();
        var isBarred = ahead.Count > 0 && (isWeak || ahead.Sum(enemy => enemy.Weight) > strength);
        // Beaten off again and again, the squad does not try alone any more, until it has been quiet for a good while.
        var isSpent = _setbacks >= MostSetbacksAlone && friends.Count == 0 && squad.IsUnderFire(SpentSeconds);
        var isRested = able.Count > 0
            && (world.Tick - _setBackAt) * Simulation.TickSeconds >= SecondsAfterSetback * Math.Min(_setbacks, LongestSetbackWait)
            && !squad.IsUnderFire(QuietBeforeGoingOn)
            // After heavy losses it never gets that far again. Then it is enough that it has been quiet for a good while.
            && (able.Average(m => m.Condition.Morale) >= Rules.BreakAwayMorale + SteadierBy
                || able.TrueForAll(m => m.Condition.IsAsSteadyAsCanBe) && !squad.IsUnderFire(SpentSeconds));
        // Fit to walk, though not to fight its way through: enough for a way the enemy does not see.
        _isSteady = isRested && !isWeak;
        if (able.Count == 0 || isBarred || isSpent)
        {
            Report = "Kommt allein nicht ans Ziel, wartet auf Unterstützung";
            return false;
        }
        Report = "Sammelt sich und nimmt das Ziel dann wieder auf";
        return isRested;
    }

    /// <summary>
    /// True when the way to the ordered place leads towards this enemy or across ground he
    /// overlooks, as far as the squad knows where he is. An enemy far off to one side, who sees
    /// the squad no better on its way than where it lies now, bars nothing.
    /// </summary>
    private bool IsAhead(Barrier enemy, List<Soldier> fit)
    {
        Contact? known = null;
        foreach (var man in fit)
            if (man.Knowledge.About(enemy.EnemyId) is { } contact && (known is null || contact.Tick > known.Tick)) known = contact;
        var place = known?.Position ?? enemy.Place;
        var way = squad.OrderCentre - squad.Centre;
        var length = way.Length();
        var along = length < 0.1f ? 0 : Math.Clamp(Vector2.Dot(place - squad.Centre, way) / (length * length), 0, 1);
        var nearest = Vector2.Distance(place, squad.Centre + way * along);
        if (nearest >= Rules.ContactRange) return false;
        if (nearest < NearerShare * Vector2.Distance(place, squad.Centre)) return true;
        // Where the squad lies in his view already, the way is no worse than staying.
        if (world.Exposure.AtAnyRange(squad.Centre, place) >= InViewShare) return false;
        // As with a way round: a short stretch in his view is no reason to stay.
        var step = MathF.Max(SeenStep, length / MostSeenSteps);
        var seen = 0f;
        for (var at = step / 2; at < length && seen <= Rules.SeenMetres; at += step)
            seen += step * world.Exposure.At(squad.Centre + way * (at / length), place);
        return seen > Rules.SeenMetres;
    }

    private const float SeenStep = 4;
    private const int MostSeenSteps = 24;
    private const float InViewShare = 0.5f;

    /// <summary>
    /// Thrown back and steady again, but the straight way is still barred: the leader looks for
    /// one to the ordered place that the enemy who threw him back hardly sees. True once he has it.
    /// </summary>
    private bool CanGoRound(List<Soldier> fit)
    {
        if (!_isSteady || _barrier.Count == 0 || FindWayRound(fit, [.. _barrier.Select(enemy => enemy.Place)]) is not { } way) return false;
        _bypass = way;
        return true;
    }

    /// <summary>
    /// A way to where the squad was sent that the given enemies hardly see, or null. Told to do
    /// exactly as ordered, the leader does not look for one.
    /// </summary>
    /// <remarks>As with a way round a flank, the first call asks and a later one brings the answer.</remarks>
    private List<Vector2>? FindWayRound(List<Soldier> fit, List<Vector2> enemies)
    {
        if (Rules.DetourShare[Freedom] <= 1 || enemies.Count == 0 || _awaitsRoute) return null;
        if (_awaitsBypass && !world.Detours.IsThinkingFor(squad)) _awaitsBypass = false;
        if (_awaitsBypass)
        {
            if (world.Detours.Take(squad) is not { } detour) return null;
            _awaitsBypass = false;
            if (detour.Route is { } way && detour.Seen <= Rules.SeenMetres) return way;
            _nextBypass = world.Tick + World.Ticks(SecondsBetweenBypasses);
            return null;
        }
        if (world.Tick < _nextBypass) return null;

        var start = fit.MinBy(m => Vector2.Distance(m.Position, squad.Centre))!.Position;
        var longest = Vector2.Distance(start, squad.OrderCentre) * Rules.DetourShare[Freedom] + BypassSlack;
        _awaitsBypass = world.Detours.Begin(squad, start, squad.OrderCentre, Groups(enemies[0], enemies), longest);
        return null;
    }

    /// <summary>True while the squad is on a way round to its ordered place.</summary>
    internal bool OnBypass => _bypass is not null && squad.HasDestination && !IsOffOrder;

    private bool IsCovered(Vector2 place, Vector2 enemy) =>
        world.IsSheltered(place) || world.Cover.Protection(world.Map.CellOf(place), enemy - place, Stance.Kneeling) >= 50;

    private void PlanAttack(List<Soldier> fit, List<Contact> threats)
    {
        var mayChoose = Freedom != Freedom.Tight;
        if (threats.Count == 0)
        {
            // Fire from somewhere: nobody walks on before the enemy is found.
            if (!squad.IsUnderFire(5)) return;
            Hold("Unter Beschuss, Gegner nicht zu sehen");
            // Nobody stays lying in the open, though, for somebody he cannot find to shoot the squad to pieces.
            if (mayChoose && DrillSeconds >= SecondsInUnseenFire && IsCaughtInTheOpen(fit))
                BreakAway("Zieht sich zurück, liegt ohne Deckung im Feuer");
            return;
        }

        var friends = Partners().Union(world.Net.StandingFor(squad)).ToList();
        var enemy = threats.Sum(c => (c.Kind == ContactKind.MachineGun ? 4 : 1) * (IsInCover(c) ? 2 : 1));
        var own = Strength(fit) + friends.Sum(friend => Strength(friend.Fit));

        // A way round is planned in quiet and walked in quiet. Shot at on it, the squad fights like any other.
        if (OnBypass && squad.IsUnderFire(ContactSeconds)) _bypass = null;
        if (OnBypass)
        {
            if (Drill != Drill.March) Enter(Drill.March);
            Report = null;
            return;
        }
        // The order comes first: a way to where the squad was sent that the enemy does not see is better than a fight.
        if (enemy * 4 > own && !squad.IsUnderFire(ContactSeconds))
        {
            List<Vector2> places = [.. threats.Select(c => c.Position), .. _barrier.Select(old => old.Place)];
            if (FindWayRound(fit, places) is { } way)
            {
                _bypass = way;
                Resume();
                return;
            }
        }

        // A covered way round is worth taking unless the enemy is hardly worth the detour.
        // Told to fight by fire, nobody goes round the side to close in.
        if (mayChoose && !_pursuit.KeepsOff && enemy * 4 > own && !_awaitsBypass && (world.Tick >= _nextPlan || _awaitsRoute))
        {
            _nextPlan = world.Tick + World.Ticks(SecondsBetweenPlans);
            if (TryFlank(fit, friends, threats)) return;
        }

        // A handful of men does not attack, not even beside another squad: it gets out of the fight
        // and waits until the others have cleared the way.
        if (mayChoose && IsTooFewToAttack(fit))
        {
            BreakAway("Zieht sich zurück, zu wenige Leute für den Angriff");
            return;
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
        AskForCover(Occasion.Stalled, "Kommen nicht weiter. Erbitten Feuerschutz.");
        var down = squad.Members.Count(m => !m.Condition.IsConscious);
        var isHopeless = Freedom == Freedom.Free ? DrillSeconds > Rules.StalledSeconds / 2
            : DrillSeconds > Rules.StalledSeconds && down * 4 >= squad.Members.Count;
        if (isHopeless) BreakAway("Zieht sich zurück, kein Weg mit Deckung");
    }


    /// <summary>
    /// True when the fire tells: a third of the men cannot lift their heads, and most of them have
    /// nothing solid between themselves and where the shots seem to come from.
    /// </summary>
    private bool IsCaughtInTheOpen(List<Soldier> fit)
    {
        if (fit.Count(m => m.Condition.Pressure >= Pressure.Pinned) * 3 < fit.Count) return false;
        return Nearest(Suspected(squad.Leader)) is { } source && fit.Count(m => IsCovered(m.Position, source.Position)) * 2 < fit.Count;
    }

    /// <summary>The enemies the leader has heard or seen lately, however roughly he knows where they are.</summary>
    private List<Contact> Suspected(Soldier? leader) => leader is null ? []
        : [.. leader.Knowledge.Contacts.Where(c => world.Tick - c.Tick <= World.Ticks(ContactSeconds))];

    /// <summary>True when a third of the squad or less is still fit to fight.</summary>
    private bool IsTooFewToAttack(List<Soldier> fit) => squad.Members.Count >= SmallestSquadToSpare
        && fit.Count(m => m.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken }) * 3 <= squad.Members.Count;

    /// <summary>True when at least half of the men could fire at an enemy from where they are.</summary>
    private bool CanEngage(List<Soldier> fit, List<Contact> threats)
    {
        var nearest = threats.OrderBy(c => Vector2.DistanceSquared(c.Position, squad.Centre)).Take(ThreatsToAimAt).ToList();
        var able = fit.Count(man => nearest.Exists(c => (!c.IsArmoured || man.Gear is { Type: GearType.Launcher, Left: > 0 }) &&
            Vector2.Distance(c.Position, man.Position) < man.Weapon.Values.Range
            && world.Combat.FiringHeight(man, c.Position, c.Lift + 1) is not null));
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
        other != squad && other.Player == squad.Player && other.Type.IsFighting()
        && other.Leader is not null && other.Order is not null
        && ((squad.Mission is not null && other.Mission == squad.Mission)
            || (squad.Order is { } own && Vector2.Distance(other.Order.Target, own.Target) < MissionRadius))
        && Vector2.Distance(other.Centre, squad.Centre) < PartnerRange);

    private bool TryFlank(List<Soldier> fit, List<Squad> friends, List<Contact> threats)
    {
        if (world.Tick < _noFlankUntil || squad.Type.Part() != SquadPart.Assault) return false;
        // The machine gun is the base of fire, and one squad on its way round is enough.
        if (fit.Any(m => m.Weapon.Type == WeaponType.MachineGun)) return false;
        if (friends.Any(friend => friend.Tactics.Drill is Drill.Flank or Drill.Assault)) return false;

        // The order comes first: an enemy off the way to where the squad was sent, or beyond it, is fought from here and not gone after.
        // How far it is to where the squad was sent is the same for every enemy: measured once, and only when needed.
        float? toGoal = null;
        if (Mind.MostUrgent(threats.Where(c => IsInTheWay(c.Position, () => toGoal ??= Walk(squad.Centre, squad.OrderCentre))).ToList(), squad.Centre) is not { } target) return false;
        var helpers = world.Net.Able(squad, Need.CoveringFire, Occasion.Flank, target.Position);
        var able = fit.Where(m => m.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken }).ToList();
        // With help the whole squad goes, alone one fireteam stays behind to fire.
        var movers = helpers.Count > 0 ? able : able.Where(m => m.Fireteam > 0).ToList();
        if (movers.Count < 2 || (helpers.Count == 0 && fit.Count - movers.Count < 2)) return false;

        // Round the flank and in among more enemies than men who go: that is no plan.
        if (FindFlank(movers, target.Position, threats) is not { } route) return false;
        if (!IsWorthTheWay(route))
        {
            _noFlankUntil = world.Tick + World.Ticks(SecondsAfterFailedFlank);
            return false;
        }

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
        if (helpers.Count == 0) world.Say(squad.Leader!, "Zweiter Halbtrupp umgeht!");
        world.Net.Ask(squad, Need.CoveringFire, Occasion.Flank, _objective, "Umgehen jetzt, erbitten Feuerschutz.", helpers);
        return true;
    }


    /// <summary>
    /// True for an enemy the squad may go after on its own while it has a place to go to: he
    /// stands in its way or close beside it, and not behind where it was sent. What counts is how
    /// far it is to walk, so that an enemy across a river is not taken for one next door.
    /// </summary>
    private bool IsInTheWay(Vector2 enemy, Func<float> walkToGoal)
    {
        if (!squad.HasDestination) return true;
        Vector2 from = squad.Centre, way = squad.OrderCentre - from;
        var share = Math.Clamp(Vector2.Dot(enemy - from, way) / MathF.Max(way.LengthSquared(), 0.01f), 0, 1);
        if (Vector2.Distance(enemy, from + way * share) > Leeway * StrayMetres) return false;
        // No way is shorter than the straight line: an enemy that far off needs no way looked for.
        var furthest = walkToGoal() + BeyondMetres;
        return Vector2.Distance(from, enemy) <= furthest && Walk(from, enemy) <= furthest;
    }

    /// <summary>True when going round and on to where the squad was sent is not much further than going there straight.</summary>
    private bool IsWorthTheWay(List<Vector2> route)
    {
        if (!squad.HasDestination) return true;
        var round = Vector2.Distance(squad.Centre, route[0]) + route.Zip(route.Skip(1), Vector2.Distance).Sum();
        return round + Walk(route[^1], squad.OrderCentre) <= Walk(squad.Centre, squad.OrderCentre) + Leeway * ExtraMetres;
    }

    /// <summary>Told to decide for himself, a leader allows himself half as much again.</summary>
    private float Leeway => Freedom == Freedom.Free ? 1.5f : 1;

    /// <summary>Metres to walk from one place to the other. Where no way is found, somewhat more than the straight line.</summary>
    private float Walk(Vector2 from, Vector2 to)
    {
        return world.Navigation.WayLength(squad.Player, from, to) ?? Vector2.Distance(from, to) * 1.5f;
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
        // A way round one enemy must not lead past the muzzles of the next.
        var spots = Groups(objective, threats);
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

    /// <summary>
    /// The objective and one place for every group of enemies away from it: always the enemy
    /// furthest from all places chosen so far, until none is left that stands apart.
    /// </summary>
    internal static List<Vector2> Groups(Vector2 objective, List<Contact> threats) => Groups(objective, [.. threats.Select(c => c.Position)]);

    private static List<Vector2> Groups(Vector2 objective, List<Vector2> enemies)
    {
        List<Vector2> spots = [objective];
        while (spots.Count < MostEnemyGroups)
        {
            var apart = enemies.MaxBy(place => spots.Min(spot => Vector2.DistanceSquared(spot, place)));
            if (spots.Min(spot => Vector2.Distance(spot, apart)) < EnemyGroupMetres) break;
            spots.Add(apart);
        }
        return spots;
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

    private void BeginClearing(Building house, List<Soldier> team)
    {
        Enter(Drill.Clear);
        Report = null;
        _movers = team;
        _clearing.Begin(house, team);
        if (squad.Leader is { } leader) world.Say(leader, "Wir nehmen das Haus!");
    }

    /// <summary>
    /// The house in which most of the squad is upstairs and nobody below, where the enemy is, or null. The other way round
    /// it is no good idea, as measured: grenades fall on all who gather at the foot of the stairs.
    /// </summary>
    private Building? HouseToTakeFromAbove(List<Soldier> fit, List<Contact> threats)
    {
        foreach (var contact in threats)
        {
            if (contact.Uncertainty > SureOfFloor || contact.Storey > 0 || world.Map.HouseAt(contact.Position) is not { Stairs: not null } house) continue;
            var able = fit.Where(IsAble).ToList();
            var inside = able.Where(m => world.Map.HouseAt(m.Position) == house).ToList();
            if (inside.Count >= 2 && inside.Count * 2 > able.Count && inside.TrueForAll(m => m.Storey > 0)) return house;
        }
        return null;
    }

    private void ContinueClearing()
    {
        if (!_clearing.House.IsEnterable)
        {
            Resume();
            return;
        }
        switch (_clearing.Continue())
        {
            case ClearingState.Done:
                _taken = _clearing.House;
                if (squad.Leader is { } leader) world.Say(leader, "Haus sauber!");
                // A squad on its way elsewhere goes on. One without an order stays in the house it took.
                if (_taken is { } house && !squad.HasDestination)
                    squad.Head(new Vector2(house.X + house.Width / 2f, house.Z + house.Depth / 2f), squad.OrderFacing);
                Resume();
                break;
            case ClearingState.Failed when _clearing.IsFromInside:
                // The floor it has is still a good place.
                _noStairsUntil = world.Tick + World.Ticks(SecondsBetweenStairs);
                if (squad.HasDestination) Resume();
                else Enter(Drill.March);
                break;
            case ClearingState.Failed:
                BreakAway($"Haus nicht genommen: {_clearing.Failure}");
                break;
        }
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
        if (world.Map.HouseAt(objective) is { } house)
        {
            BeginClearing(house, movers);
            return;
        }
        Enter(Drill.Assault);
        _movers = movers;
        _moversAtStart = movers.Count;
        _objective = objective;
        _groups = Pairs(movers);
        var middle = movers.Aggregate(Vector2.Zero, (sum, m) => sum + m.Position) / movers.Count;
        squad.Assign(movers, objective, Formations.Facing(objective - middle + new Vector2(0.01f, 0)), Formation.Line);
        if (squad.Leader is { } leader) world.Say(leader, "Sturm!");
        world.Report(squad, "Stürmen jetzt.");
        world.Net.GoingIn(squad);
    }

    private bool LostTooMany() => _movers.Count(m => !IsAble(m)) * 3 > _moversAtStart;

    /// <summary>Takes up the order of the player again, from wherever the men are now.</summary>
    private void Resume()
    {
        Enter(Drill.March);
        if (IsOffOrder || !squad.HasDestination) return;
        Report = null;
        squad.Assign([.. squad.Fit], squad.OrderCentre, squad.OrderFacing, squad.Formation);
        if (_bypass is { } way) squad.NoteWay([squad.Centre, .. way.Skip(NextOn(way, squad.Centre))]);
    }

    /// <summary>The corner of the way that comes next for somebody at the given place.</summary>
    private static int NextOn(List<Vector2> way, Vector2 place)
    {
        var next = 0;
        var least = Vector2.Distance(way[0], place);
        for (var i = 1; i < way.Count; i++)
        {
            var along = way[i] - way[i - 1];
            var share = Math.Clamp(Vector2.Dot(place - way[i - 1], along) / MathF.Max(along.LengthSquared(), 0.01f), 0, 1);
            var distance = Vector2.Distance(place, way[i - 1] + along * share);
            if (distance < least) (least, next) = (distance, i);
        }
        return next;
    }

    /// <summary>
    /// Where to fall back to: the nearest place out of the enemy's sight that is not closer to him,
    /// else where the squad came from, else simply away.
    /// </summary>
    private Vector2 FallBackPlace(List<Contact> threats)
    {
        var centre = squad.Centre;
        var isFarFromStart = Vector2.Distance(centre, squad.Start) > FallBackMetres / 2;
        // Back the way it came, but only a stretch of it: the squad is to take up its order again from there.
        var back = centre + Vector2.Normalize(squad.Start - centre + new Vector2(0.01f, 0)) * MathF.Min(FallBackMetres, Vector2.Distance(squad.Start, centre));
        if (Nearest(threats) is not { } enemy) return isFarFromStart ? back : centre;

        var map = world.Map;
        var spots = threats.OrderBy(c => Vector2.DistanceSquared(c.Position, centre))
            .Take(ThreatsPlannedFor).Select(c => c.Position).ToList();
        var here = map.CellOf((squad.Leader ?? squad.Fit.First()).Position);
        var gap = Vector2.Distance(centre, enemy.Position);
        var cover = CoverBehind(centre, enemy.Position, here);
        // Falling back inside a house leads nowhere: its back rooms are under the same fire. The squad
        // goes out to its lee instead, where there is a way out that the enemy hardly sees.
        if (map.HouseAt(map.Centre(here)) is { } home && CoverBehind(centre, enemy.Position, here, home, spots) is { } lee
            && HasHiddenWay(squad.Leader ?? squad.Fit.First(), lee, spots)) cover = lee;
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
        if (isFarFromStart && Vector2.Distance(back, enemy.Position) > gap + 10) return back;
        var away = Vector2.Normalize(centre - enemy.Position + new Vector2(0.01f, 0));
        return Vector2.Clamp(centre + away * FallBackMetres, Vector2.One, new Vector2(map.Width - 1, map.Depth - 1));
    }

    /// <summary>The nearest place further from the enemy than the squad that has something solid in front of it, or null.</summary>
    /// <param name="outside">A house in which no place is looked for, or null.</param>
    /// <param name="hiddenFrom">Enemies who must not see the place either, through a door or past a corner.</param>
    private Vector2? CoverBehind(Vector2 centre, Vector2 enemy, int here, Building? outside = null, List<Vector2>? hiddenFrom = null)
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
                if (outside is not null && map.HouseAt(x, z) is not null) continue;
                var place = map.Centre(map.Index(x, z));
                var distance = Vector2.Distance(place, centre);
                if (distance >= least || distance < 3 || Vector2.Distance(place, enemy) < gap + 3) continue;
                if (!IsCovered(place, enemy) || !map.AreOnOneSide(here, map.CellOf(place))) continue;
                if (hiddenFrom is not null && world.Exposure.At(place, hiddenFrom) >= 0.2f) continue;
                (choice, least) = (place, distance);
            }
        }
        return choice;
    }

    /// <summary>True when the way of a man to a place lies in view of the given enemies for a few steps at most.</summary>
    private bool HasHiddenWay(Soldier man, Vector2 place, List<Vector2> enemies)
    {
        if (world.Navigation.FindWay(man, place) is not { } way) return false;
        var seen = 0f;
        var last = man.Position;
        foreach (var point in way)
        {
            var stretch = Vector2.Distance(last, point);
            var parts = Math.Max(1, (int)MathF.Ceiling(stretch / 2));
            for (var part = 1; part <= parts; part++)
                seen += stretch / parts * world.Exposure.At(Vector2.Lerp(last, point, (float)part / parts), enemies);
            last = point;
        }
        return seen <= SeenOnWayOut;
    }

    private const float SeenOnWayOut = 8;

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

    /// <summary>Neither his body nor his nerves keep him from digging.</summary>
    private static bool CanWork(Soldier man) => IsAble(man) && man.Condition.Spirit != Spirit.Broken;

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

    /// <summary>What a man carried who is down is picked up by the next one, as long as there is something left to use.</summary>
    private void TakeOverGear(List<Contact> threats)
    {
        if (squad.Members.Any(m => m.Duty?.Kind == ActionKind.TakeWeapon)) return;
        var fallen = squad.Members.FirstOrDefault(m => !m.Condition.IsConscious && m.Gear is { Left: > 0 });
        if (fallen is null) return;
        var heir = squad.Fit
            .Where(m => m.Duty is null && m.Gear is null && m.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken })
            .MinBy(m => Vector2.Distance(m.Position, fallen.Position));
        if (heir is null || !IsWorthFetching(heir, fallen, threats)) return;
        heir.Duty = new TakeGearDuty(world, fallen);
    }

    /// <summary>Across open ground under the eyes of the enemy a weapon stays where it is.</summary>
    private bool IsWorthFetching(Soldier heir, Soldier fallen, List<Contact> threats) =>
        Vector2.Distance(heir.Position, fallen.Position) is var distance
        && distance <= 40 && (distance <= 6 || !world.IsSeenByAny(fallen.Position, threats, lift: fallen.Lift));

    private void TakeOverMachineGun(List<Contact> threats)
    {
        if (squad.Members.Any(m => m.Duty?.Kind == ActionKind.TakeWeapon)) return;
        var fallen = squad.Members.FirstOrDefault(m => !m.Condition.IsConscious && m.Weapon.Type == WeaponType.MachineGun);
        if (fallen is null) return;
        var heir = squad.Fit
            .Where(m => m.Duty is null && m.Weapon.Type != WeaponType.MachineGun && m.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken })
            .MinBy(m => Vector2.Distance(m.Position, fallen.Position));
        if (heir is null || !IsWorthFetching(heir, fallen, threats)) return;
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
