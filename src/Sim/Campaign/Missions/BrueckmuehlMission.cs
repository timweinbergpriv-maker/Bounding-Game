using System.Numerics;
using static Bounding.Sim.Telling;

namespace Bounding.Sim;

/// <summary>
/// The last bridge in the valley. The engineers need time to lay the charges, the First Platoon is late, and the enemy
/// gets stronger by the minute. When the bridge goes up is the player's decision alone.
/// </summary>
internal static class BrueckmuehlMission
{
    private const int Player = 0;
    private const float East = 0;

    private const string Alfa = "Alfa";
    private const string Bravo = "Bravo";
    private const string Engineers = "Golf";
    private static readonly (string Name, SquadType Type, Vector2 Place)[] Own =
    [
        (Alfa, SquadType.Rifle, new(236, 192)),
        (Bravo, SquadType.Rifle, new(236, 212)),
        ("Charlie", SquadType.MachineGun, new(180, 190)),
        ("Delta", SquadType.Medic, new(152, 203)),
        ("Echo", SquadType.Rifle, new(181, 222)),
        ("Foxtrot", SquadType.Rifle, new(181, 172)),
        (Engineers, SquadType.Engineer, new(158, 196)),
    ];

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Reinders = "Reinders";
    private const string ReindersRole = "Führer des Ersten Zugs";

    /// <summary>What the engineers need in seconds when nobody disturbs them. Others can do it too, at half the speed.</summary>
    private const int WorkNeeded = 300;
    private const float WorkReach = 17;
    private const int WorkersNeeded = 3;
    private const float TooHot = 30;
    private const string Work = "Arbeit";
    private const string Disturbed = "gestört seit";
    private const string Assigned = "Pioniere auf die Brücke geschickt";

    private const float ReindersLate = 360;
    private const float CompanyAsks = 610;
    private const float FirstComes = 830;
    private const float SecondsBetweenGroups = 14;
    private const int GroupMen = 7;
    private const int LeastOfGroup = 3;
    private const string Ordered = "Erster geschickt";

    /// <summary>West of here is the own bank.</summary>
    private static readonly float OwnBank = BrueckmuehlGround.Bridge.X;

    private const float AtBridge = 15;
    private const int MenToTake = 4;
    private const float SecondsToTake = 20;
    private const string TakenSince = "Brücke besetzt seit";
    private const string Lost = "Brücke verloren";
    private const string Blown = "Brücke gesprengt";
    private const string AcrossWhenBlown = "Erster drüben";
    private const float SecondsAfterwards = 34;

    private static readonly Assault[] Enemies =
    [
        new("Späher", SquadType.Rifle, 5, 90, new(392, 200), [new(318, 190), new(276, 176)]),
        new("Straße 1", SquadType.Rifle, 7, 210, new(392, 190), [new(330, 184), new(282, 178), new(244, 172), BrueckmuehlGround.EastEnd]),
        new("Mühle 1", SquadType.Rifle, 7, 225, new(392, 326), [new(330, 312), new(272, 280), new(242, 246), BrueckmuehlGround.EastEnd]),
        new("MG 1", SquadType.MachineGun, 3, 235, new(392, 202), [new(322, 201)]),
        new("Straße 2", SquadType.Rifle, 7, 460, new(392, 206), [new(330, 212), new(290, 222), new(252, 226), BrueckmuehlGround.EastEnd]),
        new("Norden 1", SquadType.Rifle, 7, 475, new(392, 120), [new(330, 134), new(276, 150), new(240, 168), BrueckmuehlGround.EastEnd]),
        new("Straße 3", SquadType.Rifle, 7, 650, new(392, 196), [new(330, 190), new(286, 196), new(248, 202), BrueckmuehlGround.EastEnd, BrueckmuehlGround.WestEnd]),
        new("MG 2", SquadType.MachineGun, 3, 660, new(392, 202), [new(322, 201), new(274, 201)]),
        new("Mühle 2", SquadType.Rifle, 7, 740, new(392, 326), [new(330, 312), new(272, 280), new(242, 246), BrueckmuehlGround.EastEnd, BrueckmuehlGround.WestEnd]),
        new("Straße 4", SquadType.Rifle, 8, 850, new(392, 196), [new(320, 200), new(262, 202), BrueckmuehlGround.EastEnd, BrueckmuehlGround.WestEnd, BrueckmuehlGround.Market]),
        new("Norden 2", SquadType.Rifle, 8, 920, new(392, 120), [new(330, 134), new(262, 160), BrueckmuehlGround.EastEnd, BrueckmuehlGround.WestEnd, BrueckmuehlGround.Market]),
        new("Mühle 3", SquadType.Rifle, 8, 990, new(392, 326), [new(318, 306), new(242, 246), BrueckmuehlGround.EastEnd, BrueckmuehlGround.WestEnd, BrueckmuehlGround.Market]),
        new("Straße 5", SquadType.Rifle, 8, 1060, new(392, 196), [new(320, 200), new(262, 202), BrueckmuehlGround.EastEnd, BrueckmuehlGround.WestEnd, BrueckmuehlGround.Market]),
        new("Straße 6", SquadType.Rifle, 8, 1130, new(392, 206), [new(320, 208), new(262, 202), BrueckmuehlGround.EastEnd, BrueckmuehlGround.WestEnd, BrueckmuehlGround.Market]),
    ];

    public static Scenario Create() => new("mission_brueckmuehl", "Brückmühl", "Die letzte Brücke im Tal sprengen, möglichst erst, wenn alle drüben sind.", BrueckmuehlGround.Create, Deploy,
    [
        new Step("charges", "Schickt die Pioniere auf die Brücke, dort setzen sie die Ladungen. Werden sie beschossen, müssen sie unterbrechen. "
                + "Haltet deshalb den Gegner am Ostufer auf, bei der Mühle und den Häusern.",
            new Goal("Die Ladungen an der Brücke setzen", IsCharged),
            WaitForFirst())
        {
            Marks = _ => [new Mark(BrueckmuehlGround.Bridge.Centre, WorkReach, "Brücke")],
            Ends = stage => IsCharged(stage) || IsDecided(stage),
            Next = stage => IsDecided(stage) ? "after" : null,
        },
        new Step("decide", "Die Ladungen sitzen. Ihr sprengt mit dem Knopf hier unten, wann ihr wollt. Der Erste Zug kommt von Norden am Ostufer entlang und muss über diese Brücke. "
                + "Steht der Gegner erst auf der Brücke, ist sie verloren.",
            new Goal("Die Brücke sprengen, bevor der Gegner sie nimmt", stage => stage.Note(Blown) != 0) { IsFailed = stage => stage.Note(Lost) != 0 },
            WaitForFirst())
        {
            Marks = stage => stage.Note(Blown) != 0 ? [] : [new Mark(BrueckmuehlGround.Bridge.Centre, WorkReach, "Brücke")],
            Ends = IsDecided,
        },
        new Step("after", "Sammelt euch am Westufer. Der Einsatz ist gleich zu Ende.",
            new Goal("Zurück auf die Höhe im Westen", _ => false))
        {
            Ends = stage => stage.Clock > Decided(stage) + SecondsAfterwards,
        },
    ])
    {
        Meanwhile = Update,
        IsLost = stage => !IsAnyoneLeft(stage),
        Mission = new Mission("3. April, 16:14 Uhr. Klar und kalt.", Dahlke,
            [
                "Das ist die letzte Brücke im Tal, die noch steht. Heute Abend soll sie nicht mehr stehen.",
                "Thalers Pioniere brauchen etwa fünf Minuten auf der Brücke, in denen keiner auf sie schießt. Solange braucht ihr Leute am anderen Ufer.",
                "Der Erste Zug ist noch drüben. Reinders sagt, er ist um zwanzig nach vier hier. Das hat er gestern auch gesagt.",
                "Ihr sprengt, wenn der Erste durch ist. Ihr sprengt auch, wenn er nicht durch ist und die Torländer an der Brücke stehen. Wann das ist, seht ihr besser als ich.",
            ],
            [
                new MapNote("Torländer", new(352, 214), MapNoteKind.Enemy, BrueckmuehlGround.Road[..4]),
                new MapNote("Zweiter Zug", new(140, 236), MapNoteKind.Own),
                new MapNote("Erster Zug", new(268, 26), MapNoteKind.Own, BrueckmuehlGround.BankRoad),
                new MapNote("Brücke", new(200, 186)),
                new MapNote("Mühle", new(222, 240)),
                new MapNote("Zur Höhe", new(30, 206)),
            ], Squads: 7, End)
        {
            Status = Status,
            Actions =
            [
                new MissionAction("Sprengen", "Sprengt die Brücke. Danach kommt niemand mehr hinüber, auch keiner von euch.", stage => IsCharged(stage) && !IsDecided(stage), Blow) { Doubt = Doubt },
            ],
        },
    };

    private static Goal WaitForFirst() => new("Den Ersten Zug über die Brücke lassen", stage => stage.Note(AcrossWhenBlown) != 0 || HasFirstPassed(stage))
    {
        IsOptional = true,
        IsFailed = IsDecided,
    };

    private static void Deploy(Stage stage)
    {
        for (var i = 0; i < Own.Length; i++)
        {
            var men = stage.Platoon!.Recruits(i);
            if (men.Count == 0) continue;
            stage.Add(Own[i].Name, Player, Own[i].Type, Own[i].Place, East, men);
            stage.GiveSmoke(Own[i].Name, stage.Platoon.Supplies.Smoke);
        }
        stage.PutDownAmmunition(Player, new Vector2(152, 206), 120);
        stage.PutDownAmmunition(Player, new Vector2(232, 205), 60);
    }

    private static void Update(Stage stage)
    {
        var second = (int)stage.Clock;
        if (stage.Note("Sekunde") == second) return;
        stage.Note("Sekunde", second);
        foreach (var enemy in Enemies) enemy.Update(stage);
        LayCharges(stage, second);
        LeadFirstPlatoon(stage, second);
        WatchBridge(stage, second);
        Talk(stage, second);
    }

    private static bool IsCharged(Stage stage) => stage.Note(Work) >= WorkNeeded;
    private static bool IsDecided(Stage stage) => Decided(stage) != 0;
    private static int Decided(Stage stage) => Math.Max(stage.Note(Blown), stage.Note(Lost));

    private static void LayCharges(Stage stage, int second)
    {
        if (IsCharged(stage) || IsDecided(stage)) return;
        var engineers = Workers(stage.Has(Engineers) ? [stage[Engineers]] : []);
        var isExpert = engineers.Count >= WorkersNeeded;
        var men = isExpert ? engineers : AreEngineersOut(stage) ? Workers(stage.Squads) : [];
        if (men.Count < WorkersNeeded)
        {
            CallBack(stage, second);
            return;
        }
        if (men.Average(man => man.Condition.Suppression) > TooHot)
        {
            if (stage.Note(Disturbed) == 0) stage.Note(Disturbed, second);
            if (second > stage.Note(Disturbed) + 4) SayStopped(stage);
            return;
        }
        stage.Note(Disturbed, 0);
        SayFrom(stage, Engineers, "begun", "Wir setzen jetzt die Ladungen an die Brückenpfeiler.");
        if (isExpert || second % 2 == 0) stage.Note(Work, stage.Note(Work) + 1);
        if (stage.Note(Work) >= WorkNeeded / 2) SayFrom(stage, Engineers, "half", "Die Hälfte der Ladungen sitzt.");
        if (IsCharged(stage)) SayFrom(stage, Engineers, "charged", "Alle Ladungen sitzen. Ab jetzt könnt ihr die Brücke jederzeit sprengen.");
    }

    /// <summary>Under fire they run for cover off the bridge. As long as they are not sent elsewhere they come back as soon as it is quieter.</summary>
    private static void CallBack(Stage stage, int second)
    {
        if (!stage.Has(Engineers) || AreEngineersOut(stage)) return;
        var squad = stage[Engineers];
        if (squad.Order is { } order) stage.Note(Assigned, Vector2.Distance(order.Target, BrueckmuehlGround.Bridge.Centre) < WorkReach ? 1 : 0);
        if (stage.Note(Assigned) == 0 || stage.Note(Work) == 0) return;
        if (squad.IsInCombat) SayStopped(stage);
        if (second % 15 == 0 && squad.Fit.Average(man => man.Condition.Suppression) <= TooHot) stage.Order(Engineers, new Order(BrueckmuehlGround.Bridge.Centre, Approach: Approach.Fast));
    }

    private static void SayStopped(Stage stage) =>
        SayFrom(stage, Engineers, "stopped", "Wir liegen auf der Brücke unter Feuer und können nicht weiterarbeiten. Vertreibt den Gegner am Ostufer.");

    private static List<Soldier> Workers(IEnumerable<Squad> squads) =>
        [.. squads.SelectMany(squad => squad.Fit).Where(man => man.Condition.Spirit != Spirit.Broken && Vector2.Distance(man.Position, BrueckmuehlGround.Bridge.Centre) < WorkReach)];

    private static bool AreEngineersOut(Stage stage) => !stage.Has(Engineers) || stage[Engineers].Fit.Count(man => man.Condition.Spirit != Spirit.Broken) < WorkersNeeded;

    /// <summary>The First Platoon comes late, in as many groups as got through Kaltenried.</summary>
    private static void LeadFirstPlatoon(Stage stage, int second)
    {
        for (var i = 0; i < stage.Platoon!.FirstPlatoon; i++)
        {
            var name = GroupOf(i);
            if (!stage.Has(name))
            {
                if (second < FirstComes + i * SecondsBetweenGroups || IsDecided(stage)) return;
                stage.AddAllies(name, Titles[i], SquadType.Rifle, BrueckmuehlGround.QuarryRoad, MathF.PI / 2,
                    i == 0 ? [new Recruit(Cast.Reinders, Experience.Seasoned), .. Somebody(GroupMen - 1)] : Somebody(GroupMen));
                Send(stage, name, BrueckmuehlGround.EastEnd);
                continue;
            }
            var place = stage[name].Centre;
            if (stage.Note(Blown) != 0 && place.X > OwnBank)
            {
                if (stage.IsFirst($"{name} zurück")) Send(stage, name, BrueckmuehlGround.QuarryRoad);
                continue;
            }
            var isOver = stage.Note($"{name} {Ordered}") != 0;
            if (!isOver && stage.IsAt(name, BrueckmuehlGround.EastEnd, 20)) stage.Note($"{name} {Ordered}", 1);
            else if (second % 20 != 0 || place.X < OwnBank - 12) continue;
            // One after the other they go on through the town.
            Send(stage, name, stage.Note($"{name} {Ordered}") != 0 ? BrueckmuehlGround.Market + new Vector2(-14 * i, 0) : BrueckmuehlGround.EastEnd);
        }
    }

    private static readonly string[] Titles = ["Erster Zug, 1. Gruppe", "Erster Zug, 2. Gruppe", "Erster Zug, 3. Gruppe"];

    private static string GroupOf(int number) => $"Erster {number + 1}";

    private static IEnumerable<Squad> First(Stage stage) => Enumerable.Range(0, stage.Platoon!.FirstPlatoon).Select(GroupOf).Where(stage.Has).Select(name => stage[name]);

    /// <summary>Those of the First Platoon who are still on their way. Whoever has run off or can only crawl does not come any more.</summary>
    private static int FirstStillEast(Stage stage) =>
        First(stage).SelectMany(squad => squad.Fit).Count(man => man.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken } && man.Position.X > OwnBank);

    private static bool HasFirstCome(Stage stage) => stage.Has(GroupOf(stage.Platoon!.FirstPlatoon - 1));

    /// <summary>Everybody who can still come is over, and there is somebody.</summary>
    private static bool HasFirstPassed(Stage stage) => HasFirstCome(stage) && FirstStillEast(stage) == 0 && GroupsAcross(stage) > 0;

    private static int GroupsAcross(Stage stage) => First(stage).Count(squad => squad.Fit.Count(man => man.Position.X < OwnBank) >= LeastOfGroup);

    private static void WatchBridge(Stage stage, int second)
    {
        if (IsDecided(stage)) return;
        // Nobody is left who could lay the charges.
        if (!IsCharged(stage) && stage.Squads.Sum(squad => squad.Fit.Count()) < WorkersNeeded) stage.Note(Lost, second);
        var enemies = Near(stage.Enemies, AtBridge);
        var isTaken = enemies >= MenToTake && Near(stage.Squads, AtBridge + 6) == 0 && enemies > First(stage).SelectMany(squad => squad.Fit).Count(man => Vector2.Distance(man.Position, BrueckmuehlGround.Bridge.Centre) < AtBridge);
        if (!isTaken) stage.Note(TakenSince, 0);
        else if (stage.Note(TakenSince) == 0) stage.Note(TakenSince, second);
        else if (second > stage.Note(TakenSince) + SecondsToTake) stage.Note(Lost, second);
    }

    private static int Near(IEnumerable<Squad> squads, float reach) =>
        squads.SelectMany(squad => squad.Fit).Count(man => man.Condition.Spirit != Spirit.Broken && Vector2.Distance(man.Position, BrueckmuehlGround.Bridge.Centre) < reach);

    private static void Blow(Stage stage)
    {
        stage.Note(AcrossWhenBlown, HasFirstPassed(stage) ? 1 : 0);
        stage.Note(Blown, (int)stage.Clock);
        stage.Blow(BrueckmuehlGround.Bridge);
    }

    /// <summary>Who would be cut off or go up with the bridge.</summary>
    private static string? Doubt(Stage stage)
    {
        var own = stage.Squads.SelectMany(squad => squad.Members).Count(man => man.Condition is { IsAlive: true, IsEvacuated: false } && man.Position.X > OwnBank);
        var isFirstMissing = !HasFirstPassed(stage);
        return (own, isFirstMissing) switch
        {
            (0, false) => null,
            (0, true) => "Der Erste Zug ist noch nicht drüben. Er kommt dann nicht mehr über den Fluss.",
            (1, false) => "Einer von euch ist noch auf der Brücke oder am Ostufer.",
            (_, false) => $"{own} von euch sind noch auf der Brücke oder am Ostufer.",
            (1, true) => "Einer von euch und der Erste Zug sind noch nicht drüben.",
            _ => $"{own} von euch und der Erste Zug sind noch nicht drüben.",
        };
    }

    private static void Talk(Stage stage, int clock)
    {
        if (IsDecided(stage))
        {
            TalkAfterwards(stage, clock - Decided(stage));
            return;
        }
        if (clock > 3) SayFrom(stage, Engineers, "start", "Schickt uns auf die Brücke, dann setzen wir die Ladungen. Das dauert fünf Minuten. Wenn auf uns geschossen wird, müssen wir unterbrechen.");
        if (!IsCharged(stage) && AreEngineersOut(stage)) FromSoltau("others", "Von den Pionieren kann keiner mehr weiterarbeiten. Schickt einen anderen Trupp auf die Brücke, der braucht doppelt so lange.");
        if (clock > ReindersLate) FromReinders("late", "Hier Reinders, Erster Zug. Wir schaffen es nicht bis zwanzig nach vier. Wir sind noch im Norden am Steinbruch, das dauert etwa acht Minuten.");
        if (clock > ReindersLate + 14) SayFrom(stage, Bravo, "late_answer", "Der Erste Zug kommt von Norden am Ostufer entlang. So lange müssen wir die Häuser drüben halten.");
        if (clock > CompanyAsks) FromCompany("ask", "Wartet ihr noch auf den Ersten Zug? Wenn der Gegner an der Brücke steht, wird gesprengt.");
        if (clock > CompanyAsks + 9) FromSoltau("ask_answer", "Wir warten noch. Solange der Gegner nicht auf die Brücke kommt, halten wir.");
        if (Near(stage.Enemies, 45) >= 3)
            SayFrom(stage, Alfa, "close", "Der Gegner steht am Ostufer direkt vor der Brücke. Wenn er sie besetzt, können wir sie nicht mehr sprengen.");
        if (!HasFirstCome(stage)) return;
        FromReinders("coming", "Hier Reinders. Wir kommen jetzt von Norden am Ostufer entlang zur Brücke. Nicht auf uns schießen.");
        if (HasFirstPassed(stage)) FromReinders("passed", "Hier Reinders. Alle, die noch da sind, sind über die Brücke. Von uns kommt keiner mehr.");
        else if (FirstStillEast(stage) == 0) FromCompany("first_lost", "Vom Ersten Zug meldet sich niemand mehr. Wartet nicht länger auf ihn.");

        void FromSoltau(string id, string text) => stage.Say(id, Soltau, text, role: Deputy);
        void FromReinders(string id, string text) => stage.Say(id, Reinders, text, role: ReindersRole);
        void FromCompany(string id, string text) => stage.Say(id, Company, text, role: Dahlke);
    }

    private static void TalkAfterwards(Stage stage, int since)
    {
        if (stage.Note(Blown) == 0)
        {
            stage.Say("bridge_lost", Company, "Der Gegner hat die Brücke. Geht alle zurück auf die Höhe westlich vom Ort.", role: Dahlke);
            return;
        }
        if (since > 4) SayFrom(stage, Engineers, "blown", "Die Brücke ist gesprengt. Hier kommt niemand mehr über den Fluss.");
        if (stage.Note(AcrossWhenBlown) != 0 || HasFirstCome(stage) && FirstStillEast(stage) == 0) return;
        if (since > 12) stage.Say("blown_early", Reinders, "Hier Reinders. Wir haben die Explosion gehört. Über die Brücke kommen wir nicht mehr, wir versuchen es weiter nördlich.", role: ReindersRole);
        if (since > 23) stage.Say("boat", Company, "Verstanden, Reinders. Am Wehr nördlich vom Ort liegt ein Boot für euch.", role: Dahlke);
    }

    private static string Status(Stage stage)
    {
        if (stage.Note(Blown) != 0) return "Die Brücke ist gesprengt";
        if (stage.Note(Lost) != 0) return "Der Gegner hat die Brücke";
        if (!IsCharged(stage)) return stage.Note(Work) == 0 ? "Noch keine Ladung gesetzt" : $"Ladungen zu {stage.Note(Work) * 100 / WorkNeeded} % gesetzt";
        return HasFirstPassed(stage) ? "Der Erste Zug ist drüben"
            : HasFirstCome(stage) ? "Der Erste Zug kommt zur Brücke"
            : "Ladungen sitzen, der Erste Zug fehlt noch";
    }

    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Fit.Any());

    private static MissionEnding End(Stage stage)
    {
        if (!IsAnyoneLeft(stage)) return new MissionEnding(Success.Failed, "Brückmühl ist verloren", "Vom Zug ist niemand mehr einsatzfähig.", null, []);
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        var after = stage.Platoon!.After(men, man => man.Position.X < OwnBank, "Brückmühl, 3. April");
        var isBlown = stage.Note(Blown) != 0;
        var across = isBlown && stage.Note(AcrossWhenBlown) == 0 ? 0 : GroupsAcross(stage);
        var text = (isBlown, across) switch
        {
            (true, > 0) => "Die Brücke liegt im Fluss, und der Erste Zug ist drüben.",
            (true, _) => "Die Brücke liegt im Fluss. Der Erste Zug ist noch auf der anderen Seite.",
            (false, > 0) => "Die Brücke steht noch, und der Gegner hat sie. Der Erste Zug ist drüben.",
            _ => "Die Brücke steht noch, und der Gegner hat sie. Der Erste Zug ist nicht herübergekommen.",
        };
        var seed = (uint)(211 + men.Sum(man => man.Id * (int)man.Condition.Wound) + across);
        return new MissionEnding(isBlown && across > 0 ? Success.Full : Success.Partial, "Westufer, 3. April, abends", text,
            after.Replenish(seed) with { FirstPlatoon = across, HasBlownBridge = isBlown }, Scene(men, after));
    }

    private static List<SceneLine> Scene(List<Soldier> men, Platoon after)
    {
        var roll = Roll(men, after);
        var scene = new List<SceneLine> { new(Soltau, StrengthOf(roll)) };
        if (!roll.Any(member => member.Name == Cast.Thaler && member.Fate == Fate.Serving)) return scene;
        scene.Add(new("Thaler", "Die haben den Stollen übrigens offen gelassen. Das Wasser läuft wie immer."));
        scene.Add(new(Soltau, "Woher weißt du das?"));
        scene.Add(new("Thaler", "Man hört das am Fluss. Der wäre sonst höher."));
        scene.Add(new(Soltau, "Dann schlaf jetzt."));
        return scene;
    }
}
