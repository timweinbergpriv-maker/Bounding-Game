using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The authoritative match. It advances in fixed steps, changes only through commands and
/// never touches graphics, so it runs equally in the game, in tests and on a server.
/// </summary>
public sealed class Simulation
{
    public const int TicksPerSecond = 20;
    public const float TickSeconds = 1f / TicksPerSecond;

    private readonly List<Squad> _squads = [];
    private readonly List<Soldier> _soldiers = [];
    private readonly List<IssuedCommand> _history = [];
    private readonly Queue<(int Player, Command Command)> _pending = new();
    private readonly Dictionary<int, int> _claimedCells = [];
    private readonly Navigation _navigation;
    private readonly uint _seed;

    public Simulation(GameMap map, uint seed)
    {
        Map = map;
        _seed = seed;
        _navigation = new Navigation(map);
    }

    public GameMap Map { get; }
    public int Tick { get; private set; }
    public IReadOnlyList<Squad> Squads => _squads;
    public IReadOnlyList<Soldier> Soldiers => _soldiers;

    public Squad AddSquad(int player, SquadType type, Vector2 centre, float facing)
    {
        var values = Balance.Default.Squads[type];
        var squad = new Squad(_squads.Count, player, type);
        _squads.Add(squad);
        foreach (var slot in Formations.Slots(squad.Formation, values.Size, centre, facing))
        {
            var fireteam = squad.Members.Count * values.Fireteams / values.Size;
            var soldier = new Soldier(_soldiers.Count, squad, fireteam, _seed)
            {
                Facing = facing,
                WantedFacing = facing,
            };
            soldier.Position = soldier.Destination = Claim(soldier, slot, _ => true);
            _soldiers.Add(soldier);
            squad.Add(soldier);
        }
        return squad;
    }

    /// <summary>Hands in a command. It takes effect at the next step, if it is valid.</summary>
    public void Submit(int player, Command command) => _pending.Enqueue((player, command));

    public void Step()
    {
        while (_pending.TryDequeue(out var pending)) Execute(pending.Player, pending.Command);
        _navigation.Update(_soldiers);
        foreach (var squad in _squads) squad.MeasureProgress();
        // Everyone decides on the same state before anyone moves, always in order of their numbers.
        foreach (var soldier in _soldiers) soldier.Act();
        foreach (var soldier in _soldiers) _navigation.MoveBody(soldier);
        Tick++;
    }

    public Snapshot TakeSnapshot() => new(
        Tick,
        [.. _soldiers.Select(s => new SoldierState(
            s.Id, s.Squad.Id, s.Squad.Player, s.Position, s.Facing, s.Stance, s.Activity, s.Destination))],
        [.. _squads.Select(s => new SquadState(s.Id, s.Player, s.Type, s.Formation))]);

    public Replay TakeReplay() => new(_seed, Tick, [.. _history]);

    /// <summary>Fingerprint of the state, to compare two runs of the same match.</summary>
    public ulong StateHash()
    {
        var hash = 14695981039346656037UL;
        foreach (var soldier in _soldiers)
        {
            Mix(soldier.Position.X);
            Mix(soldier.Position.Y);
            Mix(soldier.Facing);
        }
        return hash;

        void Mix(float value) => hash = (hash ^ BitConverter.SingleToUInt32Bits(value)) * 1099511628211UL;
    }

    private void Execute(int player, Command command)
    {
        // Commands may come from another computer: use only squads that exist and belong to the sender.
        var squads = command.SquadIds.Distinct()
            .Where(id => id >= 0 && id < _squads.Count && _squads[id].Player == player)
            .Select(id => _squads[id]).ToList();
        if (squads.Count == 0) return;

        switch (command)
        {
            case MoveCommand { Order.IsValid: true } move:
                Move(squads, move.Order);
                break;
            case StopCommand:
                Stop(squads);
                break;
            default:
                return;
        }
        _history.Add(new IssuedCommand(Tick, player, command));
    }

    private void Move(List<Squad> squads, Order order)
    {
        var target = Vector2.Clamp(order.Target, Vector2.Zero, new Vector2(Map.Width - 0.01f, Map.Depth - 0.01f));
        var origin = squads.Aggregate(Vector2.Zero, (sum, squad) => sum + squad.Centre) / squads.Count;
        var travel = target - origin;
        var facing = order.Facing
            ?? (travel.LengthSquared() > 1 ? Formations.Facing(travel) : squads[0].Members[0].Facing);
        var right = Formations.Right(facing);

        squads = [.. squads.OrderBy(squad => Vector2.Dot(squad.Centre, right)).ThenBy(squad => squad.Id)];
        foreach (var soldier in squads.SelectMany(squad => squad.Members)) Release(soldier);

        var centres = Formations.SquadCentres(
            order.Formation, [.. squads.Select(squad => squad.Members.Count)], target, facing);
        for (var i = 0; i < squads.Count; i++)
        {
            squads[i].Formation = order.Formation;
            squads[i].Order = order;
            SendTo(squads[i], centres[i], facing, order.Approach);
        }
    }

    private void SendTo(Squad squad, Vector2 centre, float facing, Approach approach)
    {
        // Left men take left slots, so that the squad does not cross its own ways.
        var right = Formations.Right(facing);
        var slots = Formations.Slots(squad.Formation, squad.Members.Count, centre, facing)
            .OrderBy(slot => Vector2.Dot(slot, right));
        var members = squad.Members.OrderBy(m => Vector2.Dot(m.Position, right)).ThenBy(m => m.Id);
        foreach (var (soldier, slot) in members.Zip(slots))
        {
            var here = Map.CellOf(soldier.Position);
            soldier.Destination = Claim(soldier, slot, cell => Map.AreConnected(here, cell));
            soldier.Begin(new MoveAction(_navigation, squad, approach, facing, "Befehl: Bewegen"));
        }
    }

    private void Stop(List<Squad> squads)
    {
        foreach (var soldier in squads.SelectMany(squad => squad.Members).Where(s => s.Action is not null))
        {
            Release(soldier);
            var here = Map.CellOf(soldier.Position);
            soldier.Destination = Claim(soldier, soldier.Position, cell => Map.AreConnected(here, cell));
            soldier.Begin(new MoveAction(
                _navigation, soldier.Squad, Approach.Careful, soldier.Facing, "Befehl: Halt"));
        }
    }

    private void Release(Soldier soldier)
    {
        var cell = Map.CellOf(soldier.Destination);
        if (_claimedCells.TryGetValue(cell, out var owner) && owner == soldier.Id) _claimedCells.Remove(cell);
    }

    /// <summary>Reserves the nearest free place to stand, so that no two soldiers want the same one.</summary>
    private Vector2 Claim(Soldier soldier, Vector2 wish, Func<int, bool> isReachable)
    {
        int cx = (int)MathF.Floor(wish.X), cz = (int)MathF.Floor(wish.Y);
        var limit = Map.Width + Map.Depth + Math.Abs(cx) + Math.Abs(cz);
        for (var radius = 0; radius <= limit; radius++)
        {
            var best = -1;
            var bestDistance = float.MaxValue;
            for (var z = cz - radius; z <= cz + radius; z++)
            {
                var step = Math.Abs(z - cz) == radius ? 1 : Math.Max(1, 2 * radius);
                for (var x = cx - radius; x <= cx + radius; x += step)
                {
                    if (!Map.IsPassable(x, z) || Map[x, z] == Terrain.LowWall) continue;
                    var cell = Map.Index(x, z);
                    if (_claimedCells.ContainsKey(cell) || !isReachable(cell)) continue;
                    var distance = Vector2.DistanceSquared(Map.Centre(cell), wish);
                    if (distance >= bestDistance) continue;
                    best = cell;
                    bestDistance = distance;
                }
            }
            if (best < 0) continue;
            _claimedCells[best] = soldier.Id;
            return Map.Centre(best);
        }
        throw new InvalidOperationException("No free place left on the map.");
    }
}
