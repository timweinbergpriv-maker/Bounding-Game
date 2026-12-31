using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The computer player of an operation. It builds up its base, sends for squads, takes the sites
/// from the nearest outwards, clears its roads and goes for the enemy base once it has squads to
/// spare. Like a player it knows nothing but its snapshot and only sends commands.
/// </summary>
public sealed partial class OperationBot(int player, GameMap map, BotLevel level = BotLevel.Normal) : IBot
{
    /// <summary>What it likes best in a match depends on when its armoury stands, counted in these steps.</summary>
    private const int TasteTicks = 2 * Simulation.TicksPerSecond;

    /// <summary>A squad that has not come near its goal after this long is sent again.</summary>
    private const int TicksUntilRepeat = 45 * Simulation.TicksPerSecond;

    /// <summary>Engineers who left their building site under fire are sent back sooner.</summary>
    private const int TicksUntilBackToWork = 15 * Simulation.TicksPerSecond;

    /// <summary>Goals closer together than this are the same goal, so that a squad is not ordered about for nothing.</summary>
    private const float SameGoal = 6;
    private const float Arrived = 25;

    /// <summary>An enemy this close to the base calls squads back.</summary>
    private const float Alarm = 70;

    /// <summary>Squads stand this far from the middle of their goal, each on its own side.</summary>
    private const float Spread = 9;

    /// <summary>Where the first squad begins with that. From 0 on, in the village an idle player loses twice as many men in the first two minutes.</summary>
    private const int FirstPlace = 3;

    /// <summary>With this many squads beyond those the sites need, the attack on the enemy base begins.</summary>
    private const int SpareForAttack = 3;

    /// <summary>Once it holds nearly all sites, even an easy one sends for so many squads more, or it would never take the enemy base and the operation would not end.</summary>
    private const int MoreToFinish = 3;

    /// <summary>How far crews with equipment stay behind the foremost place.</summary>
    private const float RearMetres = 40;

    /// <summary>A jammer has to cover the squads in front, so it keeps close to them.</summary>
    private const float JammerMetres = 12;

    /// <summary>The mortar that goes with its gathered attacks comes after so many fighting squads.</summary>
    private const int FightersForMortar = 5;

    /// <summary>With this many fighting squads it can afford a vehicle, with so many more a second one.</summary>
    private const int FightersForVehicle = 3;
    private const int FightersForSecond = 4;

    /// <summary>After it has sent for a vehicle it spends its supply on other things for so long.</summary>
    private const int TicksBetweenVehicles = 300 * Simulation.TicksPerSecond;

    /// <summary>How far a vehicle stays behind the place that the squads on foot go for.</summary>
    private const float VehicleMetres = 25;

    /// <summary>So far from the middle of the enemy base it looks for whoever still holds it, and goes on to another side after so long.</summary>
    private const float RoundMetres = 16;
    private const int TicksPerSide = 25 * Simulation.TicksPerSecond;

    /// <summary>Damaged like this it goes home and stays there until it is mended.</summary>
    private const float NeedsRepair = 0.35f;

    /// <summary>An enemy known this close to a place keeps squads from running there, or this close to the squad itself.</summary>
    private const float DangerAtPlace = 80;
    private const float DangerAtSquad = 150;

    /// <summary>With this many fighting squads it sets up an outpost on the way to the next site, with one less only when it can send for no more men.</summary>
    private const int FightersForOutpost = 3;

    /// <summary>An outpost stands about this far before the site it is meant for, and one is enough for a site this near.</summary>
    private const float OutpostBefore = 80;
    private const float OutpostCovers = 150;

    /// <summary>An outpost with less than this in stock is not worth the way.</summary>
    private const float LeastStock = 10;

    private static readonly OperationValues Rules = Balance.Default.Operation;

    [IfMissing(BotLevel.Normal)]
    private readonly BotLevel _level = level;

    private readonly Dictionary<int, Vector2> _goals = [];
    private readonly Dictionary<int, int> _orderedAt = [];

    /// <summary>Its squads by their ids, counted from 0 in the order in which they came.</summary>
    [IfMissing] private readonly Dictionary<int, int> _numbers = [];
    [IfMissing(From = nameof(NewEngineers))] private readonly EngineerBot _engineers = new(player, map);

    /// <summary>The squads that are fetching new ammunition.</summary>
    [IfMissing] private readonly HashSet<int> _refilling = [];
    private int _buildings;
    private bool _attacks;
    private bool _hasMetDrones;
    private bool _hasMetVehicles;
    private int _nextVehicle;
    private int _nextSquad;

    /// <summary>Which of the heavier squads it likes best in this match. Below zero as long as it has no armoury.</summary>
    private int _taste = -1;
    [NotSaved] private SupplyRoads? _roads;

    private EngineerBot NewEngineers() => new(player, map);

    public int Player => player;
    public BotLevel Level => _level;

    private OpponentValues Skill => Balance.Default.Opponents[_level];

    public bool IsDue(int tick) => tick >= World.Ticks(Skill.StartSeconds) && tick % World.Ticks(Skill.ThinkSeconds) == 1;

    private readonly record struct Unit(int Id, int Number, SquadType Type, Vector2 Centre, List<SoldierState> Men)
    {
        public int Fit => Men.Count(man => man.Wound < Wound.Severe);
        public bool Fights => Type.IsFighting() && Type != SquadType.Engineer;

        /// <summary>How far the man who is farthest from the building stands from its walls.</summary>
        public float Reach(StructureState structure) => Men.Max(man => DistanceTo(structure, man.Position));
    }

    private readonly record struct Target(Vector2 Place, int Need);

    public IEnumerable<Command> Think(Snapshot snapshot)
    {
        if (snapshot.Operation is not { Winner: < 0 } state || !IsDue(snapshot.Tick)) return [];
        var own = state.Structures.Where(structure => structure.Player == player).ToList();
        if (!own.Exists(structure => structure.Kind == StructureKind.Base)) return [];
        var home = Middle(own.Find(structure => structure.Kind == StructureKind.Base));

        var men = snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Critical).ToLookup(man => man.SquadId);
        foreach (var squad in snapshot.Squads)
            if (squad.Player == player) _numbers.TryAdd(squad.Id, _numbers.Count);
        // Where nobody is left who can walk, a squad waits for the medics. It must not count, or no other one would be sent for in its place.
        var units = snapshot.Squads.Where(squad => squad.Player == player && men[squad.Id].Any(man => man.Wound < Wound.Severe))
            .Select(squad => new Unit(squad.Id, _numbers[squad.Id], squad.Type, Centre(men[squad.Id]), [.. men[squad.Id]])).ToList();

        _hasMetDrones |= snapshot.Air.Drones.Any(drone => drone.Player != player);
        _hasMetVehicles |= snapshot.Vehicles.Any(vehicle => vehicle.Player != player) || snapshot.Suspicions.Any(suspicion => suspicion.Kind == ContactKind.Vehicle);
        var commands = new List<Command>();
        if (!CallArtillery(snapshot, state, units, commands))
        {
            LightUp(snapshot, state, units, commands);
            Provide(snapshot, state, own, units, home, commands);
        }
        Drive(snapshot, units, commands);
        Lead(snapshot, state, units, home, commands);
        _engineers.Think(snapshot, state, Skill.Fortifies, _hasMetVehicles, _hasMetDrones, commands, Skill.UsesGround, _lodgers.ContainsKey);
        if (Skill.UsesGround) Lodge(snapshot, state, units, home, EnemyHome(state, home), commands);
        return commands;
    }

    /// <summary>One step at a time: what is wanted first is saved for, the rest waits.</summary>
    private void Provide(Snapshot snapshot, OperationState state, List<StructureState> own, List<Unit> units, Vector2 home, List<Command> commands)
    {
        var engineers = units.Where(unit => unit.Type == SquadType.Engineer).ToList();
        foreach (var site in own.Where(structure => structure.Built < 1))
        {
            // Engineers who were driven off or are new go back to work: an order to the building means that.
            foreach (var squad in engineers.Where(squad => squad.Reach(site) > Rules.WorkRange))
                Send(snapshot, squad, new Order(Middle(site)), commands, TicksUntilBackToWork, within: 0);
        }

        int Count(SquadType type) => units.Count(unit => unit.Type == type) + Queued(own, type);
        var fighters = Enum.GetValues<SquadType>().Where(type => type.IsFighting() && type != SquadType.Engineer).Sum(Count);
        // In a larger operation the same level has as much larger an army.
        var most = (Skill.MostFighters + (IsFinishing(state) ? MoreToFinish : 0)) * Rules.Forces[state.Force].StartMen / Rules.Forces[ForceSize.Small].StartMen;
        bool Has(StructureKind kind) => own.Exists(structure => structure.Kind == kind);
        bool Stands(StructureKind kind) => own.Exists(structure => structure.Kind == kind && structure.Built >= 1);

        var outpost = fighters >= FightersForOutpost - 1 && !_engineers.IsAtPosition ? OutpostPlace(snapshot, state, own, home) : null;
        (StructureKind? Kind, SquadType? Type)[] wishes =
        [
            (null, Count(SquadType.Engineer) == 0 ? SquadType.Engineer : null),
            (Has(StructureKind.Barracks) ? null : StructureKind.Barracks, null),
            (null, fighters < Math.Min(Skill.FirstRifles, most) ? SquadType.Rifle : null),
            (Has(StructureKind.Armoury) ? null : StructureKind.Armoury, null),
            (null, _hasMetDrones && Stands(StructureKind.Armoury) && Count(SquadType.Jammer) == 0 ? SquadType.Jammer : null),
            (null, _hasMetVehicles && Stands(StructureKind.Armoury) && Count(SquadType.AntiTank) == 0 ? SquadType.AntiTank : null),
            // A machine gun is worth more than anything else that comes from the armoury. Without it the sites are lost again on small maps, where there are few men.
            (null, Skill.Storms && Stands(StructureKind.Armoury) && Count(SquadType.MachineGun) == 0 ? SquadType.MachineGun : null),
            (null, Skill.Storms && fighters >= FightersForMortar && Stands(StructureKind.Armoury) && Count(SquadType.Mortar) == 0 ? SquadType.Mortar : null),
            (null, fighters < Math.Min(3, most) ? Fighter() : null),
            // Drones go on costing supply, so the aid station must not wait until they are there.
            (Has(StructureKind.AidStation) ? null : StructureKind.AidStation, null),
            (null, Stands(StructureKind.AidStation) && Count(SquadType.Medic) == 0 ? SquadType.Medic : null),
            (outpost is null || fighters < FightersForOutpost ? null : StructureKind.Outpost, null),
            (null, Vehicle()),
            (null, fighters < most ? Fighter() : null),
            (outpost is null ? null : StructureKind.Outpost, null),
        ];
        foreach (var (kind, type) in wishes)
        {
            if (kind is { } building)
            {
                // One building at a time, or the engineers would stand between two sites.
                if (engineers.Count == 0 || own.Exists(structure => structure.Built < 1)) continue;
                if (state.Supply < Rules.Structures[building].Cost) return;
                if ((building == StructureKind.Outpost ? outpost : RoomFor(snapshot, building, home)) is not { } place) continue;
                commands.Add(new BuildCommand([.. engineers.Select(squad => squad.Id)], building, place));
                // The command sends them there, so they are left alone on their way.
                foreach (var squad in engineers) (_goals[squad.Id], _orderedAt[squad.Id]) = (place, snapshot.Tick);
                _buildings++;
                return;
            }
            if (type is not { } wanted || snapshot.Tick < _nextSquad) continue;
            var values = Rules.Squads[wanted];
            var waiting = own.SelectMany(structure => structure.Queue.Types).Sum(queued => Balance.Default.Squads[queued].Size);
            if (state.Men + waiting + Balance.Default.Squads[wanted].Size > state.MenLimit) continue;
            var from = own.Where(structure => structure.Kind == values.From && (structure.Built >= 1 || structure.Kind == StructureKind.Base) && Line(structure) < Rules.QueueLength)
                .OrderBy(Line).ThenBy(structure => structure.Id).ToList();
            if (from.Count == 0) continue;
            if (state.Supply < values.Cost + Reserve(state, fighters)) return;
            commands.Add(new RecruitCommand(from[0].Id, wanted));
            _nextSquad = snapshot.Tick + World.Ticks(Skill.SecondsBetweenSquads);
            if (wanted.Part() == SquadPart.Armour) _nextVehicle = snapshot.Tick + TicksBetweenVehicles;
            return;
        }

        // Vehicles are dear and need men on foot around them, so a machine gun and a drone team come before them. Which kind comes first differs from match to match.
        SquadType? Vehicle()
        {
            var guns = Count(SquadType.AntiAir);
            var vehicles = Count(SquadType.Carrier) + Count(SquadType.FightingVehicle) + Count(SquadType.Tank) + guns;
            if (Count(SquadType.MachineGun) == 0 || Count(SquadType.Drone) == 0 || snapshot.Tick < _nextVehicle || fighters < FightersForVehicle + vehicles * FightersForSecond) return null;
            // In every other match a mortar, a launcher or marksmen come before the first one.
            if (_taste % 2 == 1 && Count(SquadType.Mortar) + Count(SquadType.AntiTank) + Count(SquadType.Marksman) == 0) return null;
            // Once drones have been met, the first one is against them. Measured in large operations, that holds more sites than waiting for another vehicle.
            if (_hasMetDrones && guns == 0) return SquadType.AntiAir;
            return ((_taste / 2 + vehicles - guns) % 3) switch { 0 => SquadType.Carrier, 1 => SquadType.FightingVehicle, _ => SquadType.Tank };
        }

        // A machine gun and a drone team come first. What follows differs from match to match, and riflemen stay about half of them all.
        SquadType Fighter()
        {
            if (Stands(StructureKind.Armoury) && _taste < 0) _taste = snapshot.Tick / TasteTicks;
            var kinds = Rules.Squads.Where(squad => squad.Value.RiflesPer > 0).Select(squad => squad.Key).ToList();
            var others = kinds.Where(kind => kind is not (SquadType.MachineGun or SquadType.Drone)).ToList();
            var rifles = Count(SquadType.Rifle);
            if (kinds.Sum(Count) > rifles) return SquadType.Rifle;
            return kinds.Where(kind => Stands(Rules.Squads[kind].From) && rifles >= Rules.Squads[kind].RiflesPer * (Count(kind) + 1))
                .OrderBy(Count).ThenBy(kind => kind switch
                {
                    SquadType.MachineGun => -2,
                    SquadType.Drone => -1,
                    _ => (others.IndexOf(kind) + _taste) % others.Count,
                })
                .FirstOrDefault(SquadType.Rifle);
        }
    }

    /// <summary>Sends the squads that fight: home when the base is in danger, to a closed road, to the sites and at last against the enemy base.</summary>
    private void Lead(Snapshot snapshot, OperationState state, List<Unit> units, Vector2 home, List<Command> commands)
    {
        var free = units.Where(unit => unit.Fights).ToList();
        // Whoever has fired his last rocket, bomb or magazine fetches new ones, and stays until he has them.
        var empty = units.Where(unit => NeedsRefill(unit, state, home)).ToList();
        _refilling.Clear();
        foreach (var crew in empty)
        {
            _refilling.Add(crew.Id);
            Send(snapshot, crew, new Order(Place(crew, Depot(state, crew.Centre, home))), commands);
            free.Remove(crew);
        }
        // What is left of a squad that was shot to pieces guards the base.
        foreach (var worn in free.Where(unit => IsWorn(snapshot, unit, state, home)).ToList())
        {
            Send(snapshot, worn, new Order(Place(worn, home)), commands);
            free.Remove(worn);
        }

        var enemyHome = EnemyHome(state, home);
        var known = CanStorm ? Enemies(snapshot) : [];
        _held.Clear();
        foreach (var site in state.Sites) _held[site.Position] = Held(known, site.Position);
        var targets = new List<Target>();
        var isNear = snapshot.Soldiers.Any(man => man.Player != player && man.Wound < Wound.Critical && Vector2.Distance(man.Position, home) < Alarm)
            || snapshot.Suspicions.Any(suspicion => Vector2.Distance(suspicion.Position, home) < Alarm);
        var attackers = new List<Unit>();
        if (state.BaseFall > 0) BreakOff(commands);
        else
        {
            // Whoever is in the middle of an attack is not called away from it.
            attackers = [.. free.Where(IsAttacking)];
            free.RemoveAll(IsAttacking);
        }
        var sites = state.Sites.OrderBy(site => Vector2.Distance(site.Position, home)).ToList();
        var front = sites.Where(site => site.Owner == player).Select(site => site.Position).DefaultIfEmpty(home)
            .MinBy(place => Vector2.Distance(place, enemyHome));
        // With hardly anything left to take but the enemy base, the crews with rockets are needed there: a single vehicle can hold it against everybody else.
        var isFinishing = IsFinishing(state);
        if (state.BaseFall <= 0 && !isFinishing) LieInWait(snapshot, free, front, enemyHome, commands);
        if (state.BaseFall > 0) targets.Add(new(home, free.Count));
        else if (isNear) targets.Add(new(home, 2));
        // Right in front of a place the enemy holds one squad alone does not open it. The road is free again once that place has been taken.
        if (ClosedRoad(state, home) is { } closed && !state.Sites.Any(site => IsStormed(site) && Vector2.Distance(site.Position, closed) < OwnMenAway)) targets.Add(new(closed, 1));

        // An own site that is being taken comes first, then the others from the nearest outwards.
        targets.AddRange(sites.Where(site => site.Owner == player && site.Taker >= 0 && site.Taker != player).Select(site => new Target(site.Position, 2)));
        // Without enough men left to gather for an attack, a place that is held is one like the others.
        var others = sites.Where(site => site.Owner != player && !IsStormed(site)).Select(NeededAt).ToList();
        var busy = targets.Concat(others).Sum(target => target.Need);
        _gathers = attackers.Count > 0 || free.Select(Strength).Order().Skip(busy).Sum() >= LeastForce;
        targets.AddRange(_gathers ? others : sites.Where(site => site.Owner != player).Select(NeededAt));

        var spare = free.Count - targets.Sum(target => target.Need);
        if (free.Count < 2) _attacks = false;
        else if (spare >= SpareForAttack || (spare > 0 && sites.TrueForAll(site => site.Owner == player))) _attacks = true;

        foreach (var target in targets)
        {
            for (var i = 0; i < target.Need && free.Count > 0; i++)
            {
                // Whoever is on the way there already keeps the job.
                var squad = free.MinBy(unit => Vector2.Distance(unit.Centre, target.Place) - (IsGoal(unit, target.Place) ? 40 : 0));
                Send(snapshot, squad, new Order(Place(squad, target.Place), Approach: Haste(snapshot, squad, target.Place)), commands);
                free.Remove(squad);
            }
        }

        var foremost = targets.Count > 0 ? targets[0].Place : (Vector2?)null;

        // The rest attacks, or waits at the own site that lies nearest to the enemy.
        if (CanStorm)
        {
            foremost = Attack(snapshot, state, sites, attackers, free, [.. units.Where(unit => unit.Type == SquadType.Mortar && !empty.Contains(unit))], front, enemyHome, commands) ?? foremost ?? front;
        }
        else
        {
            if (!_attacks && HoldPosition(snapshot, state, free, enemyHome, commands) is { } holder) free.Remove(holder);
            foreach (var squad in free) Send(snapshot, squad, new Order(Place(squad, _attacks ? enemyHome : front)), commands);
        }

        // Vehicles go where the squads on foot do, a little behind them. Damaged ones have themselves mended first.
        foreach (var crew in units.Where(unit => unit.Type.Part() == SquadPart.Armour && !empty.Contains(unit) && !IsLifting(unit.Id)))
        {
            var damage = snapshot.Vehicles.Where(vehicle => vehicle.SquadId == crew.Id).Select(vehicle => vehicle.Damage).FirstOrDefault();
            var isAtHome = Vector2.Distance(crew.Centre, home) < Rules.RefillRange;
            var goal = damage > (isAtHome ? 0 : NeedsRepair) ? home : _attacks && !CanStorm ? enemyHome : foremost ?? front;
            var place = goal == home || Vector2.Distance(goal, home) <= VehicleMetres ? home
                : goal == enemyHome && isFinishing ? Round(crew) : goal + Vector2.Normalize(home - goal) * VehicleMetres;
            Send(snapshot, crew, new Order(Place(crew, place)), commands);
        }

        // Crews with equipment work from behind the foremost place, on the side of the own base.
        foreach (var crew in units.Where(unit => unit.Type.Part() == SquadPart.Rear && !empty.Contains(unit)))
            Send(snapshot, crew, new Order(Place(crew, Behind(crew.Type == SquadType.Jammer ? JammerMetres : RearMetres))), commands);

        Target NeededAt(SiteState site) => new(site.Position, site.Owner < 0 && _held[site.Position] == 0 ? 1 : 2);
        // Behind the buildings of the base two vehicles can stand close together without ever seeing each other. So it drives round it until the base falls.
        Vector2 Round(Unit crew) => state.EnemyBaseFall > 0 && _goals.TryGetValue(crew.Id, out var there) && Vector2.Distance(there, enemyHome) < RoundMetres + Spread + 1 ? there - (Place(crew, default) - default(Vector2))
            : enemyHome + Formations.Direction(crew.Number + snapshot.Tick / TicksPerSide * 2.4f) * RoundMetres;
        Vector2 Behind(float metres) => Vector2.Distance(front, home) <= metres ? home : front + Vector2.Normalize(home - front) * metres;
    }

    /// <summary>Hardly anything is left to take but the enemy base: all sites are its own, or on a map with many of them all but a fifth.</summary>
    private bool IsFinishing(OperationState state) => state.Sites.Count(site => site.Owner != player) * 5 <= state.Sites.Length;

    private Vector2 EnemyHome(OperationState state, Vector2 home) => state.Structures.Where(structure => structure.Player != player && structure.Kind == StructureKind.Base)
        .Select(Middle).DefaultIfEmpty(new Vector2(map.Width, map.Depth) - home).First();

    /// <summary>A place of the enemy with enough men known at it is attacked with gathered force, any other simply taken.</summary>
    private bool IsStormed(SiteState site) => CanStorm && site.Owner == 1 - player && (site.Position == _aim || _held.GetValueOrDefault(site.Position) >= FewestHeld);

    /// <summary>Whoever is at a place first has the better position there, so squads run as long as they know of no enemy.</summary>
    private Approach Haste(Snapshot snapshot, Unit squad, Vector2 place) => Skill.Hurries
        && !snapshot.Soldiers.Any(man => man.Player != player && Vector2.Distance(man.Position, squad.Centre) < DangerAtSquad)
        && !snapshot.Suspicions.Any(suspicion => Vector2.Distance(suspicion.Position, place) < DangerAtPlace)
        ? Approach.Fast : Approach.Careful;

    private void Send(Snapshot snapshot, Unit squad, Order order, List<Command> commands, int repeatAfter = TicksUntilRepeat, float within = Arrived)
    {
        var isKnown = _goals.TryGetValue(squad.Id, out var goal) && Vector2.Distance(goal, order.Target) < SameGoal;
        var isLate = snapshot.Tick - _orderedAt.GetValueOrDefault(squad.Id, -repeatAfter) >= repeatAfter
            && Vector2.Distance(squad.Centre, order.Target) > within;
        if (isKnown && !isLate) return;
        (_goals[squad.Id], _orderedAt[squad.Id]) = (order.Target, snapshot.Tick);
        if (!Rides(squad, order)) commands.Add(new MoveCommand([squad.Id], order));
    }

    private bool IsGoal(Unit squad, Vector2 place) => _goals.TryGetValue(squad.Id, out var goal) && Vector2.Distance(goal, place) < Spread + SameGoal;

    /// <summary>Every squad has its own side of a goal, so that several do not stand on one spot.</summary>
    /// <summary>Where the squad stands around the goal. The two sides spread turned towards each other, or one of them would always have the better places.</summary>
    private Vector2 Place(Unit squad, Vector2 goal) => goal + Formations.Direction((player == 0 ? MathF.PI : 0) + (squad.Number + FirstPlace) * 2.4f) * Spread;

    /// <summary>The closed point of a road that lies nearest to the base: whoever blocks it stands there.</summary>
    private Vector2? ClosedRoad(OperationState state, Vector2 home)
    {
        _roads ??= SupplyRoads.Of(map);
        if (state.Roads.Length != _roads.Points.Count) return null;
        var closed = _roads.NearestOf(Enumerable.Range(0, state.Roads.Length).Where(point => state.Roads[point] == 2), home);
        return closed < 0 ? null : _roads.Points[closed];
    }

    /// <summary>A free place near the base, behind it first. A place the simulation refused is not tried twice in a row.</summary>
    private Vector2? RoomFor(Snapshot snapshot, StructureKind kind, Vector2 home)
    {
        var back = Formations.Facing(home - new Vector2(map.Width, map.Depth) / 2);
        var places = new List<Vector2>();
        for (var ring = 9f; ring < Rules.BuildRadius - 2; ring += 3)
        {
            for (var turn = 0f; turn < MathF.PI; turn += 0.35f)
            {
                foreach (var side in (float[])[1, -1])
                {
                    var place = home + Formations.Direction(back + side * turn) * ring;
                    if (BuildRules.Check(map, snapshot, player, kind, place, isTurned: false) == BuildProblem.None) places.Add(place);
                }
            }
        }
        return places.Count == 0 ? null : places[_buildings % places.Count];
    }

    /// <summary>
    /// Where the next outpost belongs: at the road on the own side of the nearest site that is
    /// not its own, or of the enemy base once it holds them all. Null as long as it has too few
    /// squads (the caller sees to that), an outpost stands near there already, the enemy is about or there is no room.
    /// </summary>
    private Vector2? OutpostPlace(Snapshot snapshot, OperationState state, List<StructureState> own, Vector2 home)
    {
        var outposts = own.Where(structure => structure.Kind == StructureKind.Outpost).Select(Middle).ToList();
        if (outposts.Count >= Rules.Outpost.Most || !own.Exists(structure => structure is { Kind: StructureKind.AidStation, Built: >= 1 })) return null;
        var goal = state.Sites.Where(site => site.Owner != player).Select(site => site.Position)
            .Concat(state.Structures.Where(structure => structure.Player != player && structure.Kind == StructureKind.Base).Select(Middle))
            .OrderBy(place => Vector2.Distance(place, home)).Cast<Vector2?>().FirstOrDefault();
        if (goal is not { } ahead || Vector2.Distance(ahead, home) < Rules.Outpost.Spacing + OutpostBefore
            || outposts.Exists(place => Vector2.Distance(place, ahead) < OutpostCovers)) return null;

        _roads ??= SupplyRoads.Of(map);
        // Where the side hands out its supply anyway, an outpost adds nothing.
        bool IsSupplied(Vector2 place) => state.Sites.Any(site => site.Owner == player && site.IsLinked && Vector2.Distance(site.Position, place) <= site.Radius + Rules.RefillRange);
        bool IsWatched(Vector2 place) => snapshot.Soldiers.Any(man => man.Player != player && man.Wound < Wound.Critical && Vector2.Distance(man.Position, place) < Alarm)
            || snapshot.Suspicions.Any(suspicion => Vector2.Distance(suspicion.Position, place) < Alarm);
        var points = _roads.Points.Where(point => Vector2.Distance(point, ahead) is >= OutpostBefore and <= OutpostBefore + 40
                && Vector2.Distance(point, home) < Vector2.Distance(ahead, home) && !IsSupplied(point) && !IsWatched(point))
            .OrderBy(point => Vector2.Distance(point, home)).Take(8);
        foreach (var point in points)
        {
            for (var ring = 9f; ring < Rules.Outpost.RoadRange; ring += 4)
            {
                for (var turn = 0f; turn < MathF.Tau; turn += 0.7f)
                {
                    var place = point + Formations.Direction(turn) * ring;
                    if (BuildRules.Check(map, snapshot, player, StructureKind.Outpost, place, isTurned: false) == BuildProblem.None) return place;
                }
            }
        }
        return null;
    }

    /// <summary>The nearest place that hands out ammunition: the base, or an outpost of its own that has enough in stock.</summary>
    private Vector2 Depot(OperationState state, Vector2 from, Vector2 home) => state.Structures
        .Where(structure => structure.Player == player && structure is { Kind: StructureKind.Outpost, Built: >= 1, Stock: >= LeastStock })
        .Select(Middle).Append(home).MinBy(place => Vector2.Distance(place, from));

    /// <summary>
    /// True for a crew that has fired its last rocket or bomb and for squads on foot that are nearly
    /// out of magazines, and once they stand where new ones are handed out, until they are filled up.
    /// </summary>
    private bool NeedsRefill(Unit unit, OperationState state, Vector2 home)
    {
        var depot = Depot(state, unit.Centre, home);
        // The stock of an outpost comes and goes. Whoever only stands near one is not called back every time a lorry has been there.
        var isThere = Vector2.Distance(unit.Centre, depot) < Rules.RefillRange && (depot == home || _refilling.Contains(unit.Id));
        if (unit.Men.Exists(man => man.Details is { } details && man.Gear != GearType.None
            && (details.GearLeft == 0 || (isThere && details.GearLeft < Balance.Default.Gear[man.Gear].Supply)))) return true;
        if (!unit.Fights || unit.Type.Part() == SquadPart.Armour) return false;
        var spare = unit.Men.Sum(man => man.Details?.SpareMagazines ?? 0);
        var full = unit.Men.Sum(man => Balance.Default.Weapons[man.Weapon].SpareMagazines);
        return spare < unit.Men.Count || (isThere && spare * 4 < full * 3);
    }

    /// <summary>
    /// True for what is left of a squad that was shot to pieces. Once it stands at the base, it
    /// stays there until the lorries have brought it new men, as long as any can come.
    /// </summary>
    private bool IsWorn(Snapshot snapshot, Unit unit, OperationState state, Vector2 home)
    {
        var size = Balance.Default.Squads[unit.Type].Size;
        if (unit.Fit * 3 <= size) return true;
        if (unit.Type.Part() == SquadPart.Armour || Vector2.Distance(unit.Centre, home) > Rules.RefillRange) return false;
        var alive = snapshot.Soldiers.Count(man => man.Player == player && man.SquadId == unit.Id && man.Wound < Wound.Dead);
        return alive < size && state.IsBaseLinked && state.Men < state.MenLimit && state.Supply >= Rules.Squads[unit.Type].Replacement;
    }

    /// <summary>How many squads of the type are on their way.</summary>
    private static int Queued(List<StructureState> own, SquadType type) => own.Sum(structure => structure.Queue.CountOf(type));

    private static int Line(StructureState structure) => structure.Queue.Count;

    private static Vector2 Middle(StructureState structure) => new(structure.X + structure.Width / 2f, structure.Z + structure.Depth / 2f);

    private static float DistanceTo(StructureState structure, Vector2 place) => Vector2.Distance(place,
        Vector2.Clamp(place, new Vector2(structure.X, structure.Z), new Vector2(structure.X + structure.Width, structure.Z + structure.Depth)));

    private static Vector2 Centre(IEnumerable<SoldierState> men)
    {
        var (sum, count) = (Vector2.Zero, 0);
        foreach (var man in men) (sum, count) = (sum + man.Position, count + 1);
        return sum / count;
    }
}
