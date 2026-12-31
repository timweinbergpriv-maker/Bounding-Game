using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The head of a drone team: when to fly, where to and after whom. It goes by what its men have
/// been told over the radio or have seen through their own drones, never by the true enemy.
/// </summary>
internal sealed class DroneTeam(World world, Squad squad)
{
    private const float ScoutAhead = 110;
    private const float FreshSeconds = 15;
    private const float CertainMetres = 6;
    private const float LeastStrikeDistance = 25;
    private const float OwnMenClearance = 14;
    private const float SecondsToAvoidJammer = 60;
    private const float SecondsToAvoidGun = 60;
    private const float QuietSeconds = 6;

    /// <summary>Where to look when nothing is known: straight ahead first, then to the sides.</summary>
    private static readonly float[] Sweep = [0, 0.6f, -0.6f, 0.3f, -0.3f];

    private static readonly DroneRules Rules = Balance.Default.Drones;

    private readonly List<(Vector2 Place, int Until)> _jammed = [];

    /// <summary>Where drones were shot down by a gun with a radar. Nobody sends the next one there unless he is told to.</summary>
    private readonly List<(Vector2 Place, int Until)> _losses = [];
    private Vector2? _area;
    private Vector2? _strikeAt;

    /// <summary>True from when a drone is sent to the area the player has named.</summary>
    private bool _isWatching;
    private int _scoutFrom;
    private int _strikeFrom;
    private int _refillFrom;
    private int _flights;

    public Squad Squad => squad;
    public int Scouts { get; private set; } = Rules.Kinds[DroneKind.Scout].Stock;
    public int Strikes { get; private set; } = Rules.Kinds[DroneKind.Strike].Stock;

    /// <summary>The player names an area to watch. It is watched until he names another one or moves the team.</summary>
    public void Watch(Vector2 place)
    {
        if (IsTooFar(DroneKind.Scout, place)) return;
        (_area, _hasWatched, _isWatching) = (place, false, false);
        _jammed.Clear();
        // The drone over the old place comes home and the next one goes to the new one.
        foreach (var drone in Own(DroneKind.Scout).Where(drone => drone.Phase is DronePhase.Outbound or DronePhase.OnStation))
            drone.Phase = DronePhase.Returning;
        if (Scouts == 0 && !Own(DroneKind.Scout).Any()) Refuse("Keine Aufklärungsdrohne mehr", "Keine Aufklärungsdrohne mehr.");
        else world.Acknowledge(squad, "Verstanden.");
    }

    public void StrikeAt(Vector2 place)
    {
        if (Strikes == 0)
        {
            Refuse("Keine Angriffsdrohnen mehr", "Keine Angriffsdrohnen mehr.");
            return;
        }
        if (IsTooFar(DroneKind.Strike, place)) return;
        _strikeAt = place;
        _strikeFrom = Math.Min(_strikeFrom, world.Tick);
        world.Acknowledge(squad, "Verstanden.");
    }

    private void Refuse(string reason, string words)
    {
        squad.Reasons.Refuse(reason);
        world.Report(squad, words);
    }

    private bool IsTooFar(DroneKind kind, Vector2 place)
    {
        if (Vector2.Distance(squad.Centre, place) <= Rules.Kinds[kind].Range) return false;
        squad.Reasons.Refuse("Zu weit für die Drohne");
        return true;
    }

    /// <summary>False from when the player names an area to watch until a drone has been there and is back.</summary>
    [IfMissing(true)]
    private bool _hasWatched = true;

    /// <summary>True while a flight the player has ordered is still to be made or under way, unless nothing can come of it.</summary>
    public bool IsFlyingForPlayer => squad.Fit.Any(man => man.Duty is FlyDroneDuty { Drone: DroneKind.Strike, IsDirect: true })
        || (Obstacle is null && (_strikeAt is not null && Strikes > 0 || _area is not null && !_hasWatched && (Scouts > 0 || Own(DroneKind.Scout).Any())));

    /// <summary>What keeps the team from flying where the player wants it to, or null.</summary>
    public string? Obstacle { get; private set; }

    public void NoteJammed(Vector2 place) => _jammed.Add((place, world.Tick + World.Ticks(SecondsToAvoidJammer)));

    public void NoteLoss(Vector2 place) => _losses.Add((place, world.Tick + World.Ticks(SecondsToAvoidGun)));

    public bool Take(DroneKind kind)
    {
        if ((kind == DroneKind.Scout ? Scouts : Strikes) == 0) return false;
        if (kind == DroneKind.Scout) Scouts--;
        else Strikes--;
        return true;
    }

    /// <summary>It has landed and gets a new battery.</summary>
    public void TakeBack(Drone drone)
    {
        if (drone.Kind != DroneKind.Scout) return;
        Scouts++;
        _scoutFrom = world.Tick + World.Ticks(Rules.BatterySeconds);
    }

    public void Update()
    {
        if ((world.Tick + squad.Id * 7) % Simulation.TicksPerSecond != 0 || squad.Leader is not { } leader) return;
        Refill();
        Obstacle = null;
        _jammed.RemoveAll(zone => world.Tick >= zone.Until);
        _losses.RemoveAll(zone => world.Tick >= zone.Until);

        // What is in the air comes home before the storm takes it.
        if (world.Map.Weather.GroundsDrones)
        {
            foreach (var drone in Own(DroneKind.Scout).Where(drone => drone.Phase is DronePhase.Outbound or DronePhase.OnStation)) drone.Phase = DronePhase.Returning;
            Obstacle = _area is null && _strikeAt is null ? null : "Im Sandsturm kann keine Drohne fliegen";
            return;
        }

        // Nobody flies on the march or while bullets come in.
        if (squad.Tactics.Drill == Drill.BreakAway || squad.Fit.Any(man => man.OrderedPlace is not null) || squad.IsUnderFire(QuietSeconds)) return;
        // The leader keeps watch as long as there is somebody else to fly.
        var pilots = squad.Fit.Where(man => man.Duty is null && man.Condition is { Wound: < Wound.Severe, Pressure: < Pressure.Pinned, Spirit: not Spirit.Broken })
            .OrderBy(man => man == leader).ToList();
        if (pilots.Count == 0) return;

        if (new[] { _strikeAt, _area }.OfType<Vector2>().Any(wanted => IsBlocked(pilots[0], wanted))) Obstacle = "Ein Störsender hält die Drohne ab";

        var isScoutUp = Own(DroneKind.Scout).Any() || squad.Fit.Any(man => man.Duty is FlyDroneDuty { Drone: DroneKind.Scout });
        if (_isWatching && !isScoutUp) (_isWatching, _hasWatched) = (false, true);
        if (!isScoutUp && Scouts > 0 && world.Tick >= _scoutFrom && ScoutTarget(leader) is { } place && !IsBlocked(pilots[0], place))
        {
            Send(pilots[0], DroneKind.Scout, place, isDirect: _area is not null);
            _flights++;
            _isWatching = _area is not null && !_hasWatched;
            pilots.RemoveAt(0);
        }
        if (pilots.Count == 0 || Strikes == 0 || world.Tick < _strikeFrom) return;
        if (squad.Fit.Any(man => man.Duty is FlyDroneDuty { Drone: DroneKind.Strike })) return;
        if ((_strikeAt ?? StrikeTarget(leader)) is not { } target || IsBlocked(pilots[0], target)) return;
        Send(pilots[0], DroneKind.Strike, target, isDirect: _strikeAt is not null);
        _strikeAt = null;
        _strikeFrom = world.Tick + World.Ticks(Rules.SecondsBetweenStrikes);
    }

    private IEnumerable<Drone> Own(DroneKind kind) => world.Drones.Flying.Where(drone => drone.Kind == kind && drone.Pilot.Squad == squad && drone.IsFlown);

    private void Send(Soldier pilot, DroneKind kind, Vector2 target, bool isDirect)
    {
        pilot.Duty = new FlyDroneDuty(world, kind, target, isDirect);
        pilot.Reconsider();
    }

    private bool IsBlocked(Soldier pilot, Vector2 target) =>
        world.Drones.IsJammed(pilot.Position) || world.Drones.IsJammedByOwn(squad.Player, pilot.Position, target)
        || _jammed.Any(zone => Vector2.Distance(zone.Place, target) < Rules.JammerRadius);

    private Vector2? ScoutTarget(Soldier leader)
    {
        if (_area is { } area) return area;
        if (Freedom == Freedom.Tight) return null;
        var range = Rules.Kinds[DroneKind.Scout].Range * 0.9f;
        // Somebody is out there, but nobody knows exactly where: that is what it is for.
        var suspected = leader.Knowledge.Contacts
            .Where(contact => Vector2.Distance(contact.Position, squad.Centre) < range && !IsAvoided(contact.Position))
            .MinBy(contact => Vector2.Distance(contact.Position, squad.Centre));
        if (suspected is not null) return suspected.Position;
        var place = squad.Centre + Formations.Direction(squad.OrderFacing + Sweep[_flights % Sweep.Length]) * ScoutAhead;
        place = Vector2.Clamp(place, new Vector2(5), new Vector2(world.Map.Width - 5, world.Map.Depth - 5));
        return IsAvoided(place) ? null : place;
    }

    private bool IsAvoided(Vector2 place) => _jammed.Concat(_losses).Any(zone => Vector2.Distance(zone.Place, place) < Rules.JammerRadius);

    private Freedom Freedom => squad.Order?.Freedom ?? squad.Conduct.Freedom;

    /// <summary>An enemy whose place is known well and fresh, who is not under a roof and has none of the own men near him.</summary>
    private Vector2? StrikeTarget(Soldier leader)
    {
        var fireRule = squad.Order?.FireRule ?? squad.Conduct.FireRule;
        if (Freedom == Freedom.Tight || fireRule is FireRule.Hold or FireRule.ReturnFire) return null;
        var target = squad.Fit.SelectMany(man => man.Knowledge.Contacts)
            .Where(contact => contact.Uncertainty <= CertainMetres && world.Tick - contact.Tick <= World.Ticks(FreshSeconds) && contact.Kind != ContactKind.Unknown)
            .Where(contact => Vector2.Distance(contact.Position, squad.Centre) is > LeastStrikeDistance and var distance
                && distance < Rules.Kinds[DroneKind.Strike].Range * 0.9f)
            .Where(contact => world.Drones.Openness(contact.Position, contact.Storey) > 0.3f && !IsAvoided(contact.Position) && !IsTaken(contact.Position) && !IsNearOwnMen(contact.Position))
            .OrderByDescending(contact => contact.Danger).ThenBy(contact => Vector2.Distance(contact.Position, leader.Position)).FirstOrDefault();
        return target?.Position;
    }

    private bool IsTaken(Vector2 place) => world.Drones.Flying.Any(drone =>
        drone.Player == squad.Player && drone is { Kind: DroneKind.Strike, IsFlown: true } && Vector2.Distance(drone.Aim, place) < 8);

    private bool IsNearOwnMen(Vector2 place) => world.Soldiers.Any(man =>
        man.Squad.Player == squad.Player && man.Condition.IsAlive && Vector2.Distance(man.Position, place) < OwnMenClearance);

    /// <summary>New order to march: the area it watched no longer counts.</summary>
    public void Forget() => (_area, _strikeAt) = (null, null);

    /// <summary>At the own base and in own places with an open road to it the team gets new drones for supply, one after the other.</summary>
    private void Refill()
    {
        if (world.Operation is not { } operation || world.Tick < _refillFrom) return;
        var kinds = Rules.Kinds;
        var isScoutMissing = Scouts + Own(DroneKind.Scout).Count() < kinds[DroneKind.Scout].Stock;
        if (!isScoutMissing && Strikes >= kinds[DroneKind.Strike].Stock) return;
        var kind = isScoutMissing ? DroneKind.Scout : DroneKind.Strike;
        if (!operation.Draw(squad.Player, squad.Centre, kinds[kind].Cost)) return;
        if (kind == DroneKind.Scout) Scouts++;
        else Strikes++;
        _refillFrom = world.Tick + World.Ticks(Rules.RefillSeconds);
    }
}

internal sealed class FlyDroneDuty(World world, DroneKind kind, Vector2 target, bool isDirect) : Duty(ActionKind.FlyDrone, isDirect)
{
    public DroneKind Drone => kind;

    public override (Deed Deed, Vector2 Place)? Purpose => (kind == DroneKind.Scout ? Deed.Scout : Deed.DroneStrike, target);

    protected override SoldierAction Create() => new FlyDroneAction(world, kind, target);
}

/// <summary>Gets a drone ready, sends it up and flies it. He has eyes for nothing else.</summary>
internal sealed class FlyDroneAction(World world, DroneKind kind, Vector2 target)
    : SoldierAction(ActionKind.FlyDrone, kind == DroneKind.Scout ? "Fliegt die Aufklärungsdrohne" : "Fliegt eine Angriffsdrohne")
{
    private int _ticksLeft = World.Ticks(Balance.Default.Drones.LaunchSeconds);

    public Drone? Drone { get; private set; }

    public override Gesture Gesture => Gesture.Flying;

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        if (soldier.Stance == Stance.Standing) soldier.Stance = Stance.Kneeling;
        if (Drone is not null) return world.Drones.Find(Drone.Id) is { IsFlown: true } ? ActionStatus.Running : ActionStatus.Done;
        soldier.WantedFacing = Formations.Facing(target - soldier.Position);
        if (--_ticksLeft > 0) return ActionStatus.Running;

        if (world.Map.Weather.GroundsDrones && world.Drones.Flying.All(drone => drone.Pilot != soldier)) return ActionStatus.Failed;
        // One that is still in the air after its pilot was hit or had to take cover is taken over.
        Drone = world.Drones.Flying.FirstOrDefault(drone => drone.Kind == kind && drone.Pilot.Squad == soldier.Squad && drone.IsFlown
            && (drone.Pilot == soldier || !drone.Pilot.Condition.IsConscious));
        if (Drone is not null)
        {
            Drone.Pilot = soldier;
            return ActionStatus.Running;
        }
        if (world.Drones.TeamOf(soldier.Squad)?.Take(kind) != true) return ActionStatus.Failed;
        Drone = world.Drones.Launch(soldier, kind, target);
        world.ReportOnce(soldier.Squad, kind == DroneKind.Scout ? "Drohne ist in der Luft." : "Angriffsdrohne unterwegs.");
        return ActionStatus.Running;
    }
}

/// <summary>Fires at a drone. Without anything beside it to judge the distance by, most shots miss.</summary>
internal sealed class ShootDroneAction(World world, int droneId) : SoldierAction(ActionKind.ShootDrone, "Schießt auf eine Drohne")
{
    private const float AimSeconds = 0.6f;

    private int _nextBurst;
    private int _roundsLeft;

    internal override bool IsInterruptible => _roundsLeft == 0;
    internal int DroneId => droneId;

    internal override void Start(Soldier soldier) =>
        _nextBurst = Math.Max(world.Tick + World.Ticks(AimSeconds), soldier.LastShotTick + Pause(soldier));

    /// <summary>A drone leaves no time for aimed single shots: short bursts, one close after the other.</summary>
    private static int Pause(Soldier soldier) =>
        World.Ticks(Balance.Default.Drones.FirePause * (0.85f + 0.3f * soldier.Random.Next()));

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        if (soldier.Weapon.Rounds == 0 || world.Drones.Find(droneId) is not { } drone || !world.Drones.CanFireAt(soldier, drone)) return ActionStatus.Done;
        if (soldier.Stance == Stance.Prone) soldier.Stance = Stance.Kneeling;
        soldier.WantedFacing = Formations.Facing(drone.Place - soldier.Position);
        if (world.Tick < _nextBurst) return ActionStatus.Running;
        if (_roundsLeft == 0) _roundsLeft = Math.Min(Math.Max(soldier.Weapon.Values.RoundsPerBurst, Balance.Default.Drones.FireRounds), soldier.Weapon.Rounds);
        else if (world.Tick - soldier.LastShotTick < World.Ticks(soldier.Weapon.Values.SecondsPerRound)) return ActionStatus.Running;

        world.Combat.Fire(soldier, drone.Position, Balance.Default.Drones.FireDispersion);
        if (--_roundsLeft == 0) _nextBurst = world.Tick + Pause(soldier);
        return ActionStatus.Running;
    }
}

/// <summary>Runs from a strike drone under trees or a roof, or throws himself down when there is nothing.</summary>
internal sealed class EvadeDroneAction(World world, int droneId, Vector2? shelter) : SoldierAction(ActionKind.EvadeDrone, "Flieht vor einer Drohne")
{
    private const float DiveMetres = 9;

    private Walk? _walk;

    internal override void Start(Soldier soldier)
    {
        if (shelter is { } place) _walk = new Walk(world, soldier, place);
    }

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        var drone = world.Drones.Find(droneId);
        if (drone is not { IsFlown: true }) return ActionStatus.Done;
        var canRun = soldier.Condition is { Wound: < Wound.Severe, Pressure: < Pressure.Pinned };
        var isTooLate = Vector3.Distance(drone.Position, soldier.Top) < DiveMetres;
        if (_walk is null || _walk.IsImpossible || !canRun || isTooLate)
        {
            soldier.Stance = Stance.Prone;
            return ActionStatus.Running;
        }
        soldier.Stance = Stance.Standing;
        if (!_walk.Step(Balance.Default.Movement.Speeds[Approach.Fast])) return ActionStatus.Running;
        _walk = null;
        return ActionStatus.Running;
    }
}
