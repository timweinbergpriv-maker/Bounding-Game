using System.Numerics;

namespace Bounding.Sim;

/// <summary>What engineers of the player have begun at a bridge and not finished.</summary>
/// <param name="Bridge">Its place in the list of the map.</param>
/// <param name="Deed">To blow it up, or to mend it.</param>
/// <param name="Progress">From 0 to 1. With all charges in place it is 1, and the bridge goes up as soon as the own men are out of the way.</param>
/// <param name="IsIdle">Nobody works there.</param>
public readonly record struct BridgeWork(int Bridge, Deed Deed, float Progress, bool IsIdle);

/// <summary>
/// Engineers blow up bridges and mend them. Both are done from the bank: they stand at the end of the bridge that is nearest to them.
/// What has been begun stays, and others can go on with it. A bridge that goes up takes along whoever is on it.
/// </summary>
internal sealed class Crossings(World world)
{
    private const int Interval = Simulation.TicksPerSecond / 2;

    /// <summary>Whoever is shot at does not work for so long.</summary>
    private const float QuietSeconds = 5;

    /// <summary>The engineers go this far from the bridge before the charges go off. More than the men have to be away.</summary>
    private const float ShelterMetres = 34;

    private const int Charges = 3;

    /// <summary>What lay in the water where a bridge is mended is dragged this far beside it.</summary>
    private const float AsideMetres = 7;

    private static readonly BridgeValues Rules = Balance.Default.Bridges;

    private sealed class Work(int bridge, int player, Deed deed)
    {
        public int Bridge { get; } = bridge;
        public int Player { get; } = player;
        public Deed Deed { get; } = deed;
        public float Progress { get; set; }
        public bool IsPaid { get; set; }
    }

    private readonly List<Work> _works = [];

    /// <summary>The bridge each squad has been sent to, by the numbers of both.</summary>
    private readonly SortedDictionary<int, int> _crews = [];

    /// <summary>In missions of the campaign only the script decides about bridges.</summary>
    public bool IsClosed { get; set; }

    /// <summary>Why the squad cannot do that at the place, or null when it can.</summary>
    public string? WhyNot(Squad squad, Deed deed, Vector2 place)
    {
        if (IsClosed) return "Das geht in dieser Mission nicht";
        var number = NumberAt(world.Map, place);
        if (number < 0) return "Hier ist keine Brücke";
        var bridge = world.Map.Bridges[number];
        var isDown = world.Map.IsDown(bridge);
        if (deed == Deed.Mend && !isDown) return "Die Brücke steht noch";
        if (deed == Deed.Demolish)
        {
            if (isDown) return "Die Brücke ist schon zerstört";
            // Whoever attacks in waves has no base and no way to come back from that.
            if (world.Operation?.Defence is not null && !world.Map.HasWayAround(bridge)) return "Die letzte Brücke muss stehen bleiben";
        }
        return IsPayable(Of(number, squad.Player, deed), squad.Player, deed) ? null : TooLittle;
    }

    private const string TooLittle = "Zu wenig Nachschub für die Brücke";

    /// <summary>The bridge a place belongs to, or -1. A few steps beside it count as well.</summary>
    public static int NumberAt(GameMap map, Vector2 place)
    {
        var (nearest, number) = (Balance.Default.Bridges.CallRange, -1);
        for (var i = 0; i < map.Bridges.Count; i++)
        {
            var distance = map.Bridges[i].DistanceTo(place);
            if (distance < nearest) (nearest, number) = (distance, i);
        }
        return number;
    }

    /// <summary>Sends engineers to the bridge at the place. <see cref="WhyNot"/> has said that they can do it.</summary>
    public void Send(Squad squad, Deed deed, Vector2 place)
    {
        var number = NumberAt(world.Map, place);
        var bridge = world.Map.Bridges[number];
        var here = world.Map.CellOf(squad.Leader?.Position ?? squad.Centre);
        var end = new[] { bridge.End(false), bridge.End(true) }
            .OrderBy(end => world.Map.AreConnected(here, world.Map.CellOf(end)) ? 0 : 1).ThenBy(end => Vector2.Distance(end, squad.Centre)).First();
        var facing = Formations.Facing(bridge.Centre - end);
        squad.Follow(new Order(end, facing, Formation.Line, Freedom: Freedom.Tight), end, facing);
        _crews[squad.Id] = number;
        if (Of(number, squad.Player, deed) is null)
        {
            _works.RemoveAll(work => work.Bridge == number && work.Player == squad.Player);
            _works.Add(new Work(number, squad.Player, deed));
        }
    }

    /// <summary>The squad has been told to do something else.</summary>
    public void Leave(Squad squad) => _crews.Remove(squad.Id);

    public bool IsAtWork(Squad squad) => _crews.ContainsKey(squad.Id);

    /// <summary>What the squad is doing at a bridge, for the player, or null.</summary>
    public string? WordOf(Squad squad)
    {
        if (!_crews.TryGetValue(squad.Id, out var number) || _works.Find(work => work.Bridge == number && work.Player == squad.Player) is not { Progress: > 0 } work) return null;
        return work.Deed == Deed.Mend ? "Baut die Brücke wieder auf" : work.Progress < 1 ? "Bringt Sprengladungen an" : "Ladungen liegen, eigene Leute sind noch zu nah";
    }

    public BridgeWork[] Report(int player, bool all) =>
        [.. _works.Where(work => all || work.Player == player).Select(work => new BridgeWork(work.Bridge, work.Deed, work.Progress, work.Progress < 1 && !HasCrew(work)))];

    public void Update()
    {
        if (_works.Count == 0 || world.Tick % Interval != 0) return;
        foreach (var work in _works.ToList())
        {
            // The one before may have settled this one as well.
            if (!_works.Contains(work)) continue;
            if (work.Progress < 1) GoOn(work);
            else if (IsClear(work)) Finish(work);
        }
        _works.RemoveAll(work => work.Progress <= 0 && !HasCrew(work));
    }

    private Work? Of(int bridge, int player, Deed deed) => _works.Find(work => work.Bridge == bridge && work.Player == player && work.Deed == deed);

    private bool HasCrew(Work work) => CrewsOf(work).Any();

    private IEnumerable<Squad> CrewsOf(Work work) =>
        _crews.Where(pair => pair.Value == work.Bridge).Select(pair => world.Squads[pair.Key]).Where(squad => squad.Player == work.Player && squad.Leader is not null);

    private static float CostOf(Deed deed) => deed == Deed.Mend ? Rules.MendCost : Rules.ChargeCost;

    private bool IsPayable(Work? work, int player, Deed deed) =>
        work is { IsPaid: true } || world.Operation is not { } operation || operation.Sides[player].Supply >= CostOf(deed);

    private void GoOn(Work work)
    {
        var bridge = world.Map.Bridges[work.Bridge];
        var crews = CrewsOf(work).ToList();
        var men = crews.Where(squad => !squad.IsUnderFire(QuietSeconds)).Sum(squad => squad.Fit.Count(man => IsWorking(man, bridge)));
        if (men == 0) return;
        if (!work.IsPaid)
        {
            if (!IsPayable(work, work.Player, work.Deed))
            {
                foreach (var squad in crews)
                {
                    squad.Reasons.Refuse(TooLittle);
                    Leave(squad);
                }
                return;
            }
            if (world.Operation is { } operation) operation.Sides[work.Player].Supply -= CostOf(work.Deed);
            work.IsPaid = true;
        }
        var seconds = work.Deed == Deed.Mend ? Rules.MendSeconds : Rules.ChargeSeconds;
        work.Progress = MathF.Min(1, work.Progress + Interval * Simulation.TickSeconds / seconds * MathF.Min(men, Rules.FullCrew) / Rules.FullCrew);
        if (work.Progress < 1) return;
        if (work.Deed == Deed.Mend) Finish(work);
        else foreach (var squad in crews) TakeShelter(squad, bridge);
    }

    /// <summary>True for a man who stands at the end of the bridge and has nothing else to do.</summary>
    public static bool IsWorking(Soldier man, Bridge bridge) => man.Velocity.LengthSquared() < 0.25f && man.Vehicle is null && IsAtEnd(bridge, man.Position);

    public static bool IsAtEnd(Bridge bridge, Vector2 place) =>
        MathF.Min(Vector2.Distance(place, bridge.End(false)), Vector2.Distance(place, bridge.End(true))) <= Balance.Default.Bridges.WorkRange;

    /// <summary>The charges are in place. The engineers go back along the way they came, but the bridge stays theirs until it is gone.</summary>
    private void TakeShelter(Squad squad, Bridge bridge)
    {
        var map = world.Map;
        var end = Vector2.Distance(squad.Centre, bridge.End(false)) < Vector2.Distance(squad.Centre, bridge.End(true)) ? bridge.End(false) : bridge.End(true);
        var away = Formations.Facing(end - bridge.Centre);
        foreach (var metres in (float[])[ShelterMetres, ShelterMetres + 8, Rules.ClearMetres + 4])
        {
            foreach (var turn in (float[])[0, 0.4f, -0.4f, 0.8f, -0.8f, 1.2f, -1.2f])
            {
                var place = end + Formations.Direction(away + turn) * metres;
                if (!map.Contains((int)place.X, (int)place.Y) || !map.IsPassable(place) || map.HouseAt(place) is not null || !map.AreOnOneSide(map.CellOf(place), map.CellOf(end))) continue;
                var facing = Formations.Facing(bridge.Centre - place);
                var number = _crews[squad.Id];
                squad.Follow(new Order(place, facing, Approach: Approach.Fast).FilledWith(squad.Conduct), place, facing);
                _crews[squad.Id] = number;
                return;
            }
        }
    }

    /// <summary>Whether the own men, vehicles and lorries are far enough away. Of the enemy nobody takes care.</summary>
    private bool IsClear(Work work)
    {
        var bridge = world.Map.Bridges[work.Bridge];
        foreach (var man in world.Soldiers)
            if (man.Squad.Player == work.Player && man.Condition.IsAlive && !man.Condition.IsEvacuated && bridge.DistanceTo(man.Position) < Rules.ClearMetres) return false;
        return world.Operation?.Trucks.Exists(truck => truck.Player == work.Player && !truck.IsWreck && bridge.DistanceTo(truck.Position) < Lorries.Half.X) != true;
    }

    private void Finish(Work work)
    {
        foreach (var squad in CrewsOf(work).ToList()) Leave(squad);
        if (work.Deed == Deed.Mend) Mend(work.Bridge, work.Player);
        else Blow(work.Bridge, work.Player);
    }

    /// <summary>Blows up a bridge with charges on its piers, and whoever is on it.</summary>
    public void Blow(int number, int player)
    {
        var (map, bridge) = (world.Map, world.Map.Bridges[number]);
        if (map.IsDown(bridge)) return;
        foreach (var man in world.Soldiers.Where(man => man.Condition.IsAlive && man.Vehicle is null && bridge.IsOnSpan(man.Position)).ToList()) world.Combat.Strike(man, Wound.Dead);
        world.Vehicles.Sink(bridge);
        world.Operation?.LoseBridge(bridge);
        var (start, along) = bridge.RunsAlongX ? (new Vector2(bridge.X, bridge.Centre.Y), new Vector2(bridge.Width, 0)) : (new Vector2(bridge.Centre.X, bridge.Z), new Vector2(0, bridge.Depth));
        for (var i = 1; i <= Charges; i++) world.Grenades.Burst(start + along * i / (Charges + 1), Explosive.Shell, player);
        foreach (var cell in map.CellsOfSpan(bridge)) world.Works.Remove(cell);
        map.BringDown(bridge);
        world.Destruction.NoteBridge(number, isDown: true, player: -1);
        Settle(number);
    }

    /// <summary>The bridge can be crossed again, on what the engineers have laid across the gap.</summary>
    private void Mend(int number, int player)
    {
        var (map, bridge) = (world.Map, world.Map.Bridges[number]);
        if (!map.IsDown(bridge)) return;
        // Whatever lies in the river there would otherwise come up through the new deck.
        var aside = bridge.RunsAlongX ? new Vector2(0, AsideMetres) : new Vector2(AsideMetres, 0);
        foreach (var man in world.Soldiers) if (bridge.IsOnSpan(man.Position)) man.Position += aside;
        foreach (var vehicle in world.Vehicles.All) if (vehicle.IsWreck && bridge.DistanceToSpan(vehicle.Position) < vehicle.Values.Length / 2) vehicle.Position += aside;
        foreach (var truck in world.Operation?.Trucks ?? []) if (truck.IsWreck && bridge.DistanceToSpan(truck.Position) < Lorries.Half.X) truck.Position += aside;
        map.PutUp(bridge);
        world.Destruction.NoteBridge(number, isDown: false, player);
        world.Operation?.WinBridge(bridge, player);
        Settle(number);
    }

    /// <summary>Nothing is left of what anybody had begun there.</summary>
    private void Settle(int number)
    {
        _works.RemoveAll(work => work.Bridge == number);
        foreach (var crew in _crews.Where(pair => pair.Value == number).Select(pair => pair.Key).ToList()) _crews.Remove(crew);
    }
}
