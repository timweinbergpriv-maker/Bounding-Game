using System.Numerics;

namespace Bounding.Sim;

/// <summary>What the guns off the map fire.</summary>
public enum FireKind : byte
{
    Explosive,
    Smoke,

    /// <summary>Lights up the ground in the dark.</summary>
    Flare,
}

/// <summary>How far a call for fire has come.</summary>
public enum FirePhase : byte
{
    /// <summary>The guns are being laid.</summary>
    Preparing,

    /// <summary>Single shells, each corrected by whoever sees where the one before came down.</summary>
    Ranging,

    /// <summary>All guns fire.</summary>
    ForEffect,
}

/// <summary>Why the guns do not take a call.</summary>
public enum FireProblem : byte
{
    None,
    OutsideMap,

    /// <summary>They are still busy with the last call or not in position yet.</summary>
    NotReady,

    /// <summary>Own men are so near to the place that the shells would hit them as well.</summary>
    OwnMen,

    /// <summary>By day nobody needs a flare.</summary>
    Daylight,
}

/// <summary>
/// A call for fire that is being carried out. Seconds is the time until the next shell comes down, Left how
/// many of those for effect are still to be fired. IsHeld is true while own men at the place keep the guns waiting.
/// </summary>
public readonly record struct FireMissionState(FireKind Kind, Vector2 Target, FirePhase Phase, float Seconds, int Left, bool IsWatched, bool IsHeld);

/// <summary>The guns of the player: the seconds until they take the next call, and the one they work on now.</summary>
public readonly record struct ArtilleryState(float ReadyIn, FireMissionState? Mission);

/// <summary>What a player can tell beforehand about a call for fire. The simulation applies the same rules.</summary>
public static class FireRules
{
    private static readonly ArtilleryValues Rules = Balance.Default.Artillery;

    /// <summary>With less of the view than this nobody makes out where a shell comes down. Its flash is seen in the dark as well, but not through fog.</summary>
    internal const float SeesFrom = 0.3f;

    public static FireProblem Check(GameMap map, Snapshot snapshot, int player, FireKind kind, Vector2 target)
    {
        if (snapshot.Operation is not { } operation || operation.Artillery.ReadyIn > 0 || operation.Artillery.Mission is not null) return FireProblem.NotReady;
        return CheckPlace(map, kind, target, snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Dead).Select(man => man.Position));
    }

    internal static FireProblem CheckPlace(GameMap map, FireKind kind, Vector2 target, IEnumerable<Vector2> ownMen)
    {
        if (target.X < 0 || target.Y < 0 || target.X >= map.Width || target.Y >= map.Depth) return FireProblem.OutsideMap;
        if (kind == FireKind.Flare && map.Conditions.Daylight == Daylight.Day) return FireProblem.Daylight;
        return kind == FireKind.Explosive && ownMen.Any(man => Vector2.Distance(man, target) < Rules.OwnMenClearance) ? FireProblem.OwnMen : FireProblem.None;
    }

    /// <summary>
    /// Whether one of the player's men or drones has the place in view, as far as the player can tell. Smoke is
    /// left out: it may be gone when the shells fall.
    /// </summary>
    public static bool IsWatched(GameMap map, Snapshot snapshot, int player, Vector2 target)
    {
        var place = new Vector3(target.X, map.HeightAt(target) + 1, target.Y);
        if (snapshot.Air.Drones.Any(drone => drone.Player == player && drone.Kind == DroneKind.Scout && drone.Phase == DronePhase.OnStation
            && Vector2.Distance(new Vector2(drone.Position.X, drone.Position.Z), target) <= Balance.Default.Drones.ViewRadius)) return true;
        return snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Critical && Vector2.Distance(man.Position, target) <= Rules.SpotterRange)
            .OrderBy(man => Vector2.DistanceSquared(man.Position, target))
            .Any(man => Trace.Visibility(map, new Vector3(man.Position.X, map.HeightAt(man.Position) + MathF.Max(man.Lift, 0) + MathF.Max(man.Height - 0.1f, 0.2f), man.Position.Y), place) * MathF.Exp(-3 * Vector2.Distance(man.Position, target) / map.Sight) > SeesFrom);
    }
}

/// <summary>
/// Guns that stand far behind the front, off the map, one battery for each side of an operation. They
/// are called with supply. It takes time until the first shell comes down, and it rarely sits: whoever
/// sees it corrects the next one, and only then do all guns fire. Without anybody who sees the
/// place they fire by the map, and miss by as much as the first shell did. Flares need not sit: they are fired at once.
/// </summary>
internal sealed class Artillery(World world, Operation operation, uint seed)
{
    /// <summary>Own men closer than this make the guns start on the far side of the target.</summary>
    private const float CautiousWithin = 150;

    private const float SecondsBetweenShouts = 12;

    private static readonly ArtilleryValues Rules = Balance.Default.Artillery;

    private readonly Battery[] _batteries = [new(new RandomStream(seed, -2)), new(new RandomStream(seed, -3))];
    private readonly List<Shell> _shells = [];
    private readonly SortedDictionary<int, int> _shouts = [];

    private sealed class Battery(RandomStream random)
    {
        public RandomStream Random { get; } = random;

        /// <summary>From this tick on it takes a call.</summary>
        public int ReadyTick { get; set; } = World.Ticks(Rules.FirstReadySeconds);

        /// <summary>Whether its owner has been told that it is ready.</summary>
        public bool IsAnnounced { get; set; }

        public Mission? Mission { get; set; }
    }

    private sealed class Mission(FireKind kind, Vector2 target, Vector2 error, int nextTick, int left)
    {
        public FireKind Kind { get; } = kind;
        public Vector2 Target { get; } = target;

        /// <summary>By how much the guns are laid beside the target.</summary>
        public Vector2 Error { get; set; } = error;

        public FirePhase Phase { get; set; }

        /// <summary>When something happens next: a shell is fired, or the last one has come down and been judged.</summary>
        public int NextTick { get; set; } = nextTick;

        public int Left { get; set; } = left;
        public int RangingShells { get; set; }
        public bool IsWatched { get; set; }
        public int HeldTicks { get; set; }
    }

    private sealed record Shell(Vector2 Place, FireKind Kind, int HitTick, int Player)
    {
        public bool IsHeard { get; set; }
    }

    public bool Call(int player, FireSupportCommand command)
    {
        var (battery, side) = (_batteries[player], operation.Sides[player]);
        var values = Rules.Calls[command.Kind];
        if (battery.Mission is not null || world.Tick < battery.ReadyTick || side.Supply < values.Cost) return false;
        if (FireRules.CheckPlace(world.Map, command.Kind, command.Target, OwnMen(player)) != FireProblem.None) return false;

        side.Supply -= values.Cost;
        // Nobody lays the first shell between the target and his own men.
        var nearest = OwnMen(player).Where(man => Vector2.Distance(man, command.Target) < CautiousWithin)
            .Cast<Vector2?>().MinBy(man => Vector2.Distance(man!.Value, command.Target));
        var angle = nearest is { } own ? Formations.Facing(command.Target - own) + (battery.Random.Next() - 0.5f) * MathF.PI : battery.Random.Next() * MathF.Tau;
        var error = Formations.Direction(angle) * Rules.FirstError * MathF.Sqrt(battery.Random.Next());
        battery.Mission = new Mission(command.Kind, command.Target, error, world.Tick + World.Ticks(Rules.PrepareSeconds), values.Shells)
        {
            IsWatched = Watcher(player, command.Target).IsWatched,
        };
        return true;
    }

    /// <summary>Breaks off. What is in the air already comes down, and what has not been fired is paid back.</summary>
    public bool CeaseFire(int player)
    {
        if (_batteries[player].Mission is not { Left: > 0 } mission) return false;
        End(player, mission);
        return true;
    }

    public void Update()
    {
        for (var player = 0; player < _batteries.Length; player++)
        {
            var battery = _batteries[player];
            if (battery.Mission is { } mission) Serve(player, battery, mission);
            else if (!battery.IsAnnounced && world.Tick >= battery.ReadyTick)
            {
                battery.IsAnnounced = true;
                if (operation.Sides[player].HasBase) Tell(player, News.ArtilleryReady, operation.Sides[player].Base.Centre);
            }
        }
        for (var i = _shells.Count - 1; i >= 0; i--)
        {
            var shell = _shells[i];
            if (!shell.IsHeard && world.Tick >= shell.HitTick - World.Ticks(Rules.WhistleSeconds)) Alarm(i);
            if (world.Tick < shell.HitTick) continue;
            _shells.RemoveAt(i);
            if (shell.Kind == FireKind.Smoke) world.Smoke.Add(shell.Place);
            else if (shell.Kind == FireKind.Flare) world.Flares.Add(shell.Place);
            else world.Grenades.Burst(shell.Place, Explosive.Shell, shell.Player);
        }
    }

    public ArtilleryState Report(int player)
    {
        var battery = _batteries[player];
        FireMissionState? state = battery.Mission is { } mission
            ? new FireMissionState(mission.Kind, mission.Target, mission.Phase, SecondsToHit(player, mission), mission.Left, mission.IsWatched, mission.HeldTicks > 0)
            : null;
        return new ArtilleryState(MathF.Max(0, (battery.ReadyTick - world.Tick) * Simulation.TickSeconds), state);
    }

    private float SecondsToHit(int player, Mission mission)
    {
        var ticks = int.MaxValue;
        foreach (var shell in _shells)
            if (shell.Player == player) ticks = Math.Min(ticks, shell.HitTick - world.Tick);
        if (ticks == int.MaxValue) ticks = mission.NextTick - world.Tick + World.Ticks(Rules.FlightSeconds);
        return MathF.Max(0, ticks * Simulation.TickSeconds);
    }

    private void Serve(int player, Battery battery, Mission mission)
    {
        if (world.Tick < mission.NextTick) return;
        // The last shell has come down.
        if (mission.Left == 0)
        {
            (battery.Mission, battery.ReadyTick, battery.IsAnnounced) = (null, world.Tick + ReadyTicks(mission.Kind), false);
            return;
        }
        if (FireRules.CheckPlace(world.Map, mission.Kind, mission.Target, OwnMen(player)) != FireProblem.None)
        {
            if (mission.HeldTicks++ == 0) Tell(player, News.ArtilleryHeld, mission.Target);
            if (mission.HeldTicks > World.Ticks(Rules.HoldSeconds)) End(player, mission);
            return;
        }
        mission.HeldTicks = 0;

        if (mission.Kind == FireKind.Flare && mission.Phase == FirePhase.Preparing) (mission.Phase, mission.Error) = (FirePhase.ForEffect, Vector2.Zero);
        if (mission.Phase == FirePhase.Preparing)
        {
            mission.Phase = FirePhase.Ranging;
            Range(player, battery, mission);
            return;
        }
        if (mission.Phase == FirePhase.Ranging)
        {
            (mission.IsWatched, var spotter) = Watcher(player, mission.Target);
            if (mission.IsWatched)
            {
                mission.Error *= Rules.Correction;
                if (mission.Error.Length() > Rules.GoodEnough && mission.RangingShells < Rules.MostRangingShells)
                {
                    if (spotter is not null) world.Report(spotter, "Einschlag gesehen. Wir korrigieren.");
                    Range(player, battery, mission);
                    return;
                }
                if (spotter is not null) world.Report(spotter, "Einschlag liegt gut. Wirkungsfeuer.");
            }
            else Tell(player, News.ArtilleryBlind, mission.Target);
            mission.Phase = FirePhase.ForEffect;
        }
        Fire(player, battery, mission, Rules.Calls[mission.Kind].Scatter);
        mission.Left--;
        var pause = Rules.SecondsBetweenShells * (0.5f + battery.Random.Next());
        mission.NextTick = world.Tick + World.Ticks(mission.Left > 0 ? pause : Rules.FlightSeconds);
    }

    /// <summary>A single shell. It is judged a moment after it has come down.</summary>
    private void Range(int player, Battery battery, Mission mission)
    {
        mission.RangingShells++;
        Fire(player, battery, mission, Rules.RangingScatter);
        mission.NextTick = world.Tick + World.Ticks(Rules.FlightSeconds + Rules.CorrectSeconds);
    }

    private void Fire(int player, Battery battery, Mission mission, float scatter)
    {
        var corner = new Vector2(world.Map.Width - 0.01f, world.Map.Depth - 0.01f);
        var place = mission.Target + mission.Error + Formations.Direction(battery.Random.Next() * MathF.Tau) * scatter * MathF.Sqrt(battery.Random.Next());
        _shells.Add(new Shell(Vector2.Clamp(place, Vector2.Zero, corner), mission.Kind, world.Tick + World.Ticks(Rules.FlightSeconds), player));
    }

    private static int ReadyTicks(FireKind kind) => World.Ticks(Rules.Calls[kind].ReadySeconds ?? Rules.ReadySeconds);

    /// <summary>The guns get ready for the next call just as if they had fired everything.</summary>
    private void End(int player, Mission mission)
    {
        var values = Rules.Calls[mission.Kind];
        operation.Sides[player].Supply += values.Cost * mission.Left / values.Shells;
        var battery = _batteries[player];
        (battery.Mission, battery.ReadyTick, battery.IsAnnounced) = (null, world.Tick + ReadyTicks(mission.Kind), false);
        Tell(player, News.ArtilleryStopped, mission.Target);
    }

    /// <summary>A heavy shell can be heard coming. Whoever is quick enough throws himself down.</summary>
    private void Alarm(int index)
    {
        var shell = _shells[index];
        shell.IsHeard = true;
        // A flare goes off high up in the air, with hardly a sound.
        if (shell.Kind == FireKind.Flare) return;
        world.Events.Add(new IncomingEvent(new Vector3(shell.Place.X, world.Map.HeightAt(shell.Place), shell.Place.Y), (shell.HitTick - world.Tick) * Simulation.TickSeconds));
        if (shell.Kind == FireKind.Smoke) return;
        // Whoever holds a place with a dugout close by runs for it at the whistle, not only at the burst.
        foreach (var squad in world.Squads) squad.Tactics.TakeShelter(shell.Place);
        foreach (var soldier in world.Soldiers)
        {
            if (!soldier.Condition.IsConscious || soldier.Vehicle is not null || Vector2.Distance(soldier.Position, shell.Place) > Rules.WhistleRange) continue;
            if (soldier.Random.Next() >= Balance.Default.Grenades.NoticeChance) continue;
            soldier.Startle();
            var squad = soldier.Squad.Id;
            if (_shouts.TryGetValue(squad, out var last) && world.Tick - last < World.Ticks(SecondsBetweenShouts)) continue;
            _shouts[squad] = world.Tick;
            world.Say(soldier, "Artillerie!");
        }
    }

    /// <summary>Whether somebody has the place in view, and the squad that does. A drone may do without one that could speak.</summary>
    private (bool IsWatched, Squad? Squad) Watcher(int player, Vector2 target)
    {
        var place = new Vector3(target.X, world.Map.HeightAt(target) + 1, target.Y);
        Soldier? nearest = null;
        var least = Rules.SpotterRange;
        foreach (var soldier in world.Soldiers)
        {
            if (soldier.Squad.Player != player || soldier.Condition is not { IsConscious: true, Pressure: < Pressure.Pinned }) continue;
            var distance = Vector2.Distance(soldier.Position, target);
            if (distance > least || world.Visibility(soldier.Eyes, place, Light.Own) <= FireRules.SeesFrom) continue;
            (nearest, least) = (soldier, distance);
        }
        if (nearest is not null) return (true, nearest.Squad);
        return world.Drones.WatcherOf(player, target) is { } drone ? (true, drone.Pilot.Squad) : (false, null);
    }

    private IEnumerable<Vector2> OwnMen(int player) =>
        world.Soldiers.Where(soldier => soldier.Squad.Player == player && soldier.Condition is { IsAlive: true, IsEvacuated: false }).Select(soldier => soldier.Position);

    private void Tell(int player, News news, Vector2 place) => world.Events.Add(new NewsEvent(player, news, place));
}
