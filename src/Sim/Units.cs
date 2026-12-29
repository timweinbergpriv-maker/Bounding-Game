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
public sealed record Recruit(string? Name, Experience Experience);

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
    public Experience Experience { get; }
    public Squad Squad { get; }
    public int Fireteam { get; }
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
    public float Facing { get; internal set; }
    public Stance Stance { get; internal set; }
    public Activity Activity { get; internal set; }

    /// <summary>The place reserved for him: where he is going, or standing when idle.</summary>
    public Vector2 Destination { get; internal set; }

    /// <summary>His place in the ordered formation, until he has reached it.</summary>
    public Vector2? OrderedPlace { get; internal set; }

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

    internal float OrderedFacing { get; set; }

    /// <summary>What he is doing, or null when he has nothing to do.</summary>
    public SoldierAction? Action { get; private set; }

    /// <summary>Eye height above the ground while he looks or shoots over something.</summary>
    internal float? RaisedTo { get; set; }

    public float EyeHeight => RaisedTo ?? Balance.Default.Postures.StanceEyeHeights[Stance];
    public float TopHeight => EyeHeight + Balance.Default.Postures.Headroom;
    internal Vector3 Eyes => Above(EyeHeight);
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
    /// Ducks from a firing position. Whoever fired over a sill or a low wall goes down behind it
    /// altogether; whoever had to stand up for it kneels.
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
        new(Position.X, _world.Map.HeightAt(Position) + height, Position.Y);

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
    internal void Receive(Vector2 place, float facing)
    {
        OrderedPlace = place;
        OrderedFacing = facing;
        if (Action?.Kind == ActionKind.FollowOrder) Drop();
        Reconsider();
    }

    /// <summary>Makes him decide anew at once instead of at his next regular turn.</summary>
    internal void Reconsider() => _mind.IsUrgent = true;

    /// <summary>The reflex to the first near shot.</summary>
    internal void Startle()
    {
        if (Action is { IsInterruptible: false }) return;
        Stance = Stance.Prone;
        Reconsider();
    }

    internal void FallDown()
    {
        Drop();
        Stance = Stance.Prone;
        WantedVelocity = Velocity = Vector2.Zero;
        Activity = Activity.Idle;
        OrderedPlace = null;
        Duty = null;
        WasSeenFalling = _world.Soldiers.Any(other =>
            other.Squad.Player != Squad.Player && other.Knowledge.About(Id) is { IsVisible: true });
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
            _world.Places.Reserve(this, Position);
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
    }

    internal void Take(ConductCommand command)
    {
        Conduct = command.Change(Conduct);
        // The order of the moment changes with it. The men stand in its formation already, so that stays.
        if (Order is { } order)
            Order = order with { Approach = command.Approach ?? order.Approach, Freedom = command.Freedom ?? order.Freedom, FireRule = command.FireRule ?? order.FireRule };
    }

    internal void Follow(Order order, Vector2 centre, float facing)
    {
        if (Ride is not null)
        {
            _world.Vehicles.LetOut(this, order, centre, facing);
            return;
        }
        Order = order;
        Formation = order.Formation ?? Conduct.Formation;
        Start = Centre;
        Tactics.Reset();
        Head(centre, facing);
        Assign([.. Fit], centre, facing, Formation);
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
        if (Ride is not null && !_world.Vehicles.StopBoarding(this)) return;
        HasDestination = false;
        Way = null;
        Tactics.Reset();
        if (Vehicle is not null) _world.Vehicles.Halt(Vehicle);
        foreach (var soldier in Fit.Where(s => s.OrderedPlace is not null)) soldier.Receive(soldier.Position, soldier.Facing);
    }

    internal void NoteIncoming()
    {
        LastUnderFireTick = _world.Tick;
        _incoming.Enqueue(_world.Tick);
        IncomingPeak = Math.Max(IncomingPeak, IncomingLately);
    }

    internal void ForgetFight() => IncomingPeak = 0;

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
        var next = 0;
        foreach (var man in order)
        {
            if ((man == _leader && order.Count > 1) || next >= posts.Count)
            {
                var inside = new Vector2(house.X + 1.5f, house.Z + 1.5f);
                man.Receive(Vector2.Clamp(centre, inside, inside + new Vector2(house.Width - 3, house.Depth - 3)), facing);
                continue;
            }
            man.Receive(posts[next].Place, posts[next].Facing);
            next++;
        }
    }

    /// <summary>The house it was in or bound for is gone: whoever is left lies down in the rubble.</summary>
    internal void LosesHouse()
    {
        if (HasDestination) Assign([.. Fit], OrderCentre, OrderFacing, Formation);
        foreach (var soldier in Fit) soldier.Reconsider();
    }

    /// <summary>The places of a house in the order in which they are manned. The first ones look the ordered way.</summary>
    private List<(Vector2 Place, float Facing, bool IsFront)> HousePosts(Building house, Vector2 centre, float facing)
    {
        var ahead = Formations.Direction(facing);
        var map = _world.Map;
        var windows = house.Openings
            .Where(opening => opening is { Storey: 0, Kind: OpeningKind.Window } && house.Outward(opening.X, opening.Z) != (0, 0))
            .Select(opening =>
            {
                var (outX, outZ) = house.Outward(opening.X, opening.Z);
                var away = new Vector2(outX, outZ);
                return (Out: away, Place: new Vector2(opening.X + 0.5f, opening.Z + 0.5f), Facing: Formations.Facing(away), Front: Vector2.Dot(away, ahead));
            })
            .OrderBy(o => Vector2.DistanceSquared(o.Place, centre)).ToList();
        var front = windows.Where(o => o.Front > 0.5f).ToList();
        var rear = windows.Where(o => o.Front < -0.5f).ToList();
        var sides = windows.Where(o => MathF.Abs(o.Front) <= 0.5f).ToList();
        // Of the side windows the first one on each side of the house.
        var flanks = sides.GroupBy(o => o.Out).Select(side => side.First()).ToList();

        var posts = new List<(Vector2 Place, float Facing, bool IsFront)>();
        posts.AddRange(front.Select(o => (o.Place, o.Facing, true)));
        // A second man fires out of the room over the one at the window.
        foreach (var o in front)
        {
            var behind = o.Place - o.Out;
            if (map.IsRoom((int)behind.X, (int)behind.Y)) posts.Add((behind, o.Facing, true));
        }
        posts.AddRange(flanks.Select(o => (o.Place, o.Facing, false)));
        posts.AddRange(rear.Take(1).Select(o => (o.Place, o.Facing, false)));
        // Against the wall between the windows no bullet finds a man, and the window is one step away.
        foreach (var o in front)
        {
            var along = new Vector2(-o.Out.Y, o.Out.X);
            foreach (var step in new[] { 1, -1 })
            {
                var place = o.Place - o.Out + along * step;
                var wall = place + o.Out;
                var isSafe = map.IsRoom((int)place.X, (int)place.Y) && map[(int)wall.X, (int)wall.Y] == Terrain.Building;
                if (isSafe && !posts.Any(post => post.Place == place)) posts.Add((place, o.Facing, false));
            }
        }
        posts.AddRange(sides.Except(flanks).Select(o => (o.Place, o.Facing, false)));
        posts.AddRange(rear.Skip(1).Select(o => (o.Place, o.Facing, false)));
        return posts;
    }

    /// <summary>
    /// In a house a place that fires towards the enemy does not stay empty: when its man is out
    /// of the fight, the one with the least important place takes over.
    /// </summary>
    internal void Reman()
    {
        const float PostReach = 0.6f;
        if (!HasDestination || _world.Map.HouseAt(OrderCentre) is not { } house) return;
        var posts = HousePosts(house, OrderCentre, OrderFacing);
        var men = Fit.Where(man => man != _leader && man.Condition.Pressure < Pressure.Paralysed).ToList();
        for (var i = 0; i < posts.Count && posts[i].IsFront; i++)
        {
            if (Holder(i) is not null) continue;
            // From the back of the list, and whoever has no place at all goes first.
            var spare = men.FirstOrDefault(man => !posts.Any(post => Holds(man, post.Place)));
            for (var j = posts.Count - 1; j > i && spare is null; j--) spare = Holder(j);
            if (spare is null) return;
            spare.Receive(posts[i].Place, posts[i].Facing);
        }

        Soldier? Holder(int post) => men.FirstOrDefault(man => Holds(man, posts[post].Place));

        // A place belongs to the man who is on his way there, and to the one who has arrived:
        // on arrival his order is done, so only where he stands tells that the place is his.
        bool Holds(Soldier man, Vector2 place) =>
            man.OrderedPlace is { } ordered ? ordered == place : Vector2.Distance(man.Position, place) < PostReach;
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

    /// <summary>A man comes back from the aid station. If nobody else is left, the squad is there again with him.</summary>
    internal void Regain(Soldier man)
    {
        if (_leader is null)
        {
            _leader = man;
            Tactics.LeadsFrom = _world.Tick;
            Halt();
        }
        if (HasDestination) man.Receive(Vector2.Distance(OrderCentre, Centre) < RejoinMetres ? OrderCentre : Centre, OrderFacing);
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
