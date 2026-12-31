namespace Bounding.Sim;

public enum Fate : byte
{
    /// <summary>Alive and in the platoon, though perhaps in hospital for some missions.</summary>
    Serving,
    Fallen,
    Missing,
}

/// <summary>How the front ran at noon on the last day.</summary>
public enum LastDay : byte
{
    Ahead,

    /// <summary>Where it had been in the morning.</summary>
    Unchanged,

    /// <summary>The platoon stood on Höhe 231.</summary>
    HillTaken,

    /// <summary>The enemy stood in the platoon's own position.</summary>
    LineLost,
}

/// <summary>One of the men and women of the campaign, with all that has become of them so far.</summary>
/// <param name="Fights">Missions gone through, from which experience grows.</param>
/// <param name="Away">Missions still to be missed because of a wound.</param>
/// <param name="LastPlace">Where and when he fell or was last seen, or null while he serves.</param>
public sealed record Fighter(string Name, int Fights, int Away = 0, Fate Fate = Fate.Serving, string? LastPlace = null)
{
    private const int FightsUntilSettled = 1;
    private const int FightsUntilSeasoned = 3;
    private const int FightsUntilVeteran = 6;

    /// <summary>The step he has reached under fire. It counts where it is more than his missions alone make of him.</summary>
    [field: IfMissing(Experience.New)]
    public Experience Earned { get; init; }

    /// <summary>Seconds in fights since he last grew more experienced. He takes them along into the next mission.</summary>
    [field: IfMissing(0f)]
    public float FightSeconds { get; init; }

    public Experience Experience => ByFights > Earned ? ByFights : Earned;

    private Experience ByFights => Fights switch
    {
        < FightsUntilSettled => Experience.New,
        < FightsUntilSeasoned => Experience.Settled,
        < FightsUntilVeteran => Experience.Seasoned,
        _ => Experience.Veteran,
    };

    public bool IsReady => Fate == Fate.Serving && Away == 0;
}

/// <summary>A squad on the roll. Whoever has ever been in it stays on it.</summary>
public sealed record SquadRoll(SquadType Type, IReadOnlyList<Fighter> Members)
{
    public IEnumerable<Fighter> Ready => Members.Where(member => member.IsReady);
}

/// <summary>What the platoon carries besides rifles and what it can still get.</summary>
public sealed record Supplies(int Smoke, int Dressings);

/// <summary>
/// The player's platoon between two missions. It never changes itself: a mission makes the next
/// one out of it. The order of the squads is the order of their call signs. Its lists are plain arrays
/// or lists, because it is part of saved matches.
/// </summary>
public sealed record Platoon(IReadOnlyList<SquadRoll> Squads, Supplies Supplies)
{
    /// <summary>With fewer than this the campaign could not go on, so replacements come.</summary>
    public const int Least = 28;

    /// <summary>How many of the three groups of the First Platoon got through Kaltenried. They decide how strong it still is.</summary>
    [field: IfMissing(Groups)]
    public int FirstPlatoon { get; init; } = Groups;

    /// <summary>How many of its wounded were brought out from the chapel. Some of them come back later.</summary>
    [field: IfMissing(0)]
    public int Rescued { get; init; }

    public const int Groups = 3;

    /// <summary>Whether the bridge of Brückmühl was blown up. If it still stands, the enemy comes sooner and with more.</summary>
    [field: IfMissing(false)]
    public bool HasBlownBridge { get; init; }

    /// <summary>Whether the platoon still holds the top of Höhe 214 after the first attack on it.</summary>
    [field: IfMissing(false)]
    public bool HoldsHill { get; init; }

    /// <summary>What the platoon has dug on Höhe 214. It is still there when it comes back to the hill.</summary>
    [field: IfMissing(From = nameof(NoWorks))]
    public WorkState[] HillWorks { get; init; } = [];

    private WorkState[] NoWorks() => [];

    /// <summary>Whether the platoon let the arms rest when the enemy offered it on Höhe 214, and kept to it.</summary>
    [field: IfMissing(false)]
    public bool KeptTruce { get; init; }

    /// <summary>How many of the three parts of Kaltenried were taken back in September. The front runs behind them in winter.</summary>
    [field: IfMissing(0)]
    public int VillageTaken { get; init; }

    /// <summary>Whether the outpost in front of the line was still held after the third night in November.</summary>
    [field: IfMissing(false)]
    public bool HoldsOutpost { get; init; }

    /// <summary>Whether the drone team on the other bank of the Lauve was put out of action in January.</summary>
    [field: IfMissing(false)]
    public bool SilencedDrones { get; init; }

    /// <summary>How many of the scouts of the Third Platoon were brought back over the ice.</summary>
    [field: IfMissing(0)]
    public int ScoutsHome { get; init; }

    /// <summary>Whose the ground at Höhe 231 was when the armistice began. Until then the campaign goes on.</summary>
    [field: IfMissing(Sim.LastDay.Ahead)]
    public LastDay LastDay { get; init; }

    /// <summary>The last mission is over, nobody has to go anywhere any more.</summary>
    public bool IsHome => LastDay != LastDay.Ahead;

    /// <summary>With this many dressings a light wound is healed until the next mission, without any it takes one longer.</summary>
    private const int PlentyOfDressings = 2;

    private const int AwayWhenLight = 1;
    private const int AwayWhenSevere = 2;
    private const int AwayWhenCritical = 3;

    public IEnumerable<Fighter> Members => Squads.SelectMany(squad => squad.Members);
    public int Strength => Members.Count(member => member.IsReady);

    /// <summary>The men of a squad who go into the next mission, its leader first.</summary>
    public IReadOnlyList<Recruit> Recruits(int squad) =>
        [.. Squads[squad].Ready.Select(member => new Recruit(member.Name, member.Experience, member.FightSeconds))];

    /// <summary>
    /// The platoon after a mission. Whoever was not in it has had time to recover.
    /// </summary>
    /// <param name="soldiers">The own soldiers as the mission has left them.</param>
    /// <param name="isBroughtOut">Whether a soldier who is still alive has come away with the others.</param>
    /// <param name="place">Written behind the names of those who did not.</param>
    public Platoon After(IEnumerable<Soldier> soldiers, Func<Soldier, bool> isBroughtOut, string place)
    {
        var deployed = soldiers.Where(soldier => soldier.Name is not null).ToDictionary(soldier => soldier.Name!);
        return this with { Squads = Squads.Select(squad => squad with { Members = squad.Members.Select(Next).ToArray() }).ToArray() };

        Fighter Next(Fighter member)
        {
            if (member.Fate != Fate.Serving) return member;
            if (!deployed.TryGetValue(member.Name, out var soldier)) return member with { Away = Math.Max(0, member.Away - 1) };
            var condition = soldier.Condition;
            // Nobody who lies unconscious and bleeding lives until the next morning.
            if (!condition.IsAlive || condition is { IsConscious: false, IsBleeding: true }) return member with { Fate = Fate.Fallen, LastPlace = place };
            if (!condition.IsEvacuated && !isBroughtOut(soldier)) return member with { Fate = Fate.Missing, LastPlace = place };
            var next = member with
            {
                Fights = member.Fights + 1,
                // What the fight has made of him stays, even where his missions alone would not make him that yet.
                Earned = soldier.Experience > member.Earned ? soldier.Experience : member.Earned,
                Away = condition.Wound switch
                {
                    Wound.Light => Supplies.Dressings switch { 0 => AwayWhenLight + 1, >= PlentyOfDressings => 0, _ => AwayWhenLight },
                    Wound.Severe => AwayWhenSevere,
                    Wound.Critical => AwayWhenCritical,
                    _ => 0,
                },
            };
            // The time towards the next step goes along, unless the mission itself has just lifted him a step.
            return next with { FightSeconds = next.Experience == soldier.Experience ? soldier.FightSeconds : 0 };
        }
    }

    /// <summary>Fills the weakest squads up with new people until the platoon can fight again.</summary>
    public Platoon Replenish(uint seed)
    {
        var squads = Squads.ToList();
        var names = new Names(seed, Members.Select(member => member.Name));
        for (var strength = Strength; strength < Least; strength++)
        {
            var weakest = squads.MinBy(Share)!;
            squads[squads.IndexOf(weakest)] = weakest with { Members = weakest.Members.Append(new Fighter(names.Next(), Fights: 0)).ToArray() };
        }
        return this with { Squads = squads };
    }

    /// <summary>Someone of the story joins the platoon, and with him others who are new, as long as a squad lacks somebody.</summary>
    public Platoon Join(uint seed, string name, int others)
    {
        if (Members.Any(member => member.Name == name)) return this;
        var squads = Squads.ToList();
        var names = new Names(seed + 1, Members.Select(member => member.Name).Append(name));
        for (var i = 0; i <= others; i++)
        {
            var weakest = squads.Where(squad => squad.Type != SquadType.Medic).MinBy(Share)!;
            if (i > 0 && Share(weakest) >= 1) break;
            squads[squads.IndexOf(weakest)] = weakest with { Members = weakest.Members.Append(new Fighter(i == 0 ? name : names.Next(), Fights: 0)).ToArray() };
        }
        return this with { Squads = squads };
    }

    private static float Share(SquadRoll squad) => (float)squad.Ready.Count() / Balance.Default.Squads[squad.Type].Size;

    /// <summary>The platoon in the morning of the first day. Always the same people.</summary>
    public static Platoon Create()
    {
        var names = new Names(seed: 14, [Cast.Wiebe, Cast.Ahlers, Cast.Kolb, Cast.Thaler]);
        return new Platoon(new[]
        {
            Squad(SquadType.Rifle, Cast.Wiebe),
            Squad(SquadType.Rifle, Cast.Ahlers),
            Squad(SquadType.MachineGun),
            Squad(SquadType.Medic, Cast.Kolb),
            Squad(SquadType.Rifle),
            Squad(SquadType.Rifle),
            Squad(SquadType.Engineer, Cast.Thaler),
        }, new Supplies(Smoke: 1, Dressings: 1));

        SquadRoll Squad(SquadType type, string? leader = null)
        {
            // The leaders have served before, everyone else is here for the first time.
            var members = new List<Fighter> { new(leader ?? names.Next(), Fights: 1) };
            while (members.Count < Balance.Default.Squads[type].Size) members.Add(new Fighter(names.Next(), Fights: 0));
            return new SquadRoll(type, members);
        }
    }
}

/// <summary>The people of the campaign who have a part in its story.</summary>
public static class Cast
{
    public const string Wiebe = "Janek Wiebe";
    public const string Ahlers = "Lorenz Ahlers";
    public const string Kolb = "Birgit Kolb";
    public const string Thaler = "Ruben Thaler";
    public const string Harms = "Enno Harms";
    public const string Soltau = "Grit Soltau";
    public const string Dahlke = "Henrike Dahlke";
    public const string Reinders = "Leutnant Reinders";
}
