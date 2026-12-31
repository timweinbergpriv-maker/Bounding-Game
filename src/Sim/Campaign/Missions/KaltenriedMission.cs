using System.Numerics;
using static Bounding.Sim.Telling;

namespace Bounding.Sim;

/// <summary>
/// The second day: the First Platoon has to get through the village, and the player keeps its way open. Its groups
/// decide by themselves when to go, so what counts is whether the enemy can fire at the crossing.
/// </summary>
internal static class KaltenriedMission
{
    private const int Player = 0;
    private const float East = 0;

    private const string Alfa = "Alfa";
    private const string Bravo = "Bravo";
    private const string Echo = "Echo";
    private static readonly (string Name, SquadType Type, Vector2 Place)[] Own =
    [
        (Alfa, SquadType.Rifle, new(286, 210)),
        (Bravo, SquadType.Rifle, new(290, 268)),
        ("Charlie", SquadType.MachineGun, new(262, 236)),
        ("Delta", SquadType.Medic, new(206, 246)),
        (Echo, SquadType.Rifle, new(244, 276)),
        ("Foxtrot", SquadType.Rifle, new(206, 300)),
    ];

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Reinders = "Reinders";
    private const string ReindersRole = "Führer des Ersten Zugs";

    /// <summary>When each group of the First Platoon sets out on the hill in the north, in seconds, and how many are in it.</summary>
    private static readonly (float At, int Men)[] Groups = [(270, 8), (500, 8), (740, 7)];
    private const string Resolved = "Gruppen fertig";
    private const string Through = "Gruppen durch";
    private const float LongestWait = 150;
    private const float ClearFor = 6;
    private const float LongestCrossing = 300;

    /// <summary>West of here nobody at the crossing or in the east reaches them any more.</summary>
    private const float BehindVillage = 150;
    private const float LeavesMap = 14;

    /// <summary>What the groups have to cross, from the last house in the lane to the other side of the road.</summary>
    private static readonly Vector2[] Passage = [new(238, 214), new(240, 228), KaltenriedGround.Crossing, new(222, 242)];
    private const float RifleDanger = 95;
    private const float MachineGunDanger = 260;

    private const string Wounded = "Kapelle";
    private const int WoundedMen = 4;
    private const float WoundedReach = 14;
    private const int HelpersNeeded = 3;
    private const float SecondsToHelp = 20;

    /// <summary>So long the worst of them holds out without help.</summary>
    private const float WorstDies = 510;
    private const string WorstDead = "Einer gestorben";
    private const string Carried = "Kapelle versorgt";

    private const string Gun = "MG 1";
    private const string SecondGun = "MG 2";
    private const string AtFarm = "Hof 1";
    private const string LastFromEast = "Ost 4";
    private const string LastFromSouth = "Hof 2";

    private const float ExitReach = 34;

    /// <summary>Whoever is this close when the others leave is taken along.</summary>
    private const float TakenAlong = 60;
    private const float OutOfReach = 40;

    /// <summary>They come in waves, several squads at a time: one alone does not get past a squad in the houses.</summary>
    private static readonly Assault[] Enemies =
    [
        new("Ost 1", SquadType.Rifle, 7, 130, new(470, 246), [new(398, 262), new(362, 246), new(300, 262)]),
        new(Gun, SquadType.MachineGun, 3, 145, new(472, 224), [KaltenriedGround.Knoll]),
        new("Ost 2", SquadType.Rifle, 7, 160, new(472, 200), [new(390, 206), new(344, 206), new(296, 206)]),
        new("Ost 3", SquadType.Rifle, 7, 430, new(472, 262), [new(384, 284), new(330, 276), new(286, 270), KaltenriedGround.Crossing]),
        new("Ost 5", SquadType.Rifle, 7, 440, new(472, 200), [new(390, 200), new(330, 200), new(270, 200), new(238, 176)]),
        new(SecondGun, SquadType.MachineGun, 3, 450, new(472, 224), [KaltenriedGround.Knoll]),
        new(AtFarm, SquadType.Rifle, 7, 490, new(472, 390), [new(330, 377), KaltenriedGround.Farm, new(230, 300), KaltenriedGround.Crossing]),
        new("Ost 6", SquadType.Rifle, 7, 665, new(472, 232), [new(392, 236), new(340, 238), new(292, 238), KaltenriedGround.Crossing]),
        new("Ost 7", SquadType.Rifle, 7, 675, new(472, 268), [new(384, 284), new(300, 276), new(250, 272), KaltenriedGround.Crossing]),
        new(LastFromEast, SquadType.Rifle, 8, 890, new(472, 228), [new(392, 236), new(320, 238), KaltenriedGround.Crossing, new(170, 245), new(96, 252)]),
        new(LastFromSouth, SquadType.Rifle, 7, 900, new(472, 390), [new(330, 377), KaltenriedGround.Farm, new(150, 324), new(110, 280), new(80, 253)]),
        new("MG 3", SquadType.MachineGun, 3, 910, new(472, 226), [KaltenriedGround.Knoll, new(330, 238), new(262, 239)]),
    ];

    public static Scenario Create() => new("mission_kaltenried", "Kaltenried", "Das Dorf halten, bis der Erste Zug durch ist.", KaltenriedGround.Create, Deploy,
    [
        new Step("hold", "Drei Gruppen des Ersten Zugs kommen von Norden und gehen über die Kreuzung nach Westen. "
                + "Solange der Gegner die Kreuzung unter Feuer nehmen kann, warten sie am nördlichen Dorfrand. Rauch auf der Kreuzung hilft ihnen auch.",
            new Goal("Die Kreuzung freihalten, bis alle Gruppen durch sind", stage => stage.Note(Resolved) == Groups.Length),
            Rescue())
        {
            Marks = stage => [new Mark(KaltenriedGround.Crossing, 9, "Kreuzung"), .. ChapelMark(stage)],
            Ends = stage => stage.Note(Resolved) == Groups.Length,
        },
        new Step("withdraw", "Der Erste Zug ist raus. Geht jetzt auch, auf der Straße nach Westen, und nehmt alle mit. Der Gegner kommt von Osten und über den Hof im Süden.",
            new Goal("Alle auf die Straße nach Westen bringen", stage => HasArrived(stage)),
            Rescue())
        {
            Marks = stage => [new Mark(KaltenriedGround.RoadOut, ExitReach, "Nach Brückmühl"), .. ChapelMark(stage)],
            Ends = HasArrived,
        },
    ])
    {
        Meanwhile = Update,
        IsLost = stage => !IsAnyoneLeft(stage) || stage.Note(Resolved) == Groups.Length && stage.Note(Through) == 0,
        Mission = new Mission("15. März, 16:10 Uhr. Regen.", Dahlke,
            [
                "Der Erste Zug steht noch auf der Höhe nördlich von Kaltenried. Er kommt da nur durch das Dorf wieder raus, und er hat Verwundete dabei. Das dauert.",
                "Ihr haltet die Kreuzung im Dorf frei. Der Erste kommt in drei Gruppen. Wenn die letzte durch ist, geht ihr hinterher, nach Westen.",
                "Vier von seinen Leuten liegen an der Kapelle am östlichen Dorfrand. Die haben es heute Mittag nicht weiter geschafft. "
                    + "Ich befehle euch nicht, die zu holen. Ich sage nur, wo sie liegen.",
                "Die Torländer kommen von Osten. Passt auf den Hof im Süden auf. Wenn sie dort vorbeikommen, sitzt ihr fest.",
            ],
            [
                new MapNote("Torländer", new(420, 214), MapNoteKind.Enemy, KaltenriedGround.Road[..5]),
                new MapNote("Zweiter Zug", new(262, 262), MapNoteKind.Own),
                new MapNote("Erster Zug", new(236, 40), MapNoteKind.Own, KaltenriedGround.Lane),
                new MapNote("Kapelle", new(340, 262)),
                new MapNote("Hof", KaltenriedGround.Farm),
                new MapNote("Nach Brückmühl", KaltenriedGround.RoadOut),
            ], Squads: 6, End)
        {
            Status = Status,
            CanLeave = stage => stage.Note(Resolved) == Groups.Length && stage.Squads.SelectMany(squad => squad.Fit).Any(IsAtExit),
        },
    };

    private static Goal Rescue() => new("Die Verwundeten von der Kapelle holen", stage => Saved(stage) > 0 && StillOut(stage) == 0)
    {
        IsOptional = true,
        IsFailed = stage => Saved(stage) == 0 && StillOut(stage) == 0,
    };

    private static void Deploy(Stage stage)
    {
        for (var i = 0; i < Own.Length; i++)
        {
            var men = stage.Platoon!.Recruits(i);
            if (men.Count == 0) continue;
            stage.Add(Own[i].Name, Player, Own[i].Type, Own[i].Place, East, men);
            // What the trucks have brought out of the depot the day before.
            stage.GiveSmoke(Own[i].Name, stage.Platoon.Supplies.Smoke);
        }
        var wounded = stage.AddAllies(Wounded, "Verwundete", SquadType.Rifle, KaltenriedGround.Chapel, MathF.PI, Somebody(WoundedMen));
        foreach (var man in wounded.Members)
        {
            stage.Wound(man, Wound.Severe);
            man.Condition.StopBleeding();
        }
        stage.Order(Wounded, new Order(KaltenriedGround.Chapel, FireRule: FireRule.ReturnFire, Freedom: Freedom.Tight));
        stage.PutDownAmmunition(Player, new Vector2(196, 243), 120);
    }

    private static void Update(Stage stage)
    {
        foreach (var enemy in Enemies) enemy.Update(stage);
        LeadGroups(stage);
        CareForWounded(stage);
        Talk(stage);
    }

    /// <summary>One group after the other: down the lane, wait for a quiet moment, over the crossing and out in the west.</summary>
    private static void LeadGroups(Stage stage)
    {
        var second = (int)stage.Clock;
        if (stage.Note("Sekunde") == second) return;
        stage.Note("Sekunde", second);
        for (var i = 0; i < Groups.Length; i++)
        {
            var name = NameOf(i);
            if (!stage.Has(name))
            {
                if (stage.Clock < Groups[i].At) return;
                stage.AddAllies(name, Titles[i], SquadType.Rifle, KaltenriedGround.LaneIn, MathF.PI / 2, i == Groups.Length - 1
                    ? [new Recruit(Cast.Reinders, Experience.Seasoned), .. Somebody(Groups[i].Men - 1)] : Somebody(Groups[i].Men));
                Send(stage, name, KaltenriedGround.NorthEdge);
            }
            LeadGroup(stage, i, second);
        }
    }

    private static void LeadGroup(Stage stage, int number, int second)
    {
        var name = NameOf(number);
        if (stage.Note(name) == Done) return;
        var men = stage[name].Members.Where(man => man.Condition.IsConscious).ToList();
        foreach (var man in men.Where(man => man.Position.X < LeavesMap)) stage.Evacuate(man);
        if (men.Count == 0)
        {
            var isThrough = stage.Note($"{name} vorbei") != 0;
            if (isThrough || stage[name].Members.All(man => !man.Condition.IsConscious)) Finish(stage, number, isThrough);
            return;
        }
        if (stage.Note($"{name} vorbei") == 0 && men.Count(man => man.Position.X < BehindVillage) * 2 > men.Count)
        {
            stage.Note($"{name} vorbei", 1);
            Finish(stage, number, isThrough: true);
        }
        // Whoever is left cannot walk any more, or does not get up again.
        else if (stage.Note($"{name} vorbei") == 0 && (men.All(man => man.Condition.Wound >= Wound.Severe)
            || stage.Note(name) == Crossing && second > stage.Note($"{name} seit") + LongestCrossing)) Finish(stage, number, isThrough: false);
        switch (stage.Note(name))
        {
            case Coming when stage.IsAt(name, KaltenriedGround.NorthEdge, 26):
                stage.Note(name, Waiting);
                stage.Note($"{name} seit", second);
                stage.Note($"{name} ruhig", 0);
                break;
            case Waiting:
                var isClear = !stage.IsUnderThreat(Passage, RifleDanger, MachineGunDanger);
                stage.Note($"{name} ruhig", isClear ? stage.Note($"{name} ruhig") + 1 : 0);
                if (stage.Note($"{name} ruhig") < ClearFor && second < stage.Note($"{name} seit") + LongestWait) break;
                if (stage.Note($"{name} ruhig") < ClearFor) FromReinders(stage, $"dash_{number}", "Wir können nicht länger warten. Wir laufen jetzt über die Kreuzung, gebt uns Feuerschutz.");
                stage.Note(name, Crossing);
                stage.Note($"{name} seit", second);
                Send(stage, name, KaltenriedGround.Crossing);
                break;
            // Straight to the west they would cut across the fields and never come over the crossing.
            case Crossing when stage.IsAt(name, KaltenriedGround.Crossing, 14) && stage.IsFirst($"{name} auf der Straße"):
                Send(stage, name, new Vector2(120, 250));
                break;
            // A fight on the way may have stopped them.
            case Crossing when (second - stage.Note($"{name} seit")) % 30 == 29:
                var x = stage[name].Centre.X;
                Send(stage, name, x < BehindVillage ? new Vector2(6, 256) : stage.IsOpen($"{name} auf der Straße") ? KaltenriedGround.Crossing : new Vector2(120, 250));
                break;
            case Coming when second % 40 == 0:
                Send(stage, name, KaltenriedGround.NorthEdge);
                break;
        }
    }

    private const int Coming = 0;
    private const int Waiting = 1;
    private const int Crossing = 2;
    private const int Done = 3;

    private static readonly string[] Titles = ["Erster Zug, 1. Gruppe", "Erster Zug, 2. Gruppe", "Erster Zug, 3. Gruppe"];

    private static string NameOf(int group) => $"Gruppe {group + 1}";

    /// <summary>Counts a group once, whether it has got through or nobody of it is left.</summary>
    private static void Finish(Stage stage, int number, bool isThrough)
    {
        var name = NameOf(number);
        if (stage.IsFirst($"{name} gezählt"))
        {
            stage.Note(Resolved, stage.Note(Resolved) + 1);
            if (isThrough) stage.Note(Through, stage.Note(Through) + 1);
            var left = Groups.Length - stage.Note(Resolved);
            FromReinders(stage, isThrough ? $"through_{number}" : $"lost_{number}", (isThrough, left) switch
            {
                (true, 2) => "Hier Reinders, Erster Zug. Meine erste Gruppe ist durch. Zwei kommen noch.",
                (true, 1) => "Die zweite Gruppe ist durch. Eine kommt noch.",
                (true, _) => "Die letzte Gruppe ist durch. Vom Ersten Zug ist niemand mehr im Dorf.",
                (false, 0) => "Von der letzten Gruppe kommt niemand mehr. Wartet nicht auf sie.",
                _ when number == 0 => "Hier Reinders, Erster Zug. Von meiner ersten Gruppe kommt niemand mehr. Zwei kommen noch.",
                _ => "Von der zweiten Gruppe kommt niemand mehr. Eine kommt noch.",
            });
            if (isThrough) TakeWoundedAlong(stage);
        }
        if (stage[name].Members.All(man => !man.Condition.IsConscious)) stage.Note(name, Done);
    }

    /// <summary>Whoever can no longer walk and is bandaged leaves with a group, unless the enemy is right there.</summary>
    private static void TakeWoundedAlong(Stage stage)
    {
        var enemies = stage.Enemies.SelectMany(squad => squad.Fit).Select(man => man.Position).ToList();
        foreach (var man in stage.Squads.SelectMany(squad => squad.Members)
            .Where(man => man.Condition is { IsAlive: true, IsEvacuated: false, IsBleeding: false, Wound: >= Wound.Severe } && man.Position.X < 300))
        {
            if (enemies.Any(enemy => Vector2.Distance(enemy, man.Position) < OutOfReach)) continue;
            stage.Evacuate(man);
            stage.Say("wounded_taken", Reinders, "Wir nehmen eure Schwerverwundeten mit nach Westen.", role: ReindersRole);
        }
    }

    private static void CareForWounded(Stage stage)
    {
        var men = stage[Wounded].Members;
        if (stage.Note(Carried) == 0)
        {
            if (stage.Clock > WorstDies && stage.IsFirst(WorstDead) && men.LastOrDefault(man => man.Condition is { IsAlive: true, Wound: >= Wound.Severe }) is { } worst)
            {
                stage.Wound(worst, Wound.Dead);
                stage.Say("chapel_death", Soltau, "Einer der Verwundeten an der Kapelle ist gestorben. Die anderen warten noch auf uns.", role: Deputy);
            }
            var isSomeoneThere = stage.Squads.SelectMany(squad => squad.Fit)
                .Count(man => man.Condition.Wound < Wound.Severe && Vector2.Distance(man.Position, KaltenriedGround.Chapel) < WoundedReach) >= HelpersNeeded;
            if (!isSomeoneThere)
            {
                stage.Note("Helfer seit", 0);
                return;
            }
            if (stage.Note("Helfer seit") == 0) stage.Note("Helfer seit", (int)stage.Clock);
            stage.Say("chapel_reached", Soltau, "Wir sind bei den Verwundeten an der Kapelle. Wir verbinden sie, das dauert einen Moment.", role: Deputy);
            if (stage.Clock < stage.Note("Helfer seit") + SecondsToHelp) return;
            foreach (var man in men) stage.Treat(man);
            stage.Note(Carried, 1);
            stage.Say("chapel_leaving", Soltau, "Die Verwundeten können gehen, aber nur langsam. Deckt sie, bis sie aus dem Dorf sind.", role: Deputy);
        }
        foreach (var man in men.Where(man => man.Condition.IsConscious && man.Position.X < LeavesMap))
        {
            stage.Evacuate(man);
            stage.Note("Gerettet", stage.Note("Gerettet") + 1);
        }
        if ((int)stage.Clock % 25 == 0 && stage.Note("Kapelle geschickt") != (int)stage.Clock && StillOut(stage) > 0)
        {
            stage.Note("Kapelle geschickt", (int)stage.Clock);
            // Behind the houses first, where the machine gun does not reach them.
            var centre = stage[Wounded].Centre;
            Send(stage, Wounded, centre.X > 262 && centre.Y > 262 ? new Vector2(246, 282) : centre.X > BehindVillage ? new Vector2(136, 274) : new Vector2(6, 256));
        }
        if (Saved(stage) > 0 && StillOut(stage) == 0) stage.Say("chapel_saved", Soltau, "Die Verwundeten von der Kapelle sind in Sicherheit.", role: Deputy);
    }

    private static int Saved(Stage stage) => stage.Note("Gerettet");

    /// <summary>Those from the chapel who can still be brought out.</summary>
    private static int StillOut(Stage stage) => stage[Wounded].Members.Count(man => man.Condition is { IsConscious: true });

    private static void Talk(Stage stage)
    {
        var clock = stage.Clock;
        if (clock > 3) FromSoltau("start", "Die Kreuzung muss frei bleiben, dort kommt der Erste Zug durch. Die Torländer kommen von Osten über die Straße.");
        if (clock > 45 && StillOut(stage) > 0 && !stage.HasSaid("chapel_reached")) FromSoltau("chapel", "An der Kapelle am östlichen Dorfrand liegen vier Verwundete vom Ersten Zug. Schickt einen Trupp hin, dann holen wir sie raus.");
        if (clock > 100) FromReinders(stage, "groups", "Hier Reinders, Erster Zug. Wir kommen in drei Gruppen von Norden. Die erste geht gleich los.");

        var isGunUp = stage.Has(Gun) && !stage.IsOut(Gun);
        if (isGunUp && stage.IsInSight(Gun) && stage[Gun].HasFired(5) && stage.IsFirst("MG gesehen"))
        {
            stage.Note("MG seit", (int)clock);
            SayFrom(stage, Bravo, "gun", "Ein MG schießt von Osten die Straße entlang. Solange es schießt, kommt an der Kreuzung niemand durch.");
        }
        if (isGunUp && stage.HasSaid("gun") && clock > stage.Note("MG seit") + 60)
            SayFrom(stage, Alfa, "ditch", "Nördlich der Straße führt ein Graben bis dicht an das MG. Dort kommt ihr gedeckt hin.");
        if (stage.HasSaid("gun") && !isGunUp) SayFrom(stage, Bravo, "gun_out", "Das MG im Osten ist ausgeschaltet.");
        if (stage.Has(SecondGun) && !stage.IsOut(SecondGun) && stage.IsInSight(SecondGun) && stage[SecondGun].HasFired(5))
            SayFrom(stage, Bravo, "second_gun", "Noch ein MG im Osten, wieder auf dem Hügel an der Straße. Es schießt bis zur Kreuzung.");

        if (Enumerable.Range(0, Groups.Length).Any(i => stage.Note(NameOf(i)) == Waiting && clock > stage.Note($"{NameOf(i)} seit") + 20))
            FromReinders(stage, "stuck", "Wir liegen am nördlichen Dorfrand fest, die Kreuzung liegt unter Feuer. Macht uns den Weg frei.");

        if (stage.IsInSight(AtFarm) || stage.IsInSight(LastFromSouth))
        {
            if (stage.Has(Alfa) && stage[Alfa].Leader?.Name == Cast.Wiebe && !stage.HasSaid("farm"))
            {
                SayFrom(stage, Alfa, "farm_wiebe", "Gegner auf unserem Hof, südlich vom Dorf. Von dort kommen sie uns in den Rücken.");
                stage.Note("Hof seit", stage.Note("Hof seit") == 0 ? (int)clock : stage.Note("Hof seit"));
                if (clock > stage.Note("Hof seit") + 5) FromSoltau("farm_answer", "Janek, bleib bei deinem Trupp.");
            }
            else if (!stage.HasSaid("farm_wiebe")) SayFrom(stage, Echo, "farm", "Gegner am Hof südlich vom Dorf. Von dort kommen sie uns in den Rücken.");
        }
        if (stage.IsInSight(LastFromEast))
            SayFrom(stage, Bravo, "last", "Sie kommen jetzt mit viel mehr Leuten von Osten. Wir müssen hier raus.");
        if (stage.Squads.SelectMany(squad => squad.Members).Any(man => !man.Condition.IsAlive))
            FromSoltau("first_fallen", "Einer von uns ist gefallen. Ich schreibe den Namen auf. Macht weiter.");

        if (stage.Note(Resolved) < Groups.Length) return;
        stage.Say("company_leave", Company, "Der Erste Zug ist raus. Geht jetzt auch, auf der Straße nach Westen. Nächster Halt ist Brückmühl.", role: Dahlke);
        if (stage.Squads.SelectMany(squad => squad.Fit).Any(IsAtExit)) FromSoltau("exit", "Die Ersten von uns sind raus aus dem Dorf. Holt die anderen nach und lasst niemanden liegen.");

        void FromSoltau(string id, string text) => stage.Say(id, Soltau, text, role: Deputy);
    }

    private static void FromReinders(Stage stage, string id, string text) => stage.Say(id, Reinders, text, role: ReindersRole);

    private static string Status(Stage stage)
    {
        var through = stage.Note(Through);
        if (stage.Note(Resolved) == Groups.Length) return through == Groups.Length ? "Alle 3 Gruppen sind durch" : $"{through} von 3 Gruppen sind durch";
        var next = Enumerable.Range(0, Groups.Length).First(i => stage.IsOpen($"{NameOf(i)} gezählt"));
        var what = stage.Note(NameOf(next)) switch
        {
            Waiting => "die nächste wartet am Dorfrand",
            Crossing => "die nächste ist auf der Kreuzung",
            _ when stage.Has(NameOf(next)) => "die nächste ist unterwegs",
            _ => $"die nächste kommt in {Math.Max(0, (int)(Groups[next].At - stage.Clock)) / 60}:{Math.Max(0, (int)(Groups[next].At - stage.Clock)) % 60:00}",
        };
        return $"{through} von 3 Gruppen durch, {what}";
    }

    private static IEnumerable<Mark> ChapelMark(Stage stage) =>
        stage.Note(Carried) == 0 && StillOut(stage) > 0 ? [new Mark(KaltenriedGround.Chapel, WoundedReach, "Verwundete")] : [];

    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Fit.Any());
    private static bool IsAtExit(Soldier man) => Vector2.Distance(man.Position, KaltenriedGround.RoadOut) < ExitReach;

    private static bool HasArrived(Stage stage) => stage.Note(Resolved) == Groups.Length
        && stage.Squads.SelectMany(squad => squad.Members).Where(man => man.Condition is { IsAlive: true, IsEvacuated: false }).ToList() is { Count: > 0 } men && men.All(IsAtExit);

    private static MissionEnding End(Stage stage)
    {
        var through = stage.Note(Through);
        if (through == 0 || !IsAnyoneLeft(stage) || stage.Note(Resolved) < Groups.Length)
        {
            return new MissionEnding(Success.Failed, "Kaltenried ist verloren", !IsAnyoneLeft(stage)
                ? "Vom Zug kommt niemand aus dem Dorf."
                : "Vom Ersten Zug ist niemand durchgekommen.", null, []);
        }
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        var after = stage.Platoon!.After(men, man => Vector2.Distance(man.Position, KaltenriedGround.RoadOut) < TakenAlong, "Kaltenried, 15. März");
        var seed = (uint)(101 + men.Sum(man => man.Id * (int)man.Condition.Wound) + through);
        var saved = Saved(stage);
        var text = (through switch
        {
            3 => "Alle drei Gruppen des Ersten Zugs sind durch.",
            2 => "Zwei Gruppen des Ersten Zugs sind durch. Die dritte fehlt.",
            _ => "Nur eine Gruppe des Ersten Zugs ist durch.",
        }) + (saved switch { 0 => "", 1 => " Einer der Verwundeten von der Kapelle lebt.", WoundedMen => " Alle vier Verwundeten von der Kapelle leben.", 2 => " Von den Verwundeten an der Kapelle leben zwei.", _ => " Von den Verwundeten an der Kapelle leben drei." });
        return new MissionEnding(through == Groups.Length ? Success.Full : Success.Partial, "Turnhalle in Brückmühl, 15. März, abends", text,
            after.Replenish(seed) with { FirstPlatoon = through, Rescued = saved }, Scene(men, after));
    }

    private static List<SceneLine> Scene(List<Soldier> men, Platoon after)
    {
        var roll = Roll(men, after);
        var scene = new List<SceneLine> { new(Soltau, StrengthOf(roll)) };
        if (IsBack(Cast.Wiebe))
        {
            scene.Add(new(Soltau, "Janek, war dein Bruder noch auf dem Hof?"));
            scene.Add(new("Wiebe", "Nein, der ist seit heute Mittag weg. Aber das Licht in der Küche war noch an."));
        }
        if (IsBack(Cast.Ahlers))
        {
            scene.Add(new("Ahlers", "Um diese Zeit nehme ich sonst Prüfungen ab. Metallbau, zweites Lehrjahr."));
            scene.Add(new(Soltau, "Und wer macht das jetzt?"));
            scene.Add(new("Ahlers", "Keiner. Drei von meinen Lehrlingen sitzen da drüben und putzen ihr Gewehr."));
            if (IsBack(Cast.Kolb))
            {
                scene.Add(new("Kolb", "Zeig mal den Fuß."));
                scene.Add(new("Ahlers", "Der geht."));
                scene.Add(new("Kolb", "Das habe ich nicht gefragt."));
            }
        }
        else scene.Add(new(Soltau, "Drei von denen da drüben hatten bei Ahlers Unterricht. Metallbau, zweites Lehrjahr."));
        return scene;

        bool IsBack(string name) => roll.Any(member => member.Name == name && member.Fate == Fate.Serving);
    }
}
