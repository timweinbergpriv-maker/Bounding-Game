using System.Numerics;
using static Bounding.Sim.Fighting;
using static Bounding.Sim.Telling;

namespace Bounding.Sim;

/// <summary>
/// The village of the second mission half a year later, in ruins and in the hands of the enemy. The platoon takes it back
/// part by part, from west to east. The player calls for the guns, and he may break off whenever it costs too much:
/// what has been taken until then stays taken.
/// </summary>
internal static class SeptemberMission
{
    private const int Player = 0;
    private const int Enemy = 1;
    private const float East = 0;
    private const float West = MathF.PI;

    private const string Alfa = "Alfa";
    private const string Bravo = "Bravo";
    private const string Echo = "Echo";
    private const string Foxtrot = "Foxtrot";
    private const string Engineers = "Golf";

    /// <summary>The mist hides whoever lies at the hedges from the first houses.</summary>
    private const float Sight = 70;

    private static readonly (string Name, SquadType Type, Vector2 Place)[] Own =
    [
        (Alfa, SquadType.Rifle, new(92, 222)),
        (Bravo, SquadType.Rifle, new(97, 278)),
        ("Charlie", SquadType.MachineGun, new(94, 236)),
        ("Delta", SquadType.Medic, new(66, 246)),
        (Echo, SquadType.Rifle, new(97, 304)),
        (Foxtrot, SquadType.Rifle, new(92, 194)),
        (Engineers, SquadType.Engineer, new(76, 264)),
    ];

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Reinders = "Reinders";
    private const string ReindersRole = "Führer des Ersten Zugs";
    private const string Pohl = "Pohl";
    private const string PohlsRole = "Offizier der Torländer";

    /// <summary>What of the village is taken together.</summary>
    /// <param name="Name">As it stands on the ground and in the texts.</param>
    /// <param name="Line">Whoever is west of here is behind the front once this part is taken and the next one is not.</param>
    /// <param name="Targets">Where the guns fire: the houses in which somebody sits.</param>
    private sealed record Part(string Name, Vector2 Place, float Reach, float Line, Vector2[] Targets);

    private static readonly Part[] Parts =
    [
        new("Westrand", new(168, 243), 34, 196, [new(172, 228), new(173, 261)]),
        new("Kreuzung", KaltenriedGround.Crossing, 38, 280, [new(218, 226), new(265, 257), new(263, 224)]),
        new("Ostrand", new(328, 244), 42, KaltenriedGround.Size, [new(339, 263), new(329, 222), new(311, 254)]),
    ];

    /// <summary>What the First Platoon goes for.</summary>
    private static readonly Part Farm = new(AtFarm, new(214, 348), 34, 0, [new(233, 346), new(233, 346), new(213, 341)]);
    private const int FarmShelledUntil = 150;

    /// <summary>Before anything is taken the front runs here, in front of the village.</summary>
    private const float FirstLine = 118;

    /// <summary>The houses that still stand. All others have fallen in since March.</summary>
    private static readonly (int X, int Z, float Damage)[] Standing =
    [
        (166, 224, 0.3f), (168, 257, 0.4f), (212, 221, 0.35f), (260, 251, 0.3f), (258, 219, 0.45f), (306, 249, 0.3f), (324, 217, 0.4f), (335, 256, 0.45f),
        (206, 336, 0.55f), (228, 338, 0.35f), (246, 180, 0.6f), (190, 255, 0.6f),
    ];

    private static readonly (string Name, SquadType Type, int Men, Vector2 Place)[] Garrison =
    [
        ("West 1", SquadType.Rifle, 5, Parts[0].Targets[0]),
        ("West 2", SquadType.Rifle, 4, Parts[0].Targets[1]),
        ("Mitte 1", SquadType.Rifle, 4, Parts[1].Targets[0]),
        ("Mitte 2", SquadType.Rifle, 4, Parts[1].Targets[1]),
        ("Mitte MG", SquadType.MachineGun, 3, Parts[1].Targets[2]),
        ("Ost 1", SquadType.Rifle, 5, Parts[2].Targets[0]),
        ("Ost 2", SquadType.Rifle, 4, Parts[2].Targets[1]),
        ("Ost MG", SquadType.MachineGun, 3, Parts[2].Targets[2]),
        (AtFarm, SquadType.Rifle, 4, new(233, 346)),
    ];

    private const string AtFarm = "Hof";
    private const string InEast = "Ost ";

    private const int GunsFrom = 20;
    private const int AttackFrom = 80;
    private const int AttackEnds = 1620;

    private const string FireLeft = "Feuer übrig";
    private const string FireSince = "Feuer seit";
    private const string FireAt = "Feuer auf";
    private const int FireDelay = 12;
    private const int FireSeconds = 45;
    private const int SecondsBetweenShells = 2;
    private const float FireScatter = 7;

    /// <summary>The last shells are smoke. They come down in a line on the way to the houses.</summary>
    private const int SmokeShells = 7;
    private const float SmokeBefore = 24;
    private const float SmokeGap = 10;
    private const float SafeFromShells = 34;
    private const int Calls = 2;

    /// <summary>From the hill one looks into the village, and whoever sees where the shells come down needs fewer to find the range.</summary>
    private const int CallsFromHill = 4;

    private const string Taken = "Abschnitte genommen";
    private const string TakenSince = "Abschnitt frei seit";
    private const string CrossingSince = "Kreuzung genommen seit";
    private const string EastSince = "Ostrand genommen seit";
    private const int MenToTake = 4;
    private const int SecondsToTake = 10;

    /// <summary>One man who hides in a ruin does not hold up a whole platoon.</summary>
    private const int LeftBehind = 1;

    private const int AtCrossing = 35;
    private const int AtEast = 75;
    private const int HoldFor = 330;
    private const int LeastSecondsOfHolding = 200;
    private const int LeastOfSquad = 3;

    /// <summary>Counts from the moment the crossing is taken.</summary>
    private static readonly Assault[] FirstCounter =
    [
        new("Gegenstoß 1", SquadType.Rifle, 7, AtCrossing, new(472, 206), [new(390, 206), new(330, 206), new(282, 208), new(250, 232)]),
    ];

    /// <summary>Counts from the moment the whole village is taken.</summary>
    private static readonly Assault[] LastCounter =
    [
        new("Gegenstoß 2", SquadType.Rifle, 7, AtEast, new(472, 238), [new(404, 240), new(366, 240), new(330, 240)]),
        new("Gegenstoß 3", SquadType.Rifle, 7, AtEast + 5, new(472, 296), [new(404, 296), new(366, 284), new(336, 270)]),
        new("Gegenstoß 4", SquadType.Rifle, 7, AtEast + 15, new(472, 190), [new(404, 192), new(364, 200), new(330, 222)]),
        new("Gegenstoß MG", SquadType.MachineGun, 3, AtEast, new(472, 228), [KaltenriedGround.Knoll]),
    ];

    private const string BackSince = "Rückzug seit";
    private const int LongestBack = 150;

    /// <summary>So that what is said over the radio is still heard.</summary>
    private const int LeastBack = 14;
    private const string Held = "Dorf gehalten";
    private const string Ended = "Angriff zu Ende";
    private const int SecondsAfterwards = 20;

    /// <summary>The groups of the First Platoon that got through this village in March go for the farm.</summary>
    private const int GroupMen = 6;
    private const int FirstPlatoonAt = 95;

    public static Scenario Create() => new("mission_kaltenried_september", "Kaltenried, September", "Das zerstörte Dorf zurücknehmen und entscheiden, wie weit ihr geht.", () => KaltenriedGround.CreateMisty(Sight), Deploy,
    [
        new Step("prepare", "Ihr liegt an den Hecken westlich von Kaltenried. Unsere Artillerie schießt gleich eine Minute lang auf die ersten Häuser. "
                + "Stellt in der Zeit eure Trupps bereit: das MG an die Straße, die Schützen links und rechts davon. Geht noch nicht vor.",
            new Goal("Warten, bis die Artillerie aufhört", stage => stage.Clock >= AttackFrom))
        {
            Marks = Places,
        },
        Attack("west", 0, "Nehmt den westlichen Dorfrand. Der Gegner sitzt dort in zwei Häusern, eines nördlich und eines südlich der Straße. "
            + "Haltet ein Haus mit dem MG nieder, geht in Rauch über das Feld, werft Handgranaten hinein und stürmt es."),
        Attack("crossing", 1, "Nehmt die Kreuzung in der Dorfmitte. Dort sitzt der Gegner in drei Häusern, und ein MG schießt die Straße entlang. "
            + "Bleibt von der Straße weg und geht hinter den Trümmern vor. Mit dem Knopf „Artillerie“ könnt ihr die Häuser vorher beschießen lassen."),
        Attack("east", 2, "Nehmt den östlichen Dorfrand mit der Kapelle. Dort sitzt der Gegner in zwei Häusern und in der Kapelle südlich der Straße. "
            + "Holt vorher Munition und versorgt eure Verwundeten."),
        new Step("hold", "Das Dorf ist genommen, aber der Gegner wird es zurückhaben wollen. Er kommt von Osten über die Felder. "
                + "Besetzt die Häuser am östlichen Dorfrand und die Mauern an der Kapelle.",
            new Goal("Den östlichen Dorfrand halten", stage => stage.Note(Held) != 0) { IsFailed = stage => stage.Note(Ended) != 0 && stage.Note(Held) == 0 })
        {
            Marks = Places,
            Ends = IsOver,
            Next = stage => stage.Note(BackSince) != 0 ? "back" : "after",
        },
        new Step("back", "Der Angriff ist abgebrochen. Geht alle zurück nach Westen, hinter die Linie, die ihr schon habt, und nehmt eure Verwundeten mit.",
            new Goal("Alle hinter die eigene Linie bringen", IsEverybodyBack))
        {
            Marks = Places,
            Ends = stage => stage.Note(Ended) != 0,
        },
        new Step("after", "Der Einsatz ist gleich zu Ende.", new Goal("Sammeln", _ => false))
        {
            Ends = stage => stage.Clock > stage.Note(Ended) + SecondsAfterwards,
        },
    ])
    {
        Meanwhile = Update,
        IsLost = stage => !IsAnyoneLeft(stage),
        Mission = new Mission("19. September, 6:20 Uhr. Frühnebel über den Feldern.", Dahlke,
            [
                "Wir nehmen Kaltenried zurück. Von dem Dorf steht nicht mehr viel, die meisten Häuser sind eingestürzt.",
                "Der Gegner sitzt in den Häusern, die noch stehen: am westlichen Dorfrand, an der Kreuzung und im Osten bei der Kapelle. Ihr nehmt eines nach dem anderen, von Westen nach Osten.",
                "Vorher schießt die Artillerie auf den westlichen Dorfrand. Danach könnt ihr sie selbst anfordern, aber sie hat nicht viele Granaten. Zum Schluss schießt sie jedes Mal Rauch vor die Häuser. Dann geht ihr los.",
                "Was ihr nehmt, das behalten wir über den Winter. Ob ihr nach der Kreuzung noch weitergeht, entscheidest du. Wenn es zu viele Leute kostet, brich ab. Dafür muss sich niemand rechtfertigen.",
            ],
            [
                new MapNote("Zweiter Zug", new(82, 246), MapNoteKind.Own, [new(82, 250), new(166, 245), new(240, 240), new(330, 238)]),
                new MapNote("Westrand", Parts[0].Place + new Vector2(0, 18)),
                new MapNote("Kreuzung", KaltenriedGround.Crossing),
                new MapNote("Kapelle", new(340, 264)),
                new MapNote("Torländer", new(420, 214), MapNoteKind.Enemy),
            ], Squads: 7, End)
        {
            Situation = SituationOf,
            Status = Status,
            Actions =
            [
                new MissionAction("Artillerie auf den nächsten Abschnitt", "Beschießt eine Dreiviertelminute lang die Häuser, in denen der Gegner als Nächstes sitzt. Bleibt so lange weg von dort.",
                    CanCallFire, CallFire)
                {
                    Doubt = stage => IsAnyoneNearTargets(stage) ? "Eure eigenen Leute sind zu nah an diesen Häusern. Dort fallen dann nur wenige Granaten." : null,
                },
                new MissionAction("Angriff abbrechen", "Ihr geht hinter die Linie zurück, die ihr schon habt. Was genommen ist, bleibt genommen.",
                    stage => IsAttacking(stage) && stage.Clock > AttackFrom, stage => stage.Note(BackSince, (int)stage.Clock))
                {
                    Doubt = stage => stage.Note(Taken) switch
                    {
                        0 => "Ihr habt noch nichts vom Dorf. Es bleibt dann über den Winter beim Gegner.",
                        1 => "Ihr behaltet nur den westlichen Dorfrand. Die Kreuzung und die Kapelle bleiben über den Winter beim Gegner.",
                        2 => "Ihr behaltet das Dorf bis zur Kreuzung. Die Kapelle bleibt über den Winter beim Gegner.",
                        _ => "Ihr gebt den östlichen Dorfrand wieder auf und behaltet das Dorf bis zur Kreuzung.",
                    },
                },
            ],
        },
    };

    private static Step Attack(string id, int part, string text) => new(id, text,
        new Goal($"{PartGoals[part]}, mit mindestens {MenToTake} Einsatzfähigen und ohne Gegner darin", stage => stage.Note(Taken) > part))
    {
        Marks = Places,
        Ends = stage => stage.Note(Taken) > part || IsOver(stage),
        Next = stage => stage.Note(BackSince) != 0 ? "back" : stage.Note(Ended) != 0 ? "after" : null,
    };

    private static readonly string[] PartGoals = ["Den westlichen Dorfrand nehmen", "Die Kreuzung nehmen", "Den östlichen Dorfrand nehmen"];

    private static Situation SituationOf(Platoon platoon)
    {
        var briefing = new List<string>
        {
            platoon.HoldsHill
                ? "Von Höhe 214 aus sieht man in das Dorf hinein. Unser Beobachter sagt der Artillerie von dort, wohin sie schießen muss. Deshalb reicht es für vier Feuerschläge."
                : "Höhe 214 hat der Gegner, deshalb sieht niemand, wo unsere Granaten einschlagen. Es reicht nur für zwei Feuerschläge.",
            platoon.FirstPlatoon > 0
                ? "Der Erste Zug greift rechts von euch den Hof im Süden an. Um den Hof müsst ihr euch nicht kümmern."
                : "Den Ersten Zug gibt es nicht mehr. Auf dem Hof im Süden sitzt der Gegner, und niemand greift ihn an. Lasst einen Trupp nach Süden schauen.",
        };
        return new Situation(briefing, platoon.FirstPlatoon > 0
            ? [new MapNote("Erster Zug", new(70, 334), MapNoteKind.Own, [new(74, 336), new(150, 346), new(196, 352)])]
            : [new MapNote("Hof", KaltenriedGround.Farm, MapNoteKind.Enemy)]);
    }

    private static void Deploy(Stage stage)
    {
        foreach (var house in stage.Map.Buildings.ToList())
            stage.Ruin(house, Standing.Where(there => there.X == house.X && there.Z == house.Z).Select(there => (float?)there.Damage).FirstOrDefault() ?? 1);
        var platoon = stage.Platoon!;
        for (var i = 0; i < Own.Length; i++)
        {
            var men = platoon.Recruits(i);
            if (men.Count == 0) continue;
            stage.Add(Own[i].Name, Player, Own[i].Type, Own[i].Place, East, men);
            // An attack over an open field has been planned: there is smoke for everybody.
            stage.GiveSmoke(Own[i].Name, Math.Max(platoon.Supplies.Smoke, 2));
        }
        foreach (var (name, type, count, place) in Garrison)
        {
            stage.Add(name, Enemy, type, place, West, Somebody(count));
            // In the mist nobody in the east can tell friend from foe at the crossing.
            stage.Order(name, new Order(place, West, Freedom: Freedom.Tight, FireRule: name.StartsWith(InEast) ? FireRule.ReturnFire : FireRule.Free));
        }
        for (var i = 0; i < platoon.FirstPlatoon; i++)
        {
            stage.AddAllies(GroupOf(i), Titles[i], SquadType.Rifle, new(66 - i * 4, 324 + i * 14), East,
                i == 0 ? [new Recruit(Cast.Reinders, Experience.Seasoned), .. Somebody(GroupMen - 1)] : Somebody(GroupMen));
        }
        stage.PutDownAmmunition(Player, new Vector2(70, 238), 200);
        stage.Note(FireLeft, platoon.HoldsHill ? CallsFromHill : Calls);
    }

    private static readonly string[] Titles = ["Erster Zug, 1. Gruppe", "Erster Zug, 2. Gruppe", "Erster Zug, 3. Gruppe"];

    private static string GroupOf(int number) => $"Gruppe {number + 1}";

    private static bool IsAttacking(Stage stage) => !IsOver(stage);
    private static bool IsOver(Stage stage) => stage.Note(Ended) != 0 || stage.Note(BackSince) != 0;

    private static void Update(Stage stage)
    {
        var second = (int)stage.Clock;
        if (stage.Note("Sekunde") == second) return;
        stage.Note("Sekunde", second);
        Fire(stage, second);
        LeadFirstPlatoon(stage, second);
        if (stage.Note(Ended) == 0)
        {
            Take(stage, second);
            Counter(stage, second);
            if (stage.Note(BackSince) != 0) GoBack(stage, second);
            else if (second > AttackEnds && stage.Note(EastSince) == 0) stage.Note(Ended, second);
        }
        Talk(stage, second);
    }

    private static void Take(Stage stage, int second)
    {
        var next = stage.Note(Taken);
        if (next == Parts.Length || second < AttackFrom || IsOver(stage)) return;
        var part = Parts[next];
        if (MenAt(stage.Squads, part.Place, part.Reach) < MenToTake || MenAt(stage.Enemies, part.Place, part.Reach) > LeftBehind)
        {
            stage.Note(TakenSince, 0);
            return;
        }
        if (stage.Note(TakenSince) == 0) stage.Note(TakenSince, second);
        if (second < stage.Note(TakenSince) + SecondsToTake) return;
        stage.Note(Taken, next + 1);
        // Whoever is still in there is cut off.
        foreach (var man in stage.Enemies.SelectMany(squad => squad.Fit).Where(man => Vector2.Distance(man.Position, part.Place) < part.Reach).ToList()) stage.GiveUp(man, Player);
        stage.Note(TakenSince, 0);
        if (next == 1)
        {
            foreach (var (name, _, _, _) in Garrison.Where(squad => squad.Name.StartsWith(InEast))) stage.SetFireRule(stage[name], FireRule.Free);
            stage.Note(CrossingSince, second);
            stage.PutDownAmmunition(Player, new Vector2(186, 246), 140);
        }
        if (next == 2) stage.Note(EastSince, second);
    }

    /// <summary>The enemy sends one squad for the crossing, and all he has left for the whole village.</summary>
    private static void Counter(Stage stage, int second)
    {
        if (stage.Note(CrossingSince) is var crossing and not 0)
            foreach (var enemy in FirstCounter) (enemy with { At = enemy.At + crossing }).Update(stage);
        if (stage.Note(EastSince) is not (var since and not 0) || stage.Note(BackSince) != 0) return;
        foreach (var enemy in LastCounter) (enemy with { At = enemy.At + since }).Update(stage);
        var seconds = second - since;
        var isBeaten = seconds > LeastSecondsOfHolding && HoldsEast(stage) && LastCounter.Where(enemy => enemy.Type == SquadType.Rifle)
            .All(enemy => enemy.HasCome(stage) && stage[enemy.Name].Fit.Count(man => man.Condition.Spirit != Spirit.Broken) < LeastOfSquad);
        if (!isBeaten && seconds < HoldFor) return;
        if (HoldsEast(stage)) stage.Note(Held, second);
        else stage.Note(Taken, 2);
        stage.Note(Ended, second);
        foreach (var squad in stage.Enemies.Where(squad => squad.Fit.Any()).ToList()) stage.Send(squad, new Order(new Vector2(470, 230), West, Approach: Approach.Fast));
    }

    private static bool HoldsEast(Stage stage)
    {
        var own = MenAt(stage.Squads, Parts[2].Place, Parts[2].Reach);
        return own > 0 && own >= MenAt(stage.Enemies, Parts[2].Place, Parts[2].Reach);
    }

    private static float LineOf(Stage stage) => stage.Note(Taken) switch { 0 => FirstLine, var taken => Parts[Math.Min(taken, 2) - 1].Line };

    private static bool IsEverybodyBack(Stage stage) =>
        stage.Squads.SelectMany(squad => squad.Members).Where(man => man.Condition is { IsAlive: true, IsEvacuated: false }).All(man => man.Position.X < LineOf(stage));

    /// <summary>
    /// The attack has been broken off. If the arms rested on the hill in July and the player kept to it, the enemy lets him
    /// fetch his wounded here as well.
    /// </summary>
    private static void GoBack(Stage stage, int second)
    {
        var since = stage.Note(BackSince);
        if (stage.Platoon!.KeptTruce && stage.IsFirst("Pohl hält still"))
            foreach (var squad in stage.Enemies) stage.SetFireRule(squad, FireRule.Hold);
        if (second < since + LeastBack || !IsEverybodyBack(stage) && second < since + LongestBack) return;
        stage.Note(Taken, Math.Min(stage.Note(Taken), 2));
        stage.Note(Ended, second);
    }

    private static void LeadFirstPlatoon(Stage stage, int second)
    {
        if (second < FirstPlatoonAt || (second - FirstPlatoonAt) % 60 != 0) return;
        Vector2[] way = [new(150, 340), new(186, 352), new(214, 358)];
        for (var i = 0; i < stage.Platoon!.FirstPlatoon; i++)
        {
            if (!stage[GroupOf(i)].Fit.Any()) continue;
            var step = Math.Min((second - FirstPlatoonAt) / 60, way.Length - 1);
            if (step >= 0) stage.Order(GroupOf(i), new Order(way[step] + new Vector2(0, i * 9 - 9), Approach: Approach.Careful));
        }
    }

    private static bool IsFiring(Stage stage) => stage.Note(FireSince) != 0 && stage.Clock < stage.Note(FireSince) + FireDelay + FireSeconds;
    private static int NextPart(Stage stage) => Math.Min(stage.Note(Taken), Parts.Length - 1);

    private static bool CanCallFire(Stage stage) =>
        stage.Clock > AttackFrom && IsAttacking(stage) && stage.Note(Taken) < Parts.Length && stage.Note(FireLeft) > 0 && !IsFiring(stage);

    private static void CallFire(Stage stage)
    {
        stage.Note(FireLeft, stage.Note(FireLeft) - 1);
        stage.Note(FireSince, (int)stage.Clock);
        stage.Note(FireAt, NextPart(stage));
    }

    private static bool IsAnyoneNearTargets(Stage stage) =>
        stage.Squads.SelectMany(squad => squad.Fit).Any(man => Parts[NextPart(stage)].Targets.Any(target => Vector2.Distance(man.Position, target) < SafeFromShells));

    private static void Fire(Stage stage, int second)
    {
        if (second is >= GunsFrom and < AttackFrom) Shell(Parts[0], AttackFrom - second);
        // For the First Platoon too, whose way over the fields is longer.
        if (stage.Platoon!.FirstPlatoon > 0 && second is >= GunsFrom and < FarmShelledUntil) Shell(Farm, FarmShelledUntil - second);
        if (IsFiring(stage) && second >= stage.Note(FireSince) + FireDelay) Shell(Parts[stage.Note(FireAt)], stage.Note(FireSince) + FireDelay + FireSeconds - second);

        void Shell(Part part, int left)
        {
            if (left <= SmokeShells) stage.Smoke(new Vector2(part.Targets.Min(target => target.X) - SmokeBefore, part.Place.Y + (left - (SmokeShells + 1) / 2) * SmokeGap));
            if (second % SecondsBetweenShells != 0) return;
            var random = new RandomStream((uint)(second * 23 + 5), Player);
            var place = part.Targets[second / SecondsBetweenShells % part.Targets.Length] + Formations.Direction(random.Next() * MathF.Tau) * FireScatter * MathF.Sqrt(random.Next());
            var own = stage.Squads.SelectMany(squad => squad.Members).Concat(Neighbours(stage).SelectMany(squad => squad.Members));
            if (own.Where(man => man.Condition.IsAlive).All(man => Vector2.Distance(man.Position, place) > SafeFromShells)) stage.ShellHeavily(Player, place);
        }
    }

    private static IEnumerable<Squad> Neighbours(Stage stage) => Enumerable.Range(0, stage.Platoon!.FirstPlatoon).Select(i => stage[GroupOf(i)]);

    private static IEnumerable<Mark> Places(Stage stage)
    {
        var taken = stage.Note(Taken);
        if (stage.Note(BackSince) != 0)
        {
            yield return new Mark(taken == 0 ? new(84, 250) : Parts[Math.Min(taken, 2) - 1].Place, 26, "Hierher zurück");
            yield break;
        }
        var part = Parts[NextPart(stage)];
        yield return new Mark(part.Place, part.Reach, part.Name);
    }

    private static void Talk(Stage stage, int clock)
    {
        var taken = stage.Note(Taken);
        if (stage.Note(Ended) != 0)
        {
            if (clock < stage.Note(Ended) + 3) return;
            if (stage.Note(Held) != 0) FromCompany("held", "Der Gegner zieht sich nach Osten zurück. Das ganze Dorf gehört uns. Kümmert euch um die Verwundeten.");
            else if (stage.Note(BackSince) != 0) FromCompany("back_done", "Gut. Bleibt, wo ihr jetzt seid, und grabt euch ein. Für heute ist Schluss.");
            else FromCompany("stopped", "Es ist genug für heute. Weiter kommen wir nicht. Geht zurück hinter die Häuser, die wir sicher haben.");
            return;
        }
        if (stage.Note(BackSince) is var back and not 0)
        {
            FromCompany("back", "Verstanden, ihr brecht ab. Geht zurück hinter die eigene Linie und lasst niemanden liegen.");
            if (stage.Platoon!.KeptTruce && clock > back + 4)
                stage.Say("back_pohl", Pohl, "Hier spricht Pohl. Ich sehe, dass ihr zurückgeht. Holt eure Verwundeten, meine Leute schießen nicht.", role: PohlsRole);
            return;
        }
        if (clock > 3) FromSoltau("start", "Unsere Artillerie schießt gleich auf die ersten Häuser im Dorf, östlich von uns. Bleibt so lange an den Hecken.");
        if (clock > 14 && stage.Platoon!.FirstPlatoon > 0) stage.Say("neighbours", Reinders, "Hier Reinders, Erster Zug. Wir gehen rechts von euch auf den Hof im Süden vor.", role: ReindersRole);
        if (clock > 30 && stage.Has(Alfa) && stage[Alfa].Leader?.Name == Cast.Wiebe)
            SayFrom(stage, Alfa, "gardens", "Hier Wiebe. Ich kenne das Dorf. Nördlich der Straße kommt ihr durch die Gärten hinter den Häusern bis zur Kreuzung.");
        if (clock > AttackFrom) FromCompany("go", "Die Artillerie hört auf und hat Rauch vor die Häuser gelegt. Geht jetzt vor zum westlichen Dorfrand, solange sie dort noch die Köpfe unten haben.");
        if (stage.Note(FireSince) is var fire and not 0)
        {
            FromCompany($"fire_{stage.Note(FireLeft)}", stage.Note(FireAt) switch
            {
                0 => "Die Artillerie schießt gleich auf den westlichen Dorfrand. Bleibt weg von den Häusern dort.",
                1 => "Die Artillerie schießt gleich auf die Häuser an der Kreuzung. Bleibt so lange westlich davon.",
                _ => "Die Artillerie schießt gleich auf den östlichen Dorfrand und die Kapelle. Bleibt so lange an der Kreuzung.",
            });
            if (clock >= fire + FireDelay + FireSeconds) FromSoltau($"fire_over_{stage.Note(FireLeft)}", stage.Note(FireLeft) == 0
                ? "Die Artillerie hört auf, das war ihr letzter Feuerschlag. Jetzt stürmen."
                : "Die Artillerie hört auf. Jetzt stürmen, bevor der Gegner die Köpfe wieder hebt.");
        }
        if (taken >= 1) FromSoltau("west_taken", "Der westliche Dorfrand gehört uns. Als Nächstes kommt die Kreuzung, siebzig Meter weiter östlich.");
        if (stage.IsInSight("Mitte MG") && stage["Mitte MG"].HasFired(5)) SayFrom(stage, Bravo, "gun", "Ein MG schießt von der Kreuzung die Straße entlang. Es sitzt im Haus nördlich der Straße. Bleibt von der Straße weg.");
        if (taken >= 2)
        {
            FromCompany("crossing_taken", "Gut, die Kreuzung gehört uns. Ihr könnt hier aufhören oder bis zur Kapelle weitergehen. Du siehst, wie es deinen Leuten geht, du entscheidest.");
            if (clock > stage.Note(CrossingSince) + 12) FromSoltau("ammunition", "Am westlichen Dorfrand steht jetzt neue Munition. Holt welche, bevor ihr weitergeht.");
        }
        if (stage.IsInSight("Gegenstoß 1")) SayFrom(stage, Foxtrot, "counter", "Gegner von Osten, nördlich der Straße. Sie kommen durch die Gärten und wollen die Kreuzung zurück.");
        if (taken >= 3)
        {
            FromSoltau("east_taken", "Der östliche Dorfrand gehört uns. Besetzt die Häuser und die Kapelle und schaut nach Osten, sie kommen bestimmt zurück.");
            if (clock > stage.Note(EastSince) + AtEast - 15) FromCompany("last", "Sie kommen von Osten, drei Gruppen und ein MG. Mehr haben sie hier nicht. Haltet den Dorfrand noch ein paar Minuten.");
        }
        if (stage.Platoon!.FirstPlatoon == 0 && stage.IsInSight(AtFarm)) SayFrom(stage, Echo, "farm", "Gegner auf dem Hof südlich vom Dorf. Von dort schießen sie uns in die Seite.");
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        if (men.Any(man => !man.Condition.IsAlive)) FromSoltau("first_fallen", "Einer von uns ist gefallen. Ich schreibe den Namen auf. Macht weiter.");
        var fit = FitMen(stage);
        if (fit * 4 <= men.Count * 3) FromSoltau("quarter", "Ein Viertel von uns ist ausgefallen. Versorgt die Verwundeten, bevor ihr das nächste Haus stürmt.");
        if (fit * 2 <= men.Count) FromSoltau("half", "Nur noch die Hälfte von uns kann kämpfen. Du kannst den Angriff abbrechen, dann behalten wir, was wir haben.");

        void FromSoltau(string id, string text) => stage.Say(id, Soltau, text, role: Deputy);
        void FromCompany(string id, string text) => stage.Say(id, Company, text, role: Dahlke);
    }

    private static string Status(Stage stage)
    {
        if (stage.Note(Held) != 0) return "Der Gegner zieht sich zurück";
        if (stage.Note(Ended) != 0) return "Der Angriff ist zu Ende";
        if (stage.Note(BackSince) is var back and not 0) return $"Zurück hinter die eigene Linie, noch {Clock(back + LongestBack)}";
        if (stage.Clock < AttackFrom) return $"Der Angriff beginnt in {Clock(AttackFrom)}";
        if (IsFiring(stage)) return stage.Clock < stage.Note(FireSince) + FireDelay ? $"Artillerie schießt in {Clock(stage.Note(FireSince) + FireDelay)}" : $"Artillerie schießt, noch {Clock(stage.Note(FireSince) + FireDelay + FireSeconds)}";
        if (stage.Note(EastSince) is var east and not 0) return $"{(HoldsEast(stage) ? "Der Ostrand gehört euch" : "Der Gegner hat den Ostrand")}, noch {Clock(east + HoldFor)}";
        return $"{stage.Note(Taken)} von 3 Abschnitten, Feuerschläge übrig: {stage.Note(FireLeft)}";

        string Clock(int until) => $"{Math.Max(0, until - (int)stage.Clock) / 60}:{Math.Max(0, until - (int)stage.Clock) % 60:00}";
    }

    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Fit.Any());

    /// <summary>Whoever is on his feet gets away by himself. Only the badly wounded in front of the line are left behind.</summary>
    private static bool CanWalk(Soldier man) => man.Condition is { IsConscious: true, IsCaptive: false, Wound: < Wound.Severe };

    private static MissionEnding End(Stage stage)
    {
        if (!IsAnyoneLeft(stage)) return new MissionEnding(Success.Failed, "Der Angriff ist gescheitert", "Vom Zug ist niemand mehr einsatzfähig.", null, []);
        var taken = stage.Note(Taken);
        var isAll = stage.Note(Held) != 0;
        var isLetGo = stage.Note(BackSince) != 0 && stage.Platoon!.KeptTruce;
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        var after = stage.Platoon!.After(men, man => isAll || isLetGo || man.Position.X < LineOf(stage) || CanWalk(man), "Kaltenried, 19. September");
        var text = (isAll ? 3 : taken) switch
        {
            3 => "Ganz Kaltenried gehört wieder euch. Die Front verläuft im Winter östlich der Kapelle.",
            2 => "Das Dorf gehört euch bis zur Kreuzung. Die Kapelle hat der Gegner, dazwischen liegen achtzig Meter.",
            1 => "Ihr habt den westlichen Dorfrand. Den Rest des Dorfes behält der Gegner über den Winter.",
            _ => "Kaltenried bleibt beim Gegner. Ihr liegt wieder an den Hecken westlich vom Dorf.",
        } + (isLetGo ? " Der Gegner hat euch eure Verwundeten holen lassen." : "");
        var seed = (uint)(701 + men.Sum(man => man.Id * (int)man.Condition.Wound) + taken);
        return new MissionEnding(isAll ? Success.Full : Success.Partial, "Kaltenried, 19. September, abends", text,
            after.Replenish(seed) with { VillageTaken = isAll ? 3 : taken, KeptTruce = stage.Platoon.KeptTruce }, Scene(men, after, taken));
    }

    private static List<SceneLine> Scene(List<Soldier> men, Platoon after, int taken)
    {
        var roll = Roll(men, after);
        var scene = new List<SceneLine> { new(Soltau, StrengthOf(roll)) };
        if (IsBack(Cast.Wiebe))
        {
            scene.Add(new(Soltau, "Janek, hast du euren Hof gesehen?"));
            scene.Add(new("Wiebe", "Von Weitem. Das Dach vom Stall ist weg."));
            scene.Add(new(Soltau, "Und das Wohnhaus?"));
            scene.Add(new("Wiebe", "Da hängt noch Wäsche. Ich weiß nicht, von wem."));
        }
        if (taken > 0 && IsBack(Cast.Harms))
        {
            scene.Add(new("Harms", "Im Haus vorne steht ein Klavier. Das ist fast heil."));
            scene.Add(new(Soltau, "Finger weg, bis Thaler es angesehen hat."));
        }
        else if (IsBack(Cast.Kolb))
        {
            scene.Add(new("Kolb", "Ich brauche andere Schuhe. Die hier lassen seit dem Feld Wasser durch."));
            scene.Add(new(Soltau, "Größe?"));
            scene.Add(new("Kolb", "Neununddreißig. Zur Not vierzig mit zwei Paar Socken."));
        }
        return scene;

        bool IsBack(string name) => roll.Any(member => member.Name == name && member.Fate == Fate.Serving);
    }
}
