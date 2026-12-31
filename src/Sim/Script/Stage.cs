using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// What a script works with: the match, its squads by name, what the player has done since the step
/// began, and notes of its own. All of it is saved with the match.
/// </summary>
public sealed class Stage
{
    /// <summary>How far from the wanted place a player may click, in metres.</summary>
    private const float Beside = 14;

    private readonly Dictionary<string, int> _names = [];
    private readonly Dictionary<string, int> _notes = [];
    /// <summary>What the squads are called that fight on the player's side without being led by him.</summary>
    [IfMissing(From = nameof(NoAllies))] private readonly Dictionary<int, string> _allies;
    private readonly List<Command> _heard = [];
    private readonly List<SpokenLine> _lines = [];
    private readonly Simulation _simulation;

    internal Stage(Simulation simulation, int player, Platoon? platoon)
    {
        Platoon = platoon;
        _simulation = simulation;
        Player = player;
        // In the campaign the script decides about bridges.
        simulation.World.Crossings.IsClosed = platoon is not null;
        _allies = NoAllies();
    }

    private Dictionary<int, string> NoAllies() => [];

    public int Player { get; }
    public GameMap Map => _simulation.Map;

    /// <summary>What chance goes by in this match. The same match always has the same one.</summary>
    public uint Seed => _simulation.Seed;

    /// <summary>Who went into this mission of the campaign.</summary>
    public Platoon? Platoon { get; }

    /// <summary>Seconds of the match itself. They stand still while it is held.</summary>
    public float Clock => _simulation.Tick * Simulation.TickSeconds;

    public IReadOnlyList<SpokenLine> Lines => _lines;

    /// <summary>What the player sees now, and what he saw when the step began.</summary>
    public PlayerView View { get; internal set; } = new();
    public PlayerView ViewBefore { get; private set; } = new();

    /// <summary>Seconds since the step began. They go on while the match is held.</summary>
    public float Seconds { get; internal set; }

    /// <summary>The squads the player leads.</summary>
    public IEnumerable<Squad> Squads => _simulation.Squads.Where(squad => squad.Player == Player && !_allies.ContainsKey(squad.Id));

    /// <summary>The squads on the player's side that only the script leads, with their names.</summary>
    public IReadOnlyDictionary<int, string> Allies => _allies;

    public IEnumerable<Squad> Enemies => _simulation.Squads.Where(squad => squad.Player != Player);

    // What a script finds out.

    public Squad this[string name] => _simulation.Squads[_names[name]];

    /// <summary>The commands of the player since the step began.</summary>
    public IEnumerable<T> Heard<T>() where T : Command => _heard.Select(QueueCommand.Plain).OfType<T>();

    /// <summary>How many commands the player has given for later since the step began.</summary>
    public int Queued => _heard.OfType<QueueCommand>().Count();

    /// <summary>Whether the player has told this squad since the step began to do that.</summary>
    public bool HasOrdered(string squad, Deed deed) =>
        Heard<ActCommand>().Any(command => command.Deed == deed && command.SquadIds.Contains(_names[squad]));

    /// <summary>Whether the player has sent the squad somewhere since the step began, in the wanted way.</summary>
    public bool HasSent(string squad, Func<Order, bool>? isMeant = null) =>
        Heard<MoveCommand>().Any(command => command.SquadIds.Contains(_names[squad]) && (isMeant is null || isMeant(command.Order.FilledWith(this[squad].Conduct))));

    /// <summary>Whether a squad has been told to go to this place or right beside it.</summary>
    public bool HasSentTo(string squad, Vector2 place, Func<Order, bool>? isMeant = null) =>
        HasSent(squad, order => Vector2.Distance(order.Target, place) <= Beside && (isMeant is null || isMeant(order)));

    /// <summary>Whether the player has drawn a mission of this kind since the step began, with a point beside each of these places.</summary>
    public bool HasDrawn(MissionKind kind, Vector2 place, Vector2? other = null, float beside = Beside) =>
        Heard<SetMissionCommand>().Any(command => command.Kind == kind
            && command.Points.Any(point => Vector2.Distance(point, place) <= beside)
            && (other is null || command.Points.Any(point => Vector2.Distance(point, other.Value) <= beside)));

    /// <summary>Whether the player has a mission of this kind right now.</summary>
    public bool HasMission(MissionKind kind) => Missions(kind).Any();

    /// <summary>How many squads have got to where a mission of this kind sent them.</summary>
    public int InPlace(MissionKind kind) => Missions(kind).Sum(mission => mission.Assignments.Count(DrawnMission.IsInPlace));

    private IEnumerable<DrawnMission> Missions(MissionKind kind) =>
        _simulation.World.Missions.All.Where(mission => mission.Player == Player && mission.Kind == kind);

    public bool IsAt(string squad, Vector2 place, float radius) => Vector2.Distance(this[squad].Centre, place) <= radius;

    /// <summary>Whether exactly these squads are selected.</summary>
    public bool HasSelected(params string[] squads) => squads.Select(name => _names[name]).ToHashSet().SetEquals(View.Selected);

    /// <summary>Whether nobody of these squads can or wants to fight any more.</summary>
    public bool IsOut(IEnumerable<Squad> squads) => squads.All(squad => squad.Fit.All(man => man.Condition.Spirit == Spirit.Broken));

    public bool IsOut(string squad) => IsOut([this[squad]]);

    /// <summary>Whether the player has told this squad since the step began to build that.</summary>
    public bool HasBegun(string squad, WorkKind kind) =>
        Heard<FortifyCommand>().Any(command => command.Kind == kind && command.SquadIds.Contains(_names[squad]));

    /// <summary>Whether the squad has put down its tools.</summary>
    public bool IsDoneBuilding(string squad) => this[squad].Tactics.Drill != Drill.Build;

    /// <summary>How many finished pieces of this kind stand around a place, whoever put them there.</summary>
    public int Works(WorkKind kind, Vector2 place, float radius) => _simulation.World.Works.Count(kind, place, radius);

    /// <summary>Everything finished that this player has dug or built.</summary>
    public WorkState[] WorksOf(int player) => [.. _simulation.World.Works.KnownTo(player).Where(work => work.Player == player && work.Progress >= 1)];

    /// <summary>How many men of the squad who can still fight are in a nest.</summary>
    public int InNest(string squad) => this[squad].Fit.Count(man => _simulation.World.Works.IsNest(Map.CellOf(man.Position)));

    /// <summary>Whether someone in this squad has an enemy in view.</summary>
    public bool SeesEnemy(string squad) => this[squad].Fit.Any(man => man.Knowledge.Contacts.Any(contact => contact.IsVisible));

    /// <summary>Men of the player who lie wounded and are still bleeding.</summary>
    public IEnumerable<Soldier> Bleeding =>
        Squads.SelectMany(squad => squad.Members).Where(man => man.Condition is { IsConscious: false, IsBleeding: true });

    /// <summary>Whether a squad of this name has been put on the map.</summary>
    public bool Has(string squad) => _names.ContainsKey(squad);

    /// <summary>Whether someone of the player has a man of this enemy squad in view.</summary>
    public bool IsInSight(string enemy)
    {
        if (!Has(enemy)) return false;
        var men = this[enemy].Members.Select(man => man.Id).ToHashSet();
        return Squads.SelectMany(squad => squad.Fit).Any(man => man.Knowledge.Contacts.Any(contact => contact.IsVisible && men.Contains(contact.EnemyId)));
    }

    /// <summary>Whether somebody of the player has known within the last seconds where a man of this enemy squad is, also from a drone.</summary>
    public bool IsKnown(string enemy, float seconds)
    {
        var men = this[enemy].Members.Select(man => man.Id).ToHashSet();
        return Squads.SelectMany(squad => squad.Fit).Any(man => man.Knowledge.Contacts.Any(contact =>
            men.Contains(contact.EnemyId) && contact.Kind != ContactKind.Unknown && contact.Tick >= _simulation.Tick - seconds * Simulation.TicksPerSecond));
    }

    /// <summary>Where a squad has known enemies to be within the last seconds, the latest first.</summary>
    public IEnumerable<Vector2> KnownTo(string squad, float seconds) => this[squad].Fit.SelectMany(man => man.Knowledge.Contacts)
        .Where(contact => contact.Tick >= _simulation.Tick - seconds * Simulation.TicksPerSecond && contact.Kind != ContactKind.Unknown)
        .OrderByDescending(contact => contact.Tick).ThenBy(contact => contact.EnemyId).Select(contact => contact.Position);

    /// <summary>
    /// Whether an enemy who can and wants to shoot has one of these places in view. Smoke hides them, and whoever
    /// is pinned down does not count.
    /// </summary>
    public bool IsUnderThreat(IReadOnlyList<Vector2> places, float rifleRange, float machineGunRange)
    {
        foreach (var man in Enemies.SelectMany(squad => squad.Fit))
        {
            if (man.Condition is { Spirit: Spirit.Broken } or { Pressure: >= Pressure.Pinned }) continue;
            var range = man.Weapon.Type == WeaponType.MachineGun ? machineGunRange : rifleRange;
            foreach (var place in places)
                if (Vector2.Distance(man.Position, place) < range && _simulation.World.Visibility(man.Eyes, new Vector3(place.X, Map.HeightAt(place) + 1.2f, place.Y)) > 0.15f) return true;
        }
        return false;
    }

    /// <summary>Whether <see cref="IsFirst"/> has not been asked for this name yet.</summary>
    public bool IsOpen(string name) => Note(name) == 0;

    /// <summary>True only the first time it is asked for this name.</summary>
    public bool IsFirst(string name)
    {
        if (Note(name) != 0) return false;
        Note(name, 1);
        return true;
    }

    /// <summary>How many strike drones a team has sent off so far, and how many of them are in the air.</summary>
    public (int Sent, int Flying) DronesOf(string team)
    {
        var squad = this[team];
        var left = _simulation.World.Drones.TeamOf(squad)?.Strikes ?? 0;
        return (Balance.Default.Drones.Kinds[DroneKind.Strike].Stock - left,
            _simulation.World.Drones.Flying.Count(drone => drone.Kind == DroneKind.Strike && drone.Pilot.Squad == squad));
    }

    /// <summary>The middle of the player's base in an operation.</summary>
    public Vector2 Base => Own(StructureKind.Base).First().Centre;

    /// <summary>Whether the player has ordered a building of this kind in an operation, finished or not.</summary>
    public bool HasBegun(StructureKind kind) => Own(kind).Any();

    public bool HasBuilt(StructureKind kind) => Own(kind).Any(structure => structure.IsDone);

    /// <summary>Whether the player holds the place that can be taken there.</summary>
    public bool Holds(Vector2 site) => _simulation.World.Operation!.Sites.MinBy(place => Vector2.Distance(place.Position, site))!.Owner == Player;

    private IEnumerable<Structure> Own(StructureKind kind) =>
        _simulation.World.Operation!.Structures.Where(structure => structure.Player == Player && structure.Kind == kind);

    // What a script does.

    /// <summary>Turns the match into an operation without an opponent and names the two squads the player begins with.</summary>
    public void BeginOperation(string riflemen, string engineers)
    {
        _simulation.BeginLesson();
        _names.Add(riflemen, Squads.First(squad => squad.Type == SquadType.Rifle).Id);
        _names.Add(engineers, Squads.First(squad => squad.Type == SquadType.Engineer).Id);
        foreach (var name in new[] { riflemen, engineers }) this[name].StaysTogether = true;
    }

    /// <summary>Puts a squad on the map and gives it a name, by which the script finds it again.</summary>
    public Squad Add(string name, int player, SquadType type, Vector2 place, float facing, IReadOnlyList<Recruit>? men = null)
    {
        var squad = _simulation.AddSquad(player, type, place, facing, men);
        // The script asks for it by this name to the end, so its men stay its men.
        squad.StaysTogether = true;
        _names.Add(name, squad.Id);
        return squad;
    }

    /// <summary>Puts a squad on the player's side that he sees but does not lead.</summary>
    /// <param name="title">What the player reads for it.</param>
    public Squad AddAllies(string name, string title, SquadType type, Vector2 place, float facing, IReadOnlyList<Recruit> men)
    {
        var squad = Add(name, Player, type, place, facing, men);
        _allies.Add(squad.Id, title);
        return squad;
    }

    /// <summary>Gives an order in the name of whoever the squad belongs to.</summary>
    public void Order(string squad, Order order) => _simulation.Submit(this[squad].Player, new MoveCommand([_names[squad]], order));

    /// <summary>The same for a squad that needs no name.</summary>
    public void Send(Squad squad, Order order) => _simulation.Submit(squad.Player, new MoveCommand([squad.Id], order));

    /// <summary>Allows or forbids a squad to shoot, without sending it anywhere.</summary>
    public void SetFireRule(Squad squad, FireRule rule) => _simulation.Submit(squad.Player, new ConductCommand([squad.Id], FireRule: rule));

    /// <summary>Has a squad do something at a place, in the name of whoever it belongs to.</summary>
    public void Do(string squad, Deed deed, Vector2 place) => _simulation.Submit(this[squad].Player, new ActCommand([_names[squad]], deed, place));

    /// <summary>A man lays down his arms because the script knows that he has nowhere left to go.</summary>
    public void GiveUp(Soldier man, int captor) => Captives.GiveUp(_simulation.World, man, captor);

    /// <summary>Takes a man out of action, as if he had been hit.</summary>
    public void Wound(Soldier man, Wound wound) => _simulation.World.Combat.Strike(man, wound);

    /// <summary>Bandages a wounded man so far that he can walk again, slowly.</summary>
    public void Treat(Soldier man)
    {
        var wasConscious = man.Condition.IsConscious;
        man.Condition.Treat();
        // A squad of which nobody was awake has no leader and hears no order until it is there again.
        if (!wasConscious && man.Condition.IsConscious) man.Squad.Regain(man);
    }

    /// <summary>Gives every man of a squad so many smoke grenades.</summary>
    public void GiveSmoke(string squad, int grenades)
    {
        foreach (var man in this[squad].Members) man.SmokeGrenades = grenades;
    }

    /// <summary>Blows up a bridge with charges on its piers, and whoever is on it.</summary>
    public void Blow(Bridge bridge) => _simulation.World.Crossings.Blow(Map.Bridges.IndexOf(bridge), Player);

    /// <summary>Has a mortar somewhere off the map fire a bomb that comes down at this place.</summary>
    public void Shell(int player, Vector2 place) => _simulation.World.Mortars.Drop(player, place, seconds: 1.5f);

    /// <summary>The same with the shell of a big gun, which also brings down houses.</summary>
    public void ShellHeavily(int player, Vector2 place) => _simulation.World.Mortars.Drop(player, place, seconds: 1.5f, Explosive.Shell);

    /// <summary>Has a smoke shell come down at this place.</summary>
    public void Smoke(Vector2 place) => _simulation.World.Smoke.Add(place);

    /// <summary>Has a flare burn over this place. It lights up both sides.</summary>
    public void Flare(Vector2 place) => _simulation.World.Flares.Add(place);

    /// <summary>Lets a house look as if it had been fired at long ago, which both sides know. From a damage of 1 on it is a heap of rubble.</summary>
    public void Ruin(Building house, float damage) => _simulation.World.Destruction.Ruin(house, damage);

    /// <summary>Has a wounded man carried off the map.</summary>
    public void Evacuate(Soldier man) => man.Evacuate();

    /// <summary>Moves a man to another place at once. For scenes that are set up instead of played.</summary>
    public void Place(Soldier man, Vector2 place)
    {
        man.ComeDown();
        man.Position = place;
        man.Receive(place, man.Facing);
    }

    /// <summary>Puts up a piece of an obstacle at once.</summary>
    public void Raise(int player, WorkKind kind, Vector2 place) => _simulation.World.Works.Raise(player, kind, place);

    /// <summary>
    /// Puts down crates of ammunition for a player. His men get magazines within a few metres of them, and squads that run low
    /// send a runner there by themselves from up to 150 m away.
    /// </summary>
    public void PutDownAmmunition(int player, Vector2 place, int magazines) => _simulation.World.Ammunition.PutDown(player, place, magazines);

    /// <summary>Magazines left in the crates nearest to the place.</summary>
    public int AmmunitionAt(Vector2 place) =>
        _simulation.World.Ammunition.Dumps.OrderBy(dump => Vector2.Distance(dump.Position, place)).Select(dump => dump.Magazines).FirstOrDefault();

    /// <summary>Has the leader say something over the radio.</summary>
    public void Report(string squad, string text) => _simulation.Announce(this[squad], text);

    /// <summary>The same for a squad that needs no name.</summary>
    public void Announce(Squad squad, string text) => _simulation.Announce(squad, text);

    /// <summary>Has someone say something over the radio who need not be on the map. Each line is said only once.</summary>
    public void Say(string id, string speaker, string text, Squad? squad = null, string? role = null)
    {
        if (_lines.All(line => line.Id != id)) _lines.Add(new SpokenLine(id, _simulation.Tick, speaker, text, squad?.Id, role));
    }

    public bool HasSaid(string id) => _lines.Any(line => line.Id == id);

    /// <summary>A note of the script, for later steps. Nothing noted reads as 0.</summary>
    public int Note(string name) => _notes.GetValueOrDefault(name);

    public void Note(string name, int value) => _notes[name] = value;

    internal void Hear(Command command) => _heard.Add(command);

    internal void BeginStep()
    {
        _heard.Clear();
        ViewBefore = View;
        Seconds = 0;
    }
}
