using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Leads a side on the practice ground that is to attack. Squads with nothing to do go for the nearest
/// enemy they know of. Without one they look where the enemy was put, and then all over the map. Whoever has an order
/// is left alone, so the player can step in at any time.
/// </summary>
public sealed class SandboxBot(int player, GameMap map, Vector2[] enemyPlaces) : IBot
{
    private const int TicksBetweenThoughts = 3 * Simulation.TicksPerSecond;

    /// <summary>Squads that go for enemies this close together attack as one.</summary>
    private const float SameEnemy = 35;

    /// <summary>A place counts as searched once a man has come this near.</summary>
    private const float Searched = 18;

    /// <summary>Of an enemy who is only suspected this vaguely there is nothing to go for.</summary>
    private const float MostUncertain = 15;

    /// <summary>A squad that has got nowhere with its order for so long gets another one.</summary>
    private const int TicksUntilNextOrder = 90 * Simulation.TicksPerSecond;

    private readonly List<Vector2> _left = [.. enemyPlaces];
    private readonly Dictionary<int, int> _orderedAt = [];

    /// <summary>One for each side that is to attack. A side that holds needs nobody to lead it.</summary>
    public static IBot[] For(GameMap map, SandboxPlan plan) =>
        [.. new[] { 0, 1 }.Where(side => plan.StanceOf(side) == SandboxStance.Attack)
            .Select(side => new SandboxBot(side, map, [.. plan.Squads.Where(squad => squad.Player != side).Select(squad => squad.Place)]))];

    public int Player => player;

    // Both sides at the same tick would think twice as long in one step.
    public bool IsDue(int tick) => tick % TicksBetweenThoughts == player;

    public IEnumerable<Command> Think(Snapshot snapshot)
    {
        if (!IsDue(snapshot.Tick)) return [];
        var men = snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Severe).ToLookup(man => man.SquadId);
        _left.RemoveAll(place => men.Any(squad => squad.Any(man => Vector2.Distance(man.Position, place) < Searched)));
        if (_left.Count == 0) _left.AddRange(Everywhere());

        var enemies = snapshot.Soldiers.Where(man => man.Player != player && man.Wound < Wound.Critical).Select(man => man.Position)
            .Concat(snapshot.Suspicions.Where(suspicion => suspicion.Uncertainty <= MostUncertain).Select(suspicion => suspicion.Position)).ToList();
        var attacks = new List<(Vector2 Enemy, List<int> Squads)>();
        var commands = new List<Command>();
        foreach (var squad in snapshot.Squads)
        {
            if (!men[squad.Id].Any() || !IsFree(squad, snapshot.Tick)) continue;
            var centre = men[squad.Id].Aggregate(Vector2.Zero, (sum, man) => sum + man.Position) / men[squad.Id].Count();
            var isKnown = enemies.Count > 0;
            var goal = (isKnown ? enemies : _left).MinBy(place => Vector2.DistanceSquared(place, centre));
            _orderedAt[squad.Id] = snapshot.Tick;
            if (!attacks.Exists(attack => Vector2.Distance(attack.Enemy, goal) < SameEnemy)) attacks.Add((goal, []));
            attacks.Find(attack => Vector2.Distance(attack.Enemy, goal) < SameEnemy).Squads.Add(squad.Id);
        }
        foreach (var (enemy, squads) in attacks)
            commands.Add(enemies.Count > 0 ? new AttackCommand([.. squads], new Order(enemy)) : new MoveCommand([.. squads], new Order(enemy)));
        return commands;
    }

    private bool IsFree(SquadState squad, int tick) =>
        !_orderedAt.TryGetValue(squad.Id, out var last) ? squad.Plan is not { Goal: not null }
        : squad.Plan is { Goal: null, Deed: null } ? tick - last >= TicksBetweenThoughts : tick - last >= TicksUntilNextOrder;

    /// <summary>The places of the map and a wide grid between them.</summary>
    private IEnumerable<Vector2> Everywhere()
    {
        const float grid = 70;
        for (var x = grid / 2; x < map.Width; x += grid)
            for (var z = grid / 2; z < map.Depth; z += grid)
                if (map.IsPassable(new Vector2(x, z))) yield return new Vector2(x, z);
    }
}
