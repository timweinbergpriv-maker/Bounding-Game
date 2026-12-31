using System.Numerics;

namespace Bounding.Sim;

/// <summary>Something short that happened during a tick.</summary>
public abstract record SimEvent;

public sealed record ShotEvent(int SoldierId, WeaponType Weapon, Vector3 From, Vector3 To, bool HitSomeone) : SimEvent;

/// <summary>Something a soldier shouts, for the ears of the player.</summary>
public sealed record CallEvent(int SoldierId, string Text) : SimEvent;

/// <summary>
/// What a squad says over the radio, without its name. The words are spoken exactly as they are
/// written here, one or more sentences. ToSquad is the squad it answers, or null when it speaks to all.
/// </summary>
public sealed record RadioEvent(int SoldierId, string Text, int? ToSquad = null) : SimEvent;

public sealed record CasualtyEvent(int SoldierId, Wound Wound) : SimEvent;

/// <summary>A hand grenade leaves the hand and lands after the given seconds. It goes off later.</summary>
public sealed record GrenadeEvent(int SoldierId, Vector3 From, Vector3 To, float Seconds) : SimEvent;

/// <summary>A rocket leaves its launcher and flies straight to where it hits something, for the given seconds.</summary>
public sealed record RocketEvent(int SoldierId, Vector3 From, Vector3 To, float Seconds) : SimEvent;

/// <summary>A mortar bomb leaves its tube and comes down after the given seconds.</summary>
public sealed record MortarEvent(int SoldierId, Vector3 From, Vector3 To, float Seconds) : SimEvent;

/// <summary>The gun of a tank goes off. Seconds is how long the shell flies.</summary>
public sealed record CannonEvent(int SoldierId, Vector3 From, Vector3 To, float Seconds, [field: IfMissing(false)] bool IsAutomatic = false) : SimEvent;

/// <summary>Something struck a vehicle: it went through the armour, or did next to nothing to it.</summary>
public sealed record ArmourEvent(Vector3 Position, bool IsThrough) : SimEvent;

/// <summary>A heavy shell from off the map is heard coming down, for the given seconds.</summary>
public sealed record IncomingEvent(Vector3 Position, float Seconds) : SimEvent;

/// <summary>
/// A blast throws a man away, whether he comes off alive or not. From and To are on the ground: where he stood and
/// where he comes to lie, which are the same when a wall holds him. Force runs from 0 to 3.
/// </summary>
public sealed record ThrownEvent(int SoldierId, Vector3 From, Vector3 To, Vector3 BlastPosition, float Force) : SimEvent;

/// <summary>Something goes off.</summary>
public sealed record BlastEvent(Vector3 Position, Explosive Explosive) : SimEvent;

/// <summary>
/// What the owner knows about one of his men beyond what everyone can see. GearLeft is how often he can still use his gear.
/// GoesUpstairs is true when his destination is on the upper floor of a house. Experience grows with the time he spends in fights.
/// </summary>
public sealed record SoldierDetails(
    Vector2 Destination, Pressure Pressure, Spirit Spirit, float Stamina, bool IsBleeding,
    int Rounds, int SpareMagazines, string? Doing, ActionKind? Action, int GearLeft = 0, bool IsTended = false, bool GoesUpstairs = false,
    Experience Experience = Experience.Settled);

/// <summary>
/// Height is the visible height of the body in metres. Lift is how far his feet are above the
/// ground as it lies: below zero in a hole or a trench. Details are null for enemies. Gesture is
/// what anyone sees him do, so it is there for enemies in view as well. Aboard he sits in a vehicle and is not seen himself.
/// KnockedDown is true while a blast has him lying on the ground, able to do nothing, although he is still in the fight.
/// Rest says what he lays his rifle on while he is up at an edge and looks over it, and RestHeight how high that edge
/// stands above his feet. Ducked behind it, or anywhere else, Rest is None.
/// </summary>
/// <summary>What a man lays his rifle on: the sill of a window, the rim of a hole or trench, sandbags or a low wall.</summary>
public enum Rest
{
    None,
    Sill,
    Rim,
    Sandbags,
    Wall,
}

/// <summary>An edge to fire over, and how high it stands above the feet of the man behind it.</summary>
public readonly record struct Edge(Rest Kind, float Height);

public readonly record struct SoldierState(
    int Id, int SquadId, int Player, WeaponType Weapon, Vector2 Position, float Facing, Stance Stance, float Height,
    Activity Activity, Wound Wound, SoldierDetails? Details, float Lift = 0, Gesture Gesture = Gesture.None,
    GearType Gear = GearType.None, bool IsAboard = false, bool KnockedDown = false, Rest Rest = Rest.None, float RestHeight = 0)
{
    /// <summary>True for a man who takes part in the fight: neither out of action nor a prisoner.</summary>
    public bool IsFit => Wound < Wound.Critical && Gesture != Gesture.GivenUp;
}

/// <summary>
/// What an own squad is about to do. Way holds the corners of the way it is taking, from where it
/// set out; it stays the same while the squad walks along it and is empty when nobody has to go anywhere. Aim is the
/// place the deed is meant for. Goal is the ordered place, until the squad has reached it.
/// </summary>
public sealed record SquadPlan(Vector2[] Way, Deed? Deed, Vector2? Aim, Vector2? Goal, float Facing, Approach Approach);

/// <summary>The plan and the conduct are null for enemies. Next is what the squad does after that, one after the other, or null for nothing.</summary>
public readonly record struct SquadState(int Id, int Player, SquadType Type, Formation Formation, Drill Drill, string? Trouble, SquadPlan? Plan, Conduct? Conduct = null, QueuedStep[]? Next = null);

/// <summary>What one squad is to do for a mission, and where.</summary>
public readonly record struct MissionTask(int SquadId, MissionRole Role, Vector2 Place);

/// <summary>
/// A mission of the player as he marked it, with how it is going and which squads have taken
/// it on. Points is the course of a line or the one place of an area or objective, in the order
/// they were set. Facing points to the front.
/// </summary>
public readonly record struct MissionState(
    int Id, MissionKind Kind, Vector2[] Points, float Radius, float Facing, string? Status, MissionTask[] Tasks);

/// <summary>An enemy who is not in view, where the own soldiers last suspected him.</summary>
public readonly record struct Suspicion(ContactKind Kind, Vector2 Position, float Uncertainty);

public readonly record struct SmokeState(Vector3 Centre, float Radius, float Strength);

/// <summary>A flare in the air, seen by everyone. Strength runs from 0 to 1.</summary>
public readonly record struct FlareState(Vector3 Position, float Strength);

/// <summary>
/// What a player gets to see of the match at one tick: all of his own men, but only those
/// enemies that one of them sees. The view knows nothing else.
/// </summary>
public sealed record Snapshot(
    int Tick, SoldierState[] Soldiers, SquadState[] Squads, Suspicion[] Suspicions, SmokeState[] Smoke, WorkState[] Works,
    WreckState[] Wrecks, MissionState[] Missions, SimEvent[] Events)
{
    /// <summary>Base, supply and sites as the player knows them, or null in a plain battle.</summary>
    public OperationState? Operation { get; init; }

    /// <summary>How a match on the practice ground was set up and how it goes, or null in any other.</summary>
    public SandboxState? Sandbox { get; init; }

    /// <summary>Drones and jammers as far as the player knows of them.</summary>
    public AirState Air { get; init; } = AirState.Empty;

    /// <summary>The own vehicles, those of the enemy in view, and wrecks near the own men.</summary>
    public VehicleState[] Vehicles { get; init; } = [];

    public FlareState[] Flares { get; init; } = [];

    /// <summary>The weather just now and the one that comes, known to everyone.</summary>
    public WeatherState Weather { get; init; }

    /// <summary>Crates of ammunition a script has put down for the player. Only in matches on this computer: they are not sent over the net.</summary>
    public AmmunitionDump[] Dumps { get; init; } = [];

    /// <summary>What the own side has marked out to be built and has not finished, whether somebody works on it or not.</summary>
    public PlannedWork[] Planned { get; init; } = [];

    /// <summary>What the own engineers have begun at bridges, to blow them up or to mend them.</summary>
    public BridgeWork[] Bridges { get; init; } = [];
}
