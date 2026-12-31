using System.Numerics;

namespace Bounding.Sim;

public enum DroneKind : byte
{
    /// <summary>Hovers over a place and shows its team what is down there.</summary>
    Scout,

    /// <summary>Carries a charge and is flown into its target.</summary>
    Strike,
}

public enum DronePhase : byte
{
    Outbound,
    OnStation,
    Diving,
    Returning,

    /// <summary>Shot down or without a signal: nobody flies it any more.</summary>
    Falling,
}

/// <summary>A drone in the air. The position is that of the machine itself, Y is its height.</summary>
/// <param name="Battery">What is left of the battery from 0 to 1. Always 1 for drones of the enemy.</param>
public readonly record struct DroneState(int Id, int Player, DroneKind Kind, DronePhase Phase, Vector3 Position, float Facing, float Battery);

/// <summary>An own jammer that is switched on.</summary>
public readonly record struct JammerState(int SquadId, Vector2 Position, float Radius);

/// <summary>What an own drone team has left, not counting what is in the air.</summary>
public readonly record struct DroneTeamState(int SquadId, int Scouts, int Strikes);

/// <summary>Everything about drones that a player knows.</summary>
public sealed record AirState(DroneState[] Drones, JammerState[] Jammers, DroneTeamState[] Teams)
{
    public static readonly AirState Empty = new([], [], []);
}

internal sealed class Drone(int id, DroneKind kind, Soldier pilot, Vector3 position, Vector2 target)
{
    public int Id { get; } = id;
    public DroneKind Kind { get; } = kind;
    public int Player { get; } = pilot.Squad.Player;

    /// <summary>Whoever flies it. Another man of the team may take over.</summary>
    public Soldier Pilot { get; set; } = pilot;

    /// <summary>Where it set out, and where it lands when nobody waits for it.</summary>
    public Vector2 Home { get; } = new(position.X, position.Z);

    public Vector2 Target { get; } = target;
    public Vector3 Position { get; set; } = position;
    public Vector3 Velocity { get; set; }
    public float Facing { get; set; } = Formations.Facing(target - new Vector2(position.X, position.Z));
    public DronePhase Phase { get; set; }
    public float Seconds { get; set; }
    public float StationSeconds { get; set; }

    /// <summary>The man a strike drone is flown at.</summary>
    public Soldier? Victim { get; set; }

    /// <summary>The place it dives at: where the victim was last in its picture.</summary>
    public Vector2 Aim { get; set; } = target;

    /// <summary>How far each enemy below has caught the eye of the pilot. He is seen from 1 on.</summary>
    public SortedDictionary<int, float> Attention { get; } = [];

    /// <summary>Men of the other side who know of it, and since which tick they have not heard it any more.</summary>
    public SortedDictionary<int, int> KnownTo { get; } = [];

    public DroneValues Values => Balance.Default.Drones.Kinds[Kind];
    public Vector2 Place => new(Position.X, Position.Z);
    public bool IsFlown => Phase != DronePhase.Falling;
}

/// <summary>
/// Everything that flies: how drones get to their target, what they see from above, who hears and
/// hits them, and what a jammer does to them. When and where to fly is up to <see cref="DroneTeam"/>.
/// </summary>
internal sealed class Drones(World world)
{
    private const int LookInterval = 5;
    private const float LookSeconds = LookInterval * Simulation.TickSeconds;
    private const float AttentionSeconds = 3;
    private const float KnownSeconds = 2;
    private const float OrbitMetres = 10;
    private const float LandedMetres = 3;
    private const float PickUpMetres = 25;
    private const float Climb = 9;
    private const float Gravity = 10;

    /// <summary>A pilot takes aim at men this near to the place he was sent to.</summary>
    private const float SearchMetres = 25;
    private const float SearchFrom = 45;
    private const float LongestSearchSeconds = 12;
    private const float RunningTargetShare = 0.6f;
    private const float ChanceThroughBranches = 0.5f;
    private const float CrownReach = 2.5f;
    private const float CrownShare = 0.6f;
    private const float DugInShare = 0.6f;
    private const float NestShare = 0.3f;

    private static readonly DroneRules Rules = Balance.Default.Drones;

    private readonly List<Drone> _flying = [];
    private readonly SortedDictionary<int, DroneTeam> _teams = [];
    private readonly SortedDictionary<int, Jammer> _jammers = [];
    private int _nextId;

    public IReadOnlyList<Drone> Flying => _flying;

    public void Enlist(Squad squad)
    {
        if (squad.Type == SquadType.Drone) _teams[squad.Id] = new DroneTeam(world, squad);
        if (squad.Type == SquadType.Jammer) _jammers[squad.Id] = new Jammer(world, squad);
    }

    public void Clear()
    {
        _teams.Clear();
        _jammers.Clear();
    }

    public DroneTeam? TeamOf(Squad squad) => _teams.GetValueOrDefault(squad.Id);

    public Drone Launch(Soldier pilot, DroneKind kind, Vector2 target)
    {
        var drone = new Drone(_nextId++, kind, pilot, pilot.Above(1.5f), target);
        _flying.Add(drone);
        return drone;
    }

    public void Update()
    {
        foreach (var team in _teams.Values) team.Update();
        foreach (var jammer in _jammers.Values) jammer.Update();
        for (var i = _flying.Count - 1; i >= 0; i--)
        {
            var drone = _flying[i];
            if (drone.IsFlown) Check(drone);
            if (Fly(drone))
            {
                _flying.RemoveAt(i);
                continue;
            }
            if ((world.Tick + drone.Id) % LookInterval != 0) continue;
            BeNoticed(drone);
            BeTracked(drone);
            if (drone.IsFlown && IsLinked(drone)) Look(drone);
        }
    }

    // ---- What others ask

    /// <summary>
    /// How open a place lies to the sky, from 0 under a roof to 1 on a field. Trees spread their
    /// crowns over the ground next to them.
    /// </summary>
    /// <param name="storey">The floor of a house he is on: on a roof that men walk on nothing is over him.</param>
    public float Openness(Vector2 place, int storey = 0)
    {
        if (world.Map.HouseAt(place) is { } house && !(house.HasTerrace && storey > 0) || world.Works.IsDugout(place)) return 0;
        var openness = world.Works.NetOver(place) is null ? 1f : Balance.Default.Works.NetView;
        if (world.Works.IsNest(world.Map.CellOf(place))) openness *= NestShare;
        int px = (int)MathF.Floor(place.X), pz = (int)MathF.Floor(place.Y), reach = (int)MathF.Ceiling(CrownReach);
        for (var z = pz - reach; z <= pz + reach; z++)
            for (var x = px - reach; x <= px + reach; x++)
                if (world.Map.Contains(x, z) && world.Map[x, z] == Terrain.Tree
                    && Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), place) <= CrownReach) openness *= CrownShare;
        return openness;
    }

    /// <summary>What a drone can make out of a man, from 0 to 1.</summary>
    public float ViewOf(Drone drone, Soldier man)
    {
        var openness = Openness(man.Position, man.Storey);
        if (openness < 0.05f) return 0;
        if (world.Map.DugAt((int)man.Position.X, (int)man.Position.Y) >= 0.5f) openness *= DugInShare;
        return openness * world.Visibility(drone.Position, man.Top, Light.Thermal);
    }

    /// <summary>A scout drone of the player that has the place in its picture, or null.</summary>
    public Drone? WatcherOf(int player, Vector2 place) => _flying.Find(drone => drone.Player == player && drone is { Kind: DroneKind.Scout, IsFlown: true }
        && Vector2.Distance(drone.Place, place) <= Rules.ViewRadius && IsLinked(drone)
        && world.Visibility(drone.Position, new Vector3(place.X, world.Map.HeightAt(place) + 1, place.Y)) > 0.3f);

    public bool Sees(int player, int soldierId) =>
        _flying.Any(drone => drone.Player == player && drone.IsFlown && drone.Attention.GetValueOrDefault(soldierId) >= 1);

    /// <summary>The strike drone this man knows to be coming close, or null.</summary>
    public Drone? ThreatTo(Soldier soldier) => _flying
        .Where(drone => drone.Kind == DroneKind.Strike && drone.IsFlown && Knows(soldier, drone)
            && Vector2.Distance(drone.Place, soldier.Position) <= Rules.AlarmRange)
        .MinBy(drone => Vector3.Distance(drone.Position, soldier.Top));

    /// <summary>The nearest hostile drone this man knows of and can fire at, the dangerous ones first.</summary>
    public Drone? TargetFor(Soldier soldier) => _flying
        .Where(drone => drone.IsFlown && Knows(soldier, drone) && CanFireAt(soldier, drone))
        .OrderByDescending(drone => drone.Kind).ThenBy(drone => Vector3.Distance(drone.Position, soldier.Top)).FirstOrDefault();

    /// <summary>The hostile drone a vehicle with a radar fires at, those that attack first.</summary>
    /// <param name="mindsScouts">Whether one that only watches is worth it as well.</param>
    public Drone? TargetFor(Vehicle vehicle, float range, bool mindsScouts) => _flying
        .Where(drone => drone.IsFlown && drone.Player != vehicle.Squad.Player && (mindsScouts || drone.Kind == DroneKind.Strike) && Knows(vehicle.Commander, drone)
            && IsInReach(vehicle, drone, range))
        .OrderByDescending(drone => drone.Kind).ThenBy(drone => Vector3.Distance(drone.Position, vehicle.Commander.Eyes)).FirstOrDefault();

    private bool IsInReach(Vehicle vehicle, Drone drone, float range) => Vector3.Distance(drone.Position, vehicle.Commander.Eyes) <= range
        && Trace.Reach(world.Map, vehicle.Commander.Eyes, drone.Position, () => false) > 0.99f;

    /// <summary>A shell has gone off right beside it. Its team keeps others away from there for a while.</summary>
    public void ShootDown(Drone drone, Soldier shooter)
    {
        Drop(drone);
        world.Say(shooter, "Drohne ist unten!");
        TeamOf(drone.Pilot.Squad)?.NoteLoss(drone.Place);
    }

    public bool CanFireAt(Soldier soldier, Drone drone) =>
        drone.IsFlown && Vector3.Distance(drone.Position, soldier.Eyes) <= Rules.FireRange
        && world.Visibility(soldier.Eyes, drone.Position) > 0.3f
        && Trace.Reach(world.Map, soldier.Eyes, drone.Position, () => false) > 0.99f;

    public Drone? Find(int id) => _flying.Find(drone => drone.Id == id);

    public bool IsKnownNear(int player, Vector2 place, float within) => _flying.Any(drone =>
        drone.Player != player && drone.IsFlown && Vector2.Distance(drone.Place, place) <= within && IsKnownTo(player, drone));

    /// <summary>True where a jammer drowns the signal. It makes no difference whose drone it is.</summary>
    public bool IsJammed(Vector2 place) => JammerAt(place) is not null;

    /// <summary>True when the way leads through the field of an own jammer, which the team knows about.</summary>
    public bool IsJammedByOwn(int player, Vector2 from, Vector2 to) => _jammers.Values.Any(jammer =>
    {
        if (jammer.Squad.Player != player || !jammer.IsOn || jammer.Carrier is not { } carrier) return false;
        var way = to - from;
        var share = Math.Clamp(Vector2.Dot(carrier.Position - from, way) / MathF.Max(way.LengthSquared(), 0.01f), 0, 1);
        return Vector2.Distance(from + way * share, carrier.Position) <= Rules.JammerRadius;
    });

    /// <summary>A bullet flies from one point to the other. A drone of the enemy in its way comes down.</summary>
    public void Struck(Soldier shooter, Vector3 from, Vector3 to)
    {
        foreach (var drone in _flying)
        {
            if (drone.Player == shooter.Squad.Player || !drone.IsFlown) continue;
            var way = to - from;
            var share = Math.Clamp(Vector3.Dot(drone.Position - from, way) / way.LengthSquared(), 0, 1);
            if (Vector3.Distance(from + way * share, drone.Position) > drone.Values.Size) continue;
            Drop(drone);
            world.Say(shooter, "Drohne ist unten!");
        }
    }

    public AirState Report(int player, bool seesAll = false)
    {
        if (_flying.Count + _teams.Count + _jammers.Count == 0) return AirState.Empty;
        return new AirState(
            [.. _flying.Where(drone => seesAll || drone.Player == player || IsKnownTo(player, drone)).Select(drone => new DroneState(
                drone.Id, drone.Player, drone.Kind, drone.Phase, drone.Position, drone.Facing,
                drone.Player == player ? Math.Clamp(1 - drone.Seconds / drone.Values.FlightSeconds, 0, 1) : 1))],
            [.. _jammers.Values.Where(jammer => jammer.Squad.Player == player && jammer is { IsOn: true, Carrier: not null })
                .Select(jammer => new JammerState(jammer.Squad.Id, jammer.Carrier!.Position, Rules.JammerRadius))],
            [.. _teams.Values.Where(team => team.Squad.Player == player && team.Squad.Fit.Any())
                .Select(team => new DroneTeamState(team.Squad.Id, team.Scouts, team.Strikes))]);
    }

    // ---- Flying

    private Jammer? JammerAt(Vector2 place) => _jammers.Values.FirstOrDefault(jammer =>
        jammer is { IsOn: true, Carrier: { } carrier } && Vector2.Distance(carrier.Position, place) <= Rules.JammerRadius);

    private static bool IsLinked(Drone drone) =>
        drone.Pilot.Condition.IsConscious && drone.Pilot.Action is FlyDroneAction action && action.Drone == drone;

    /// <summary>Looks after signal and battery.</summary>
    private void Check(Drone drone)
    {
        drone.Seconds += Simulation.TickSeconds;
        var isJammed = JammerAt(drone.Place) is not null;
        var isOutOfRange = Vector2.Distance(drone.Place, drone.Pilot.Position) > drone.Values.Range;
        var hasSignal = IsLinked(drone) && !isJammed && !isOutOfRange;
        if (drone.Kind == DroneKind.Strike)
        {
            // In a dive the last metres go by themselves; before that no picture means no hit.
            var isAsGoodAsThere = drone.Phase == DronePhase.Diving && Vector2.Distance(drone.Place, drone.Aim) < 6;
            if (hasSignal || isAsGoodAsThere) return;
            if (isJammed) world.ReportOnce(drone.Pilot.Squad, "Drohne gestört, kein Bild mehr.");
            Drop(drone);
            return;
        }
        if (drone.Phase == DronePhase.Returning) return;
        var flightHome = Vector2.Distance(drone.Place, drone.Pilot.Position) / drone.Values.Speed;
        var isEmpty = drone.Seconds + flightHome + 5 > drone.Values.FlightSeconds;
        if (hasSignal && !isEmpty) return;
        // Without a signal it turns round by itself and flies home.
        if (isJammed)
        {
            world.ReportOnce(drone.Pilot.Squad, "Drohne gestört, kommt zurück.");
            TeamOf(drone.Pilot.Squad)?.NoteJammed(drone.Target);
        }
        drone.Attention.Clear();
        drone.Phase = DronePhase.Returning;
    }

    /// <summary>Moves it on. True when it is gone: landed, crashed or gone off.</summary>
    private bool Fly(Drone drone)
    {
        var values = drone.Values;
        switch (drone.Phase)
        {
            case DronePhase.Falling:
                drone.Velocity = new Vector3(drone.Velocity.X * 0.98f, drone.Velocity.Y - Gravity * Simulation.TickSeconds, drone.Velocity.Z * 0.98f);
                var isDown = Move(drone);
                if (isDown && drone.Kind == DroneKind.Strike && drone.Pilot.Random.Next() < Rules.CrashBurstChance) Burst(drone);
                return isDown;

            case DronePhase.Diving:
                if (drone.Victim is { } victim && victim.Condition.IsAlive && ViewOf(drone, victim) > 0.1f) drone.Aim = victim.Position;
                var goal = new Vector3(drone.Aim.X, world.Map.HeightAt(drone.Aim) + 0.5f, drone.Aim.Y);
                var way = goal - drone.Position;
                if (way.Length() <= values.Speed * Simulation.TickSeconds * 1.5f)
                {
                    Impact(drone);
                    return true;
                }
                drone.Velocity = Vector3.Normalize(way) * values.Speed;
                if (IsCaught(drone)) return true;
                if (!Move(drone)) return false;
                Burst(drone);
                return true;

            case DronePhase.Returning:
                var waits = drone.Pilot.Condition.IsConscious;
                var home = waits ? drone.Pilot.Position : drone.Home;
                Steer(drone, home, Vector2.Distance(drone.Place, home) < 12 ? 1 : values.Altitude);
                if (Vector2.Distance(drone.Place, home) > LandedMetres || drone.Position.Y > world.Map.HeightAt(drone.Place) + 3) return false;
                var team = TeamOf(drone.Pilot.Squad);
                if (team is not null && team.Squad.Fit.Any(man => Vector2.Distance(man.Position, home) < PickUpMetres)) team.TakeBack(drone);
                return true;

            case DronePhase.OnStation:
                drone.StationSeconds += Simulation.TickSeconds;
                Steer(drone, drone.Target + Formations.Direction(drone.StationSeconds * 0.5f) * OrbitMetres, values.Altitude);
                if (drone.Kind == DroneKind.Strike && drone.StationSeconds > LongestSearchSeconds) drone.Phase = DronePhase.Diving;
                return false;

            default:
                Steer(drone, drone.Target, values.Altitude);
                if (Vector2.Distance(drone.Place, drone.Target) < OrbitMetres) drone.Phase = DronePhase.OnStation;
                return false;
        }
    }

    /// <summary>Whether a net stops it on the way down. It goes off up there or stays hanging, and does nobody harm.</summary>
    private bool IsCaught(Drone drone)
    {
        var rules = Balance.Default.Works;
        var top = world.Map.SurfaceAt(drone.Place) + rules.NetHeight;
        var next = drone.Position.Y + drone.Velocity.Y * Simulation.TickSeconds;
        // Only in the moment in which it gets to the net.
        if (drone.Position.Y < top || next >= top || world.Works.NetOver(drone.Place) is not { } net) return false;
        if (drone.Pilot.Random.Next() >= rules.NetCatches) return false;
        if (drone.Pilot.Random.Next() < rules.NetTears)
        {
            world.Events.Add(new BlastEvent(new Vector3(drone.Place.X, top, drone.Place.Y), Explosive.DroneCharge));
            world.Works.Remove(net);
        }
        if (world.Squads.Where(squad => squad.Player != drone.Player && squad.Leader is not null).MinBy(squad => Vector2.Distance(squad.Centre, drone.Place)) is { } saved
            && Vector2.Distance(saved.Centre, drone.Place) < Rules.AlarmRange) world.Report(saved, "Drohne hängt im Netz.");
        return true;
    }

    private void Steer(Drone drone, Vector2 goal, float altitude)
    {
        var way = goal - drone.Place;
        var level = way.Length() < 0.1f ? Vector2.Zero : Vector2.Normalize(way) * MathF.Min(drone.Values.Speed, way.Length() * 1.5f);
        // It keeps its height over whatever is highest just ahead.
        var ahead = Inside(drone.Place + level * 0.7f);
        var ground = MathF.Max(world.Map.SurfaceAt(drone.Place), world.Map.SurfaceAt(ahead));
        var lift = Math.Clamp((ground + altitude - drone.Position.Y) * 1.5f, -Climb, Climb);
        drone.Velocity = Vector3.Lerp(drone.Velocity, new Vector3(level.X, lift, level.Y), 0.12f);
        Move(drone);
    }

    /// <summary>True when it runs into something on the way, which only matters in a dive or a fall.</summary>
    private bool Move(Drone drone)
    {
        var next = drone.Position + drone.Velocity * Simulation.TickSeconds;
        var place = Inside(new Vector2(next.X, next.Z));
        next = new Vector3(place.X, next.Y, place.Y);
        var level = new Vector2(drone.Velocity.X, drone.Velocity.Z);
        if (level.Length() > 0.5f) drone.Facing = Formations.Facing(level);
        var isLow = drone.Phase is DronePhase.Diving or DronePhase.Falling;
        if (isLow)
        {
            var reach = Trace.Reach(world.Map, drone.Position, next, () => drone.Pilot.Random.Next() < ChanceThroughBranches);
            var ground = world.Map.HeightAt(place);
            if (reach < 1 || next.Y <= ground)
            {
                drone.Position = reach < 1 ? Vector3.Lerp(drone.Position, next, MathF.Max(0, reach - 0.01f)) : next with { Y = ground };
                return true;
            }
        }
        drone.Position = next;
        return false;
    }

    private Vector2 Inside(Vector2 place) => Vector2.Clamp(place, new Vector2(0.5f), new Vector2(world.Map.Width - 0.5f, world.Map.Depth - 0.5f));

    private void Drop(Drone drone)
    {
        drone.Phase = DronePhase.Falling;
        drone.Attention.Clear();
        if (drone.Kind == DroneKind.Scout) world.ReportOnce(drone.Pilot.Squad, "Drohne verloren.");
    }

    /// <summary>
    /// The end of a dive. Even a good pilot misses often: the picture breaks up near the ground,
    /// the target runs, or it gets caught in the branches.
    /// </summary>
    private void Impact(Drone drone)
    {
        var random = drone.Pilot.Random;
        var chance = Rules.HitChance * MathF.Min(1, Openness(drone.Aim, world.Map.HouseAt(drone.Aim) is { HasTerrace: true } ? 1 : 0) + 0.1f)
            * (drone.Victim?.Activity == Activity.Running ? RunningTargetShare : 1);
        if (random.Next() < chance)
        {
            Burst(drone);
            return;
        }
        // Some do not go off at all, the others beside the target.
        if (random.Next() < Rules.DudChance) return;
        var miss = 4 + 5 * random.Next();
        var place = Inside(drone.Aim + Formations.Direction(random.Next() * MathF.Tau) * miss);
        if (world.Map.HouseAt(place) is null) drone.Position = new Vector3(place.X, world.Map.HeightAt(place), place.Y);
        Burst(drone);
    }

    private void Burst(Drone drone) => world.Grenades.Burst(drone.Place, Explosive.DroneCharge, drone.Player);

    // ---- Seeing and being noticed

    private void Look(Drone drone)
    {
        if (drone.Kind == DroneKind.Strike)
        {
            Aim(drone);
            return;
        }
        if (drone.Phase == DronePhase.Returning) return;
        foreach (var enemy in world.Soldiers)
        {
            if (enemy.Squad.Player == drone.Player) continue;
            var isInView = enemy.Condition.IsConscious && !Perception.IsHidden(enemy) && Vector2.Distance(enemy.Position, drone.Place) <= Rules.ViewRadius;
            var view = isInView ? ViewOf(drone, enemy) : 0;
            var attention = drone.Attention.GetValueOrDefault(enemy.Id);
            attention = view > 0.05f
                ? MathF.Min(1, attention + view * LookSeconds / Rules.NoticeSeconds * enemy.Activity switch
                {
                    Activity.Running or Activity.Climbing => 2,
                    Activity.Walking => 1.3f,
                    _ => 0.7f,
                })
                : attention - LookSeconds / AttentionSeconds;
            if (attention <= 0)
            {
                drone.Attention.Remove(enemy.Id);
                continue;
            }
            // Out of the picture he is gone at once, but his pilot still knows where to look.
            drone.Attention[enemy.Id] = view > 0.05f ? attention : MathF.Min(attention, 0.9f);
            if (view > 0.05f && attention >= 1) world.Perception.Relay(drone.Pilot, enemy, Rules.ReportError);
        }
    }

    /// <summary>The pilot of a strike drone looks for the man he was sent after, or anyone near him.</summary>
    private void Aim(Drone drone)
    {
        if (drone.Phase is not (DronePhase.Outbound or DronePhase.OnStation) || Vector2.Distance(drone.Place, drone.Target) > SearchFrom) return;
        var victim = world.Soldiers
            .Where(enemy => enemy.Squad.Player != drone.Player && enemy.Condition.IsConscious
                && Vector2.Distance(enemy.Position, drone.Target) <= SearchMetres && ViewOf(drone, enemy) > 0.25f)
            .MinBy(enemy => Vector2.Distance(enemy.Position, drone.Target));
        if (victim is null) return;
        drone.Victim = victim;
        drone.Aim = victim.Position;
        drone.Phase = DronePhase.Diving;
    }

    private bool Knows(Soldier soldier, Drone drone) =>
        drone.KnownTo.TryGetValue(soldier.Id, out var tick) && world.Tick - tick <= World.Ticks(KnownSeconds);

    private bool IsKnownTo(int player, Drone drone) => drone.KnownTo.Any(known =>
        world.Soldiers[known.Key] is { Condition.IsConscious: true } soldier && soldier.Squad.Player == player
        && world.Tick - known.Value <= World.Ticks(KnownSeconds));

    /// <summary>A radar finds it from far away, at night and in fog as well, but not behind houses and hills. The whole side hears of it.</summary>
    private void BeTracked(Drone drone)
    {
        if (!drone.IsFlown) return;
        foreach (var vehicle in world.Vehicles.All)
            if (!vehicle.IsWreck && vehicle.Squad.Player != drone.Player && vehicle.Values.AirDefence is { } rules && vehicle.Commander.Condition.IsConscious
                && IsInReach(vehicle, drone, rules.RadarRange)) drone.KnownTo[vehicle.Commander.Id] = world.Tick;
    }

    /// <summary>A drone is heard before it is seen. Whoever knows of it tells the men next to him.</summary>
    private void BeNoticed(Drone drone)
    {
        foreach (var soldier in world.Soldiers)
        {
            if (soldier.Squad.Player == drone.Player || !soldier.Condition.IsConscious) continue;
            var distance = Vector3.Distance(soldier.Top, drone.Position);
            var range = drone.Values.HeardFrom * world.Hearing * (soldier.Squad.IsInCombat ? 0.6f : 1) * (world.Map.HouseAt(soldier.Position) is null ? 1 : 0.5f);
            if (distance > range) continue;
            if (!Knows(soldier, drone))
            {
                var isTold = soldier.Squad.Members.Any(other => other != soldier && Knows(other, drone));
                var chance = LookSeconds * (isTold ? 1 : 0.4f) * (1.1f - distance / range) * Balance.Default.Perception.Pressure[soldier.Condition.Pressure];
                if (soldier.Random.Next() >= chance) continue;
                var isFirst = !soldier.Squad.Members.Any(other => drone.KnownTo.ContainsKey(other.Id));
                if (isFirst)
                {
                    world.Say(soldier, drone.Kind == DroneKind.Strike ? "Drohne, Deckung!" : "Drohne über uns!");
                    world.ReportOnce(soldier.Squad, drone.Kind == DroneKind.Strike ? "Angriffsdrohne im Anflug!" : "Drohne über uns.");
                }
                if (drone.Kind == DroneKind.Strike) soldier.Reconsider();
            }
            drone.KnownTo[soldier.Id] = world.Tick;
        }
    }
}

/// <summary>
/// A set on the back of one man that drowns the signal of every drone around it, whoever it
/// belongs to. The team switches it on when a drone comes near. While it is on, others can take
/// its bearings.
/// </summary>
internal sealed class Jammer(World world, Squad squad)
{
    private const float SecondsBetweenBearings = 10;

    private int _onUntil = -1;
    private int _nextBearing;

    public Squad Squad => squad;
    public bool IsOn => world.Tick < _onUntil;
    public Soldier? Carrier => squad.Members.FirstOrDefault(man => man.Condition.IsConscious && man != squad.Leader) ?? squad.Leader;

    public void Update()
    {
        if ((world.Tick + squad.Id) % (Simulation.TicksPerSecond / 2) != 0 || Carrier is not { } carrier) return;
        var rules = Balance.Default.Drones;
        if (world.Drones.IsKnownNear(squad.Player, carrier.Position, rules.JammerRadius * 1.5f))
        {
            if (!IsOn) world.ReportOnce(squad, "Störsender läuft.");
            _onUntil = world.Tick + World.Ticks(rules.JammerSeconds);
        }
        if (!IsOn || world.Tick < _nextBearing) return;
        _nextBearing = world.Tick + World.Ticks(SecondsBetweenBearings);
        foreach (var other in world.Squads)
            if (other.Player != squad.Player && other.Type is (SquadType.Drone or SquadType.Jammer) && other.Leader is { } listener)
                world.Perception.TakeBearing(listener, carrier, rules.BearingError);
    }
}
