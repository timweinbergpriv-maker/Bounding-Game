using System.Numerics;

namespace Bounding.Sim;

/// <summary>Something short that happened during a tick.</summary>
public abstract record SimEvent;

public sealed record ShotEvent(int SoldierId, WeaponType Weapon, Vector3 From, Vector3 To, bool HitSomeone) : SimEvent;

public sealed record CasualtyEvent(int SoldierId, Wound Wound) : SimEvent;

/// <summary>What the owner knows about one of his men beyond what everyone can see.</summary>
public sealed record SoldierDetails(
    Vector2 Destination, Pressure Pressure, Spirit Spirit, float Stamina, bool IsBleeding,
    int Rounds, int SpareMagazines, string? Doing);

/// <summary>Height is the visible height of the body in metres. Details are null for enemies.</summary>
public readonly record struct SoldierState(
    int Id, int SquadId, int Player, WeaponType Weapon, Vector2 Position, float Facing, Stance Stance, float Height,
    Activity Activity, Wound Wound, SoldierDetails? Details);

public readonly record struct SquadState(int Id, int Player, SquadType Type, Formation Formation, string? Trouble);

/// <summary>An enemy who is not in view, where the own soldiers last suspected him.</summary>
public readonly record struct Suspicion(ContactKind Kind, Vector2 Position, float Uncertainty);

/// <summary>
/// What a player gets to see of the match at one tick: all of his own men, but only those
/// enemies that one of them sees. The view knows nothing else.
/// </summary>
public sealed record Snapshot(
    int Tick, SoldierState[] Soldiers, SquadState[] Squads, Suspicion[] Suspicions, SimEvent[] Events);
