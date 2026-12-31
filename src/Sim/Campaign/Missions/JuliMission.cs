using System.Numerics;
using static Bounding.Sim.Fighting;
using static Bounding.Sim.Telling;

namespace Bounding.Sim;

/// <summary>
/// Two months later on the same hill, in the trenches of the fourth mission. Whoever held the top then has to hold it
/// again, whoever lost it takes it back. In between the enemy offers to let the arms rest, to recover the wounded.
/// </summary>
internal static class JuliMission
{
    private const int Player = 0;
    private const int Enemy = 1;
    private const float East = 0;
    private const float West = MathF.PI;

    private const string Alfa = "Alfa";
    private const string Bravo = "Bravo";
    private const string Medics = "Delta";
    private const string Echo = "Echo";
    private const string Foxtrot = "Foxtrot";

    /// <summary>Where the squads begin: in the trench on the top, or behind the hill when the enemy has it.</summary>
    private static readonly (string Name, SquadType Type, Vector2 OnTop, Vector2 Behind)[] Own =
    [
        (Alfa, SquadType.Rifle, new(189, 194), new(128, 194)),
        (Bravo, SquadType.Rifle, new(189, 219), new(128, 218)),
        ("Charlie", SquadType.MachineGun, new(190, 206), new(134, 206)),
        (Medics, SquadType.Medic, new(138, 208), new(110, 210)),
        (Echo, SquadType.Rifle, new(178, 244), new(126, 236)),
        (Foxtrot, SquadType.Rifle, new(180, 166), new(126, 176)),
        ("Golf", SquadType.Engineer, new(166, 206), new(116, 200)),
    ];

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Pohl = "Pohl";
    private const string PohlsRole = "Offizier der Torländer";

    /// <summary>The morning mist hides where the enemy comes from.</summary>
    private const float Sight = 170;

    private static readonly Vector2 Trench = new(190, 206);
    private const float TrenchReach = 30;
    private const float FrontOfTrench = 193;
    private const float BackTrench = 134;
    private const float BehindTop = 154;
    private const float AlongRidge = 60;

    /// <summary>With less of a trench than this on the top, others have dug on in the meantime.</summary>
    private const int LeastTrench = 25;

    /// <summary>The trench of the enemy, half way down the slope. From here he comes, and back here he goes.</summary>
    private static readonly Vector2 EnemyTrench = new(272, 206);

    private const int ShellsWarned = 60;
    private const int ShellsFrom = 90;
    private const int ShellsUntil = 150;
    private const int FirstAttack = 95;
    private const int FirstEnds = 480;

    /// <summary>In front of the attack on the trench the company's own mortars fire at it.</summary>
    private const int OwnShellsFrom = 45;
    private const int OwnShellsUntil = 65;
    private const float SafeFromOwnShells = 28;
    private const int RetakeEnds = 660;
    private const int MenToRetake = 4;
    private const int SecondsToRetake = 15;
    private const string RetakenSince = "Graben genommen seit";
    private const string FirstOver = "Erster Kampf vorbei";

    private static readonly Assault[] First =
    [
        new("Mitte 1", SquadType.Rifle, 7, FirstAttack, new(374, 200), [new(316, 200), new(272, 196), new(228, 194), new(191, 196)]),
        new("Süden 1", SquadType.Rifle, 7, FirstAttack + 5, new(374, 252), [new(318, 250), new(270, 244), new(228, 232), new(191, 220)]),
        new("Norden 1", SquadType.Rifle, 7, FirstAttack + 10, new(374, 150), [new(318, 152), new(262, 160), new(222, 166), new(191, 188)]),
        new("MG 1", SquadType.MachineGun, 3, 15, new(374, 212), [new(EnemyTrench.X, 210)]),
    ];

    /// <summary>What lies in the two trenches when the top was lost in May.</summary>
    private static readonly (string Name, SquadType Type, int Men, Vector2 Place)[] Garrison =
    [
        ("Graben 1", SquadType.Rifle, 8, new(191, 194)),
        ("Graben 2", SquadType.Rifle, 8, new(191, 218)),
        ("Graben MG", SquadType.MachineGun, 3, new(191, 206)),
        ("Posten", SquadType.Rifle, 8, new(EnemyTrench.X, 196)),
        ("Posten MG", SquadType.MachineGun, 3, new(EnemyTrench.X, 212)),
    ];

    private const string Patrol = "Spähtrupp";
    private const int PatrolMen = 3;
    private static readonly Vector2 PatrolPlace = new(252, 206);
    private const float PatrolReach = 7;
    private const int SecondsToHelp = 12;
    private const string HelpSince = "Helfer seit";
    private const string Helped = "Spähtrupp versorgt";
    private const string Saved = "Spähtrupp gerettet";
    private const string SentBack = "Spähtrupp geschickt";

    /// <summary>West of here the wounded are behind the hill and are taken over.</summary>
    private const float BehindHill = 140;

    private const int SecondsToAnswer = 60;
    private const int TruceSeconds = 180;
    private const int SecondsUntilQuiet = 15;
    private const float CarryReach = 4;
    private const string OfferedAt = "Angebot seit";
    private const string Answer = "Antwort";
    private const int Accepted = 1;
    private const int Refused = 2;
    private const string TruceSince = "Feuerpause seit";
    private const string TruceOver = "Feuerpause vorbei";
    private const int EndedInTime = 1;
    private const int BrokenByPlayer = 2;

    private const string LastSince = "Letzter Angriff seit";
    private const string HeldBefore = "Graben vor dem letzten Angriff gehalten";
    private const int LastShellsFrom = 25;
    private const int LastShellsUntil = 60;
    private const int LastEnds = 420;
    private const int LeastSecondsOfLast = 200;

    /// <summary>Whom the enemy has fetched while the arms rested.</summary>
    private const string Fresh = "Verstärkung";

    private static readonly Assault[] Last =
    [
        new("Mitte 2", SquadType.Rifle, 7, 40, new(374, 206), [new(316, 206), new(272, 204), new(228, 206), new(191, 204)]),
        new("Süden 2", SquadType.Rifle, 7, 40, new(374, 262), [new(318, 266), new(264, 264), new(222, 250), new(191, 222)]),
        new("Norden 2", SquadType.Rifle, 7, 45, new(374, 140), [new(316, 140), new(258, 144), new(216, 156), new(191, 186)]),
        new(Fresh, SquadType.Rifle, 7, 90, new(374, 196), [new(316, 192), new(266, 188), new(226, 190), new(191, 196)]),
    ];

    /// <summary>Whoever has lost the trench that morning wants it back, and sends stronger squads for it.</summary>
    private const int MenAfterRetaking = 9;

    /// <summary>With fewer men than this nobody can hold the trench through the night.</summary>
    private const int LeastToHold = 10;
    private const string Held = "Graben gehalten";
    private const string Lost = "Graben verloren";
    private const int SecondsAfterwards = 25;

    public static Scenario Create() => new("mission_hoehe_juli", "Höhe 214, Juli", "Um die Gräben auf der Höhe kämpfen und über eine Feuerpause entscheiden.", CreateMap, Deploy,
    [
        new Step("start", "Euer Zug ist auf seinen Plätzen.", new Goal("Auf den Plätzen sein", _ => true))
        {
            Next = stage => HeldInMay(stage) ? "hold" : "retake",
        },
        new Step("hold", "Der Gegner kommt von Osten und will in den Graben auf der Kuppe. Haltet ihn dort auf. "
                + "Fallen Granaten auf die Kuppe, geht durch den Laufgraben nach Westen an den Hang und danach sofort wieder nach vorn. Ist der Gegner schon im Graben, werft Handgranaten hinein und stürmt.",
            new Goal("Den Graben auf der Kuppe halten, bis der erste Angriff vorbei ist", stage => stage.Note(FirstOver) != 0 && HoldsTrench(stage)),
            FetchPatrol())
        {
            Marks = Places,
            Ends = stage => stage.Note(FirstOver) != 0,
            Next = _ => "offer",
        },
        new Step("retake", "Der Gegner sitzt im Graben auf der Kuppe, östlich von euch. Der Laufgraben führt vom Hang bis zu ihm hinauf. "
                + "Haltet ihn mit dem MG nieder, werft Handgranaten in den Graben und stürmt ihn dann.",
            new Goal("Den Graben auf der Kuppe zurücknehmen", stage => stage.Note(FirstOver) != 0 && HoldsTrench(stage)),
            FetchPatrol())
        {
            Marks = Places,
            Ends = stage => stage.Note(FirstOver) != 0,
            Next = _ => "offer",
        },
        new Step("offer", "Der Gegner bietet eine Feuerpause von drei Minuten an. Solange sie gilt, könnt ihr die Verwundeten vor dem Graben gefahrlos holen. "
                + "Der Gegner holt in der Zeit aber eine frische Gruppe heran. Antwortet mit einem der Knöpfe. Ohne Antwort gilt das Angebot als abgelehnt.",
            new Goal("Auf das Angebot antworten", stage => stage.Note(Answer) != 0))
        {
            Marks = Places,
            Ends = stage => stage.Note(Answer) != 0,
            Next = stage => stage.Note(Answer) == Accepted ? "truce" : "last",
        },
        new Step("truce", "Die Feuerpause gilt. Eure Trupps haben Feuerverbot, lasst es dabei. Schickt einen Trupp zu den Verwundeten vor dem Graben. "
                + "Die anderen können graben und Munition holen.",
            new Goal("Die Feuerpause einhalten", stage => stage.Note(TruceOver) == EndedInTime) { IsFailed = stage => stage.Note(TruceOver) == BrokenByPlayer },
            FetchPatrol())
        {
            Marks = Places,
            Ends = stage => stage.Note(TruceOver) != 0,
        },
        new Step("last", "Der Gegner greift noch einmal an. Es zählt, wer am Ende im Graben auf der Kuppe steht. Habt ihr ihn verloren, holt ihn euch zurück.",
            new Goal($"Am Ende den Graben auf der Kuppe haben, mit mindestens {LeastToHold} Einsatzfähigen", stage => stage.Note(Held) != 0) { IsFailed = stage => stage.Note(Lost) != 0 },
            FetchPatrol())
        {
            Marks = Places,
            Ends = IsDecided,
        },
        new Step("after", "Der Einsatz ist gleich zu Ende.", new Goal("Sammeln", _ => false))
        {
            Ends = stage => stage.Clock > Decided(stage) + SecondsAfterwards,
        },
    ])
    {
        Meanwhile = Update,
        IsLost = stage => !IsAnyoneLeft(stage),
        Mission = new Mission("17. Juli, 4:40 Uhr. Morgendunst, es wird wieder heiß.", Dahlke,
            [
                "Seit zwei Monaten liegen beide Seiten auf Höhe 214 in ihren Gräben. Der Graben der Torländer ist achtzig Meter östlich der Kuppe.",
            ],
            [
                new MapNote("Graben der Torländer", EnemyTrench with { Y = 240 }, MapNoteKind.Enemy),
                new MapNote("Kuppe", Trench),
                new MapNote("Verwundete", PatrolPlace),
                new MapNote("Zweiter Graben", new(BackTrench, 230)),
                new MapNote("Forsthütte", HoeheGround.Hut),
            ], Squads: 7, End)
        {
            Situation = SituationOf,
            Status = Status,
            Actions =
            [
                new MissionAction("Feuerpause annehmen", "Drei Minuten lang schießt niemand. Ihr könnt Verwundete holen, der Gegner holt eine frische Gruppe.", IsOffered, stage => Reply(stage, Accepted)),
                new MissionAction("Ablehnen", "Der Kampf geht gleich weiter, der Gegner bekommt keine Zeit für Verstärkung.", IsOffered, stage => Reply(stage, Refused)),
            ],
        },
    };

    private static Goal FetchPatrol() => new("Die drei Verwundeten vor dem Graben holen", stage => stage.Note(Saved) > 0 && StillOut(stage) == 0)
    {
        IsOptional = true,
        IsFailed = stage => stage.Note(Saved) == 0 && StillOut(stage) == 0,
    };

    private static IEnumerable<Mark> Places(Stage stage)
    {
        yield return new Mark(Trench, TrenchReach, "Graben auf der Kuppe");
        if (stage.Note(Helped) == 0 && StillOut(stage) > 0) yield return new Mark(PatrolPlace, PatrolReach, "Verwundete");
        if (IsShelled(stage, warning: 30)) yield return new Mark(new(BackTrench, 206), 14, "Hier fallen keine Granaten");
    }

    private static GameMap CreateMap()
    {
        var map = HoeheGround.Create(Sight);
        map.Conditions = new Conditions(Daylight.Dusk);
        return map;
    }

    private static bool HeldInMay(Stage stage) => stage.Platoon!.HoldsHill;

    private static Situation SituationOf(Platoon platoon)
    {
        List<string> briefing = platoon.HoldsHill
            ?
            [
                "Ihr haltet die Kuppe seit Mai. Euer Graben ist noch da, und dahinter gibt es jetzt einen Laufgraben bis zum Hang. Durch den kommt ihr ungesehen vor und zurück.",
                "Heute Morgen greifen sie an, erst mit Mörsern, dann zu Fuß. Kommen sie in den Graben, müsst ihr sie wieder hinauswerfen. Dafür sind die Handgranaten da.",
            ]
            :
            [
                "Die Kuppe haben sie seit Mai. Ihr liegt am Hang dahinter, und ein Laufgraben führt von euch bis zu ihnen hinauf.",
                "Heute Morgen nehmt ihr den Graben zurück. Dort sitzen zwei Gruppen und ein MG. Unsere Mörser schießen kurz auf sie, dann stürmt ihr. Seid ihr oben, werden sie von Osten kommen und ihn wiederhaben wollen.",
            ];
        briefing.Add("Vor dem Graben liegen drei Verwundete vom Dritten Zug, seit heute Nacht. Holt sie, wenn es geht. Aber nicht um jeden Preis.");
        if (IsReady(platoon, Cast.Harms)) briefing.Add("Bei euch sind seit gestern neue Leute, einer davon heißt Harms. Sie waren noch nie im Gefecht. Lasst sie nicht allein, stellt immer jemand Erfahrenen daneben.");
        return new Situation(briefing, platoon.HoldsHill
            ? [new MapNote("Ihr", new(170, 178), MapNoteKind.Own), new MapNote("Angriff", new(346, 176), MapNoteKind.Enemy, [new(340, 200), new(280, 202), new(214, 204)])]
            : [new MapNote("Ihr", new(120, 180), MapNoteKind.Own, [new(136, 206), new(180, 206)]), new MapNote("Torländer", new(204, 178), MapNoteKind.Enemy)]);
    }

    private static bool IsReady(Platoon platoon, string name) => platoon.Members.Any(member => member.Name == name && member.IsReady);

    private static void Deploy(Stage stage)
    {
        var platoon = stage.Platoon!;
        DigTrenches(stage, platoon);
        for (var i = 0; i < Own.Length; i++)
        {
            var men = platoon.Recruits(i);
            if (men.Count == 0) continue;
            stage.Add(Own[i].Name, Player, Own[i].Type, platoon.HoldsHill ? Own[i].OnTop : Own[i].Behind, East, men);
            // For the attack on the trench there is one for everybody, whatever has been saved.
            stage.GiveSmoke(Own[i].Name, Math.Max(platoon.Supplies.Smoke, platoon.HoldsHill ? 0 : 1));
        }
        stage.PutDownAmmunition(Player, new Vector2(140, 200), 160);
        if (platoon.HoldsHill) stage.PutDownAmmunition(Player, new Vector2(176, 211), 80);
        var patrol = stage.AddAllies(Patrol, "Verwundete", SquadType.Rifle, PatrolPlace, West, Somebody(PatrolMen));
        foreach (var man in patrol.Members)
        {
            // They have crept into holes, or the fight above them would be their end.
            stage.Raise(Player, WorkKind.Foxhole, man.Position);
            // Unconscious and bandaged: nobody shoots at them, and nobody runs out to them unless he is told to.
            stage.Wound(man, Wound.Critical);
            man.Condition.StopBleeding();
        }
        stage.Order(Patrol, new Order(PatrolPlace, FireRule: FireRule.Hold, Freedom: Freedom.Tight));
        if (platoon.HoldsHill) return;
        foreach (var (name, type, count, place) in Garrison)
        {
            stage.Add(name, Enemy, type, place, West, Somebody(count));
            stage.Order(name, new Order(place, West, Freedom: Freedom.Tight));
        }
    }

    /// <summary>What the platoon dug in May, and what has been added on both sides since.</summary>
    private static void DigTrenches(Stage stage, Platoon platoon)
    {
        foreach (var work in platoon.HillWorks) stage.Raise(Player, work.Kind, Middle(work.X, work.Z));
        if (platoon.HillWorks.Count(work => work is { Kind: WorkKind.Trench, X: >= (int)BehindTop }) < LeastTrench)
            for (var z = 186; z <= 226; z++) Dig(FrontOfTrench, z);
        for (var x = (int)BackTrench; x <= FrontOfTrench; x++) Dig(x, 206);
        for (var z = 196; z <= 216; z++) Dig(BackTrench, z);
        for (var z = 184; z <= 228; z++) stage.Raise(Enemy, WorkKind.Trench, Middle((int)EnemyTrench.X, z));
        // Whoever has the top has wire in front of it, with a gap for the way out.
        if (platoon.HoldsHill)
            for (var z = 184; z <= 230; z++)
                if (z is < 203 or > 209) stage.Raise(Player, WorkKind.Wire, Middle(213, z));

        void Dig(float x, int z) => stage.Raise(Player, WorkKind.Trench, Middle((int)x, z));
        static Vector2 Middle(int x, int z) => new(x + 0.5f, z + 0.5f);
    }

    private static void Update(Stage stage)
    {
        var second = (int)stage.Clock;
        if (stage.Note("Sekunde") == second) return;
        stage.Note("Sekunde", second);
        if (!IsDecided(stage))
        {
            if (stage.Note(FirstOver) == 0) FightFirst(stage, second);
            else if (stage.Note(LastSince) == 0) Negotiate(stage, second);
            else FightLast(stage, second);
        }
        CareForPatrol(stage, second);
        Talk(stage, second);
    }

    private static bool HoldsTrench(Stage stage) => InTrench(stage.Squads) > 0 && InTrench(stage.Squads) >= InTrench(stage.Enemies);
    private static int InTrench(IEnumerable<Squad> squads) => MenAt(squads, Trench, TrenchReach);

    private static void FightFirst(Stage stage, int second)
    {
        if (!HeldInMay(stage))
        {
            if (second is >= OwnShellsFrom and < OwnShellsUntil && second % 2 == 0) ShellGarrison(stage, second);
            var isTaken = InTrench(stage.Squads) >= MenToRetake && InTrench(stage.Enemies) == 0;
            if (!isTaken) stage.Note(RetakenSince, 0);
            else if (stage.Note(RetakenSince) == 0) stage.Note(RetakenSince, second);
            if (isTaken && second >= stage.Note(RetakenSince) + SecondsToRetake || second > RetakeEnds) stage.Note(FirstOver, second);
            return;
        }
        foreach (var enemy in First) enemy.Update(stage);
        if (second is >= ShellsFrom and < ShellsUntil) ShellTop(stage, second);
        var isBeaten = First.All(enemy => enemy.HasCome(stage)) && second > FirstAttack + 60
            && stage.Enemies.Where(squad => squad.Type == SquadType.Rifle).All(squad => squad.Fit.Count(man => man.Condition.Spirit != Spirit.Broken) < LeastOfSquad);
        if (isBeaten || second > FirstEnds) stage.Note(FirstOver, second);
    }

    private const int LeastOfSquad = 3;

    private static void ShellTop(Stage stage, int second) =>
        Mortars(stage, second, place => place.X > BehindTop && Vector2.Distance(place, Trench) < AlongRidge, new(FrontOfTrench, Trench.Y), byMap: second % 3 == 0);

    /// <summary>The company's own mortars. They stay clear of whoever is on his way up.</summary>
    private static void ShellGarrison(Stage stage, int second)
    {
        var random = new RandomStream((uint)(second * 17 + 3), Player);
        var place = new Vector2(FrontOfTrench + (random.Next() - 0.5f) * 8, Trench.Y + (random.Next() - 0.5f) * 44);
        if (stage.Squads.SelectMany(squad => squad.Fit).All(man => Vector2.Distance(man.Position, place) > SafeFromOwnShells)) stage.Shell(Player, place);
    }

    private static bool IsShelled(Stage stage, int warning = 0)
    {
        if (stage.Note(LastSince) is var last and not 0) return stage.Note(HeldBefore) != 0 && stage.Clock >= last && stage.Clock < last + LastShellsUntil;
        return HeldInMay(stage) && stage.Note(FirstOver) == 0 && stage.Clock >= ShellsFrom - warning && stage.Clock < ShellsUntil;
    }

    private static bool IsOffered(Stage stage) => stage.Note(OfferedAt) != 0 && stage.Note(Answer) == 0;

    private static void Reply(Stage stage, int answer)
    {
        var second = (int)stage.Clock;
        stage.Note(Answer, answer);
        if (answer == Refused)
        {
            BeginLast(stage, second);
            return;
        }
        stage.Note(TruceSince, second);
        foreach (var squad in stage.Squads.Concat(stage.Enemies))
        {
            stage.Note(RuleOf(squad), (int)squad.Conduct.FireRule);
            stage.SetFireRule(squad, FireRule.Hold);
        }
    }

    /// <summary>Every squad goes by the rule again that it had before.</summary>
    private static void AllowFire(Stage stage)
    {
        foreach (var squad in stage.Squads.Concat(stage.Enemies)) stage.SetFireRule(squad, (FireRule)stage.Note(RuleOf(squad)));
    }

    private static string RuleOf(Squad squad) => $"Schießen {squad.Id}";

    /// <summary>From the offer to the last attack: the enemy goes back, and it is up to the player whether the arms rest.</summary>
    private static void Negotiate(Stage stage, int second)
    {
        if (stage.Note(OfferedAt) == 0)
        {
            if (second < stage.Note(FirstOver) + 8) return;
            stage.Note(OfferedAt, second);
            foreach (var squad in stage.Enemies.Where(squad => squad.Fit.Any() && Vector2.Distance(squad.Centre, Trench) > TrenchReach).ToList())
                stage.Send(squad, new Order(EnemyTrench + new Vector2(0, squad.Id % 3 * 12 - 12), West, Approach: Approach.Fast, Freedom: Freedom.Tight));
            return;
        }
        if (stage.Note(Answer) == 0)
        {
            if (second > stage.Note(OfferedAt) + SecondsToAnswer) Reply(stage, Refused);
            return;
        }
        var seconds = second - stage.Note(TruceSince);
        if (seconds > SecondsUntilQuiet)
        {
            CarryAway(stage);
            // Nobody but the player can have begun: the enemy keeps to it.
            if (stage.Enemies.Any(squad => squad.Fit.Any() && squad.IsUnderFire(2)))
            {
                EndTruce(BrokenByPlayer);
                return;
            }
        }
        if (seconds >= TruceSeconds) EndTruce(EndedInTime);

        void EndTruce(int how)
        {
            stage.Note(TruceOver, how);
            AllowFire(stage);
            BeginLast(stage, second);
        }
    }

    /// <summary>While nobody shoots, whoever lies there unconscious is taken away: the own men when somebody gets to them, the enemy sees to his.</summary>
    private static void CarryAway(Stage stage)
    {
        var helpers = stage.Squads.SelectMany(squad => squad.Fit).Where(man => man.Condition.Wound < Wound.Severe).Select(man => man.Position).ToList();
        foreach (var man in stage.Squads.SelectMany(squad => squad.Members).Where(IsDown).ToList())
            if (helpers.Any(helper => Vector2.Distance(helper, man.Position) < CarryReach)) stage.Evacuate(man);
        foreach (var man in stage.Enemies.SelectMany(squad => squad.Members).Where(IsDown).ToList())
            if (Vector2.Distance(man.Position, Trench) > TrenchReach) stage.Evacuate(man);

        static bool IsDown(Soldier man) => man.Condition is { Wound: Wound.Critical, IsEvacuated: false, IsCaptive: false };
    }

    private static void BeginLast(Stage stage, int second)
    {
        stage.Note(LastSince, second);
        stage.Note(HeldBefore, HoldsTrench(stage) ? 1 : 0);
    }

    private static void FightLast(Stage stage, int second)
    {
        var (since, isHeld) = (stage.Note(LastSince), stage.Note(HeldBefore) != 0);
        var seconds = second - since;
        // If the enemy has the top anyway, he sends only one squad to those who are there.
        var coming = Last.Where(enemy => enemy.Name == Fresh ? stage.Note(Answer) == Accepted : isHeld || enemy.Name == "Mitte 2").ToList();
        foreach (var enemy in coming) (enemy with { At = enemy.At + since, Men = HeldInMay(stage) ? enemy.Men : MenAfterRetaking }).Update(stage);
        if (isHeld && seconds is >= LastShellsFrom and < LastShellsUntil) ShellTop(stage, second);

        var isBeaten = isHeld && seconds > LeastSecondsOfLast && InTrench(stage.Enemies) == 0
            && coming.All(enemy => enemy.HasCome(stage) && stage[enemy.Name].Fit.Count(man => man.Condition.Spirit != Spirit.Broken) < LeastOfSquad);
        if (!isBeaten && seconds < LastEnds) return;
        stage.Note(HoldsTrench(stage) && FitMen(stage) >= LeastToHold ? Held : Lost, second);
        foreach (var squad in stage.Enemies.Where(squad => squad.Fit.Any() && (stage.Note(Held) != 0 || Vector2.Distance(squad.Centre, Trench) > TrenchReach)).ToList())
            stage.Send(squad, new Order(EnemyTrench, West, Approach: Approach.Fast));
    }

    private static bool IsDecided(Stage stage) => Decided(stage) != 0;
    private static int Decided(Stage stage) => Math.Max(stage.Note(Held), stage.Note(Lost));

    private static void CareForPatrol(Stage stage, int second)
    {
        var men = stage[Patrol].Members;
        if (stage.Note(Helped) == 0)
        {
            var isSomeoneThere = stage.Squads.SelectMany(squad => squad.Fit).Any(man => man.Condition.Wound < Wound.Severe && Vector2.Distance(man.Position, PatrolPlace) < PatrolReach);
            if (!isSomeoneThere)
            {
                stage.Note(HelpSince, 0);
                return;
            }
            if (stage.Note(HelpSince) == 0) stage.Note(HelpSince, second);
            if (second < stage.Note(HelpSince) + SecondsToHelp) return;
            foreach (var man in men) stage.Treat(man);
            // They want to get back and nothing else. A shot of theirs would end the truce.
            stage.SetFireRule(stage[Patrol], FireRule.Hold);
            stage.Note(Helped, second);
        }
        foreach (var man in men.Where(man => man.Condition.IsConscious && man.Position.X < BehindHill))
        {
            stage.Evacuate(man);
            stage.Note(Saved, stage.Note(Saved) + 1);
        }
        if (StillOut(stage) > 0 && second >= stage.Note(SentBack) + 25)
        {
            stage.Note(SentBack, second);
            stage.Order(Patrol, new Order(new(BackTrench - 8, 208), Formation: Formation.Column, Approach: Approach.Fast, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        }
    }

    private static int StillOut(Stage stage) => stage[Patrol].Members.Count(man => man.Condition is { IsAlive: true, IsEvacuated: false });

    private static void Talk(Stage stage, int clock)
    {
        if (IsDecided(stage))
        {
            if (clock < Decided(stage) + 3) return;
            if (stage.Note(Held) != 0) FromCompany("held", "Sie gehen in ihren Graben zurück. Die Kuppe gehört uns. Kümmert euch um die Verwundeten.");
            else if (HoldsTrench(stage)) FromCompany("too_few", "Ihr seid zu wenige, um den Graben über Nacht zu halten. Geht zurück an den Hang westlich der Kuppe.");
            else FromCompany("lost", "Der Gegner hat den Graben auf der Kuppe. Geht alle zurück an den Hang westlich davon.");
            return;
        }
        if (HeldInMay(stage)) TalkOfAttack(stage, clock);
        else TalkOfRetaking(stage, clock);
        if (clock > 24 && IsHere(stage, Cast.Harms)) stage.Say("harms", "Harms", "Hier Harms. Ich bin seit gestern da. Sagt mir, wo ich hin soll.", role: "neu im Zug");
        if (clock > 38 && stage.Note(Helped) == 0 && StillOut(stage) > 0) FromSoltau("patrol", "Sechzig Meter östlich vom Graben liegen drei Verwundete vom Dritten Zug in Granattrichtern. Das ist dicht vor dem Graben des Gegners, unter Feuer kommt da kaum jemand hin.");
        if (stage.Note(Helped) != 0) FromSoltau("patrol_helped", "Die drei Verwundeten sind verbunden und gehen zurück zum Hang. Deckt sie, bis sie hinter der Kuppe sind.");
        if (stage.Note(Saved) > 0 && StillOut(stage) == 0) FromSoltau("patrol_saved", "Die Verwundeten vom Dritten Zug sind hinter der Kuppe in Sicherheit.");
        if (stage.Squads.SelectMany(squad => squad.Members).Any(man => !man.Condition.IsAlive))
            FromSoltau("first_fallen", "Einer von uns ist gefallen. Ich schreibe den Namen auf. Macht weiter.");
        TalkOfTruce(stage, clock);
        TalkOfLast(stage, clock);

        void FromSoltau(string id, string text) => Tell(stage, Soltau, id, text);
        void FromCompany(string id, string text) => Tell(stage, Company, id, text);
    }

    private static void Tell(Stage stage, string speaker, string id, string text) =>
        stage.Say(id, speaker, text, role: speaker switch { Company => Dahlke, Pohl => PohlsRole, _ => Deputy });

    private static void TalkOfAttack(Stage stage, int clock)
    {
        if (clock > 3) Tell(stage, Soltau, "start", "Der Gegner macht sich in seinem Graben bereit. Lasst alle im Graben auf der Kuppe in Deckung gehen und nach Osten schauen.");
        if (clock > ShellsWarned) Tell(stage, Company, "shells", "Gleich fallen Granaten auf die Kuppe. Geht alle durch den Laufgraben zurück an den Hang, bis es aufhört.");
        if (clock > ShellsUntil - 4) Tell(stage, Soltau, "shells_over", "Der Beschuss hört auf. Alle wieder nach vorn in den Graben, der Gegner ist schon auf dem Weg.");
        if (stage.IsInSight("Norden 1")) SayFrom(stage, Foxtrot, "north", "Gegner im Nordosten. Sie kommen am Wald entlang auf den Graben zu.");
        if (stage.IsInSight("Süden 1")) SayFrom(stage, Echo, "south", "Gegner im Südosten. Sie kommen den Hang herauf auf den Graben zu.");
        if (stage.Note(FirstOver) == 0 && stage.Clock > ShellsUntil && InTrench(stage.Enemies) >= MenToRetake)
            SayFrom(stage, Bravo, "broken_in", "Der Gegner ist in unserem Graben. Werft Handgranaten hinein und stürmt, solange es wenige sind.");
    }

    private static void TalkOfRetaking(Stage stage, int clock)
    {
        if (clock > 3) Tell(stage, Soltau, "start_retake", "Der Gegner sitzt oben im Graben, sechzig Meter östlich von uns. Gleich schießen unsere Mörser auf ihn. Bleibt so lange am Hang.");
        if (clock > 14) SayFrom(stage, Alfa, "way_up", "Der Laufgraben führt gerade nach oben, da kommt aber immer nur einer nach dem anderen durch. Schickt einen Trupp außen herum, von Norden oder Süden.");
        if (clock > OwnShellsUntil - 6) Tell(stage, Company, "own_shells_over", "Unsere Mörser hören jetzt auf. Los, nach oben, bevor sie die Köpfe wieder heben.");
        if (stage.Note(RetakenSince) != 0) SayFrom(stage, Alfa, "taken", "Der Graben auf der Kuppe ist frei. Wir sehen nach Osten, da liegt ihr anderer Graben.");
        if (stage.Note(FirstOver) != 0 && stage.Note(OfferedAt) == 0 && !HoldsTrench(stage)) Tell(stage, Company, "not_taken", "Der Gegner ist immer noch im Graben. Sammelt euch am Hang, wir versuchen es gleich noch einmal.");
    }

    private static void TalkOfTruce(Stage stage, int clock)
    {
        if (stage.Note(OfferedAt) is not (var offered and not 0)) return;
        Tell(stage, Pohl, "offer", "Hier spricht Pohl, ich führe die Kompanie gegenüber. Vor den Gräben liegen Verwundete, eure und unsere. Ich biete drei Minuten an, in denen niemand schießt.");
        if (clock > offered + 12 && stage.Note(Answer) == 0) Tell(stage, Company, "offer_company", "Ich habe mitgehört. Er hält so etwas ein, aber er holt in der Zeit auch frische Leute heran. Du bist vor Ort, du entscheidest.");
        if (stage.Note(Answer) == Refused) Tell(stage, Pohl, "refused", "Verstanden. Dann geht es weiter.");
        if (stage.Note(Answer) != Accepted) return;
        Tell(stage, Pohl, "accepted", "Gut. Ab jetzt drei Minuten. Meine Leute bleiben im Graben, eure können hinaus.");
        if (clock > stage.Note(TruceSince) + 8 && stage.Note(TruceOver) == 0 && stage.Note(Helped) == 0 && StillOut(stage) > 0)
            SayFrom(stage, Medics, "medics", "Schickt uns hinaus zu den Verwundeten. Wir brauchen nur ein paar Sekunden bei ihnen, dann können sie gehen.");
        if (clock > stage.Note(TruceSince) + TruceSeconds - 40 && stage.Note(TruceOver) == 0)
            Tell(stage, Soltau, "truce_ends", "Noch vierzig Sekunden, dann ist die Feuerpause vorbei. Holt alle zurück in den Graben.");
        if (stage.Note(TruceOver) == BrokenByPlayer) Tell(stage, Pohl, "truce_broken", "Ihr habt geschossen. Damit ist die Feuerpause zu Ende.");
        if (stage.Note(TruceOver) == EndedInTime) Tell(stage, Pohl, "truce_over", "Die drei Minuten sind um. Danke. Nehmt die Köpfe herunter.");
    }

    private static void TalkOfLast(Stage stage, int clock)
    {
        if (stage.Note(LastSince) is not (var since and not 0) || clock < since + 5) return;
        if (stage.Note(HeldBefore) == 0)
        {
            Tell(stage, Company, "last_chance", "Ihr habt noch sieben Minuten, um den Graben auf der Kuppe zu nehmen. Danach ist es zu hell. Nehmt alles, was ihr habt.");
            return;
        }
        Tell(stage, Company, "last", "Sie greifen noch einmal an, zuerst mit Mörsern. Geht kurz an den Hang zurück und dann sofort wieder in den Graben.");
        if (clock > since + LastShellsUntil) Tell(stage, Soltau, "last_shells_over", "Es fallen keine Granaten mehr. Alle nach vorn in den Graben.");
        if (stage.IsInSight(Fresh)) SayFrom(stage, Alfa, "fresh", "Von Osten kommt noch eine Gruppe. Das sind die, die er in der Feuerpause geholt hat.");
        if (clock > since + LastShellsUntil + 30 && InTrench(stage.Enemies) >= MenToRetake && InTrench(stage.Squads) == 0)
            Tell(stage, Soltau, "last_broken_in", "Der Gegner hat den Graben auf der Kuppe. Wir müssen ihn zurückholen, mit Handgranaten durch den Laufgraben.");
    }

    private static string Status(Stage stage)
    {
        if (stage.Note(Held) != 0) return "Der Gegner geht zurück";
        if (stage.Note(Lost) != 0) return HoldsTrench(stage) ? "Ihr seid zu wenige für den Graben" : "Der Gegner hat den Graben";
        if (IsOffered(stage)) return $"Antwort auf das Angebot in {Clock(stage.Note(OfferedAt) + SecondsToAnswer - (int)stage.Clock)}";
        if (stage.Note(TruceSince) != 0 && stage.Note(TruceOver) == 0) return $"Feuerpause, noch {Clock(stage.Note(TruceSince) + TruceSeconds - (int)stage.Clock)}";
        if (stage.Note(LastSince) is var since and not 0)
            return IsShelled(stage) && stage.Clock >= since + LastShellsFrom ? "Granaten auf die Kuppe"
                : $"{(HoldsTrench(stage) ? "Der Graben gehört euch" : "Der Gegner hat den Graben")}, noch {Clock(since + LastEnds - (int)stage.Clock)}";
        if (stage.Note(FirstOver) != 0) return "Es wird ruhiger";
        if (!HeldInMay(stage)) return stage.Note(RetakenSince) != 0 ? "Der Graben ist frei" : "Der Gegner hat den Graben";
        if (stage.Clock < ShellsWarned) return "Der Angriff kommt gleich";
        return stage.Clock < ShellsFrom ? $"Granaten auf die Kuppe in {Clock(ShellsFrom - (int)stage.Clock)}" : IsShelled(stage) ? "Granaten auf die Kuppe" : "Erster Angriff";

        static string Clock(int seconds) => $"{Math.Max(0, seconds) / 60}:{Math.Max(0, seconds) % 60:00}";
    }

    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Fit.Any());

    private static MissionEnding End(Stage stage)
    {
        if (!IsAnyoneLeft(stage)) return new MissionEnding(Success.Failed, "Der Graben ist verloren", "Vom Zug ist niemand mehr einsatzfähig.", null, []);
        var isHeld = stage.Note(Held) != 0;
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        var after = stage.Platoon!.After(men, man => isHeld || HoldsTrench(stage) || man.Position.X < BehindTop, "Höhe 214, 17. Juli");
        var hasKeptTruce = stage.Note(TruceOver) == EndedInTime;
        var text = (isHeld ? "Der Graben auf der Kuppe gehört euch." : "Der Graben auf der Kuppe gehört dem Gegner. Ihr liegt wieder am Hang dahinter.")
            + stage.Note(Saved) switch
            {
                0 => " Die Verwundeten vom Dritten Zug sind nicht zurückgekommen.",
                PatrolMen => " Alle drei Verwundeten vom Dritten Zug leben.",
                var saved => $" Von den drei Verwundeten des Dritten Zugs {(saved == 1 ? "lebt einer" : "leben zwei")}.",
            };
        var seed = (uint)(509 + men.Sum(man => man.Id * (int)man.Condition.Wound) + stage.Note(Saved));
        return new MissionEnding(isHeld ? Success.Full : Success.Partial, "Höhe 214, 17. Juli, abends", text,
            after.Replenish(seed) with { HoldsHill = isHeld, HillWorks = [], KeptTruce = hasKeptTruce }, Scene(stage, men, after));
    }

    private static List<SceneLine> Scene(Stage stage, List<Soldier> men, Platoon after)
    {
        var roll = Roll(men, after);
        var scene = new List<SceneLine> { new(Soltau, StrengthOf(roll)) };
        if (IsBack(Cast.Harms))
        {
            scene.Add(new("Harms", "Darf ich was fragen? Wo schläft man hier?"));
            scene.Add(new(Soltau, "Im Sitzen. Such dir jemanden zum Anlehnen."));
        }
        if (stage.Note(TruceOver) == EndedInTime && IsBack(Cast.Kolb))
        {
            scene.Add(new("Kolb", "Drüben stand einer mit demselben Koffer wie ich. Er hat mir zwei Verbände gegeben."));
            scene.Add(new(Soltau, "Und du ihm?"));
            scene.Add(new("Kolb", "Zigaretten. Verbände hatte ich ja keine."));
        }
        else if (IsBack(Cast.Wiebe))
        {
            scene.Add(new("Wiebe", "Um die Zeit würde ich jetzt die Gerste einfahren."));
            scene.Add(new(Soltau, "Trink was. Es sind noch immer dreißig Grad."));
        }
        return scene;

        bool IsBack(string name) => roll.Any(member => member.Name == name && member.Fate == Fate.Serving);
    }
}
