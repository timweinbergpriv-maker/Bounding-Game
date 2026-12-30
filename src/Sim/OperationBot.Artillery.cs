using System.Numerics;

namespace Bounding.Sim;

/// <summary>When the computer player calls for its artillery: at enemies who stay together in one place, out of doors and away from its own men.</summary>
public sealed partial class OperationBot
{
    /// <summary>So many enemies have to be near each other to be worth the shells.</summary>
    private const int WorthFiringAt = 4;
    private const float GroupRadius = 18;

    /// <summary>Whoever has moved less than this since the last thought stays where he is.</summary>
    private const float StaysWithin = 4;

    /// <summary>Farther than the guns themselves ask for, since its men may be on their way there.</summary>
    private const float OwnMenAway = 75;

    /// <summary>Before that squads are more useful than shells.</summary>
    private const int FightersForArtillery = 2;

    /// <summary>With this many it keeps the price of a call back once the guns are ready, so that it can fire as soon as there is something to fire at. The same goes for a place it is about to attack.</summary>
    private const int FightersForReserve = 4;

    private readonly Dictionary<int, Vector2> _seenAt = [];

    /// <summary>Of men out of sight only those count whose place is known this well.</summary>
    private const float KnownWithin = 12;

    private float Reserve(OperationState state, int fighters) =>
        (fighters >= FightersForReserve || (_gathers && _aim is not null)) && state.Artillery is { Mission: null } guns && guns.ReadyIn <= LongestWaitForGuns ? Balance.Default.Artillery.Calls[FireKind.Explosive].Cost : 0;

    /// <summary>True when the guns are called or worth waiting for, so that the supply is not spent on something else.</summary>
    private bool CallArtillery(Snapshot snapshot, OperationState state, List<Unit> units, List<Command> commands)
    {
        var enemies = snapshot.Soldiers.Where(man => man.Player != player && man.Wound < Wound.Critical && !man.IsAboard).ToList();
        var still = enemies.Where(man => _seenAt.TryGetValue(man.Id, out var before) && Vector2.Distance(before, man.Position) < StaysWithin
            && map.HouseAt(man.Position) is null).Select(man => man.Position).ToList();
        still.AddRange(snapshot.Suspicions.Where(suspicion => suspicion.Kind != ContactKind.Vehicle && suspicion.Uncertainty < KnownWithin && map.HouseAt(suspicion.Position) is null)
            .Select(suspicion => suspicion.Position));
        _seenAt.Clear();
        foreach (var man in enemies) _seenAt[man.Id] = man.Position;

        var cost = Balance.Default.Artillery.Calls[FireKind.Explosive].Cost;
        if (still.Count < WorthFiringAt || units.Count(unit => unit.Fights) < FightersForArtillery || _level == BotLevel.Easy) return false;

        // The largest group that is far enough from every one of its own men.
        var own = snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Dead).Select(man => man.Position).ToList();
        var targets = still.Select(place => still.Where(other => Vector2.Distance(other, place) <= GroupRadius).ToList())
            .Where(group => group.Count >= WorthFiringAt).OrderByDescending(group => group.Count)
            .Select(group => group.Aggregate(Vector2.Zero, (sum, place) => sum + place) / group.Count);
        foreach (var target in targets)
        {
            if (own.Exists(man => Vector2.Distance(man, target) < OwnMenAway)) continue;
            if (FireRules.Check(map, snapshot, player, FireKind.Explosive, target) != FireProblem.None) return false;
            // It does not put off building up its base for the guns.
            if (state.Supply < cost) return state.Structures.Any(structure => structure.Player == player && structure is { Kind: StructureKind.AidStation, Built: >= 1 });
            commands.Add(new FireSupportCommand(FireKind.Explosive, target));
            return true;
        }
        return false;
    }
}
