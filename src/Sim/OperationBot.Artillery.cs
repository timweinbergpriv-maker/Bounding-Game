using System.Numerics;

namespace Bounding.Sim;

/// <summary>When the computer player calls for its artillery: at enemies who stay together in one place, out of doors and away from its own men.</summary>
public sealed partial class OperationBot
{
    /// <summary>So many enemies have to be near each other to be worth the shells.</summary>
    private const int WorthFiringAt = 5;
    private const float GroupRadius = 18;

    /// <summary>Whoever has moved less than this since the last thought stays where he is.</summary>
    private const float StaysWithin = 2;

    /// <summary>Farther than the guns themselves ask for, since its men may be on their way there.</summary>
    private const float OwnMenAway = 100;

    /// <summary>Before that squads are more useful than shells.</summary>
    private const int FightersForArtillery = 2;

    private readonly Dictionary<int, Vector2> _seenAt = [];

    private void CallArtillery(Snapshot snapshot, OperationState state, List<Unit> units, List<Command> commands)
    {
        var enemies = snapshot.Soldiers.Where(man => man.Player != player && man.Wound < Wound.Critical && !man.IsAboard).ToList();
        var still = enemies.Where(man => _seenAt.TryGetValue(man.Id, out var before) && Vector2.Distance(before, man.Position) < StaysWithin
            && map.HouseAt(man.Position) is null).Select(man => man.Position).ToList();
        _seenAt.Clear();
        foreach (var man in enemies) _seenAt[man.Id] = man.Position;

        if (still.Count < WorthFiringAt || state.Supply < Balance.Default.Artillery.Calls[FireKind.Explosive].Cost) return;
        // The supply may have been spent a moment ago.
        if (commands.Exists(command => command is BuildCommand or RecruitCommand) || units.Count(unit => unit.Fights) < FightersForArtillery) return;

        List<Vector2> Near(Vector2 place) => [.. still.Where(other => Vector2.Distance(other, place) <= GroupRadius)];
        var group = still.Select(Near).MaxBy(near => near.Count)!;
        if (group.Count < WorthFiringAt) return;
        var target = group.Aggregate(Vector2.Zero, (sum, place) => sum + place) / group.Count;
        if (snapshot.Soldiers.Any(man => man.Player == player && man.Wound < Wound.Dead && Vector2.Distance(man.Position, target) < OwnMenAway)) return;
        if (FireRules.Check(map, snapshot, player, FireKind.Explosive, target) == FireProblem.None) commands.Add(new FireSupportCommand(FireKind.Explosive, target));
    }
}
