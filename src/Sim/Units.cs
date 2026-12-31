using System.Numerics;

namespace Bounding.Sim;

public enum Stance : byte
{
    Standing,
    Kneeling,
    Prone,
}

/// <summary>What a soldier has been through. It steadies him far more than it helps him to hit.</summary>
public enum Experience : byte
{
    New,
    Settled,
    Seasoned,
    Veteran,
}

/// <summary>A certain man to be put into a squad, instead of just anyone. Nobody needs to know the name of an enemy.</summary>
/// <param name="FightSeconds">Time in fights he brings along towards the next step of experience.</param>
public sealed record Recruit(string? Name, Experience Experience, float FightSeconds = 0);

public static class Seasoning
{
    /// <summary>
    /// What a squad counts as: the average of the men it still has, rounded. So new people among old
    /// hands pull it down, and it takes most of them to pull it up. Null without anyone.
    /// </summary>
    public static Experience? Of(IEnumerable<Experience> men)
    {
        var (sum, count) = (0, 0);
        foreach (var man in men) (sum, count) = (sum + (int)man, count + 1);
        return count == 0 ? null : (Experience)((2 * sum + count) / (2 * count));
    }
}

public enum Activity : byte
{
    Idle,
    Walking,
    Running,
    Climbing,
}

/// <summary>The basic unit of the game. He moves, sees and decides on his own.</summary>
public sealed class Soldier
{
    private readonly World _world;
    private readonly Mind _mind;

    internal Soldier(World world, Squad squad, int fireteam, WeaponType weapon, uint seed, Recruit? recruit = null, GearType gear = GearType.None)
    {
        Gear = gear == GearType.None ? null : new Gear(gear);
        Name = recruit?.Name;
        Experience = recruit?.Experience ?? Experience.Settled;
        FightSeconds = recruit?.FightSeconds ?? 0;
        _world = world;
        Id = world.Soldiers.Count;
        Squad = squad;
        Fireteam = fireteam;
        Random = new RandomStream(seed, Id);
        var spread = Balance.Default.Movement.PaceSpread;
        Pace = 1 - spread + 2 * spread * Random.Next();
        Condition = new Condition(Random, Experience);
        Weapon = new Weapon(weapon);
        _mind = new Mind(world, this);
    }

    public int Id { get; }

    /// <summary>Only known men of the campaign have a name.</summary>
    public string? Name { get; }
    public Experience Experience { get; private set; }

    /// <summary>Seconds he has been in a fight since he last grew more experienced.</summary>
    public float FightSeconds { get; private set; }
    /// <summary>The squad he belongs to. Only the last man of a squad ever gets another one.</summary>
    public Squad Squad { get; internal set; }
    public int Fireteam { get; internal set; }
    internal World World => _world;

    /// <summary>Individual pace, so that a squad does not march in lockstep.</summary>
    public float Pace { get; }

    public Condition Condition { get; }
    public Weapon Weapon { get; internal set; }

    /// <summary>The vehicle he sits in, or null on foot. It moves and fights for him.</summary>
    public Vehicle? Vehicle { get; internal set; }

    /// <summary>What he carries for the whole squad, or null.</summary>
    public Gear? Gear { get; internal set; }
    public int SmokeGrenades { get; internal set; } = Balance.Default.Smoke.GrenadesPerMan;
    public int Grenades { get; internal set; } = Balance.Default.Grenades.PerMan;
    public Knowledge Knowledge { get; } = new();

    public Vector2 Position { get; internal set; }
    public Vector2 Velocity { get; internal set; }

    /// <summary>The floor of the house he is on: 0 on the ground, 1 upstairs. On the stairs the nearer one.</summary>
    public int Storey { get; internal set; }

    /// <summary>On the stairs: how many metres he has come from their foot. Null anywhere else.</summary>
    internal float? Climbed { get; set; }

    /// <summary>How high above the ground of the place his feet are.</summary>
    public float Lift => Storey == 0 && Climbed is null ? 0
        : Climbed is { } way && _world.Map.HouseAt(Position)?.Stairs is { } stairs ? stairs.HeightAt(way)
        : Storey * Building.StoreyHeight;

    /// <summary>Height of his feet on the map.</summary>
    internal float Ground => _world.Map.HeightAt(Position) + Lift;

    /// <summary>Where he comes to the ground: at the foot of the stairs, or right where he is.</summary>
    internal Vector2 WayOut => (Storey > 0 || Climbed is not null) && _world.Map.HouseAt(Position)?.Stairs is { } stairs ? stairs.Foot : Position;

    /// <summary>True when the other one is so near on the same floor, where his hands reach him.</summary>
    internal bool IsBeside(Soldier other, float within) => Storey == other.Storey && Climbed is null && Vector2.Distance(Position, other.Position) <= within;
    public float Facing { get; internal set; }
    public Stance Stance { get; internal set; }
    public Activity Activity { get; internal set; }

    /// <summary>The place reserved for him: where he is going, or standing when idle.</summary>
    public Vector2 Destination { get; internal set; }

    /// <summary>The floor on which that is.</summary>
    internal int DestinationStorey { get; set; }

    /// <summary>His place in the ordered formation, until he has reached it.</summary>
    public Vector2? OrderedPlace { get; internal set; }

    /// <summary>The floor on which that is.</summary>
    internal int OrderedStorey { get; set; }

    /// <summary>What the leader wants from him personally.</summary>
    internal Duty? Duty { get; set; }

    /// <summary>The comrade who is taking care of him.</summary>
    internal Soldier? Rescuer { get; set; }

    /// <summary>True while he lies on a stretcher or somebody drags him: then he does nothing himself.</summary>
    internal bool IsCarried { get; set; }

    /// <summary>
    /// True from the moment he is brought to an aid station until he is back with his squad. That
    /// long the squad does not count on him.
    /// </summary>
    public bool IsAway { get; internal set; }

    /// <summary>A vehicle has driven off with his squad and without him. True until he has caught up with it.</summary>
    internal bool IsLeftBehind { get; set; }

    /// <summary>He was the last of his squad and is on his way to the one that took him in. True until he is there.</summary>
    internal bool IsJoining { get; set; }

    /// <summary>The tick at which he last went down.</summary>
    internal int FellAt { get; private set; }

    /// <summary>Until this tick a blast keeps him on the ground, and until the other one he gets up again.</summary>
    private int _downUntil, _dazedUntil;

    /// <summary>True while a blast has him lying there, able to do nothing.</summary>
    internal bool IsKnockedDown => _world.Tick < _downUntil && Condition.IsConscious;

    /// <summary>True until he has also got up again.</summary>
    internal bool IsDazed => _world.Tick < _dazedUntil && Condition.IsConscious;

    /// <summary>Until this tick he puts away the ammunition that he was last given.</summary>
    internal int RefillsUntil { get; set; }

    /// <summary>Until then a comrade's word to him still counts, and nobody else needs to talk to him.</summary>
    internal int SteadiedUntil { get; set; }

    /// <summary>The tick in which he last called for a magazine, or 0 when nobody needs to answer that any more.</summary>
    internal int CalledForAmmunition { get; set; }

    /// <summary>Magazines he is bringing for his squad, counted by the kind of weapon they are for, or null.</summary>
    internal int[]? Carried { get; set; }

    internal float OrderedFacing { get; set; }

    /// <summary>What he is doing, or null when he has nothing to do.</summary>
    public SoldierAction? Action { get; private set; }

    /// <summary>Eye height above the ground while he looks or shoots over something.</summary>
    internal float? RaisedTo { get; set; }

    public float EyeHeight => RaisedTo ?? Balance.Default.Postures.StanceEyeHeights[Stance];

    /// <summary>How far below an edge his eyes may be while his rifle still lies on it.</summary>
    private const float RestSlack = 0.05f;

    /// <summary>
    /// The edge his rifle lies on: he stands still at it, looks over it and is up, not ducked behind
    /// it. Null for a man anywhere else, on his way, lying flat or out of the fight.
    /// </summary>
    public Edge? Rest => Condition.IsConscious && Vehicle is null && Stance != Stance.Prone && !IsKnockedDown && Velocity.LengthSquared() < 0.01f
        && World.EdgeAt(Position, Formations.Direction(Facing)) is { } edge && EyeHeight >= edge.Height - RestSlack ? edge : null;
    public float TopHeight => EyeHeight + Balance.Default.Postures.Headroom;
    internal Vector3 Eyes => Above(EyeHeight);

    /// <summary>
    /// True in a house, on either storey or on its roof, where the window sills or the parapet hide
    /// a man who goes bent double from everybody outside.
    /// </summary>
    internal bool IsBelowSills
    {
        get
        {
            int x = (int)MathF.Floor(Position.X), z = (int)MathF.Floor(Position.Y);
            if (Climbed is not null || World.Map.HouseAt(x, z) is not { } house) return false;
            // In a door between two rooms as well; in the door to the street it does no harm.
            return (Storey > 0 ? house.UpstairsAt(x, z) : World.Map[x, z]) is Terrain.Floor or Terrain.Window or Terrain.Stairs or Terrain.Door;
        }
    }
    internal Vector3 Top => Above(TopHeight - 0.1f);

    internal RandomStream Random { get; }
    internal Vector2 WantedVelocity { get; set; }
    internal float WantedFacing { get; set; }
    internal int LastShotTick { get; set; } = -100000;

    /// <summary>True when an enemy watched him go down, who then knows where he lies.</summary>
    internal bool WasSeenFalling { get; private set; }

    /// <summary>The side he has given himself up to, or -1.</summary>
    [field: IfMissing(-1)]
    public int Captor { get; private set; } = -1;

    /// <summary>Takes the stance and height that bring his eyes to the given level.</summary>
    internal void RaiseTo(float eyeHeight)
    {
        var stances = Balance.Default.Postures.StanceEyeHeights;
        Stance = eyeHeight <= stances[Stance.Prone] ? Stance.Prone
            : eyeHeight < stances[Stance.Standing] ? Stance.Kneeling
            : Stance.Standing;
        RaisedTo = eyeHeight;
    }

    /// <summary>
    /// Ducks from a firing position. Whoever fired over something low goes down behind it
    /// altogether; whoever had to stand up for it kneels. Under a sill, behind sandbags or a wall
    /// he squats instead of lying flat.
    /// </summary>
    internal void LowerTo(float eyeHeight, bool isIndoors = false)
    {
        if (eyeHeight >= Balance.Default.Postures.StanceEyeHeights[Stance.Standing]) (Stance, RaisedTo) = (Stance.Kneeling, null);
        else if (isIndoors) Crouch();
        else (Stance, RaisedTo) = (Stance.Prone, null);
    }

    /// <summary>
    /// Squats so low that nothing of him shows above a window sill. In a house that is as safe
    /// as lying flat, and he is up again at once.
    /// </summary>
    internal void Crouch()
    {
        Stance = Stance.Kneeling;
        RaisedTo = Balance.Default.Postures.CrouchEyeHeight;
    }

    internal Vector3 Above(float height) =>
        new(Position.X, Ground + height, Position.Y);

    internal void Act()
    {
        if (Condition is { IsCaptive: true, Wound: < Wound.Critical, IsEvacuated: false })
        {
            Captives.Lead(_world, this);
            if (Action?.Step(this) is ActionStatus.Done or ActionStatus.Failed) Drop();
            if (Action is null) WantedVelocity = Vector2.Zero;
            return;
        }
        if (!Condition.IsConscious || Vehicle is not null) return;
        if (IsCarried)
        {
            WantedVelocity = Vector2.Zero;
            return;
        }
        if (IsDazed)
        {
            WantedVelocity = Vector2.Zero;
            // Up on his knees, unless what comes in keeps his head down.
            if (_world.Tick == _downUntil && Condition is { Wound: < Wound.Severe, Pressure: < Pressure.Pinned }) Stance = Stance.Kneeling;
            return;
        }
        _mind.Think();
        if (Action?.Step(this) is ActionStatus.Done or ActionStatus.Failed)
        {
            if (Duty?.Action == Action) Duty = null;
            Drop();
        }
        if (Action is null) WantedVelocity = Vector2.Zero;
    }

    internal void Begin(SoldierAction action)
    {
        Drop();
        Action = action;
        action.Start(this);
    }

    /// <summary>A new order replaces the old one, also while he is still following that.</summary>
    internal void Receive(Vector2 place, float facing, int storey = 0)
    {
        OrderedPlace = place;
        OrderedStorey = storey;
        OrderedFacing = facing;
        if (Action?.Kind == ActionKind.FollowOrder) Drop();
        Reconsider();
    }

    /// <summary>Makes him decide anew at once instead of at his next regular turn.</summary>
    internal void Reconsider() => _mind.IsUrgent = true;

    /// <summary>May a man whom fire holds down crawl on to this point of his way?</summary>
    internal bool CrawlsTo(Vector2 next) => _mind.CrawlsTo(Destination, next);

    /// <summary>His way leads into the fire: he stays down for now and tries again later.</summary>
    internal void WaitToCrawl() => _mind.WaitToCrawl();

    /// <summary>True for a house he will not go into or stay in, because a tank has it under its gun.</summary>
    internal bool Shuns(Building house) => _mind.IsDeathTrap(house);

    /// <summary>The reflex to the first near shot.</summary>
    internal void Startle()
    {
        if (Action is { IsInterruptible: false }) return;
        Stance = Stance.Prone;
        Reconsider();
    }

    /// <summary>A blast throws him to the ground. What he was told to do he takes up again afterwards.</summary>
    internal void KnockDown(float seconds)
    {
        Drop();
        Stance = Stance.Prone;
        WantedVelocity = Velocity = Vector2.Zero;
        WantedFacing = Facing;
        Activity = Activity.Idle;
        _downUntil = Math.Max(_downUntil, _world.Tick + World.Ticks(seconds));
        _dazedUntil = _downUntil + World.Ticks(Balance.Default.Grenades.RisingSeconds);
    }

    internal void FallDown()
    {
        Drop();
        LeaveStairs();
        FellAt = _world.Tick;
        Stance = Stance.Prone;
        WantedVelocity = Velocity = Vector2.Zero;
        Activity = Activity.Idle;
        OrderedPlace = null;
        Duty = null;
        WasSeenFalling = _world.Soldiers.Any(other =>
            other.Squad.Player != Squad.Player && other.Knowledge.About(Id) is { IsVisible: true });
    }

    /// <summary>
    /// Time in a fight makes a man: after enough of it he counts as one step more experienced, with
    /// steadier nerves, more courage, sharper eyes and a surer aim. Returns true in the moment he does.
    /// </summary>
    internal bool Fight(float seconds)
    {
        var needed = Balance.Default.Experience[Experience].FightSeconds;
        if (needed <= 0 || Experience == Experience.Veteran) return false;
        FightSeconds += seconds;
        if (FightSeconds < needed) return false;
        FightSeconds = 0;
        Experience++;
        Condition.Grow(Experience);
        return true;
    }

    /// <summary>He puts his hands up for the given side. The squad goes on without him.</summary>
    internal void GiveUp(int captor)
    {
        Condition.GiveUp();
        Drop();
        (Captor, IsAway, WasSeenFalling) = (captor, true, true);
        if (Condition.Wound < Wound.Severe) (Stance, RaisedTo) = (Stance.Standing, null);
        WantedVelocity = Velocity = Vector2.Zero;
        Activity = Activity.Idle;
        OrderedPlace = null;
        Duty = null;
    }

    /// <summary>
    /// His own side has got him back. He stays away from his squad until he has walked back to it;
    /// badly wounded he lies where he is, as one of their wounded again.
    /// </summary>
    internal void Free()
    {
        Condition.Free();
        Drop();
        Captor = -1;
        WantedVelocity = Velocity = Vector2.Zero;
        if (Condition.Wound < Wound.Severe) WasSeenFalling = false;
        Reconsider();
    }

    /// <summary>Whoever goes down on the stairs ends up at their nearer end: nobody could get at him halfway up.</summary>
    internal void LeaveStairs()
    {
        if (Climbed is null) return;
        Climbed = null;
        if (_world.Map.HouseAt(Position)?.Stairs is { } stairs) Position = Storey > 0 ? stairs.Head : stairs.Foot;
        else Storey = 0;
    }

    /// <summary>He is pulled along or carried by another, also over stairs.</summary>
    internal void Follow(Soldier bearer, Vector2 place) => (Position, Storey, Climbed) = (place, bearer.Storey, bearer.Climbed);

    /// <summary>The house is gone and he lies on the ground.</summary>
    internal void ComeDown() => (Storey, Climbed, OrderedStorey, DestinationStorey) = (0, null, 0, 0);

    /// <summary>Others carry him away. Whoever follows him in the squad takes over the lead.</summary>
    internal void Evacuate()
    {
        Condition.Evacuate();
        FallDown();
        Squad.LosesLeader(this);
    }

    /// <summary>He is on his way to an aid station. The squad goes on without him.</summary>
    internal void TakeAway()
    {
        IsCarried = true;
        if (IsAway) return;
        IsAway = true;
        var wasSeen = WasSeenFalling;
        FallDown();
        WasSeenFalling = wasSeen;
        _world.Places.Release(this);
        Squad.LosesLeader(this);
    }

    /// <summary>A medic or an aid station has done all there is to do for him: he gets up again.</summary>
    internal void Treat()
    {
        var wasOut = !Condition.IsConscious;
        Condition.Treat();
        IsCarried = false;
        if (wasOut || IsAway)
        {
            Condition.Rest();
            WasSeenFalling = false;
            IsAway = true;
            Stance = Stance.Kneeling;
            WantedFacing = Facing;
            _world.Places.Reserve(this, Position, storey: Storey);
        }
        Reconsider();
    }

    private void Drop()
    {
        // A duty that was interrupted is taken up again from the start.
        if (Duty is { } duty && duty.Action == Action) duty.Action = null;
        Action?.End(this);
        Action = null;
        RaisedTo = null;
    }
}

/// <summary>A group of soldiers with fireteams, a leader and an order.</summary>
public sealed class Squad
{
    private const float CombatSeconds = 15;
    private const float IncomingSeconds = 5;
    private const float RejoinMetres = 30;

    private readonly World _world;
    private readonly List<Soldier> _members = [];
    private readonly Queue<int> _incoming = new();
    private Soldier? _leader;

    internal Squad(World world, int player, SquadType type)
    {
        _world = world;
        Id = world.Squads.Count;
        Player = player;
        Type = type;
        Tactics = new Tactics(world, this);
        Reasons = NewReasons();
        Queue = NewQueue();
    }

    public int Id { get; }
    public int Player { get; }
    public SquadType Type { get; }

    /// <summary>Everyone who ever belonged to the squad, including the fallen.</summary>
    public IReadOnlyList<Soldier> Members => _members;

    /// <summary>What the squad is the crew of, as long as that can drive.</summary>
    public Vehicle? Vehicle { get; internal set; }

    /// <summary>The vehicle it rides in or is about to get into, as a passenger.</summary>
    public Vehicle? Ride { get; internal set; }

    /// <summary>The first man who can still lead, or null when all are out of action.</summary>
    public Soldier? Leader => _leader;

    public Formation Formation { get; internal set; }

    /// <summary>What counts for every order that does not say otherwise.</summary>
    public Conduct Conduct { get; private set; } = Conduct.Standard;

    /// <summary>The last order, or null before the first one. It leaves nothing open.</summary>
    public Order? Order { get; internal set; }

    /// <summary>The mission the squad takes part in, which then gives it its orders.</summary>
    internal DrawnMission? Mission { get; set; }

    /// <summary>
    /// True for engineers from the order to put up a building until no building is left to be put
    /// up, or until they get another order. In between they go from one site to the next.
    /// </summary>
    internal bool IsBuilding { get; private set; }

    /// <summary>The number of the building they are at or on their way to, or -1.</summary>
    [field: IfMissing(-1)] internal int Site { get; private set; } = -1;

    /// <summary>Middle and facing of the last order, to return to after a fight.</summary>
    internal Vector2 OrderCentre { get; private set; }
    internal float OrderFacing { get; private set; }

    /// <summary>The way the squad takes to the places given out last, once the first man has found one. Only for the player to see.</summary>
    internal List<Vector2>? Way { get; private set; }

    /// <summary>The middle of the places given out last.</summary>
    internal Vector2 WayEnd { get; private set; }

    /// <summary>False after a halt: then the squad stays where a fight leaves it.</summary>
    internal bool HasDestination { get; private set; }

    /// <summary>Near shots at the squad within the last seconds, and the most there ever were in this fight.</summary>
    internal int IncomingLately
    {
        get
        {
            while (_incoming.TryPeek(out var tick) && _world.Tick - tick > World.Ticks(IncomingSeconds)) _incoming.Dequeue();
            return _incoming.Count;
        }
    }

    internal int IncomingPeak { get; private set; }

    /// <summary>Where the squad stood when it got its order: the place to fall back to.</summary>
    internal Vector2 Start { get; set; }

    internal Tactics Tactics { get; }

    /// <summary>What to tell the player when the squad does not do what he asked.</summary>
    [field: IfMissing(From = nameof(NewReasons))]
    internal Reasons Reasons { get; }

    private Reasons NewReasons() => new(_world, this);

    /// <summary>What the player wants it to do after what it is doing now.</summary>
    [field: IfMissing(From = nameof(NewQueue))]
    internal OrderQueue Queue { get; }

    private OrderQueue NewQueue() => new(_world, this);

    /// <summary>True for a squad a script knows by its name: its last man does not leave it for another one, and no stranger joins it.</summary>
    internal bool StaysTogether { get; set; }

    /// <summary>The squad its last man has gone over to, or -1 as long as it has men of its own.</summary>
    [field: IfMissing(-1)] internal int GoneTo { get; private set; } = -1;

    /// <summary>True after the leader fell, until the next man has taken over.</summary>
    public bool IsLeaderless => _world.Tick < Tactics.LeadsFrom;

    public FitMen Fit => new(_members);

    /// <summary>Middle of all who can still act.</summary>
    public Vector2 Centre
    {
        get
        {
            var (sum, count) = (Vector2.Zero, 0);
            foreach (var member in Fit) (sum, count) = (sum + member.Position, count + 1);
            return count == 0 ? _members[0].Position : sum / count;
        }
    }

    /// <summary>
    /// Where whoever was left behind goes to: the vehicle that has some of them on board, otherwise the middle of
    /// those who are together. Several who are missing would else draw the middle to themselves and stay there.
    /// </summary>
    internal Vector2 Gathering
    {
        get
        {
            if (Ride is { } ride && _members.Exists(man => man.Vehicle == ride)) return ride.Position;
            var (sum, count) = (Vector2.Zero, 0);
            foreach (var member in Fit)
                if (!member.IsLeftBehind) (sum, count) = (sum + member.Position, count + 1);
            return count == 0 ? Centre : sum / count;
        }
    }

    public bool IsInCombat => IsUnderFire(CombatSeconds) || HasFired(CombatSeconds);

    internal float AverageRemaining { get; private set; }
    internal int LastUnderFireTick { get; set; } = -100000;
    internal int LastGrenadeTick { get; set; } = -100000;

    internal bool IsUnderFire(float withinSeconds) => _world.Tick - LastUnderFireTick <= World.Ticks(withinSeconds);

    internal bool HasFired(float withinSeconds)
    {
        var since = _world.Tick - World.Ticks(withinSeconds);
        foreach (var member in _members)
            if (member.LastShotTick >= since) return true;
        return false;
    }

    internal void Add(Soldier soldier)
    {
        _members.Add(soldier);
        _leader ??= soldier;
        GoneTo = -1;
    }

    /// <summary>
    /// Takes in the last man of another squad for good. He walks over like a man who comes back
    /// from the aid station, and the squad does not count on him before he is there. His old
    /// squad keeps those who lie on the field, and is there again when one of them gets up.
    /// </summary>
    internal void TakeIn(Soldier man)
    {
        var old = man.Squad;
        old._members.Remove(man);
        if (old._leader == man) old._leader = null;
        old.Halt();
        old.GoneTo = Id;
        man.Squad = this;
        man.Fireteam = Enumerable.Range(0, Balance.Default.Squads[Type].Fireteams)
            .MinBy(team => _members.Count(member => member.Condition.IsAlive && member.Fireteam == team));
        (man.Duty, man.OrderedPlace, man.IsAway, man.IsJoining) = (null, null, true, true);
        _members.Add(man);
    }

    /// <summary>How many more men the squad has room for: as many as it has lost for good. Replacements are counted the same way.</summary>
    internal int Room => Balance.Default.Squads[Type].Size - _members.Count(member => member.Condition.IsAlive);

    internal void Take(ConductCommand command)
    {
        Conduct = command.Change(Conduct);
        // The order of the moment changes with it. The men stand in its formation already, so that stays.
        if (Order is { } order)
            Order = order with { Approach = command.Approach ?? order.Approach, Freedom = command.Freedom ?? order.Freedom, FireRule = command.FireRule ?? order.FireRule };
    }

    internal void Follow(Order order, Vector2 centre, float facing)
    {
        LeaveSites();
        if (Ride is not null)
        {
            _world.Vehicles.LetOut(this, order, centre, facing);
            return;
        }
        if (Vehicle is not null) _world.Vehicles.Hurry(Vehicle);
        Order = order;
        Formation = order.Formation ?? Conduct.Formation;
        Start = Centre;
        Tactics.Reset();
        Head(centre, facing);
        Assign([.. Fit], centre, facing, Formation);
    }

    /// <summary>Takes on a building, or with -1 whichever comes next once the squad has finished what it is at.</summary>
    internal void TakeSite(int structure) => (IsBuilding, Site) = (true, structure);

    /// <summary>The squad has been told to do something else, or nothing is left to be put up.</summary>
    internal void LeaveSites()
    {
        (IsBuilding, Site) = (false, -1);
        _world.Crossings.Leave(this);
    }

    /// <summary>Sets where the squad is to end up, without telling anyone to go yet.</summary>
    internal void Head(Vector2 centre, float facing)
    {
        (OrderCentre, OrderFacing) = (centre, facing);
        HasDestination = true;
        Reasons.NoteGoal(centre);
    }

    internal void Halt()
    {
        LeaveSites();
        if (Ride is not null && !_world.Vehicles.StopBoarding(this)) return;
        HasDestination = false;
        Way = null;
        Tactics.Reset();
        if (Vehicle is not null) _world.Vehicles.Halt(Vehicle);
        foreach (var soldier in Fit.Where(s => s.OrderedPlace is not null)) soldier.Receive(soldier.Position, soldier.Facing, soldier.Storey);
    }

    internal void NoteIncoming()
    {
        LastUnderFireTick = _world.Tick;
        _incoming.Enqueue(_world.Tick);
        IncomingPeak = Math.Max(IncomingPeak, IncomingLately);
    }

    internal void ForgetFight() => IncomingPeak = 0;

    /// <summary>
    /// Before the match begins: whoever was put at a nest, a trench, sandbags or a low wall stands there already
    /// as if the squad had been sent there. Elsewhere everyone stays where he is.
    /// </summary>
    internal void TakePosts(Vector2 centre, float facing)
    {
        if (Vehicle is not null || _world.Map.HouseAt(centre) is not null) return;
        if (_world.Works.NestAt(centre).Count == 0 && _world.Works.PostsAt(centre, _members.Count, this).Count == 0
            && _world.Works.BreastworkAt(centre, _members.Count, facing, this).Count == 0) return;
        Assign([.. _members], centre, facing, Formation);
        foreach (var man in _members) _world.Places.Release(man);
        foreach (var man in _members)
        {
            var place = man.OrderedPlace!.Value;
            _world.Places.Deploy(man, place);
            // Right behind sandbags he stands closer than in the middle of his cell.
            if (_world.Map.CellOf(man.Position) == _world.Map.CellOf(place) && _world.Map.IsSnug(place)) man.Position = man.Destination = place;
            man.OrderedPlace = null;
        }
        Start = Centre;
    }

    /// <summary>Gives everyone a place. Left men take left ones, so that nobody crosses another.</summary>
    internal void Assign(List<Soldier> men, Vector2 centre, float facing, Formation formation)
    {
        (Way, WayEnd) = (null, centre);
        if (Vehicle is not null)
        {
            _world.Vehicles.Drive(Vehicle, centre, facing);
            return;
        }
        if (_world.Map.HouseAt(centre) is { } house)
        {
            Occupy(men, house, centre, facing);
            return;
        }
        // The gun goes into the middle of the nest, and as many others as have room beside it.
        if (_world.Works.NestAt(centre) is [_, ..] nest)
        {
            men = [.. men.OrderBy(man => man.Weapon.Type == WeaponType.MachineGun ? 0 : 1).ThenBy(man => man.Id)];
            var isTaken = men.Count > 0 && _world.Soldiers.Any(man => man.Squad != this && man.Squad.Player == Player && man.Condition.IsConscious && Vector2.Distance(man.Position, nest[0]) < 0.6f);
            if (!isTaken)
            {
                for (var i = 0; i < Math.Min(nest.Count, men.Count); i++) men[i].Receive(nest[i], facing);
                men = [.. men.Skip(nest.Count)];
                if (men.Count == 0) return;
                centre -= Formations.Direction(facing) * 4;
            }
        }
        // In a trench or among holes everyone takes one, and under the roof of a dugout a place there.
        if (_world.Works.PostsAt(centre, men.Count, this) is [_, ..] posts)
        {
            // The farthest place goes first, to the man nearest to it: so nobody has to squeeze past another in the trench.
            men = [.. men];
            var from = men.Aggregate(Vector2.Zero, (sum, man) => sum + man.Position) / men.Count;
            foreach (var post in posts.OrderByDescending(post => Vector2.DistanceSquared(post, from)).ThenBy(post => post.Y).ThenBy(post => post.X))
            {
                var man = men.OrderBy(one => Vector2.DistanceSquared(one.Position, post)).ThenBy(one => one.Id).First();
                men.Remove(man);
                man.Receive(post, facing);
            }
            if (men.Count == 0) return;
            centre -= Formations.Direction(facing) * 4;
        }
        // Sent right behind sandbags or a low wall without being told where to look, the squad looks over them.
        if (Order is { Facing: null } && centre == OrderCentre && _world.Works.FacingOver(centre) is { } over) (facing, OrderFacing) = (over, over);
        // Sent to sandbags or a low wall, everyone who has room takes a place right behind them.
        if (_world.Works.BreastworkAt(centre, men.Count, facing, this) is [_, ..] breastwork)
        {
            men = [.. men];
            foreach (var post in breastwork.OrderBy(post => Vector2.Dot(post, Formations.Right(facing))).ThenBy(post => post.Y).ThenBy(post => post.X))
            {
                var man = men.OrderBy(one => Vector2.Dot(one.Position, Formations.Right(facing))).ThenBy(one => one.Id).First();
                men.Remove(man);
                man.Receive(post, facing);
            }
            if (men.Count == 0) return;
            centre -= Formations.Direction(facing) * 4;
        }
        var right = Formations.Right(facing);
        // Sent to a place beside a house, nobody goes inside.
        var slots = Formations.Slots(formation, men.Count, centre, facing).Select(_world.Map.Outside).OrderBy(slot => Vector2.Dot(slot, right));
        foreach (var (soldier, slot) in men.OrderBy(m => Vector2.Dot(m.Position, right)).ThenBy(m => m.Id).Zip(slots))
            soldier.Receive(_world.Places.KeepAshore(slot, centre), facing);
    }

    /// <summary>
    /// Sends the squad into a house. The gun and the first rifles take the windows that look the
    /// ordered way, the next ones fire out of the room behind them. One man each watches the sides
    /// and the rear. Whoever is left waits against the front wall beside the windows, out of the
    /// line of fire. The leader stays in the room.
    /// </summary>
    private void Occupy(List<Soldier> men, Building house, Vector2 centre, float facing)
    {
        var posts = HousePosts(house, centre, facing);
        var order = men.OrderBy(man => man.Weapon.Type == WeaponType.MachineGun ? 0 : 1).ThenBy(man => man.Id).ToList();
        var held = TakenByOthers(house);
        var waiting = new List<Soldier>();
        var next = 0;
        foreach (var man in order)
        {
            if ((man == _leader && order.Count > 1) || next >= posts.Count)
            {
                waiting.Add(man);
                continue;
            }
            man.Receive(posts[next].Place, posts[next].Facing, posts[next].Storey);
            held.Add((_world.Map.CellOf(posts[next].Place), posts[next].Storey));
            next++;
        }

        var inside = new Vector2(house.X + 1.5f, house.Z + 1.5f);
        var middle = Vector2.Clamp(centre, inside, inside + new Vector2(house.Width - 3, house.Depth - 3));
        // The leader stays in the room he was sent to. Whoever else has no window waits where
        // there is room, in the next room if this one is full: nobody lies on top of anybody.
        foreach (var man in waiting.OrderBy(man => man == _leader ? 0 : 1))
        {
            var place = WaitingPlace(house, middle, facing, held, man == _leader) ?? middle;
            held.Add((_world.Map.CellOf(place), 0));
            man.Receive(place, facing);
        }
    }

    /// <summary>How far from the next man somebody without a window waits if the house has the room for it.</summary>
    private const float RoomToWait = 2;

    /// <summary>
    /// A free place on the ground floor for a man who has no window: for the leader the nearest to
    /// the middle, for the others one with room around it and out of the line of the windows and
    /// doors that look the ordered way. Null when the house is full.
    /// </summary>
    private Vector2? WaitingPlace(Building house, Vector2 middle, float facing, HashSet<(int Cell, int Storey)> held, bool isLeader)
    {
        var map = _world.Map;
        var ahead = Formations.Direction(facing);
        var lines = house.Openings.Where(opening => opening.Storey == 0 && house.Outward(opening.X, opening.Z) is var (x, z) && (x, z) != (0, 0)
            && Vector2.Dot(new Vector2(x, z), ahead) > 0.5f).Select(opening => (opening.X, opening.Z, IsAlongX: house.Outward(opening.X, opening.Z).X != 0)).ToList();
        var others = held.Where(one => one.Storey == 0).Select(one => map.Centre(one.Cell)).ToList();
        (Vector2? Place, float Worth) best = (null, float.MinValue);
        for (var z = house.Z; z < house.Z + house.Depth; z++)
        {
            for (var x = house.X; x < house.X + house.Width; x++)
            {
                var cell = map.Index(x, z);
                if (!map.IsRoom(x, z) || !_world.Places.CanStandAt(x, z) || house.Stairs?.Covers(x, z) == true || held.Contains((cell, 0)) || _world.Places.IsTaken(cell)) continue;
                var place = map.Centre(cell);
                var room = others.Count == 0 ? RoomToWait : MathF.Min(RoomToWait, others.Min(other => Vector2.Distance(other, place)));
                var isInLine = lines.Exists(line => line.IsAlongX ? line.Z == z : line.X == x);
                // Room around him counts for most, then cover from what comes in at the front, then a short way.
                var worth = (isLeader ? 0 : room * 100 - (isInLine ? 50 : 0)) - Vector2.Distance(place, middle);
                if (worth > best.Worth) best = (place, worth);
            }
        }
        return best.Place;
    }

    /// <summary>The places in a house that men of other squads of the same side have or are on their way to.</summary>
    private HashSet<(int Cell, int Storey)> TakenByOthers(Building house)
    {
        var map = _world.Map;
        var cells = new HashSet<(int, int)>();
        foreach (var other in _world.Squads)
        {
            if (other == this || other.Player != Player) continue;
            foreach (var man in other.Members)
            {
                if (!man.Condition.IsConscious || man.Vehicle is not null) continue;
                // Until he has made up his mind the order is all that tells where he will stand.
                var (place, storey) = man.OrderedPlace is { } ordered ? (ordered, man.OrderedStorey) : (man.Destination, man.DestinationStorey);
                if (map.HouseAt(place) == house) cells.Add((map.CellOf(place), storey));
            }
        }
        return cells;
    }

    /// <summary>The house it was in or bound for is gone: whoever is left lies down in the rubble.</summary>
    internal void LosesHouse()
    {
        if (HasDestination) Assign([.. Fit], OrderCentre, OrderFacing, Formation);
        foreach (var soldier in Fit) soldier.Reconsider();
    }

    /// <summary>
    /// The places of a house in the order in which they are manned. The first ones look the ordered way,
    /// and the very first is one upstairs, for the gun: from there it sees and reaches furthest.
    /// </summary>
    private List<(Vector2 Place, float Facing, bool IsFront, int Storey)> HousePosts(Building house, Vector2 centre, float facing)
    {
        var ahead = Formations.Direction(facing);
        var map = _world.Map;
        var windows = house.Openings
            .Where(opening => opening.Kind == OpeningKind.Window && house.Outward(opening.X, opening.Z) is var (x, z) && (x, z) != (0, 0)
                && (opening.Storey == 0 ? house.Stairs?.Covers(opening.X - x, opening.Z - z) != true : house.UpstairsAt(opening.X, opening.Z) == Terrain.Window))
            .Select(opening =>
            {
                var (outX, outZ) = house.Outward(opening.X, opening.Z);
                var away = new Vector2(outX, outZ);
                return (Out: away, Place: new Vector2(opening.X + 0.5f, opening.Z + 0.5f), Facing: Formations.Facing(away), Front: Vector2.Dot(away, ahead), opening.Storey);
            })
            .OrderBy(o => Vector2.DistanceSquared(o.Place, centre)).ThenBy(o => o.Storey).ToList();
        var front = windows.Where(o => o.Front > 0.5f).ToList();
        if (front.FindIndex(o => o.Storey > 0) is > 0 and var upper)
        {
            front.Insert(0, front[upper]);
            front.RemoveAt(upper + 1);
        }
        var rear = windows.Where(o => o.Front < -0.5f).ToList();
        var sides = windows.Where(o => MathF.Abs(o.Front) <= 0.5f).ToList();
        // Of the side windows the first one on each side of the house.
        var flanks = sides.GroupBy(o => o.Out).Select(side => side.First()).ToList();

        var posts = new List<(Vector2 Place, float Facing, bool IsFront, int Storey)>();
        posts.AddRange(front.Select(o => (o.Place, o.Facing, true, o.Storey)));
        // A second man fires out of the room over the one at the window.
        // Not on a roof: there the parapet is all there is, and behind the man who kneels at it nothing covers a second one.
        foreach (var o in front)
        {
            var behind = o.Place - o.Out;
            if (!IsRoof(o.Storey) && IsRoom(behind, o.Storey)) posts.Add((behind, o.Facing, true, o.Storey));
        }
        posts.AddRange(flanks.Select(o => (o.Place, o.Facing, false, o.Storey)));
        posts.AddRange(rear.Take(1).Select(o => (o.Place, o.Facing, false, o.Storey)));
        // Against the wall between the windows no bullet finds a man, and the window is one step away.
        foreach (var o in front)
        {
            if (IsRoof(o.Storey)) continue;
            var along = new Vector2(-o.Out.Y, o.Out.X);
            foreach (var step in new[] { 1, -1 })
            {
                var place = o.Place - o.Out + along * step;
                var wall = place + o.Out;
                var isSafe = IsRoom(place, o.Storey)
                    && (o.Storey > 0 ? house.UpstairsAt((int)wall.X, (int)wall.Y) : map[(int)wall.X, (int)wall.Y]) == Terrain.Building;
                if (isSafe && !posts.Any(post => post.Place == place && post.Storey == o.Storey)) posts.Add((place, o.Facing, false, o.Storey));
            }
        }
        posts.AddRange(sides.Except(flanks).Select(o => (o.Place, o.Facing, false, o.Storey)));
        posts.AddRange(rear.Skip(1).Select(o => (o.Place, o.Facing, false, o.Storey)));
        // Two squads in one house share its windows: what the other one has is not handed out again.
        var taken = TakenByOthers(house);
        if (taken.Count > 0) posts.RemoveAll(post => taken.Contains((map.CellOf(post.Place), post.Storey)));
        return posts;

        bool IsRoof(int storey) => storey > 0 && house.HasTerrace;

        bool IsRoom(Vector2 place, int storey) => storey > 0
            ? house.UpstairsAt((int)place.X, (int)place.Y) == Terrain.Floor && Places.CanStandUpstairs(house, (int)place.X, (int)place.Y)
            : map.IsRoom((int)place.X, (int)place.Y);
    }

    /// <summary>
    /// In a house a place that fires towards the enemy does not stay empty: when its man is out
    /// of the fight, the one with the least important place takes over.
    /// </summary>
    internal void Reman()
    {
        const float PostReach = 0.6f;
        if (!HasDestination || _world.Map.HouseAt(OrderCentre) is not { } house) return;
        // Nobody is sent to a window a tank has under its gun.
        if (_world.Destruction.IsShelled(house, 30)) return;
        var posts = HousePosts(house, OrderCentre, OrderFacing);
        var men = Fit.Where(man => man != _leader && man.Condition.Pressure < Pressure.Paralysed).ToList();
        for (var i = 0; i < posts.Count && posts[i].IsFront; i++)
        {
            if (Holder(i) is not null || IsStillTaken(i)) continue;
            // From the back of the list, and whoever has no place at all goes first: of those the one who is nearest,
            // so that nobody crosses the house, past its doors, while another stands right beside the window.
            var spare = men.Where(man => !posts.Any(post => Holds(man, post.Place, post.Storey)))
                .OrderBy(man => man.Storey == posts[i].Storey ? 0 : 1).ThenBy(man => Vector2.DistanceSquared(man.Position, posts[i].Place)).ThenBy(man => man.Id).FirstOrDefault();
            for (var j = posts.Count - 1; j > i && spare is null; j--) spare = Holder(j);
            if (spare is null) return;
            spare.Receive(posts[i].Place, posts[i].Facing, posts[i].Storey);
        }

        Soldier? Holder(int post) => men.FirstOrDefault(man => Holds(man, posts[post].Place, posts[post].Storey));

        // A man whom the fire has frozen at his window, or who sits there wounded, still fills it: nobody gets in
        // beside him. Sent there all the same, the next one would stand behind him, be sent again and again,
        // and with every turn somebody else would cross the room for it.
        bool IsStillTaken(int post) => Members.Any(man => man.Condition.IsConscious && !men.Contains(man) && man != _leader
            && man.Storey == posts[post].Storey && Vector2.Distance(man.Position, posts[post].Place) < PostReach);

        // A place belongs to the man who is on his way there, and to the one who has arrived:
        // on arrival his order is done, so only where he stands tells that the place is his.
        bool Holds(Soldier man, Vector2 place, int storey) => man.OrderedPlace is { } ordered ? ordered == place && man.OrderedStorey == storey
            : man.Storey == storey && Vector2.Distance(man.Position, place) < PostReach;
    }

    /// <summary>
    /// Ordered into a house, nobody stays outside for good: whoever has no place any more and
    /// can walk gets one inside again.
    /// </summary>
    internal void CallIn()
    {
        if (!HasDestination || _world.Map.HouseAt(OrderCentre) is not { } house) return;
        var inside = new Vector2(house.X + 1.5f, house.Z + 1.5f);
        var room = Vector2.Clamp(OrderCentre, inside, inside + new Vector2(house.Width - 3, house.Depth - 3));
        foreach (var man in Fit)
        {
            if (man.OrderedPlace is not null || _world.Map.HouseAt(man.Position) == house) continue;
            if (man.Condition.Spirit == Spirit.Broken || man.Condition.Pressure >= Pressure.Pinned || man.Duty is not null) continue;
            man.Receive(room, OrderFacing);
        }
    }

    /// <summary>So far from the others a man is on his own.</summary>
    private const float StrayMetres = 15;

    /// <summary>Whoever has a house or a trench to sit in may be further off: he may well hold a part of the position.</summary>
    private const float ShelteredStrayMetres = 20;

    /// <summary>
    /// After a fight nobody stays for good where he ran to for cover or in fear: whoever is far from the others
    /// and has nothing else to do walks back to them. They gather around the one who is nearest to all the others.
    /// </summary>
    /// <returns>False as long as somebody is not yet fit to go.</returns>
    internal bool CallTogether()
    {
        if (Ride is not null) return true;
        var fit = Fit.Where(man => man is { IsAway: false, Vehicle: null }).ToList();
        if (fit.Count < 2) return true;
        var middle = fit.MinBy(man => fit.Sum(other => Vector2.Distance(other.Position, man.Position)))!.Position;
        var isDone = true;
        foreach (var man in fit)
        {
            if (man.Condition.Wound == Wound.Severe) continue;
            if (Vector2.Distance(man.Position, middle) <= (_world.IsSheltered(man.Position) ? ShelteredStrayMetres : StrayMetres)) continue;
            if (man.OrderedPlace is not null || man.Duty is not null) continue;
            if (man.Condition.Spirit == Spirit.Broken || man.Condition.Pressure > Pressure.Calm || man.Climbed is not null) isDone = false;
            else man.Receive(_world.Map.Outside(middle), OrderFacing);
        }
        return isDone;
    }

    internal void NoteWay(List<Vector2> way) => Way ??= way;

    /// <summary>Passes the lead on when the fallen man had it.</summary>
    internal bool LosesLeader(Soldier fallen)
    {
        if (_leader != fallen) return false;
        var values = Balance.Default.Tactics;
        // The deputy leads the second fireteam. Behind him nobody is prepared for it.
        var deputy = _members.FirstOrDefault(m => m.Fireteam > 0) ?? _members[Math.Min(1, _members.Count - 1)];
        _leader = deputy.Condition.IsConscious && !deputy.IsAway ? deputy : Fit.FirstOrDefault();
        var seconds = _leader != deputy ? values.NextManSeconds
            : deputy.Condition.Pressure >= Pressure.Pinned ? values.PinnedDeputySeconds : values.DeputySeconds;
        Tactics.LeadsFrom = _world.Tick + World.Ticks(seconds);
        return true;
    }

    /// <summary>Somebody who is there takes over when the leader was left behind. All of them saw it, so nobody is at a loss.</summary>
    internal void PassLead()
    {
        if (_leader is { IsLeftBehind: true }) _leader = Fit.FirstOrDefault(man => !man.IsLeftBehind) ?? _leader;
    }

    /// <summary>A man comes back from the aid station. If nobody else is left, the squad is there again with him.</summary>
    internal void Regain(Soldier man)
    {
        if (_leader is null)
        {
            _leader = man;
            Tactics.LeadsFrom = _world.Tick;
            Halt();
            GoneTo = -1;
        }
        // On board there is no place for him to go to but the ramp, and least of all the one from before the ride.
        if (Ride is not null) man.OrderedPlace = null;
        // All the way to the others, and not only until he can see them.
        else if (man.IsLeftBehind) man.Receive(_world.Map.Outside(Gathering), OrderFacing);
        else if (HasDestination) man.Receive(Vector2.Distance(OrderCentre, Centre) < RejoinMetres ? OrderCentre : Centre, OrderFacing);
        else man.OrderedPlace = null;
    }

    internal void MeasureProgress()
    {
        var sum = 0f;
        var count = 0;
        foreach (var member in _members)
        {
            if (member.Action is not MoveAction { Kind: ActionKind.FollowOrder } move) continue;
            move.Measure(member);
            if (move.RemainingDistance is not { } remaining) continue;
            sum += remaining;
            count++;
        }
        AverageRemaining = count == 0 ? 0 : sum / count;
    }
}

/// <summary>The men of a squad who can still act. Asked for all the time, so that a loop over them takes no memory.</summary>
public readonly struct FitMen(List<Soldier> members) : IEnumerable<Soldier>
{
    public Enumerator GetEnumerator() => new(members);

    IEnumerator<Soldier> IEnumerable<Soldier>.GetEnumerator() => GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Goes through the men one after the other.</summary>
    public struct Enumerator(List<Soldier> members) : IEnumerator<Soldier>
    {
        private List<Soldier>.Enumerator _all = members.GetEnumerator();

        public readonly Soldier Current => _all.Current;

        readonly object System.Collections.IEnumerator.Current => Current;

        public bool MoveNext()
        {
            while (_all.MoveNext())
                if (_all.Current.Condition.IsConscious && !_all.Current.IsAway) return true;
            return false;
        }

        public readonly void Reset() => throw new NotSupportedException();

        public readonly void Dispose() { }
    }
}
