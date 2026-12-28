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

/// <summary>The basic unit of the game. He moves, and later sees and decides, on his own.</summary>
public sealed class Soldier
{
    internal Soldier(int id, Squad squad, int fireteam, uint seed)
    {
        Id = id;
        Squad = squad;
        Fireteam = fireteam;
        Random = new RandomStream(seed, id);
        var spread = Balance.Default.Movement.PaceSpread;
        Pace = 1 - spread + 2 * spread * Random.Next();
    }

    public int Id { get; }
    public Squad Squad { get; }
    public int Fireteam { get; }

    /// <summary>Individual pace, so that a squad does not march in lockstep.</summary>
    public float Pace { get; }

    public Vector2 Position { get; internal set; }
    public Vector2 Velocity { get; internal set; }
    public float Facing { get; internal set; }
    public Stance Stance { get; internal set; }
    public Activity Activity { get; internal set; }

    /// <summary>The place reserved for him: where he is going, or standing when idle.</summary>
    public Vector2 Destination { get; internal set; }

    /// <summary>What he is doing, or null when he has nothing to do.</summary>
    public SoldierAction? Action { get; private set; }

    internal RandomStream Random { get; }
    internal Vector2 WantedVelocity { get; set; }
    internal float WantedFacing { get; set; }

    internal void Begin(SoldierAction action)
    {
        Action?.Cancel(this);
        Action = action;
        action.Start(this);
    }

    internal void Act()
    {
        if (Action?.Step(this) is ActionStatus.Done or ActionStatus.Failed) Action = null;
        if (Action is null) WantedVelocity = Vector2.Zero;
    }
}

/// <summary>A group of soldiers with fireteams, a leader and an order.</summary>
public sealed class Squad
{
    private readonly List<Soldier> _members = [];

    internal Squad(int id, int player, SquadType type)
    {
        Id = id;
        Player = player;
        Type = type;
    }

    public int Id { get; }
    public int Player { get; }
    public SquadType Type { get; }
    public IReadOnlyList<Soldier> Members => _members;
    public Soldier Leader => _members[0];
    public Formation Formation { get; internal set; }

    /// <summary>The last order, or null before the first one.</summary>
    public Order? Order { get; internal set; }

    public Vector2 Centre => _members.Aggregate(Vector2.Zero, (sum, member) => sum + member.Position) / _members.Count;

    internal float AverageRemaining { get; private set; }

    internal void Add(Soldier soldier) => _members.Add(soldier);

    internal void MeasureProgress()
    {
        var sum = 0f;
        var count = 0;
        foreach (var member in _members)
        {
            if (member.Action is not MoveAction move) continue;
            move.Measure(member);
            if (move.RemainingDistance is not { } remaining) continue;
            sum += remaining;
            count++;
        }
        AverageRemaining = count == 0 ? 0 : sum / count;
    }
}
