using System.Numerics;

namespace Bounding.Sim;

/// <summary>How a match is played.</summary>
public enum GameMode : byte
{
    /// <summary>Both sides start with all their squads and fight it out.</summary>
    Battle,

    /// <summary>Both sides start with a base and two squads, build up, take sites and live on supply.</summary>
    Operation,

    /// <summary>One side holds a position with a base against waves of the other.</summary>
    Defence,

    /// <summary>The practice ground: the player has put both sides on the map himself and watches them.</summary>
    Sandbox,
}

/// <summary>A place to take, by the houses around it.</summary>
public enum SiteKind : byte
{
    Farm,
    Village,
    Town,
}

/// <summary>What makes a place a farm, a village or a town, for whoever wants to know before a match begins.</summary>
public static class SiteKinds
{
    /// <summary>It goes by the houses around the point.</summary>
    public static SiteKind Of(GameMap map, Vector2 point)
    {
        var rules = Balance.Default.Operation;
        var near = map.Buildings.Count(house => Vector2.Distance(new Vector2(house.X + house.Width / 2f, house.Z + house.Depth / 2f), point) <= rules.HouseRange);
        return near >= rules.TownHouses ? SiteKind.Town : near >= rules.VillageHouses ? SiteKind.Village : SiteKind.Farm;
    }

    /// <summary>What such a place brings its owner in supply per minute.</summary>
    public static float InflowOf(SiteKind kind, ForceSize force) => Balance.Default.Operation.SiteInflow[kind] * Balance.Default.Operation.Forces[force].Supply;
}

public enum StructureKind : byte
{
    /// <summary>The main base at the own edge of the map. Supply arrives here, and losing it ends the operation.</summary>
    Base,
    Barracks,
    Armoury,
    AidStation,

    /// <summary>A forward base at a road, away from the main one. Lorries fill its stock, and whoever stands at it is supplied from that.</summary>
    Outpost,
}

/// <summary>Why an operation is over.</summary>
public enum Ending : byte
{
    None,

    /// <summary>The loser's main base was taken.</summary>
    BaseTaken,

    /// <summary>The loser held fewer sites for so long that his command called the operation off.</summary>
    SupportLost,

    /// <summary>The winner has beaten off every wave.</summary>
    Held,

    /// <summary>The loser had lost his base and hardly anybody was left to fight.</summary>
    WipedOut,

    /// <summary>The time was up and the winner held more sites.</summary>
    TimeUp,
}

/// <summary>Something about the operation that a player should hear of.</summary>
public enum News : byte
{
    SiteTaken,
    SiteLost,
    Built,
    SquadReady,
    RoadCut,
    RoadFree,
    BaseAttacked,

    /// <summary>The enemy took a lorry and its load.</summary>
    TruckLost,
    TruckTaken,

    /// <summary>One of the own lorries has been shot to pieces with its load.</summary>
    TruckWrecked,

    /// <summary>An explosion has damaged a building of the player. It serves again once engineers have mended it.</summary>
    StructureHit,
    StructureLost,
    Repaired,

    /// <summary>An aid station has got a man who was out of action back on his feet.</summary>
    Healed,

    /// <summary>An outpost of the player is gone: blown up, or taken by an enemy who stood at it alone.</summary>
    OutpostLost,

    /// <summary>The player's men have taken an outpost of the enemy and what was stored in it.</summary>
    OutpostTaken,

    /// <summary>The stock of an outpost is used up.</summary>
    OutpostEmpty,

    /// <summary>The guns off the map take a call from now on.</summary>
    ArtilleryReady,

    /// <summary>Nobody has seen where the first shell came down, so the guns fire without being corrected.</summary>
    ArtilleryBlind,

    /// <summary>Own men have come too close to the target, and the guns wait for them to leave.</summary>
    ArtilleryHeld,

    /// <summary>The guns have broken off. What was not fired is paid back.</summary>
    ArtilleryStopped,

    /// <summary>The next wave of a defence is on its way.</summary>
    WaveComes,
    WaveBeaten,

    /// <summary>New men have come for squads that had lost some.</summary>
    MenArrived,

    /// <summary>One of the own men has given himself up to the enemy.</summary>
    GaveUp,

    /// <summary>An enemy has given himself up to the player's men.</summary>
    Captured,

    /// <summary>A vehicle has driven off before all men of a squad were in it. They follow on foot.</summary>
    LeftBehind,

    /// <summary>The player's men have got to one of their own who had given himself up: he is theirs again.</summary>
    Freed,

    /// <summary>The enemy has got a prisoner of the player back whom nobody watched.</summary>
    CaptiveLost,

    /// <summary>A bridge has been blown up, by whichever side.</summary>
    BridgeBlown,

    /// <summary>The player's engineers have mended a bridge.</summary>
    BridgeMended,
}

/// <summary>Only the player it concerns gets it.</summary>
public sealed record NewsEvent(int Player, News News, Vector2 Place) : SimEvent;

/// <summary>
/// A site as the player knows it. The owner is the last one his men saw there, -1 for nobody.
/// Taker and progress show who is taking it right now, as far as he can know; IsLinked is true
/// when a road to his base is free, which is what makes an own site count. IsWatched tells that his
/// men are near enough to know whose it is; otherwise the enemy may have taken it since.
/// </summary>
public readonly record struct SiteState(Vector2 Position, float Radius, SiteKind Kind, int Owner, int Taker, float Progress, bool IsLinked, bool IsWatched = false);

/// <summary>
/// A building of a base, in cells. Built runs from 0 to 1, and IsDamaged tells a building that
/// explosions have brought down from one that is still going up. Which squads it has been asked
/// for and how far the first of them is, is only told to its owner. So are the stock of an
/// outpost, whether a road from the base to it is free, and how many men the squads that
/// wait at the base or the outpost are short of. IsWaiting tells him that no engineers
/// have taken on a new building yet.
/// </summary>
public readonly record struct StructureState(
    int Id, int Player, StructureKind Kind, int X, int Z, int Width, int Depth, float Height, float Built,
    SquadQueue Queue, float Trained, bool IsDamaged = false, float Stock = 0, bool IsLinked = false, int Wanted = 0, bool IsWaiting = false)
{
    public float DistanceTo(Vector2 place) =>
        Vector2.Distance(place, Vector2.Clamp(place, new Vector2(X, Z), new Vector2(X + Width, Z + Depth)));
}

/// <summary>
/// A lorry on its way to the base of its side with a load of supply. It stands while an enemy is
/// at it. A player sees those of the enemy only near his own men. A wreck stays where it burnt out.
/// </summary>
public readonly record struct TruckState(int Id, int Player, Vector2 Position, float Facing, float Load, bool IsHeld, bool IsWreck = false);

/// <summary>
/// A stretcher that stands or lies in the field, or is on its way. PatientId is the man on it, or -1. Folded ones
/// that medics carry along or that are inside a tent do not show. A player sees those of the enemy only near his own men.
/// </summary>
public readonly record struct StretcherState(int Id, int Player, Vector2 Position, float Facing, int PatientId, bool IsCarried);

/// <summary>How many men each side of an operation can bring up.</summary>
public enum ForceSize : byte
{
    Small,
    Medium,
    Large,
}

/// <summary>
/// What an operation has cost and brought one side. Out counts the men who could no longer fight when it
/// ended, the dead among them. Sites are those that counted for the side at the end.
/// </summary>
public readonly record struct SideResult(int Squads, int Men, int Out, int Dead, int VehiclesLost, int LorriesLost, int Sites, int Captured = 0);

/// <summary>How it all stood in the moment the operation was decided, one entry for each player. Then nothing is a secret any more.</summary>
public sealed record OperationResult(int Tick, SideResult[] Sides);

/// <summary>
/// What a player knows of the operation. Inflow is what comes in per minute, by lorry. Roads holds a number for every
/// point of <see cref="SupplyRoads"/>: 0 for a road he does not use, 1 for one his supply
/// travels on and 2 where a way he needs is closed. BaseFall and EnemyBaseFall run from 0 to 1 while
/// a base is in the hands of the other side; at 1 it is lost, which <see cref="Victory"/> may let its side survive.
/// </summary>
public sealed record OperationState(
    float Supply, float Inflow, int Men, int MenLimit, float Support, float EnemySupport, bool IsBaseLinked,
    float BaseFall, float EnemyBaseFall, SiteState[] Sites, StructureState[] Structures, byte[] Roads, int Winner, Ending Ending)
{
    /// <summary>The lorries he can see: all of his own, and those of the enemy near his men.</summary>
    public TruckState[] Trucks { get; init; } = [];

    public StretcherState[] Stretchers { get; init; } = [];

    public ForceSize Force { get; init; }

    /// <summary>What decides this operation.</summary>
    public VictoryRules Victory { get; init; } = new();

    /// <summary>What a site of that kind brings per minute.</summary>
    public float InflowOf(SiteKind kind) => SiteKinds.InflowOf(kind, Force);

    /// <summary>The guns off the map as they stand for this player.</summary>
    public ArtilleryState Artillery { get; init; }

    /// <summary>Null while the operation goes on.</summary>
    public OperationResult? Result { get; init; }

    /// <summary>How it stands with the waves, or null unless this is a defence.</summary>
    public DefenceState? Defence { get; init; }
}
