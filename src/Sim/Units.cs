using System.Numerics;

namespace Bounding.Sim;

public enum SquadType : byte
{
    Rifle,
    MachineGun,
    Engineer,
    Medic,
}

public enum Gait : byte
{
    Walk,
    Run,
}

public enum Activity : byte
{
    Idle,
    Walking,
    Running,
    Climbing,
}

public sealed class Soldier
{
    public required int Id { get; init; }
    public required int SquadId { get; init; }
    public required int Player { get; init; }

    /// <summary>Individual pace, so that a squad does not march in lockstep.</summary>
    public required float Pace { get; init; }

    public Vector2 Position { get; internal set; }
    public Vector2 Velocity { get; internal set; }
    public float Facing { get; internal set; }
    public Activity Activity { get; internal set; }

    /// <summary>Where the soldier is going, or standing when idle.</summary>
    public Vector2 Destination { get; internal set; }

    public bool IsUnderway { get; internal set; }

    internal float FinalFacing;
    internal Gait Gait;
    internal bool NeedsPath;
    internal List<Vector2> Path = [];
    internal int PathStep;
    internal int StuckTicks;
    internal float RemainingDistance;
}

public sealed class Squad
{
    public required int Id { get; init; }
    public required int Player { get; init; }
    public required SquadType Type { get; init; }
    public List<Soldier> Members { get; } = [];
    public Formation Formation { get; internal set; }

    public static int Size(SquadType type) => type switch
    {
        SquadType.Rifle => 8,
        SquadType.MachineGun => 3,
        SquadType.Engineer => 4,
        SquadType.Medic => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public Vector2 Centre
    {
        get
        {
            var sum = Vector2.Zero;
            foreach (var member in Members) sum += member.Position;
            return sum / Members.Count;
        }
    }
}
