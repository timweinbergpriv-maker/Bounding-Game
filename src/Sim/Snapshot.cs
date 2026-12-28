using System.Numerics;

namespace Bounding.Sim;

public readonly record struct SoldierState(
    int Id, int SquadId, int Player, Vector2 Position, float Facing, Stance Stance, Activity Activity, Vector2 Destination);

public readonly record struct SquadState(int Id, int Player, SquadType Type, Formation Formation);

/// <summary>What a player gets to see of the match at one tick. The view knows nothing else.</summary>
public sealed record Snapshot(int Tick, SoldierState[] Soldiers, SquadState[] Squads);
