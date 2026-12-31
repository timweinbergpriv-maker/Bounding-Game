namespace Bounding.Sim;

public enum SquadType : byte
{
    Rifle,
    MachineGun,
    Engineer,
    Medic,
    AntiTank,
    Drone,
    Jammer,
    Mortar,
    Marksman,

    /// <summary>The crew of an armoured carrier.</summary>
    Carrier,
    Tank,

    /// <summary>The crew of an infantry fighting vehicle.</summary>
    FightingVehicle,

    /// <summary>The crew of an armoured vehicle with a radar and a gun against drones.</summary>
    AntiAir,
}

/// <summary>What a kind of squad is there for. Leaders, missions and the computer player go by this, not by the kind itself.</summary>
public enum SquadPart : byte
{
    /// <summary>Goes in and takes places.</summary>
    Assault,

    /// <summary>Fights from where it overlooks the enemy, and does not storm.</summary>
    Support,

    /// <summary>Works from behind the others and keeps out of the fight, such as a crew with equipment.</summary>
    Rear,

    /// <summary>Looks after the wounded.</summary>
    Aid,

    /// <summary>Sits in an armoured vehicle and goes only where the player sends it.</summary>
    Armour,
}

/// <summary>What a man carries besides his weapon. What it can do is written where it is used.</summary>
public enum GearType : byte
{
    None,

    /// <summary>A shoulder launcher with rockets against vehicles, houses and positions.</summary>
    Launcher,

    /// <summary>A light mortar for targets that others see and report.</summary>
    Mortar,

    /// <summary>The gun of a tank, which belongs to whoever commands it.</summary>
    Cannon,

    /// <summary>The automatic gun of a fighting vehicle, with small shells.</summary>
    Autocannon,

    /// <summary>The fast gun of an anti-aircraft vehicle.</summary>
    AirGun,
}

/// <summary>A piece of equipment with what is left to use up.</summary>
public sealed class Gear(GearType type)
{
    public GearType Type { get; } = type;
    public GearValues Values => Balance.Default.Gear[Type];

    /// <summary>How often it can still be used.</summary>
    public int Left { get; internal set; } = Balance.Default.Gear[type].Supply;

    /// <summary>From this tick on it can be used again.</summary>
    internal int ReadyFrom { get; set; }

    /// <summary>So many shells of a burst are out already.</summary>
    internal int InBurst { get; set; }

    /// <summary>From this tick on the next round can be fetched from the stores.</summary>
    internal int RefillFrom { get; set; }
}

public static class SquadKinds
{
    /// <summary>True for the guns that are built into a vehicle.</summary>
    public static bool IsCannon(this GearType type) => type is GearType.Cannon or GearType.Autocannon or GearType.AirGun;

    public static SquadPart Part(this SquadType type) => Balance.Default.Squads[type].Part;

    /// <summary>True for squads that go where the enemy is. The others stay behind them.</summary>
    public static bool IsFighting(this SquadType type) => type.Part() is SquadPart.Assault or SquadPart.Support;
}

/// <summary>The squads a building has been asked for, the first one in training. Two are equal when their squads are.</summary>
public readonly struct SquadQueue(params SquadType[] types) : IEquatable<SquadQueue>
{
    public IReadOnlyList<SquadType> Types => types ?? [];

    public int Count => Types.Count;

    /// <summary>The one in training, or null.</summary>
    public SquadType? First => Count == 0 ? null : Types[0];

    public int CountOf(SquadType type) => Types.Count(queued => queued == type);

    public bool Equals(SquadQueue other) => Types.SequenceEqual(other.Types);
    public override bool Equals(object? other) => other is SquadQueue queue && Equals(queue);
    public override int GetHashCode() => Types.Aggregate(0, HashCode.Combine);
    public override string ToString() => string.Join(", ", Types);
}
