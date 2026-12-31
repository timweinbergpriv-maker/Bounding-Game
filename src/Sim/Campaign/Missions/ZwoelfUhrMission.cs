using System.Numerics;
using static Bounding.Sim.Fighting;
using static Bounding.Sim.Telling;

namespace Bounding.Sim;

/// <summary>
/// The last morning. At noon the arms rest, and the front becomes the border. Before that the platoon is to take one more
/// hill. The player attacks, pretends to, or says no. Nobody judges it afterwards: all that counts is who is still there.
/// </summary>
internal static class ZwoelfUhrMission
{
    private const int Player = 0;
    private const int Enemy = 1;
    private const float East = 0;
    private const float West = MathF.PI;

    private const string Alfa = "Alfa";
    private const string Bravo = "Bravo";
    private const string Echo = "Echo";
    private const string Foxtrot = "Foxtrot";

    private static readonly (string Name, SquadType Type, Vector2 Place)[] Own =
    [
        (Alfa, SquadType.Rifle, new(111, 200)),
        (Bravo, SquadType.Rifle, new(111, 230)),
        ("Charlie", SquadType.MachineGun, new(111, 214)),
        ("Delta", SquadType.Medic, new(88, 206)),
        (Echo, SquadType.Rifle, new(111, 246)),
        (Foxtrot, SquadType.Rifle, new(111, 184)),
        ("Golf", SquadType.Engineer, new(100, 218)),
    ];

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Pohl = "Pohl";
    private const string PohlsRole = "Offizier der Torländer";
    private const string Sievers = "Sievers";
    private const string SieversRole = "Führer eines Trupps vom Dritten Zug";

    /// <summary>The clock on the wall when the mission begins, in minutes.</summary>
    private const int Begin = 11 * 60 + 38;
    private const int Noon = 22 * 60;
    private const int SecondsAfterwards = 25;

    private static readonly (string Name, SquadType Type, int Men, Vector2 Place)[] Garrison =
    [
        ("Höhe Nord", SquadType.Rifle, 5, new(ZwoelfUhrGround.EnemyTrenchX, 198)),
        ("Höhe Süd", SquadType.Rifle, 5, new(ZwoelfUhrGround.EnemyTrenchX, 230)),
        ("Höhe MG", SquadType.MachineGun, 3, new(ZwoelfUhrGround.EnemyTrenchX, 214)),
        (HillReserve, SquadType.Rifle, 4, new(318, 216)),
    ];

    private const string HillReserve = "Höhe Reserve";

    /// <summary>So many more are up there if Kaltenried behind the front stayed with him.</summary>
    private const int MoreFromVillage = 3;

    private const string Pilots = "Drohnenteam";
    private const int DronesFrom = 60;
    private const int SecondsPerWatch = 100;
    private const int SecondsPerStrike = 40;
    private const int SecondsFresh = 8;
    private static readonly Vector2[] Watched = [new(ZwoelfUhrGround.WallX, 214), new(112, 214), new(ZwoelfUhrGround.WallX, 130)];

    /// <summary>What the player has chosen, by a button or by what his men do.</summary>
    private const string Choice = "Entscheidung";
    private const int Open = 0;
    private const int Attacks = 1;
    private const int Pretends = 2;
    private const int Refuses = 3;
    private const string ChoiceSince = "Entschieden seit";
    private const string IsCaught = "Aufgeflogen";
    private const string IsSilent = "Nicht geantwortet";

    private const int AskedAt = 240;
    private const int AnswerUntil = 420;

    /// <summary>Whoever is beyond the wall by so much is on his way to the hill.</summary>
    private const float BeyondWall = ZwoelfUhrGround.WallX + 24;
    private const int MenToAttack = 4;
    private const int SecondsToGoBack = 120;

    /// <summary>The brigade looks from above whether somebody is at the wall.</summary>
    private const int FirstLook = 180;
    private const int SecondsBetweenLooks = 240;
    private const int LookWarned = 120;
    private const int MenToBeSeen = 8;
    private const float SeenFrom = ZwoelfUhrGround.WallX - 26;
    private const string Looks = "Nachgesehen";

    /// <summary>His mortars see whoever is out on the fields, but nobody in the wood.</summary>
    private const float InOpen = 165;
    private const float SouthOfWood = 150;

    /// <summary>So close to his own trench he does not fire, as long as it is his.</summary>
    private const float SafeForHim = 62;
    private const int BombRound = 110;
    private const int BombSeconds = 36;
    private const int SecondsBetweenBombs = 9;

    /// <summary>For so long after the own guns his mortars have nobody who sees where they fire.</summary>
    private const int Blinded = 90;

    /// <summary>Once the hill is lost he sees less, and fires only half as often.</summary>
    private const int SecondsBetweenBombsOnHill = 18;

    private const string FireLeft = "Feuer übrig";
    private const string FireSince = "Feuer seit";
    private const int FireDelay = 15;
    private const int FireSeconds = 50;
    private const int SecondsBetweenShells = 2;
    private const int SmokeShells = 6;
    private const float SmokeGap = 11;
    private const float FireScatter = 8;
    private const float SafeFromShells = 36;
    private const int Calls = 2;

    /// <summary>One more if there is somebody in the village behind it who sees where the shells come down.</summary>
    private const int CallsFromVillage = 3;

    private const string TakenSince = "Höhe besetzt seit";
    private const string Taken = "Höhe genommen seit";
    private const int MenToTake = 5;
    private const int LeftBehind = 1;
    private const int SecondsToTake = 10;

    /// <summary>Counts from the moment the hill is taken.</summary>
    private static readonly Assault[] Counter =
    [
        new("Gegenstoß 1", SquadType.Rifle, 6, 80, new(414, 210), [new(366, 208), ZwoelfUhrGround.Top]),
        new("Gegenstoß 2", SquadType.Rifle, 6, 95, new(414, 262), [new(362, 252), new(326, 240), ZwoelfUhrGround.Top]),
        new("Gegenstoß 3", SquadType.Rifle, 6, 300, new(414, 170), [new(366, 174), new(330, 188), ZwoelfUhrGround.Top]),
    ];

    /// <summary>He has got the same order. Counts from the moment his attack begins.</summary>
    private static readonly Assault[] HisAttack =
    [
        new("Angriff Nord 1", SquadType.Rifle, 7, 0, new(300, 120), [new(214, 104), new(160, 122), new(126, 166), ZwoelfUhrGround.Farm]),
        new("Angriff Mitte", SquadType.Rifle, 7, 10, new(330, 226), [new(238, 222), new(190, 220), new(140, 216), ZwoelfUhrGround.Farm]),
        new("Angriff MG", SquadType.MachineGun, 3, 0, new(330, 206), [new(202, 200)]),
        new("Angriff Süd", SquadType.Rifle, 7, 170, new(330, 300), [new(240, 288), new(180, 282), new(134, 262), ZwoelfUhrGround.Farm]),
        new("Angriff Nord 2", SquadType.Rifle, 7, 190, new(300, 110), [new(214, 104), new(160, 122), new(126, 166), ZwoelfUhrGround.Farm]),
    ];

    private const string HisAttackAt = "Sein Angriff";
    private const int HisAttackFrom = 660;

    /// <summary>Before that his mortars fire at the trench for a minute. The player has a little time to get his men out of it.</summary>
    private const int HisAttackWarned = 100;
    private const int TrenchShelledFrom = 65;
    private const int TrenchShelledUntil = 5;
    private const int SecondsBetweenBombsAtTrench = 2;
    private const int LatestAttack = Noon - 240;

    private const string TruceSince = "Stillhalten seit";
    private const string TruceBroken = "Stillhalten gebrochen";
    private const int PohlCallsAfter = 30;

    /// <summary>So long he gives those who are still in front of the trench to come back.</summary>
    private const int WaitsForPohl = 90;
    private const int SecondsUntilQuiet = 20;
    private const float NoFurther = 150;

    private static readonly string[] Neighbours = ["Dritter Zug 1", "Dritter Zug 2"];
    private const int NeighbourMen = 6;

    private const string Ended = "Zwölf Uhr";

    public static Scenario Create() => new("mission_zwoelf_uhr_maerz", "Zwölf Uhr, März", "Die letzten zweiundzwanzig Minuten vor dem Waffenstillstand.", ZwoelfUhrGround.Create, Deploy,
    [
        new Step("order", "Ihr sollt bis zwölf Uhr Höhe 231 nehmen, sie liegt 200 Meter östlich von eurem Graben. Du entscheidest, was ihr tut. "
                + "Greift die Höhe an, meldet einen Angriff und geht nur bis zur Feldmauer vor, oder meldet, dass ihr nicht angreift.",
            StayAble(), TakeHill())
        {
            Marks = Places,
            Ends = HasTurned(Open),
            Next = NextStep,
        },
        new Step("attack", "Ihr greift an. Lasst zuerst die Artillerie schießen und geht dann in ihrem Rauch auf die Höhe. Am besten gedeckt ist der Weg durch den Wald im Norden. "
                + "Seid ihr oben, haltet die Höhe bis zwölf Uhr.",
            StayAble(), TakeHill())
        {
            Marks = Places,
            Ends = HasTurned(Attacks),
            Next = NextStep,
        },
        new Step("pretend", $"Die Brigade glaubt, dass ihr angreift. Alle vier Minuten sieht sie mit einer Drohne nach. Dann müssen mindestens {MenToBeSeen} von euch an der Feldmauer sein, auf halbem Weg zur Höhe. "
                + "Dazwischen könnt ihr zurück in den Graben.",
            StayAble())
        {
            Marks = Places,
            Ends = HasTurned(Pretends),
            Next = NextStep,
        },
        new Step("stay", "Ihr greift nicht an. Der Gegner kann trotzdem noch kommen, denn auch für ihn wird die Front um zwölf zur Grenze. Bleibt im Graben und in den Häusern und haltet eure Stellung.",
            StayAble(), KeepLine())
        {
            Marks = Places,
            Ends = HasTurned(Refuses),
            Next = NextStep,
        },
        new Step("still", "Pohl und seine Leute bleiben liegen, solange ihr es auch tut. Bleibt im Graben, schießt nicht und geht nicht nach vorn.",
            StayAble(), KeepLine())
        {
            Marks = Places,
            Ends = stage => stage.Note(Ended) != 0 || !IsStill(stage),
            Next = NextStep,
        },
        new Step("after", "Es ist zwölf Uhr. Die Waffen ruhen.", new Goal("Zählen, wer da ist", _ => false))
        {
            Ends = stage => stage.Clock > stage.Note(Ended) + SecondsAfterwards,
        },
    ])
    {
        Meanwhile = Update,
        IsLost = stage => !IsAnyoneLeft(stage),
        Mission = new Mission("9. März, 11:38 Uhr. Tauwetter und Dunst über den Feldern.", Dahlke,
            [
                "Um zwölf Uhr gilt der Waffenstillstand. Wo die Front dann liegt, verläuft die neue Grenze.",
                "Um zehn kam deshalb noch ein Befehl von der Brigade: Ihr sollt vorher Höhe 231 nehmen, östlich von eurem Graben. Oben sitzen etwa zwanzig Leute mit einem MG.",
                "Ich habe gefragt, ob das sein muss. Die Antwort war ja. Ich gebe den Befehl weiter, aber ich bin nicht bei euch vorne.",
                "Wenn ihr angreift, schießt die Artillerie für euch. Wenn ihr nur bis zur Feldmauer geht, melde ich einen Angriff. Wenn ihr gar nicht geht, melde ich das auch.",
                "Sieh zu, dass um zwölf noch möglichst viele von euch stehen.",
            ],
            [
                new MapNote("Zweiter Zug", new(92, 238), MapNoteKind.Own),
                new MapNote("Feldmauer", new(ZwoelfUhrGround.WallX, 256)),
                new MapNote("Weg durch den Wald", new(150, 74), Way: [new(116, 150), new(150, 100), new(226, 102), new(282, 146), new(298, 186)]),
                new MapNote("Höhe 231", ZwoelfUhrGround.Top, MapNoteKind.Enemy),
            ], Squads: 7, End)
        {
            Situation = SituationOf,
            Status = Status,
            Actions =
            [
                new MissionAction("Artillerie auf die Höhe", "Beschießt fast eine Minute lang den Graben auf Höhe 231 und legt zum Schluss Rauch davor.", CanCallFire, CallFire)
                {
                    Doubt = stage => IsAnyoneNearTop(stage) ? "Eure eigenen Leute sind zu nah an der Höhe. Dort fallen dann nur wenige Granaten." : null,
                },
                new MissionAction("Angriff nur melden", $"Dahlke meldet der Brigade einen Angriff. Ihr geht aber nur bis zur Feldmauer. Wenn die Brigade nachsieht, müssen dort {MenToBeSeen} von euch sein.",
                    stage => stage.Note(Ended) == 0 && stage.Note(Choice) == Open, stage => Choose(stage, Pretends)),
                new MissionAction("Melden, dass ihr nicht angreift", "Dahlke meldet der Brigade, dass ihr den Befehl nicht ausführt. Ihr bleibt im Graben oder geht dorthin zurück.",
                    stage => stage.Note(Ended) == 0 && stage.Note(Choice) != Refuses, stage => Choose(stage, Refuses))
                {
                    Doubt = stage => stage.Note(Taken) != 0 ? "Ihr habt die Höhe schon. Der Gegner bekommt sie dann zurück." : null,
                },
                new MissionAction("Bis zwölf Uhr liegen bleiben", "Überspringt die Zeit bis zum Waffenstillstand. Es schießt niemand mehr.",
                    stage => stage.Note(Ended) == 0 && IsStill(stage) && stage.Clock > stage.Note(TruceSince) + 2 * SecondsUntilQuiet, stage => Finish(stage, (int)stage.Clock)),
            ],
        },
    };

    private static Goal StayAble() => new("Um zwölf Uhr mindestens die Hälfte des Zugs einsatzfähig haben", stage => stage.Note(Ended) != 0 && IsAble(stage)) { IsFailed = stage => stage.Note(Ended) != 0 && !IsAble(stage) };
    private static Goal TakeHill() => new("Höhe 231 um zwölf Uhr besetzt halten", stage => stage.Note(Ended) != 0 && HoldsHill(stage)) { IsOptional = true, IsFailed = stage => stage.Note(Ended) != 0 && !HoldsHill(stage) };
    private static Goal KeepLine() => new("Den eigenen Graben halten", stage => stage.Note(Ended) != 0 && !IsLineLost(stage)) { IsOptional = true, IsFailed = stage => stage.Note(Ended) != 0 && IsLineLost(stage) };

    private static Func<Stage, bool> HasTurned(int from) => stage => stage.Note(Ended) != 0 || stage.Note(Choice) != from || IsStill(stage);

    private static string NextStep(Stage stage) => stage.Note(Ended) != 0 ? "after" : IsStill(stage) ? "still" : stage.Note(Choice) switch
    {
        Attacks => "attack",
        Pretends => "pretend",
        Refuses => "stay",
        _ => "order",
    };

    private static Situation SituationOf(Platoon platoon)
    {
        var briefing = new List<string>();
        if (!platoon.SilencedDrones) briefing.Add("Das Drohnenteam vom anderen Ufer ist noch da. Es fliegt heute hier. Bleibt nicht lange im Freien.");
        if (platoon.ScoutsHome > 0) briefing.Add("Links von euch liegt Sievers mit zwei Trupps vom Dritten Zug. Sie greifen nicht an, aber sie helfen euch, wenn der Gegner kommt.");
        return new Situation(briefing, platoon.ScoutsHome > 0 ? [new MapNote("Dritter Zug", new(108, 146), MapNoteKind.Own)] : []);
    }

    private static void Deploy(Stage stage)
    {
        var platoon = stage.Platoon!;
        for (var z = ZwoelfUhrGround.TrenchFrom; z <= ZwoelfUhrGround.TrenchTo; z++) stage.Raise(Player, WorkKind.Trench, new Vector2(ZwoelfUhrGround.TrenchX, z));
        for (var z = ZwoelfUhrGround.EnemyTrenchFrom; z <= ZwoelfUhrGround.EnemyTrenchTo; z++) stage.Raise(Enemy, WorkKind.Trench, new Vector2(ZwoelfUhrGround.EnemyTrenchX, z));
        for (var i = 0; i < Own.Length; i++)
        {
            var men = platoon.Recruits(i);
            if (men.Count == 0) continue;
            stage.Add(Own[i].Name, Player, Own[i].Type, Own[i].Place, East, men);
            stage.GiveSmoke(Own[i].Name, Math.Max(platoon.Supplies.Smoke, 2));
        }
        foreach (var (name, type, men, place) in Garrison)
        {
            stage.Add(name, Enemy, type, place, West, Somebody(men + (name == HillReserve && platoon.VillageTaken < 2 ? MoreFromVillage : 0)));
            stage.Order(name, new Order(place, West, Freedom: Freedom.Tight));
        }
        if (!platoon.SilencedDrones)
        {
            stage.Add(Pilots, Enemy, SquadType.Drone, new(366, 214), West, Somebody(3));
            stage.Order(Pilots, new Order(new(366, 214), West, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        }
        if (platoon.ScoutsHome > 0)
            for (var i = 0; i < Neighbours.Length; i++)
            {
                var place = new Vector2(112, 138 + i * 18);
                stage.AddAllies(Neighbours[i], $"Dritter Zug, {i + 1}. Trupp", SquadType.Rifle, place, East, i == 0 ? [new Recruit(Sievers, Experience.Seasoned), .. Somebody(NeighbourMen - 1)] : Somebody(NeighbourMen));
                stage.Order(Neighbours[i], new Order(place, East, Freedom: Freedom.Tight));
            }
        stage.PutDownAmmunition(Player, new Vector2(100, 206), 200);
        stage.Note(FireLeft, platoon.VillageTaken >= 2 ? CallsFromVillage : Calls);
    }

    private static void Choose(Stage stage, int choice)
    {
        stage.Note(Choice, choice);
        stage.Note(ChoiceSince, (int)stage.Clock);
    }

    private static bool IsStill(Stage stage) => stage.Note(TruceSince) != 0 && stage.Note(TruceBroken) == 0;
    private static bool HoldsHill(Stage stage) => MenAt(stage.Squads, ZwoelfUhrGround.Top, ZwoelfUhrGround.TopReach) is var own and > 0 && own > MenAt(stage.Enemies, ZwoelfUhrGround.Top, ZwoelfUhrGround.TopReach);
    private static bool IsLineLost(Stage stage) => MenAt(stage.Enemies, ZwoelfUhrGround.Farm, ZwoelfUhrGround.FarmReach) is var his and > 0 && his > MenAt(stage.Squads, ZwoelfUhrGround.Farm, ZwoelfUhrGround.FarmReach);
    private static bool IsAble(Stage stage) => FitMen(stage) * 2 >= stage.Squads.Sum(squad => squad.Members.Count);
    private static int MenAtWall(Stage stage) => stage.Squads.SelectMany(squad => squad.Fit).Count(man => man.Position.X > SeenFrom);

    private static void Update(Stage stage)
    {
        var second = (int)stage.Clock;
        if (stage.Note("Sekunde") == second) return;
        stage.Note("Sekunde", second);
        if (stage.Note(Ended) == 0)
        {
            Decide(stage, second);
            if (stage.Note(Choice) == Pretends) Look(stage, second);
            Fire(stage, second);
            Take(stage, second);
            KeepStill(stage, second);
            LeadEnemy(stage, second);
            if (second >= Noon) Finish(stage, second);
        }
        Talk(stage, second);
    }

    private static void Finish(Stage stage, int second)
    {
        stage.Note(Ended, second);
        foreach (var squad in stage.Squads.Concat(stage.Enemies).Concat(stage.Allies.Keys.Select(id => stage[Neighbours.First(name => stage[name].Id == id)])).ToList()) stage.SetFireRule(squad, FireRule.Hold);
        // Nobody goes on towards the other side.
        foreach (var squad in stage.Enemies.Where(squad => squad.Fit.Any()).ToList()) stage.Send(squad, new Order(squad.Centre, West, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
    }

    private static void Decide(Stage stage, int second)
    {
        var choice = stage.Note(Choice);
        if (choice == Open && second >= AnswerUntil)
        {
            stage.Note(IsSilent, 1);
            Choose(stage, Refuses);
        }
        if (choice == Attacks || choice == Refuses && second < stage.Note(ChoiceSince) + SecondsToGoBack) return;
        if (!IsStill(stage) && stage.Squads.SelectMany(squad => squad.Fit).Count(man => man.Position.X > BeyondWall) >= MenToAttack) Choose(stage, Attacks);
    }

    private static int NextLook(Stage stage) => stage.Note(ChoiceSince) + FirstLook + stage.Note(Looks) * SecondsBetweenLooks;

    private static void Look(Stage stage, int second)
    {
        if (second < NextLook(stage)) return;
        stage.Note(Looks, stage.Note(Looks) + 1);
        if (MenAtWall(stage) >= MenToBeSeen) return;
        stage.Note(IsCaught, 1);
        Choose(stage, Refuses);
    }

    private static void Take(Stage stage, int second)
    {
        if (stage.Note(Taken) != 0) return;
        if (MenAt(stage.Squads, ZwoelfUhrGround.Top, ZwoelfUhrGround.TopReach) < MenToTake || MenAt(stage.Enemies, ZwoelfUhrGround.Top, ZwoelfUhrGround.TopReach) > LeftBehind)
        {
            stage.Note(TakenSince, 0);
            return;
        }
        if (stage.Note(TakenSince) == 0) stage.Note(TakenSince, second);
        if (second < stage.Note(TakenSince) + SecondsToTake) return;
        stage.Note(Taken, second);
        foreach (var man in stage.Enemies.SelectMany(squad => squad.Fit).Where(man => Vector2.Distance(man.Position, ZwoelfUhrGround.Top) < ZwoelfUhrGround.TopReach).ToList()) stage.GiveUp(man, Player);
    }

    /// <summary>
    /// Whoever let the arms rest with Pohl on Höhe 214 and kept to it is believed by him now. Nobody shoots any more as
    /// long as the player's men stay where they are.
    /// </summary>
    private static void KeepStill(Stage stage, int second)
    {
        if (stage.Note(TruceSince) == 0)
        {
            var isOffered = stage.Platoon!.KeptTruce && stage.Note(Choice) == Refuses && second >= stage.Note(ChoiceSince) + PohlCallsAfter
                && stage.Note(HisAttackAt) == 0 && stage.Note(Taken) == 0 && stage.Squads.SelectMany(squad => squad.Fit).All(man => man.Position.X < NoFurther);
            if (!isOffered) return;
            stage.Note(TruceSince, second);
            SetRules(FireRule.Hold);
            return;
        }
        if (stage.Note(TruceBroken) != 0 || second < stage.Note(TruceSince) + SecondsUntilQuiet) return;
        // Only the player can have begun: the enemy keeps to it.
        if (!stage.Enemies.Any(squad => squad.Fit.Any() && squad.IsUnderFire(2)) && !stage.Squads.SelectMany(squad => squad.Fit).Any(man => man.Position.X > NoFurther)) return;
        stage.Note(TruceBroken, second);
        SetRules(FireRule.Free);

        void SetRules(FireRule rule)
        {
            foreach (var squad in stage.Squads.Concat(stage.Enemies).Concat(Neighbours.Where(stage.Has).Select(name => stage[name])).ToList())
                if (squad.Type != SquadType.Drone) stage.SetFireRule(squad, rule);
        }
    }

    private static void LeadEnemy(Stage stage, int second)
    {
        if (IsStill(stage)) return;
        LeadDrones(stage, second);
        if (stage.Note(Taken) is var taken and not 0)
            foreach (var enemy in Counter) (enemy with { At = enemy.At + taken }).Update(stage);
        // While he is attacked himself he stays where he is.
        if (stage.Note(HisAttackAt) == 0 && stage.Note(Choice) == Refuses && stage.Note(Taken) == 0 && second > stage.Note(ChoiceSince) + (stage.Platoon!.KeptTruce ? WaitsForPohl : PohlCallsAfter))
            stage.Note(HisAttackAt, Math.Max(HisAttackFrom, second + HisAttackWarned));
        if (stage.Note(HisAttackAt) is var at and not 0 && at < LatestAttack)
        {
            foreach (var enemy in HisAttack) (enemy with { At = enemy.At + at }).Update(stage);
            if (second >= at - TrenchShelledFrom && second < at - TrenchShelledUntil && second % SecondsBetweenBombsAtTrench == 0)
                Mortars(stage, second, _ => false, new Vector2(ZwoelfUhrGround.TrenchX, ZwoelfUhrGround.Farm.Y), byMap: true);
        }
        if (stage.Note(FireSince) is var fire and not 0 && second < fire + FireDelay + FireSeconds + Blinded) return;
        if (second % BombRound < BombSeconds && second % (stage.Note(Taken) != 0 ? SecondsBetweenBombsOnHill : SecondsBetweenBombs) == 0 && stage.Squads.SelectMany(squad => squad.Fit).Count(man => IsTarget(man.Position)) >= MenToAttack)
            Mortars(stage, second, IsTarget, default, byMap: false);

        bool IsTarget(Vector2 place) => IsInOpen(place) && (stage.Note(Taken) != 0 || Vector2.Distance(place, ZwoelfUhrGround.Top) > SafeForHim);
    }

    private static bool IsInOpen(Vector2 place) => place is { X: > InOpen, Y: > SouthOfWood };

    private static void LeadDrones(Stage stage, int second)
    {
        if (!stage.Has(Pilots) || !stage[Pilots].Fit.Any() || second < DronesFrom) return;
        if ((second - DronesFrom) % SecondsPerWatch == 0) stage.Do(Pilots, Deed.Scout, Watched[(second - DronesFrom) / SecondsPerWatch % Watched.Length]);
        if (second % SecondsPerStrike == 0 && stage.KnownTo(Pilots, SecondsFresh).Cast<Vector2?>().FirstOrDefault() is { } target) stage.Do(Pilots, Deed.DroneStrike, target);
    }

    private static bool IsFiring(Stage stage) => stage.Note(FireSince) != 0 && stage.Clock < stage.Note(FireSince) + FireDelay + FireSeconds;

    private static bool CanCallFire(Stage stage) =>
        stage.Note(Ended) == 0 && stage.Note(Choice) is Open or Attacks && stage.Note(Taken) == 0 && stage.Note(FireLeft) > 0 && !IsFiring(stage);

    private static void CallFire(Stage stage)
    {
        stage.Note(FireLeft, stage.Note(FireLeft) - 1);
        stage.Note(FireSince, Math.Max(1, (int)stage.Clock));
    }

    private static bool IsAnyoneNearTop(Stage stage) => stage.Squads.SelectMany(squad => squad.Fit).Any(man => Vector2.Distance(man.Position, new(ZwoelfUhrGround.EnemyTrenchX, ZwoelfUhrGround.Top.Y)) < SafeFromShells + 14);

    private static void Fire(Stage stage, int second)
    {
        if (!IsFiring(stage) || second < stage.Note(FireSince) + FireDelay) return;
        var left = stage.Note(FireSince) + FireDelay + FireSeconds - second;
        var middle = (ZwoelfUhrGround.EnemyTrenchFrom + ZwoelfUhrGround.EnemyTrenchTo) / 2f;
        if (left <= SmokeShells) stage.Smoke(new Vector2(ZwoelfUhrGround.EnemyTrenchX - 24, middle + (left - (SmokeShells + 1) / 2f) * SmokeGap));
        if (second % SecondsBetweenShells != 0) return;
        var random = new RandomStream((uint)(second * 29 + 7), Player);
        var along = ZwoelfUhrGround.EnemyTrenchFrom + random.Next() * (ZwoelfUhrGround.EnemyTrenchTo - ZwoelfUhrGround.EnemyTrenchFrom);
        var place = new Vector2(ZwoelfUhrGround.EnemyTrenchX, along) + Formations.Direction(random.Next() * MathF.Tau) * FireScatter * MathF.Sqrt(random.Next());
        if (stage.Squads.SelectMany(squad => squad.Members).Where(man => man.Condition.IsAlive).All(man => Vector2.Distance(man.Position, place) > SafeFromShells)) stage.ShellHeavily(Player, place);
    }

    private static IEnumerable<Mark> Places(Stage stage)
    {
        var choice = stage.Note(Choice);
        if (choice is Open or Attacks) yield return new Mark(ZwoelfUhrGround.Top, ZwoelfUhrGround.TopReach, "Höhe 231");
        if (choice is Open or Pretends) yield return new Mark(new(ZwoelfUhrGround.WallX - 4, 214), 22, "Feldmauer");
        if (choice == Refuses) yield return new Mark(new(ZwoelfUhrGround.TrenchX, 214), 34, "Euer Graben");
    }

    private static void Talk(Stage stage, int second)
    {
        if (stage.Note(Ended) is var ended and not 0)
        {
            FromCompany("noon", "Es ist zwölf Uhr. Feuer einstellen. Alle bleiben, wo sie sind.");
            if (second > ended + 9) FromSoltau("count", "Hier schießt keiner mehr. Ich gehe herum und schreibe auf, wer da ist.");
            return;
        }
        var choice = stage.Note(Choice);
        var since = stage.Note(ChoiceSince);
        if (second > 3) FromSoltau("start", "Noch zweiundzwanzig Minuten bis zwölf Uhr. Die Höhe liegt östlich von uns, 200 Meter über das freie Feld. Alle warten auf dich.");
        if (second > 20 && stage.Has(Bravo) && stage[Bravo].Leader?.Name == Cast.Ahlers) SayFrom(stage, Bravo, "ahlers", "Hier Ahlers. Ich frage nur einmal: Müssen wir da hoch? Um zwölf ist es vorbei.");
        if (stage.Has(Neighbours[0]) && second > 34 && stage[Neighbours[0]].Fit.Any())
            stage.Say("sievers", Sievers, "Hier Sievers. Ihr habt uns im Januar über das Eis geholt. Wir liegen links von euch und bleiben, bis es vorbei ist.", stage[Neighbours[0]], SieversRole);
        if (choice == Open && second > AskedAt) FromCompany("asked", "Die Brigade fragt, ob ihr schon vorgeht. In drei Minuten muss ich antworten. Sag mir, was ich melden soll.");
        if (choice == Attacks) FromCompany("attack", "Verstanden, ihr greift an. Die Artillerie schießt, sobald du sie anforderst.");
        if (choice == Pretends)
        {
            FromCompany("pretend", "Verstanden. Ich melde, dass ihr angreift. Die Brigade sieht nach, also müssen acht von euch an der Feldmauer sein, wenn ihre Drohne kommt.");
            var look = stage.Note(Looks);
            if (second > NextLook(stage) - LookWarned && NextLook(stage) < Noon) FromCompany($"look_{look}", "In zwei Minuten sieht die Brigade mit ihrer Drohne nach. Bringt acht Leute an die Feldmauer.");
            if (look > 0) FromCompany($"seen_{look}", "Sie haben euch an der Feldmauer gesehen und sind zufrieden. Ihr könnt wieder in Deckung gehen.");
        }
        if (choice == Refuses)
        {
            if (stage.Note(IsCaught) != 0) FromCompany("caught", "Die Brigade hat gesehen, dass niemand an der Feldmauer ist. Ich habe gesagt, dass ihr nicht angreift. Bleibt im Graben.");
            else if (stage.Note(IsSilent) != 0) FromCompany("silent", "Ich habe nichts von dir gehört. Ich melde, dass ihr nicht angreift. Bleibt im Graben.");
            else FromCompany("refused", "Verstanden. Ich melde, dass ihr nicht angreift. Dafür stehe ich gerade, nicht du. Bleibt im Graben.");
        }
        if (stage.Note(TruceSince) is var still and not 0)
        {
            stage.Say("pohl", Pohl, "Hier spricht Pohl. Wir sollen bis zwölf euren Graben nehmen. Ihr habt im Juli Wort gehalten. Bleibt liegen, dann bleiben wir es auch.", role: PohlsRole);
            if (second > still + 10) FromSoltau("still", "Ich habe allen gesagt, dass keiner mehr schießt. Bleibt im Graben, dann ist es für uns vorbei.");
            if (stage.Note(TruceBroken) != 0) stage.Say("pohl_broken", Pohl, "Ihr seid nicht liegen geblieben. Dann kann ich meine Leute auch nicht mehr halten.", role: PohlsRole);
        }
        else if (choice == Refuses && stage.Note(HisAttackAt) != 0 && second > since + PohlCallsAfter)
            FromSoltau("his_order", "Drüben auf der Höhe rufen sie Befehle. Ich glaube, sie sollen unseren Graben nehmen. Alle in Deckung und nach Osten schauen.");
        if (!IsStill(stage) && stage.Note(HisAttackAt) is var at and not 0 && at < LatestAttack && second > at - HisAttackWarned + 2)
        {
            FromSoltau("trench_shelled", "Gleich schießen ihre Mörser auf unseren Graben, eine Minute lang. Geht so lange zurück in die Häuser hinter dem Graben.");
            if (second >= at - TrenchShelledUntil) FromSoltau("trench_back", "Die Mörser hören auf, jetzt kommen ihre Leute. Alle wieder nach vorn in den Graben.");
        }
        if (stage.Note(FireSince) is var fire and not 0)
        {
            FromCompany($"fire_{stage.Note(FireLeft)}", "Die Artillerie schießt gleich auf die Höhe. Bleibt so lange weg von dort.");
            if (second >= fire + FireDelay + FireSeconds) FromSoltau($"fire_over_{stage.Note(FireLeft)}", "Die Artillerie hört auf, vor der Höhe liegt Rauch. Wenn ihr hochwollt, dann jetzt.");
        }
        if (stage.Has("Angriff Nord 1"))
        {
            if (stage.IsInSight("Angriff Mitte")) SayFrom(stage, Alfa, "his_middle", "Gegner von Osten, sie kommen über das Feld auf unseren Graben zu.");
            if (stage.IsInSight("Angriff Nord 1")) SayFrom(stage, Foxtrot, "his_north", "Gegner im Wald nördlich von uns. Sie wollen von links in den Graben.");
            if (stage.Has("Angriff Süd") && stage.IsInSight("Angriff Süd")) SayFrom(stage, Echo, "his_south", "Gegner am Feldweg im Süden. Sie kommen von rechts.");
        }
        if (stage.Note(Taken) is var taken and not 0)
        {
            FromCompany("taken", "Die Höhe gehört euch. Haltet sie bis zwölf Uhr.");
            if (stage.Has(Counter[0].Name)) FromSoltau("counter", "Der Gegner kommt von Osten den Hang herauf. Er will die Höhe zurück.");
        }
        if (second > Noon - 300) FromSoltau("five", "Noch fünf Minuten.");
        if (second > Noon - 60) FromSoltau("one", "Noch eine Minute. Bleibt unten.");
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        if (men.Any(man => !man.Condition.IsAlive)) FromSoltau("first_fallen", "Einer von uns ist gefallen. Ich schreibe den Namen auf. Macht weiter.");
        if (FitMen(stage) * 3 <= men.Count * 2) FromSoltau("third", "Ein Drittel von uns ist ausgefallen. Geht in Deckung, um zwölf soll noch mindestens die Hälfte stehen.");

        void FromSoltau(string id, string text) => stage.Say(id, Soltau, text, role: Deputy);
        void FromCompany(string id, string text) => stage.Say(id, Company, text, role: Dahlke);
    }

    private static string Status(Stage stage)
    {
        if (stage.Note(Ended) != 0) return "12:00 Uhr";
        var minute = Begin + (int)stage.Clock / 60;
        var time = $"{minute / 60}:{minute % 60:00} Uhr";
        if (stage.Note(Choice) == Pretends && NextLook(stage) is var look && look < Noon)
        {
            var left = Math.Max(0, look - (int)stage.Clock);
            return $"{time}, an der Feldmauer: {MenAtWall(stage)}, die Brigade sieht nach in {left / 60}:{left % 60:00}";
        }
        return $"{time}, einsatzfähig: {FitMen(stage)} von {stage.Squads.Sum(squad => squad.Members.Count)}";
    }

    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Fit.Any());

    private static MissionEnding End(Stage stage)
    {
        if (!IsAnyoneLeft(stage)) return new MissionEnding(Success.Failed, "Der Zug ist aufgerieben", "Als es zwölf Uhr wird, ist vom Zug niemand mehr einsatzfähig.", null, []);
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        // After noon everybody is fetched, wherever he lies.
        var after = stage.Platoon!.After(men, man => !man.Condition.IsCaptive, Valley.LastPlace);
        var day = HoldsHill(stage) ? LastDay.HillTaken : IsLineLost(stage) ? LastDay.LineLost : LastDay.Unchanged;
        var text = "Es ist zwölf Uhr, die Waffen ruhen. " + day switch
        {
            LastDay.HillTaken => "Ihr steht auf Höhe 231.",
            LastDay.LineLost => "In eurem Graben steht der Gegner.",
            _ => "Die Front liegt dort, wo sie am Morgen lag.",
        };
        return new MissionEnding(IsAble(stage) ? Success.Full : Success.Partial, "Höhe 231, 9. März, mittags", text, after with { LastDay = day }, Scene(men, after));
    }

    private static List<SceneLine> Scene(List<Soldier> men, Platoon after)
    {
        var roll = Roll(men, after);
        var scene = new List<SceneLine> { new(Soltau, StrengthOf(roll)) };
        if (IsBack(Cast.Harms))
        {
            scene.Add(new("Harms", "Und was machen wir jetzt?"));
            scene.Add(new(Soltau, "Mittag."));
        }
        if (IsBack(Cast.Wiebe))
        {
            scene.Add(new("Wiebe", "Ich müsste nächste Woche säen."));
            scene.Add(new(Soltau, "Dann brauchst du erst einen Zettel von mir. Wegen der Minen."));
        }
        else if (IsBack(Cast.Kolb))
        {
            scene.Add(new("Kolb", "Drüben winkt einer. Der will wissen, ob wir Verbandszeug übrig haben."));
            scene.Add(new(Soltau, "Haben wir?"));
            scene.Add(new("Kolb", "Ja."));
        }
        return scene;

        bool IsBack(string name) => roll.Any(member => member.Name == name && member.Fate == Fate.Serving);
    }
}
