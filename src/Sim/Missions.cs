using System.Numerics;

namespace Bounding.Sim;

/// <summary>What the player marks on the map for his squads to achieve on their own.</summary>
public enum MissionKind : byte
{
    /// <summary>Squads spread along a line and hold it.</summary>
    HoldLine,

    /// <summary>Squads move into an area and guard it to all sides.</summary>
    SecureArea,

    /// <summary>Squads take an objective: some keep it down while the others storm it.</summary>
    Attack,
}

/// <summary>The part a squad plays in its mission.</summary>
public enum MissionRole : byte
{
    Hold,
    Reserve,
    Support,
    Assault,
    Aid,
}

/// <summary>One squad in a mission: its part, its place and the last order it got for it.</summary>
internal sealed class Assignment(Squad squad)
{
    public Squad Squad { get; } = squad;
    public MissionRole Role { get; set; } = MissionRole.Reserve;
    public Vector2 Place { get; set; } = squad.Centre;
    public float Facing { get; set; }

    /// <summary>False until the mission has told the squad where to go.</summary>
    public bool HasOrder { get; set; }

    public Vector2 OrderedPlace { get; set; }
    public float OrderedFacing { get; set; }
    public Formation OrderedFormation { get; set; }

    /// <summary>True after the order to storm, which a later order to move has to replace.</summary>
    public bool IsStorming { get; set; }
}

/// <summary>
/// The head of whoever leads several squads towards one aim. The player only marks the aim: the
/// free squads around take it on by themselves. The mission gives every squad a part and a
/// place and plans anew when squads are lost. It leads through the same orders a player gives,
/// so every squad still fights its own fight on the way, and it knows of the enemy only what
/// the leaders of its squads know.
/// </summary>
internal abstract class DrawnMission(World world, int player, int key)
{
    /// <summary>Every free squad this close to the marking takes part.</summary>
    private const float NearRange = 35;

    /// <summary>From up to here squads are called, the nearest first, until there are enough.</summary>
    private const float RecruitRange = 150;
    private const float SamePlace = 5;
    private const float SameFacing = 0.5f;
    private const float RecoveredMorale = 55;
    private const float QuietSeconds = 30;
    private const float VagueContact = 15;
    private const float FreshSeconds = 20;

    private readonly List<Assignment> _assignments = [];

    /// <summary>Squads the player took out himself. The mission leaves them alone from then on.</summary>
    private readonly HashSet<int> _released = [];

    public World World => world;
    public int Player => player;
    public int Key => key;
    public abstract MissionKind Kind { get; }

    /// <summary>The course of a line, or the one place of an area or an objective.</summary>
    public Vector2[] Points { get; private set; } = [];

    public float Radius { get; protected set; }

    /// <summary>Where the front is.</summary>
    public float Facing { get; protected set; }

    /// <summary>How it is going, in a few words for the player.</summary>
    public string? Status { get; protected set; }

    public IReadOnlyList<Assignment> Assignments => _assignments;

    /// <summary>Rises whenever the place or the squads change, so that plans are made anew.</summary>
    public int Revision { get; private set; }

    /// <summary>Set to plan at the next step instead of at the regular turn.</summary>
    public bool IsUrgent { get; set; } = true;

    /// <summary>The middle of what was marked.</summary>
    public abstract Vector2 Anchor { get; }

    /// <summary>How many fighting squads the mission needs. It calls squads from further away until it has them.</summary>
    protected abstract int WantedFighters { get; }

    /// <summary>How far a place is from what was marked.</summary>
    protected abstract float DistanceTo(Vector2 place);

    protected static bool IsFighter(Assignment assignment) => assignment.Squad.Type.IsFighting();

    public void Shape(Vector2[] points, float radius, float? facing)
    {
        Points = points;
        Reshape(radius, facing);
        Revision++;
        IsUrgent = true;
    }

    /// <summary>Takes over the new marking: limits the size and works out where the front is.</summary>
    protected abstract void Reshape(float radius, float? facing);

    /// <summary>Gives every squad its part and its place.</summary>
    protected abstract void Plan();

    public void Add(Squad squad)
    {
        if (squad.Mission == this) return;
        squad.Mission?.Remove(squad);
        squad.Mission = this;
        _assignments.Add(new Assignment(squad));
        // Always in the order of the numbers, so that the same match runs the same way again.
        _assignments.Sort((a, b) => a.Squad.Id.CompareTo(b.Squad.Id));
        _released.Remove(squad.Id);
        Revision++;
        IsUrgent = true;
    }

    public void Remove(Squad squad, bool byPlayer = false)
    {
        var index = _assignments.FindIndex(assignment => assignment.Squad == squad);
        if (index < 0) return;
        _assignments.RemoveAt(index);
        squad.Mission = null;
        if (byPlayer) _released.Add(squad.Id);
        Revision++;
        IsUrgent = true;
    }

    /// <summary>Ends the mission. Whoever was on his way for it stops.</summary>
    public void Dissolve()
    {
        foreach (var assignment in _assignments)
        {
            assignment.Squad.Mission = null;
            if (assignment.HasOrder && assignment.Squad.Leader is not null) assignment.Squad.Halt();
        }
        _assignments.Clear();
    }

    public void Update()
    {
        IsUrgent = false;
        for (var i = _assignments.Count - 1; i >= 0; i--)
            if (_assignments[i].Squad.Leader is null) Remove(_assignments[i].Squad);
        Recruit();
        if (_assignments.Count == 0)
        {
            Status = "Keine freien Trupps in der Nähe";
            return;
        }
        Plan();
    }

    public MissionState Report() => new(Key, Kind, [.. Points], Radius, Facing, Status,
        [.. _assignments.Select(assignment => new MissionTask(assignment.Squad.Id, assignment.Role, assignment.Place))]);

    /// <summary>Tells a squad where to be. It only hears of it when something has changed.</summary>
    public void Send(Assignment assignment, Vector2 place, float facing, Formation formation = Formation.Line, float tolerance = SamePlace)
    {
        (assignment.Place, assignment.Facing) = (place, facing);
        var squad = assignment.Squad;
        var isSame = assignment.HasOrder && !assignment.IsStorming && assignment.OrderedFormation == formation
            && Vector2.Distance(assignment.OrderedPlace, place) < tolerance
            && MathF.Abs(Turn(assignment.OrderedFacing, facing)) < SameFacing;
        if (isSame && !squad.Tactics.HasGivenUp) return;
        // Whoever is falling back is not turned round in the middle of it.
        if (squad.Tactics.Drill is Drill.BreakAway or Drill.Regroup) return;

        var target = OnMap(place);
        // The mission decides on place and formation; how careful to be and when to fire is set for the squad.
        squad.Follow(new Order(target, facing, formation, null, null, null).FilledWith(squad.Conduct), target, facing);
        assignment.HasOrder = true;
        assignment.IsStorming = false;
        (assignment.OrderedPlace, assignment.OrderedFacing, assignment.OrderedFormation) = (place, facing, formation);
    }

    /// <summary>Has a squad storm a place, as the player could order it himself.</summary>
    public void Storm(Assignment assignment, Vector2 target)
    {
        var squad = assignment.Squad;
        target = OnMap(target);
        squad.Order ??= new Order(target, null, null, null, null, null).FilledWith(squad.Conduct);
        (assignment.Place, assignment.Facing) = (target, Formations.Facing(target - CentreOf(squad) + new Vector2(0.01f, 0)));
        (assignment.HasOrder, assignment.IsStorming, assignment.OrderedPlace) = (true, true, target);
        squad.Tactics.Storm(target);
    }

    /// <summary>True when the squad has got to where the mission sent it.</summary>
    public static bool IsInPlace(Assignment assignment)
    {
        var squad = assignment.Squad;
        if (!assignment.HasOrder || squad.Tactics.Drill is Drill.Flank or Drill.Assault or Drill.BreakAway) return false;
        return Vector2.Distance(CentreOf(squad), assignment.Place) < 6
            || !squad.Fit.Any(man => man.Condition.Wound < Wound.Severe && man.OrderedPlace is not null);
    }

    /// <summary>
    /// True for a squad that can still be given a task: it has enough men on their feet and has
    /// not given up, or it has had the time to pull itself together again.
    /// </summary>
    public static bool IsEffective(Squad squad)
    {
        if (squad.Leader is null) return false;
        var able = squad.Fit.Count(man => man.Condition.Wound < Wound.Severe);
        if (able < (squad.Members.Count + 1) / 2) return false;
        return !squad.Tactics.HasGivenUp
            || (!squad.IsUnderFire(QuietSeconds) && squad.Tactics.Drill == Drill.March
                && squad.Fit.Average(man => man.Condition.Morale) >= RecoveredMorale);
    }

    /// <summary>True when half of the squad cannot lift their heads, or the squad is spent.</summary>
    protected static bool IsPressed(Squad squad)
    {
        var fit = squad.Fit.ToList();
        return !IsEffective(squad) || fit.Count(man => man.Condition.Pressure >= Pressure.Pinned) * 2 >= fit.Count;
    }

    /// <summary>The enemies that the leaders of the squads know of, each as the one who knows him best does.</summary>
    protected List<Contact> Known(float uncertainty = VagueContact)
    {
        var best = new SortedDictionary<int, Contact>();
        foreach (var assignment in _assignments)
        {
            if (assignment.Squad.Leader is not { } leader || assignment.Squad.IsLeaderless) continue;
            foreach (var contact in leader.Knowledge.All)
            {
                if (contact.Uncertainty > uncertainty) continue;
                if (!best.TryGetValue(contact.EnemyId, out var other) || contact.Uncertainty < other.Uncertainty) best[contact.EnemyId] = contact;
            }
        }
        return [.. best.Values];
    }

    /// <summary>An enemy somebody sees or saw a moment ago. Old reports do not hold up an attack.</summary>
    public bool IsFresh(Contact contact) => contact.IsVisible || world.Tick - contact.Tick < World.Ticks(FreshSeconds);

    /// <summary>Towards the known enemies as seen from a place, or the given direction when none are known.</summary>
    protected float TowardsEnemy(Vector2 from, float fallback)
    {
        var known = Known();
        if (known.Count == 0) return fallback;
        var middle = known.Aggregate(Vector2.Zero, (sum, contact) => sum + contact.Position) / known.Count;
        return Vector2.Distance(middle, from) < 1 ? fallback : Formations.Facing(middle - from);
    }

    /// <summary>The middle of the squads of the mission or, before it has any, of all squads of the player.</summary>
    protected Vector2 OwnSide()
    {
        var squads = _assignments.Count > 0
            ? _assignments.Select(assignment => assignment.Squad).ToList()
            : world.Squads.Where(squad => squad.Player == player && squad.Leader is not null).ToList();
        return squads.Count == 0 ? Anchor : Middle(squads);
    }

    public static Vector2 Middle(IEnumerable<Assignment> assignments) => Middle(assignments.Select(assignment => assignment.Squad));

    public static Vector2 Middle(IEnumerable<Squad> squads)
    {
        var sum = Vector2.Zero;
        var count = 0;
        foreach (var squad in squads)
        {
            sum += CentreOf(squad);
            count++;
        }
        return count == 0 ? Vector2.Zero : sum / count;
    }

    /// <summary>The middle of the men who can still walk. The badly wounded stay behind and do not count.</summary>
    public static Vector2 CentreOf(Squad squad)
    {
        var sum = Vector2.Zero;
        var count = 0;
        foreach (var man in squad.Fit)
        {
            if (man.Condition.Wound >= Wound.Severe) continue;
            sum += man.Position;
            count++;
        }
        return count == 0 ? squad.Centre : sum / count;
    }

    /// <summary>The angle from one direction to another, between -π and π.</summary>
    public static float Turn(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);

    public Vector2 OnMap(Vector2 place) =>
        Vector2.Clamp(place, new Vector2(2, 2), new Vector2(world.Map.Width - 2, world.Map.Depth - 2));

    /// <summary>
    /// The medics, and whoever else does not fight, wait at a place behind the others. They go to the wounded from there on their
    /// own, so they are only sent on when the place has moved a good way.
    /// </summary>
    protected void PlaceAid(Vector2 place, float facing)
    {
        foreach (var assignment in _assignments)
        {
            if (IsFighter(assignment)) continue;
            assignment.Role = assignment.Squad.Type.Part() == SquadPart.Aid ? MissionRole.Aid : MissionRole.Reserve;
            Send(assignment, place, facing, Formation.Wedge, tolerance: 15);
        }
    }

    /// <summary>
    /// Takes on the free squads around: everyone close to the marking, and from further away the
    /// nearest until there are as many as the mission needs. Runs again and again, so that lost
    /// squads are replaced and squads that become free close by join in.
    /// </summary>
    private void Recruit()
    {
        var free = world.Squads
            .Where(squad => squad.Player == player && squad.Mission is null && !_released.Contains(squad.Id)
                && IsEffective(squad) && !IsBusy(squad) && DistanceTo(CentreOf(squad)) < RecruitRange)
            .OrderBy(squad => DistanceTo(CentreOf(squad))).ThenBy(squad => squad.Id).ToList();
        if (free.Count == 0) return;

        var have = _assignments.Count(assignment => IsFighter(assignment) && IsEffective(assignment.Squad));
        var missing = WantedFighters - have;
        var fighters = free.Where(squad => squad.Type.IsFighting()).ToList();
        var picked = fighters.TakeWhile((squad, index) => index < missing || DistanceTo(CentreOf(squad)) < NearRange).ToList();
        // A machine gun is worth more to any mission than one more squad of rifles.
        var hasGun = _assignments.Any(assignment => assignment.Squad.Type == SquadType.MachineGun) || picked.Any(squad => squad.Type == SquadType.MachineGun);
        if (!hasGun && picked.Count > 1 && fighters.Find(squad => squad.Type == SquadType.MachineGun) is { } gun) picked[^1] = gun;

        // Medics close by come along, and one squad of them is called for anything that takes more than one squad.
        var medics = free.Where(squad => squad.Type == SquadType.Medic).ToList();
        var hasMedics = _assignments.Any(assignment => assignment.Squad.Type == SquadType.Medic);
        picked.AddRange(medics.TakeWhile((squad, index) =>
            DistanceTo(CentreOf(squad)) < NearRange || (index == 0 && !hasMedics && have + picked.Count >= 2)));
        foreach (var squad in picked) Add(squad);
    }

    /// <summary>On its way by an order of the player himself.</summary>
    private static bool IsBusy(Squad squad) =>
        !squad.Queue.IsEmpty || squad.HasDestination && squad.Fit.Any(man => man.OrderedPlace is not null);
}

/// <summary>All missions of a match.</summary>
internal sealed class Missions(World world)
{
    public const int MostPerPlayer = 24;
    private const float ShortestLine = 3;

    private readonly List<DrawnMission> _missions = [];

    public IReadOnlyList<DrawnMission> All => _missions;

    public DrawnMission? Find(int player, int key) => _missions.Find(mission => mission.Player == player && mission.Key == key);

    /// <summary>Sets up a mission or changes the one with the same key. False when the command asks for something impossible.</summary>
    public bool Set(int player, SetMissionCommand command, List<Squad> squads)
    {
        var corner = new Vector2(world.Map.Width - 0.01f, world.Map.Depth - 0.01f);
        Vector2[] points = [.. command.Points.Select(point => Vector2.Clamp(point, Vector2.Zero, corner))];
        if (command.Kind == MissionKind.HoldLine && LineMission.LengthOf(points) < ShortestLine) return false;

        var mission = Find(player, command.Key);
        if (mission is null || mission.Kind != command.Kind)
        {
            if (mission is null && _missions.Count(other => other.Player == player) >= MostPerPlayer) return false;
            DrawnMission created = command.Kind == MissionKind.HoldLine
                ? new LineMission(world, player, command.Key)
                : new AreaMission(world, player, command.Key, command.Kind);
            if (mission is not null)
            {
                // Another kind of mission at the same key: the squads stay with it.
                foreach (var assignment in mission.Assignments.ToList()) created.Add(assignment.Squad);
                _missions.Remove(mission);
            }
            _missions.Add(created);
            // Always in the same order, whatever order they were set up in.
            _missions.Sort((a, b) => a.Player != b.Player ? a.Player.CompareTo(b.Player) : a.Key.CompareTo(b.Key));
            mission = created;
        }
        foreach (var squad in squads) mission.Add(squad);
        mission.Shape(points, command.Radius, command.Facing);
        return true;
    }

    public bool Join(int player, int key, List<Squad> squads)
    {
        if (Find(player, key) is not { } mission) return false;
        foreach (var squad in squads) mission.Add(squad);
        return true;
    }

    public bool Remove(int player, int key)
    {
        if (Find(player, key) is not { } mission) return false;
        mission.Dissolve();
        _missions.Remove(mission);
        return true;
    }

    /// <summary>An order of the player himself takes a squad out of its mission.</summary>
    public void Release(Squad squad) => squad.Mission?.Remove(squad, byPlayer: true);

    /// <summary>Every mission is thought over once a second, each at its own moment.</summary>
    public void Update()
    {
        foreach (var mission in _missions)
            if (mission.IsUrgent || (world.Tick + mission.Key * 7) % Simulation.TicksPerSecond == 0) mission.Update();
    }
}
