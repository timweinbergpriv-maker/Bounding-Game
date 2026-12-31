using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The authoritative match. It advances in fixed steps, changes only through commands and
/// never touches graphics, so it runs equally in the game, in tests and on a server.
/// </summary>
public sealed partial class Simulation
{
    public const int TicksPerSecond = 20;
    public const float TickSeconds = 1f / TicksPerSecond;

    private const float LonelyDistance = 25;

    private readonly World _world;
    private readonly List<IssuedCommand> _history = [];
    private readonly Queue<(int Player, Command Command)> _pending = new();
    private readonly Queue<(Squad Squad, string Text)> _announced = new();
    private readonly uint _seed;
    [IfMissing(From = nameof(NewCourse))] private readonly WeatherCourse _weather;
    [NotSaved] private CommandFeed? _feed;
    [NotSaved] private Recorder? _recorder;
    [NotSaved] private bool? _showsAll;

    public Simulation(GameMap map, uint seed)
    {
        _world = new World(map);
        _seed = seed;
        _weather = NewCourse();
    }

    private WeatherCourse NewCourse() => new(_world.Map, _seed);

    public GameMap Map => _world.Map;
    internal World World => _world;
    internal uint Seed => _seed;
    public int Tick => _world.Tick;
    public GameMode Mode => _world.Operation switch
    {
        null when _world.Sandbox is not null => GameMode.Sandbox,
        null => GameMode.Battle,
        { Defence: not null } => GameMode.Defence,
        _ => GameMode.Operation,
    };

    /// <summary>True when the player may let shells come down to try things out. Never in a match against people.</summary>
    public bool AllowsTrials { get; set; }
    public IReadOnlyList<Squad> Squads => _world.Squads;
    public IReadOnlyList<Soldier> Soldiers => _world.Soldiers;

    /// <summary>What happened during the last step.</summary>
    public IReadOnlyList<SimEvent> Events => _world.Events;

    /// <param name="men">Who is in it, the leader first. Without them it is a full squad of nobody in particular.</param>
    public Squad AddSquad(int player, SquadType type, Vector2 centre, float facing, IReadOnlyList<Recruit>? men = null)
    {
        var values = Balance.Default.Squads[type];
        var size = men?.Count ?? values.Size;
        var squad = new Squad(_world, player, type);
        _world.Squads.Add(squad);
        foreach (var slot in Formations.Slots(squad.Formation, size, centre, facing))
        {
            var number = squad.Members.Count;
            var (weapon, gear) = values.IsCarrier(number, size) ? (values.Weapon, values.Gear) : (WeaponType.Rifle, GearType.None);
            var soldier = new Soldier(_world, squad, number * values.Fireteams / size, weapon, _seed, men?[number], gear)
            {
                Facing = facing,
                WantedFacing = facing,
                OrderedFacing = facing,
            };
            _world.Places.Deploy(soldier, slot);
            _world.Soldiers.Add(soldier);
            squad.Add(soldier);
        }
        if (values.Vehicle is { } vehicle) _world.Vehicles.Man(squad, vehicle, centre, facing);
        squad.Start = squad.Centre;
        _world.Drones.Enlist(squad);
        return squad;
    }

    /// <summary>
    /// A new man for a squad that has lost some. He gets off at the given place and walks to his
    /// squad, which does not count on him before he is there. He takes the place in the fireteam
    /// that is weakest, and the weapon of the squad when nobody alive carries it any more.
    /// </summary>
    internal Soldier Join(Squad squad, Vector2 place)
    {
        var values = Balance.Default.Squads[squad.Type];
        var alive = squad.Members.Where(member => member.Condition.IsAlive).ToList();
        var carriers = alive.Count(member => member != squad.Members[0] && member.Weapon.Type == values.Weapon && (member.Gear?.Type ?? GearType.None) == values.Gear);
        var (weapon, gear) = carriers < Math.Min(values.Carriers, values.Size - 1) ? (values.Weapon, values.Gear) : (WeaponType.Rifle, GearType.None);
        var fireteam = Enumerable.Range(0, values.Fireteams).MinBy(team => alive.Count(member => member.Fireteam == team));
        var facing = Formations.Facing(squad.Centre - place);
        var soldier = new Soldier(_world, squad, fireteam, weapon, _seed, new Recruit(null, Experience.New), gear)
        {
            Facing = facing,
            WantedFacing = facing,
            OrderedFacing = facing,
            IsAway = true,
        };
        _world.Places.Deploy(soldier, place);
        _world.Soldiers.Add(soldier);
        squad.Add(soldier);
        return soldier;
    }

    /// <summary>Turns the match into an operation: both sides get a base, riflemen and engineers instead of an army.</summary>
    public void BeginOperation(ForceSize force = ForceSize.Small, VictoryRules? victory = null, int enemySupply = Operation.UsualSupply) =>
        Operation.Begin(this, force: force, victory: victory, enemySupply: enemySupply);

    /// <summary>Turns the match into a defence: the first player holds a position, the other one attacks it in waves.</summary>
    public void BeginDefence(DefenceOptions? options = null) => Operation.Begin(this, options ?? new DefenceOptions(), _seed);

    /// <summary>An operation for a script: only the first player gets squads, and nobody wins.</summary>
    internal void BeginLesson() => Operation.Begin(this, isLesson: true);

    /// <summary>Puts both sides on the map the way the player wants them. Until he says otherwise he sees all of them.</summary>
    public void BeginSandbox(SandboxPlan plan) => Sandbox.Begin(this, plan);

    /// <summary>Takes everybody off the map again. Only before the first step, when nobody knows of anybody yet.</summary>
    internal void Clear()
    {
        if (Tick > 0) throw new InvalidOperationException("The match has begun.");
        _world.Squads.Clear();
        _world.Soldiers.Clear();
        _world.Vehicles.Clear();
        _world.Drones.Clear();
        _world.Places.Clear();
    }

    /// <summary>Whether the player may put the building there in an operation, leaving aside what it costs.</summary>
    public bool CanBuild(int player, StructureKind kind, Vector2 centre, bool isTurned = false) =>
        _world.Operation?.CanBuild(player, kind, centre, isTurned) == true;

    /// <summary>Hands in a command. It takes effect at the next step, if it is valid.</summary>
    public void Submit(int player, Command command) => _pending.Enqueue((player, command));

    /// <summary>For a bot that helps a player: what the player himself has ordered in the meantime comes later and so stands.</summary>
    internal void SubmitFirst(int player, IEnumerable<Command> commands)
    {
        (int, Command)[] others = [.. _pending];
        _pending.Clear();
        foreach (var command in commands) _pending.Enqueue((player, command));
        foreach (var other in others) _pending.Enqueue(other);
    }

    /// <summary>Has the leader of a squad say something over the radio at the next step, when everyone hears it.</summary>
    internal void Announce(Squad squad, string text) => _announced.Enqueue((squad, text));

    /// <summary>The commands of a player that take effect at the next step.</summary>
    public IReadOnlyList<Command> WaitingOf(int player) =>
        [.. _pending.Where(pending => pending.Player == player).Select(pending => pending.Command)];

    /// <summary>For the session that runs this match in the given loop, see <see cref="IRecordable"/>.</summary>
    public void Record(int player, SimulationLoop loop)
    {
        if (_recorder is not null) return;
        loop.Settle();
        _recorder = new Recorder(this, player);
    }

    /// <summary>See <see cref="IRecordable"/>.</summary>
    public MatchRecording? TakeRecording(int player, SimulationLoop loop, DateTime now, string view)
    {
        loop.Settle();
        return _recorder?.Take(this, player, now, view);
    }

    /// <summary>From now on takes its commands from a recording, which also holds those that are still waiting.</summary>
    internal void PlayBack(CommandFeed feed)
    {
        _pending.Clear();
        _feed = feed;
    }

    public void Step()
    {
        _world.Events.Clear();
        foreach (var issued in _feed?.At(Tick) ?? []) Submit(issued.Player, issued.Command);
        while (_pending.TryDequeue(out var pending))
        {
            _recorder?.Note(Tick, pending.Player, pending.Command);
            Execute(pending.Player, pending.Command);
        }
        _weather.Update(Tick);
        _world.FeelWeather();
        foreach (var squad in _world.Squads) GoOn(squad);
        while (_announced.TryDequeue(out var announced)) _world.Report(announced.Squad, announced.Text);
        _world.Navigation.Update(_world.Soldiers);
        _world.Perception.Update();
        _world.Smoke.Update();
        _world.Flares.Update();
        _world.Grenades.Update();
        _world.Rockets.Update();
        _world.Mortars.Update();
        _world.Works.Update();
        _world.Crossings.Update();
        _world.Destruction.Update();
        _world.Detours.Update();
        _world.Net.Update();
        _world.Missions.Update();
        _world.Drones.Update();
        _world.Vehicles.Update();
        Medical.BringBack(_world);
        Captives.Update(_world);
        foreach (var squad in _world.Squads) squad.Tactics.Update();
        foreach (var squad in _world.Squads) squad.MeasureProgress();
        // Always in order of their numbers, so that the same match runs the same way again.
        foreach (var soldier in _world.Soldiers) soldier.Act();
        foreach (var soldier in _world.Soldiers) Live(soldier);
        _world.Bodies.Update();
        _world.Operation?.Update(this);
        _world.Ammunition.Update();
        _world.Sandbox?.Update();
        _world.Tick++;
        _recorder?.NoteStep(this);
    }

    /// <summary>What the given player may see right now.</summary>
    public Snapshot TakeSnapshot(int player) => Reporter.Report(_world, player);

    /// <summary>What is shown to the player: what his men know, or both sides if he watches them on the practice ground or in a replay.</summary>
    public Snapshot TakePicture(int player) => Reporter.Report(_world, player, _showsAll ?? _world.Sandbox is { SeesAll: true });

    /// <summary>Settles for a replay whether <see cref="TakePicture"/> shows both sides, whatever was chosen in the match itself.</summary>
    internal bool? ShowsAll
    {
        get => _showsAll;
        set => _showsAll = value;
    }

    public Replay TakeReplay() => new(_seed, Tick, [.. _history]);

    /// <summary>Fingerprint of the state, to compare two runs of the same match.</summary>
    public ulong StateHash()
    {
        var hash = 14695981039346656037UL;
        foreach (var soldier in _world.Soldiers)
        {
            Mix(soldier.Position.X);
            Mix(soldier.Position.Y);
            Mix(soldier.Facing);
            Mix(soldier.Condition.Suppression);
            Mix(soldier.Condition.Morale);
            Mix((float)soldier.Condition.Wound);
            Mix(soldier.Weapon.Rounds);
        }
        foreach (var drone in _world.Drones.Flying)
        {
            Mix(drone.Position.X);
            Mix(drone.Position.Y);
            Mix(drone.Position.Z);
        }
        foreach (var vehicle in _world.Vehicles.All)
        {
            Mix(vehicle.Position.X);
            Mix(vehicle.Position.Y);
            Mix(vehicle.Facing);
            Mix(vehicle.TurretFacing);
            Mix(vehicle.Damage);
        }
        foreach (var side in _world.Operation?.Sides ?? [])
        {
            Mix(side.Supply);
            Mix(side.Support);
        }
        return hash;

        void Mix(float value) => hash = (hash ^ BitConverter.SingleToUInt32Bits(value)) * 1099511628211UL;
    }

    /// <summary>So long after the last shot near him, or from his squad, a man still counts as in a fight.</summary>
    private const float FightSeconds = 10;

    private void Live(Soldier soldier)
    {
        if (!soldier.Condition.IsAlive) return;
        if ((soldier.Condition.IsConscious || soldier.Condition is { IsCaptive: true, Wound: < Wound.Critical, IsEvacuated: false }) && soldier.Vehicle is null) _world.Navigation.MoveBody(soldier);
        var squad = soldier.Squad;
        var isAlone = squad.Members.Count > 1 && !soldier.IsAway && !HasCompany(soldier);
        var hasDied = soldier.Condition.Pass(TickSeconds, soldier.Velocity.Length(),
            soldier.Stance == Stance.Prone, isAlone, squad.HasFired(5));
        if (hasDied) _world.Combat.Shock(soldier);
        // Under fire, or with his squad firing: that is a fight, and it is what makes a man experienced.
        if (soldier.Condition.IsConscious && (soldier.Condition.SecondsSinceFire < FightSeconds || squad.HasFired(FightSeconds))) soldier.Fight(TickSeconds);
    }

    private bool HasCompany(Soldier soldier)
    {
        foreach (var other in soldier.Squad.Fit)
            if (other != soldier && Vector2.Distance(other.Position, soldier.Position) < LonelyDistance) return true;
        // A man of another squad beside him is company as well: nobody asks which squad he belongs to.
        foreach (var other in _world.Soldiers)
            if (other.Squad != soldier.Squad && other.Squad.Player == soldier.Squad.Player && other.Vehicle is null
                && other.Condition.IsConscious && !other.IsAway && Vector2.Distance(other.Position, soldier.Position) < LonelyDistance) return true;
        return false;
    }

    private void Execute(int player, Command command)
    {
        if (command is TrialShellCommand shell)
        {
            if (!AllowsTrials || !shell.IsValid) return;
            _world.Grenades.Burst(Clamp(shell.Target), Explosive.Shell, player);
            // Whoever tries it out wants to see what it does, wherever the own men are.
            _world.Destruction.Reveal(player);
            _history.Add(new IssuedCommand(Tick, player, command));
            return;
        }
        if (command is WatchCommand watch)
        {
            if (_world.Sandbox is not { } sandbox) return;
            sandbox.SeesAll = watch.SeesAll;
            _history.Add(new IssuedCommand(Tick, player, command));
            return;
        }
        if (command is BuildCommand or RecruitCommand or FireSupportCommand or CeaseFireCommand or CallWaveCommand or PlayOnCommand)
        {
            if (_world.Operation?.Execute(this, player, command) == true) _history.Add(new IssuedCommand(Tick, player, command));
            return;
        }

        // Commands may come from another computer: use only squads that exist and belong to the sender.
        var squads = command.SquadIds.Distinct()
            .Where(id => id >= 0 && id < _world.Squads.Count && _world.Squads[id].Player == player)
            .Select(id => _world.Squads[id]).Where(squad => squad.Leader is not null).ToList();
        switch (command)
        {
            case SetMissionCommand { IsValid: true } set:
                if (!_world.Missions.Set(player, set, squads)) return;
                foreach (var squad in squads) squad.Queue.Clear();
                break;
            case JoinMissionCommand join when squads.Count > 0:
                if (!_world.Missions.Join(player, join.Key, squads)) return;
                foreach (var squad in squads) squad.Queue.Clear();
                break;
            case RemoveMissionCommand remove:
                if (!_world.Missions.Remove(player, remove.Key)) return;
                break;
            case QueueCommand { IsValid: true } queue when squads.Count > 0 || queue.Next is BuildCommand:
                if (!PutOff(player, squads, queue.Next)) return;
                break;
            case MoveCommand { Order.IsValid: true } move when squads.Count > 0:
                StayAboard(squads);
                foreach (var squad in squads) TakeOver(squad);
                Move(squads, move.Order);
                break;
            case AttackCommand { IsValid: true } attack when squads.Count > 0:
                StayAboard(squads);
                foreach (var squad in squads) TakeOver(squad);
                Attack(squads, attack.Order, way: attack.Way);
                break;
            case ActCommand act when act.IsValid && squads.Count > 0:
                // Together with others who can, whoever cannot simply stays out of it.
                var able = squads.Where(squad => squad.Reasons.WhyUnable(act.Deed) is null).ToList();
                if (able.Count == 0)
                {
                    foreach (var squad in squads) squad.Reasons.Refuse(squad.Reasons.WhyUnable(act.Deed)!);
                }
                foreach (var squad in able)
                {
                    if (!OrderQueue.GoesAlong(act.Deed, squad)) squad.Queue.Clear();
                    Act(squad, act);
                }
                break;
            // Told to dig in at a place, a squad leaves its mission as it does for a march order.
            case FortifyCommand build when build.IsValid && squads.Count > 0:
                if (build.Joins) JoinWork(player, squads, build.From);
                else Fortify(squads, build);
                break;
            case DropWorkCommand { IsValid: true } drop when _world.Works.PlanAt(player, drop.Place) is { } plan:
                var builders = _world.Works.BuildersOf(plan).ToList();
                _world.Works.GiveUp(plan);
                if (builders.Count > 0) Stop(builders);
                break;
            case ConductCommand { IsValid: true } conduct when squads.Count > 0:
                foreach (var squad in squads) squad.Take(conduct);
                break;
            case StopCommand when squads.Count > 0:
                foreach (var squad in squads) TakeOver(squad);
                Stop(squads);
                break;
            default:
                return;
        }
        _history.Add(new IssuedCommand(Tick, player, command));
    }

    /// <summary>Whoever can build it sets to work. A line that was drawn is shared out along its length, so that several squads do not get in each other's way.</summary>
    private void Fortify(List<Squad> squads, FortifyCommand build)
    {
        var skill = build.HasCoveredWay ? WorkKind.Dugout : build.Kind;
        var builders = squads.Where(squad => squad.Reasons.WhyUnable(skill) is null).ToList();
        if (builders.Count == 0)
        {
            foreach (var squad in squads) squad.Reasons.Refuse(squad.Reasons.WhyUnable(skill)!);
            return;
        }
        Vector2[] path = [.. build.Path.Select(Clamp)];
        // A mere point every squad understands in its own way.
        var isLine = WorkLayout.Length(path) >= WorkLayout.ShortestLine;
        var along = WorkLayout.Along(path);
        var all = builders.Sum(squad => squad.Fit.Count());
        var before = 0;
        WorkPlan? plan = null;
        foreach (var squad in builders.OrderBy(squad => isLine ? Vector2.Dot(squad.Centre, along) : 0).ToList())
        {
            var men = squad.Fit.Count();
            TakeOver(squad);
            squad.LeaveSites();
            var made = squad.Tactics.Build(build.Kind, path, build.Facing, build.HasCoveredWay, isLine ? (before, before + men, all) : (0, men, men), plan);
            if (isLine) plan = made;
            before += men;
        }
    }

    private const string NothingToBuild = "Hier gibt es nichts mehr zu bauen";

    /// <summary>More men for a work that is not finished. Whoever is at it already goes on.</summary>
    private void JoinWork(int player, List<Squad> squads, Vector2 place)
    {
        var plan = _world.Works.PlanAt(player, place);
        foreach (var squad in squads)
        {
            if ((plan is null ? NothingToBuild : squad.Reasons.WhyUnable(plan.Kind)) is { } reason)
            {
                // Together with others who can, whoever cannot simply stays out of it.
                if (plan is null || !squads.Exists(other => other.Reasons.WhyUnable(plan.Kind) is null)) squad.Reasons.Refuse(reason);
                continue;
            }
            TakeOver(squad);
            // Whom a fight keeps from it, the player tells to begin again now.
            if (squad.Tactics.IsAtWorkOn(plan!) && !squad.Tactics.HasWorkWaiting) continue;
            squad.LeaveSites();
            squad.Tactics.Join(plan!, []);
        }
    }

    /// <summary>Sent off together with the vehicle it sits in, a squad drives along and does not get out.</summary>
    private static void StayAboard(List<Squad> squads) => squads.RemoveAll(squad => squad.Ride is { } ride && squads.Contains(ride.Squad));

    private Vector2 Clamp(Vector2 place) => Vector2.Clamp(place, Vector2.One, new Vector2(Map.Width - 1, Map.Depth - 1));

    /// <summary>A squad of which only badly wounded men are left answers no order to go anywhere: it cannot.</summary>
    private static bool CanWalk(Squad squad) => squad.Vehicle is not null || squad.Ride is not null || squad.Fit.Any(man => man.Condition.Wound < Wound.Severe);

    private void Move(List<Squad> squads, Order order, string answer = "Verstanden. Rücken vor.")
    {
        var target = Vector2.Clamp(order.Target, Vector2.Zero, new Vector2(Map.Width - 0.01f, Map.Depth - 0.01f));
        var places = squads.Select(squad => new SquadPlace(squad.Id, squad.Centre, squad.Fit.Count(), squad.Conduct.Formation)).ToList();
        var facing = order.Facing ?? Formations.TravelFacing(places, target, squads[0].Leader!.Facing);
        foreach (var place in Formations.Spread(order.Formation, places, target, facing))
        {
            var squad = _world.Squads[place.Id];
            squad.Follow(order.FilledWith(squad.Conduct), place.Centre, facing);
            _world.Operation?.Resume(squad, target);
            _world.Drones.TeamOf(squad)?.Forget();
        }
        if (squads.Find(CanWalk) is { } able) _world.Acknowledge(able, answer);
    }

    /// <param name="beside">How far beside the enemy a squad goes that was told together with others, so that they do not all end up at one place.</param>
    private void Attack(List<Squad> squads, Order order, Vector2 beside = default, string answer = "Verstanden. Rücken vor.", AttackWay way = AttackWay.Bounds)
    {
        const float metresBehind = 30;
        // A storm is run and not thought over: whoever is to close in does exactly that.
        var storm = order with { Approach = Approach.Fast, Freedom = Freedom.Tight };
        var enemy = Clamp(order.Target);
        // The nearest squad goes into the house he is in. There is no room for the others.
        var isInHouse = Map.HouseAt(enemy) is not null;
        var first = squads.Where(squad => squad.Type.Part() == SquadPart.Assault)
            .MinBy(squad => Vector2.Distance(squad.Centre, enemy));
        foreach (var kind in squads.GroupBy(squad => (squad.Type, IsFirst: isInHouse && squad == first)))
        {
            var places = kind.Select(squad => new SquadPlace(squad.Id, squad.Centre, squad.Fit.Count(), squad.Conduct.Formation)).ToList();
            var facing = order.Facing ?? Formations.TravelFacing(places, enemy, kind.First().Leader!.Facing);
            var target = kind.Key.Type.Part() switch
            {
                SquadPart.Armour => enemy,
                SquadPart.Support => Pursuit.FirePlace(_world, kind.First(), enemy),
                SquadPart.Assault when way == AttackWay.Fire => Pursuit.FirePlace(_world, kind.First(), enemy),
                SquadPart.Rear or SquadPart.Aid => Pursuit.OnMap(Map, enemy - Formations.Direction(facing) * metresBehind) + beside,
                _ => enemy + beside,
            };
            List<Vector2> taken = [];
            foreach (var place in Formations.Spread(order.Formation, places, target, facing))
            {
                var squad = _world.Squads[place.Id];
                var centre = place.Centre;
                if (squad.Vehicle is { } vehicle)
                {
                    centre = _world.Vehicles.FirePlaceFor(vehicle, enemy, taken);
                    // Those for whom there is no such place still do not all go to the same one.
                    if (centre == enemy) centre = place.Centre;
                    taken.Add(centre);
                }
                var isOnFoot = squad.Type.Part() == SquadPart.Assault && squad.Vehicle is null;
                squad.Follow((way == AttackWay.Storm && isOnFoot ? storm : order).FilledWith(squad.Conduct), centre, facing);
                if (squad.Type.IsFighting() || squad.Vehicle is not null) squad.Tactics.Pursue(enemy, keepsOff: way == AttackWay.Fire && isOnFoot);
            }
        }
        if (squads.Find(CanWalk) is { } able) _world.Acknowledge(able, answer);
    }

    private void Stop(List<Squad> squads)
    {
        foreach (var squad in squads) squad.Halt();
        _world.Acknowledge(squads[0], "Verstanden. Halten Stellung.");
    }

    private void Act(Squad squad, ActCommand command)
    {
        var target = Vector2.Clamp(command.Target, Vector2.One, new Vector2(Map.Width - 1, Map.Depth - 1));
        if (command.Deed is Deed.Storm or Deed.BreakAway or Deed.Board or Deed.Clear or Deed.Entrench or Deed.Demolish or Deed.Mend) squad.LeaveSites();
        if (squad.Vehicle is { } vehicle)
        {
            if (command.Deed is Deed.Storm or Deed.BreakAway) _world.Missions.Release(squad);
            _world.Vehicles.Act(vehicle, command.Deed, target);
            return;
        }
        if (command.Deed == Deed.Board)
        {
            _world.Missions.Release(squad);
            _world.Vehicles.Board(squad, target);
            return;
        }
        // From inside a vehicle nobody does anything but get out.
        if (squad.Ride is { } ride)
        {
            if (command.Deed == Deed.Dismount) _world.Vehicles.LetOut(ride);
            return;
        }
        switch (command.Deed)
        {
            case Deed.Suppress:
                squad.Tactics.Suppress(target);
                break;
            case Deed.Smoke:
                squad.Tactics.LaySmoke(target);
                break;
            case Deed.Storm:
                _world.Missions.Release(squad);
                squad.Tactics.Storm(target);
                break;
            case Deed.Recover:
                squad.Tactics.Recover(target);
                break;
            case Deed.BreakAway:
                _world.Missions.Release(squad);
                squad.Tactics.BreakAway();
                break;
            case Deed.Grenade:
                squad.Tactics.ThrowGrenade(target);
                break;
            case Deed.Scout:
                _world.Drones.TeamOf(squad)?.Watch(target);
                break;
            case Deed.DroneStrike:
                _world.Drones.TeamOf(squad)?.StrikeAt(target);
                break;
            case Deed.Clear when squad.Type == SquadType.Engineer:
                _world.Missions.Release(squad);
                squad.Tactics.ClearObstacles(target);
                break;
            case Deed.Entrench when squad.Type == SquadType.Engineer:
                _world.Missions.Release(squad);
                squad.Tactics.Entrench(target);
                break;
            case Deed.Demolish or Deed.Mend when squad.Type == SquadType.Engineer:
                if (_world.Crossings.WhyNot(squad, command.Deed, target) is { } obstacle)
                {
                    squad.Reasons.Refuse(obstacle);
                    break;
                }
                _world.Missions.Release(squad);
                _world.Crossings.Send(squad, command.Deed, target);
                _world.Acknowledge(squad, "Verstanden. Rücken vor.");
                break;
            case Deed.Bombard:
                squad.Tactics.Bombard(target);
                break;
        }
    }
}
