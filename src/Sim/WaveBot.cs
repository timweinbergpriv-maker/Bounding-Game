using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Leads the attackers of a defence. Every part of a wave forms up out of range on its own side of the position, then goes for it
/// with its machine guns in support and the crews with equipment behind. Beaten, it falls back to the edge of the map and waits
/// there for the next one. Like a player it knows nothing but its snapshot and only sends commands.
/// </summary>
public sealed class WaveBot(int player, GameMap map) : IBot
{
    private const int TicksBetweenThoughts = 2 * Simulation.TicksPerSecond;
    private const int TicksUntilRepeat = 40 * Simulation.TicksPerSecond;

    /// <summary>Nobody waits longer than this for the others of his part to form up.</summary>
    private const int LongestForming = 75 * Simulation.TicksPerSecond;

    /// <summary>So far from the position a part of a wave forms up, or half way on a short one.</summary>
    private const float FormUpMetres = 110;
    private const float FormedWithin = 25;
    private const float FormedShare = 0.7f;
    private const float Frontage = 22;
    private const float RearMetres = 45;
    private const float SupportMetres = 45;
    private const float VehicleMetres = 30;
    private const float SameGoal = 6;

    private readonly Dictionary<int, Vector2> _goals = [];
    private readonly Dictionary<int, int> _orderedAt = [];

    /// <summary>Which of the axes a squad belongs to, for this wave.</summary>
    private readonly Dictionary<int, int> _parts = [];

    /// <summary>The parts that have formed up and attack.</summary>
    private readonly HashSet<int> _attacking = [];
    private int _wave;
    private int _begun;

    public int Player => player;

    public bool IsDue(int tick) => tick % TicksBetweenThoughts == 1;

    private readonly record struct Unit(int Id, SquadType Type, Vector2 Centre);

    public IEnumerable<Command> Think(Snapshot snapshot)
    {
        if (snapshot.Operation is not { Winner: < 0, Defence: { } defence } state || !IsDue(snapshot.Tick)) return [];
        if (state.Structures.FirstOrDefault(structure => structure.Kind == StructureKind.Base) is not { Width: > 0 } home) return [];
        var position = new Vector2(home.X + home.Width / 2f, home.Z + home.Depth / 2f);
        var men = snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Critical).ToLookup(man => man.SquadId);
        var units = snapshot.Squads.Where(squad => squad.Player == player && men[squad.Id].Any())
            .Select(squad => new Unit(squad.Id, squad.Type, Middle(men[squad.Id]))).ToList();

        var commands = new List<Command>();
        if (defence.Phase == WavePhase.Lull)
        {
            foreach (var unit in units) Send(snapshot, unit, new Order(Edge(unit), Formations.Facing(position - unit.Centre), Approach: Approach.Fast), commands);
            return commands;
        }

        if (_wave != defence.Wave)
        {
            (_wave, _begun) = (defence.Wave, snapshot.Tick);
            _parts.Clear();
            _attacking.Clear();
            _goals.Clear();
        }
        foreach (var unit in units)
            if (!_parts.ContainsKey(unit.Id)) _parts[unit.Id] = Enumerable.Range(0, defence.Axes.Length).MinBy(axis => Vector2.Distance(defence.Axes[axis], unit.Centre));
        for (var part = 0; part < defence.Axes.Length; part++)
            Lead(snapshot, part, defence.Axes[part], position, [.. units.Where(unit => _parts[unit.Id] == part)], commands);
        return commands;
    }

    private void Lead(Snapshot snapshot, int part, Vector2 axis, Vector2 position, List<Unit> units, List<Command> commands)
    {
        var outwards = Vector2.Normalize(axis - position);
        var side = new Vector2(-outwards.Y, outwards.X);
        var facing = Formations.Facing(-outwards);
        var forming = position + outwards * MathF.Min(FormUpMetres, Vector2.Distance(axis, position) * 0.7f);
        var fighters = units.Where(unit => unit.Type.IsFighting()).ToList();

        if (!_attacking.Contains(part))
        {
            var formed = fighters.Count(unit => _goals.TryGetValue(unit.Id, out var goal) && Vector2.Distance(goal, unit.Centre) < FormedWithin);
            if (formed >= fighters.Count * FormedShare || snapshot.Tick - _begun > LongestForming + Vector2.Distance(axis, forming) / 2 * Simulation.TicksPerSecond) _attacking.Add(part);
        }
        var isAttacking = _attacking.Contains(part);
        foreach (var (number, unit) in fighters.Index())
        {
            var aside = side * ((number + 1) / 2 * (number % 2 == 0 ? 1 : -1) * Frontage);
            var goal = !isAttacking ? forming + aside
                : unit.Type.Part() == SquadPart.Support ? position + outwards * SupportMetres + aside
                : position + aside / 3;
            Send(snapshot, unit, new Order(goal, facing, isAttacking ? Formation.Line : Formation.Wedge, isAttacking ? Approach.Careful : Approach.Fast), commands);
        }
        foreach (var (number, unit) in units.Where(unit => !unit.Type.IsFighting()).Index())
        {
            var aside = side * ((number + 1) / 2 * (number % 2 == 0 ? 1 : -1) * Frontage);
            var goal = unit.Type.Part() switch
            {
                SquadPart.Armour => (isAttacking ? position + outwards * VehicleMetres : forming) + aside,
                SquadPart.Aid when isAttacking => position + outwards * (SupportMetres + 25) + aside,
                _ => forming + outwards * RearMetres + aside,
            };
            Send(snapshot, unit, new Order(goal, facing), commands);
        }
    }

    /// <summary>The nearest place at the edge of the map.</summary>
    private Vector2 Edge(Unit unit)
    {
        const float inset = 8;
        var place = unit.Centre;
        float left = place.X, right = map.Width - place.X, top = place.Y, bottom = map.Depth - place.Y;
        var least = MathF.Min(MathF.Min(left, right), MathF.Min(top, bottom));
        return least == left ? place with { X = inset } : least == right ? place with { X = map.Width - inset }
            : least == top ? place with { Y = inset } : place with { Y = map.Depth - inset };
    }

    private void Send(Snapshot snapshot, Unit unit, Order order, List<Command> commands)
    {
        order = order with { Target = Vector2.Clamp(order.Target, new Vector2(3), new Vector2(map.Width - 3, map.Depth - 3)) };
        var isKnown = _goals.TryGetValue(unit.Id, out var goal) && Vector2.Distance(goal, order.Target) < SameGoal;
        var isLate = snapshot.Tick - _orderedAt.GetValueOrDefault(unit.Id, -TicksUntilRepeat) >= TicksUntilRepeat && Vector2.Distance(unit.Centre, order.Target) > FormedWithin;
        if (isKnown && !isLate) return;
        (_goals[unit.Id], _orderedAt[unit.Id]) = (order.Target, snapshot.Tick);
        commands.Add(new MoveCommand([unit.Id], order));
    }

    private static Vector2 Middle(IEnumerable<SoldierState> men)
    {
        var (sum, count) = (Vector2.Zero, 0);
        foreach (var man in men) (sum, count) = (sum + man.Position, count + 1);
        return sum / count;
    }
}
