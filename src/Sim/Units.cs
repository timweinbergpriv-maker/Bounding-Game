using System.Numerics;

namespace Bounding.Sim;

public enum SquadType : byte
{
    Rifle,
    MachineGun,
    Engineer,
    Medic,
}

public enum Stance : byte
{
    Standing,
    Kneeling,
    Prone,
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

    internal Soldier(World world, Squad squad, int fireteam, WeaponType weapon, uint seed)
    {
        _world = world;
        Id = world.Soldiers.Count;
        Squad = squad;
        Fireteam = fireteam;
        Random = new RandomStream(seed, Id);
        var spread = Balance.Default.Movement.PaceSpread;
        Pace = 1 - spread + 2 * spread * Random.Next();
        Condition = new Condition(Random);
        Weapon = new Weapon(weapon);
        _mind = new Mind(world, this);
    }

    public int Id { get; }
    public Squad Squad { get; }
    public int Fireteam { get; }

    /// <summary>Individual pace, so that a squad does not march in lockstep.</summary>
    public float Pace { get; }

    public Condition Condition { get; }
    public Weapon Weapon { get; }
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

    /// <summary>Takes the stance and height that bring his eyes to the given level.</summary>
    internal void RaiseTo(float eyeHeight)
    {
        var stances = Balance.Default.Postures.StanceEyeHeights;
        Stance = eyeHeight <= stances[Stance.Prone] ? Stance.Prone
            : eyeHeight < stances[Stance.Standing] ? Stance.Kneeling
            : Stance.Standing;
        RaisedTo = eyeHeight;
    }

    /// <summary>Ducks from a firing position without lying down behind cover.</summary>
    internal void LowerTo(float eyeHeight)
    {
        Stance = eyeHeight <= Balance.Default.Postures.StanceEyeHeights[Stance.Prone] ? Stance.Prone : Stance.Kneeling;
        RaisedTo = null;
    }

    internal Vector3 Above(float height) =>
        new(Position.X, _world.Map.HeightAt(Position) + height, Position.Y);

    internal void Act()
    {
        if (!Condition.IsConscious) return;
        _mind.Think();
        if (Action?.Step(this) is ActionStatus.Done or ActionStatus.Failed) Drop();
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
        WasSeenFalling = _world.Soldiers.Any(other =>
            other.Squad.Player != Squad.Player && other.Knowledge.About(Id) is { IsVisible: true });
    }

    private void Drop()
    {
        Action?.End(this);
        Action = null;
        RaisedTo = null;
    }
}

/// <summary>A group of soldiers with fireteams, a leader and an order.</summary>
public sealed class Squad
{
    private const float CombatSeconds = 15;

    private readonly World _world;
    private readonly List<Soldier> _members = [];
    private Soldier? _leader;

    internal Squad(World world, int player, SquadType type)
    {
        _world = world;
        Id = world.Squads.Count;
        Player = player;
        Type = type;
    }

    public int Id { get; }
    public int Player { get; }
    public SquadType Type { get; }

    /// <summary>Everyone who ever belonged to the squad, including the fallen.</summary>
    public IReadOnlyList<Soldier> Members => _members;

    /// <summary>The first man who can still lead, or null when all are out of action.</summary>
    public Soldier? Leader => _leader;

    public Formation Formation { get; internal set; }

    /// <summary>The last order, or null before the first one.</summary>
    public Order? Order { get; internal set; }

    public IEnumerable<Soldier> Fit => _members.Where(member => member.Condition.IsConscious);

    /// <summary>Middle of all who can still act.</summary>
    public Vector2 Centre
    {
        get
        {
            var fit = Fit.ToList();
            return fit.Count == 0
                ? _members[0].Position
                : fit.Aggregate(Vector2.Zero, (sum, member) => sum + member.Position) / fit.Count;
        }
    }

    public bool IsInCombat => IsUnderFire(CombatSeconds) || HasFired(CombatSeconds);

    internal float AverageRemaining { get; private set; }
    internal int LastUnderFireTick { get; set; } = -100000;

    internal bool IsUnderFire(float withinSeconds) => _world.Tick - LastUnderFireTick <= World.Ticks(withinSeconds);

    internal bool HasFired(float withinSeconds) =>
        _members.Any(member => _world.Tick - member.LastShotTick <= World.Ticks(withinSeconds));

    internal void Add(Soldier soldier)
    {
        _members.Add(soldier);
        _leader ??= soldier;
    }

    /// <summary>Passes the lead on when the fallen man had it.</summary>
    internal bool LosesLeader(Soldier fallen)
    {
        if (_leader != fallen) return false;
        _leader = Fit.FirstOrDefault();
        return true;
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
