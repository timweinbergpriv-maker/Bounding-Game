using System.Numerics;

namespace Bounding.Sim;

/// <summary>How a match is played.</summary>
public enum GameMode : byte
{
    /// <summary>Both sides start with all their squads and fight it out.</summary>
    Battle,

    /// <summary>Both sides start with a base and two squads, build up, take sites and live on supply.</summary>
    Operation,
}

/// <summary>A place to take, by the houses around it.</summary>
public enum SiteKind : byte
{
    Farm,
    Village,
    Town,
}

public enum StructureKind : byte
{
    /// <summary>The main base at the own edge of the map. Supply arrives here, and losing it ends the operation.</summary>
    Base,
    Barracks,
    Armoury,
    AidStation,
}

/// <summary>Why an operation is over.</summary>
public enum Ending : byte
{
    None,

    /// <summary>The loser's main base was taken.</summary>
    BaseTaken,

    /// <summary>The loser held fewer sites for so long that his command called the operation off.</summary>
    SupportLost,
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
}

/// <summary>Only the player it concerns gets it.</summary>
public sealed record NewsEvent(int Player, News News, Vector2 Place) : SimEvent;

/// <summary>
/// A site as the player knows it. The owner is the last one his men saw there, -1 for nobody.
/// Taker and progress show who is taking it right now, as far as he can know; IsLinked is true
/// when a road to his base is free, which is what makes an own site count.
/// </summary>
public readonly record struct SiteState(Vector2 Position, float Radius, SiteKind Kind, int Owner, int Taker, float Progress, bool IsLinked);

/// <summary>
/// A building of a base, in cells. Built runs from 0 to 1. What it is training, how far that is
/// and how many more squads wait behind it is only told to its owner.
/// </summary>
public readonly record struct StructureState(
    int Id, int Player, StructureKind Kind, int X, int Z, int Width, int Depth, float Height, float Built,
    SquadType? Training, float Trained, int Waiting);

/// <summary>
/// What a player knows of the operation. Supply comes in per minute. Roads holds a number for every
/// point of <see cref="SupplyRoads"/>: 0 for a road he does not use, 1 for one his supply
/// travels on and 2 where a way he needs is closed. BaseFall and EnemyBaseFall run from 0 to 1 while
/// a base is in the hands of the other side; at 1 it is lost.
/// </summary>
public sealed record OperationState(
    float Supply, float Inflow, int Men, int MenLimit, float Support, float EnemySupport, bool IsBaseLinked,
    float BaseFall, float EnemyBaseFall, SiteState[] Sites, StructureState[] Structures, byte[] Roads, int Winner, Ending Ending);
