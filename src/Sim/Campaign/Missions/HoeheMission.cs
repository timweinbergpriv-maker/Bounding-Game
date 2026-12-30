using System.Numerics;
using static Bounding.Sim.Telling;

namespace Bounding.Sim;

/// <summary>
/// The first mission in which the platoon digs in: some minutes to build, then mortars on the top of the hill, then
/// the attack. Who lies beside the platoon and how soon and with what the enemy comes, the missions before have decided.
/// </summary>
internal static class HoeheMission
{
    private const int Player = 0;
    private const int Enemy = 1;
    private const float East = 0;

    private const string Alfa = "Alfa";
    private const string Bravo = "Bravo";
    private const string Echo = "Echo";
    private const string Foxtrot = "Foxtrot";
    private const string Engineers = "Golf";
    private static readonly (string Name, SquadType Type, Vector2 Place)[] Own =
    [
        (Alfa, SquadType.Rifle, new(184, 192)),
        (Bravo, SquadType.Rifle, new(184, 220)),
        ("Charlie", SquadType.MachineGun, new(174, 206)),
        ("Delta", SquadType.Medic, new(140, 212)),
        (Echo, SquadType.Rifle, new(176, 244)),
        (Foxtrot, SquadType.Rifle, new(178, 166)),
        (Engineers, SquadType.Engineer, new(164, 200)),
    ];

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Reinders = "Reinders";
    private const string ReindersRole = "Führer des Ersten Zugs";

    private const int TrenchWanted = 25;
    private const int BackTrenchWanted = 12;
    private const int NestPieces = 2;

    /// <summary>What is dug east of this belongs to the top of the hill, the rest to the slope behind it.</summary>
    private const float BehindTop = 154;
    private const float AlongRidge = 60;
    private const string Trench = "Graben";
    private const string BackTrench = "Hinterer Graben";
    private const string Nest = "MG-Stellung";

    /// <summary>Without a bridge they have to cross the river in boats, and that takes so many seconds longer.</summary>
    private const int LaterByBoat = 120;
    private const int FirstAttack = 330;
    private const int CarrierAt = 800;
    private const int LastAttack = 860;
    private const int AttackEnds = 1200;

    private const int LongestStandoff = 90;

    private const int ShellsWarned = 565;
    private const int ShellsFrom = 600;
    private const int ShellsUntil = 690;
    private const int SecondsBetweenShells = 1;
    private const float ShellScatter = 10;

    private const int MenToTake = 4;
    private const int SecondsToTake = 45;
    private const float TakenReach = 30;

    /// <summary>With fewer men than this nobody can hold the hill through the night, even when the attack is over.</summary>
    private const int LeastToHold = 10;
    private const string TooFew = "Zu wenige übrig";
    private const string TakenSince = "Kuppe besetzt seit";
    private const string Lost = "Kuppe verloren";
    private const string Held = "Kuppe gehalten";
    private const int SecondsAfterwards = 30;

    private const int GroupMen = 7;
    private const int LeastOfGroup = 3;
    private const string Recovered = "Genesene";
    private const string Carrier = "Transportpanzer";

    private static readonly Assault[] ByBridge =
    [
        new("Späher", SquadType.Rifle, 5, 240, new(392, 214), [new(330, 206), new(268, 200)]),
        new("Mitte 1", SquadType.Rifle, 7, FirstAttack, new(392, 190), [new(326, 186), new(280, 182), new(236, 188), HoeheGround.Top]),
        new("Süden 1", SquadType.Rifle, 7, FirstAttack + 15, new(392, 262), [new(330, 262), new(280, 256), new(236, 238), HoeheGround.Top]),
        new("MG 1", SquadType.MachineGun, 3, FirstAttack + 10, new(392, 222), [new(300, 213)]),
        new("Mitte 2", SquadType.Rifle, 7, 650, new(392, 200), [new(326, 200), new(264, 218), new(226, 210), HoeheGround.Top]),
        new("Norden 1", SquadType.Rifle, 7, 640, new(392, 104), [new(320, 100), new(256, 100), new(212, 116), new(192, 158), HoeheGround.Top]),
        new("Süden 2", SquadType.Rifle, 6, 665, new(392, 262), [new(320, 276), new(262, 282), new(218, 262), HoeheGround.Top]),
        new("MG 2", SquadType.MachineGun, 3, 655, new(392, 196), [new(300, 212), new(262, 226)]),
        new(Carrier, SquadType.Carrier, 3, CarrierAt, new(392, 253), [new(306, 274), new(262, 296), HoeheGround.RoadBend, new(214, 304)]),
        new("Norden 2", SquadType.Rifle, 7, LastAttack - 20, new(392, 110), [new(320, 106), new(250, 112), new(206, 132), new(188, 172), HoeheGround.Top]),
        new("Mitte 3", SquadType.Rifle, 7, LastAttack, new(392, 190), [new(318, 188), new(256, 184), new(222, 196), HoeheGround.Top]),
        new("Süden 3", SquadType.Rifle, 6, LastAttack + 10, new(392, 262), [new(320, 266), new(262, 262), new(220, 244), HoeheGround.Top]),
    ];

    /// <summary>The same without a vehicle and later.</summary>
    private static readonly Assault[] ByBoat = Later(ByBridge);

    private static Assault[] Later(Assault[] assaults) =>
        [.. assaults.Where(assault => assault.Name != Carrier).Select(assault => assault with { At = assault.At + LaterByBoat })];

    /// <summary>With the whole First Platoon in the north the enemy leaves that side alone and comes from the south instead, out of its reach.</summary>
    private static readonly Dictionary<string, Assault> AroundTheSouth = new()
    {
        ["Norden 1"] = new("Süden 4", SquadType.Rifle, 7, 680, new(392, 300), [new(320, 304), new(256, 310), new(204, 290), new(184, 252), HoeheGround.Top]),
        ["Norden 2"] = new("Süden 5", SquadType.Rifle, 7, LastAttack + 25, new(392, 300), [new(320, 304), new(256, 310), new(204, 290), new(184, 252), HoeheGround.Top]),
    };

    private static readonly Assault[] ByBridgeAroundTheSouth = [.. ByBridge.Select(assault => AroundTheSouth.GetValueOrDefault(assault.Name, assault))];
    private static readonly Assault[] ByBoatAroundTheSouth = Later(ByBridgeAroundTheSouth);

    public static Scenario Create() => new("mission_hoehe_mai", "Höhe 214", "Auf dem Berg über dem Tal eingraben und den ersten Angriff abwehren.", HoeheGround.Create, Deploy,
    [
        new Step("dig", "Grabt auf der Kuppe einen Graben und baut dort eine MG-Stellung, beides mit Blick nach Osten. Haltet dafür die rechte Maustaste auf dem Boden gedrückt und wählt aus, was gebaut wird. "
                + "Graben kann jeder Trupp, die MG-Stellung bauen nur die Pioniere, Trupp Golf.",
            DigInFront(),
            BuildNest(),
            DigBehind())
        {
            Marks = Places,
            Ends = stage => IsDecided(stage) || Time(stage) > FirstAttack,
            Next = stage => IsDecided(stage) ? "after" : null,
        },
        new Step("hold", "Die Torländer kommen von Osten den Hang herauf und wollen auf die Kuppe. Haltet sie dort auf. "
                + "Fallen Granaten auf die Kuppe, geht an den Hang westlich davon. Hören sie auf, müsst ihr sofort wieder nach vorn.",
            new Goal($"Die Kuppe halten, bis der Gegner aufgibt, mit mindestens {LeastToHold} Einsatzfähigen", stage => stage.Note(Held) != 0) { IsFailed = stage => stage.Note(Lost) != 0 },
            DigBehind())
        {
            Marks = Places,
            Ends = IsDecided,
        },
        new Step("after", "Der Einsatz ist gleich zu Ende.",
            new Goal("Sammeln", _ => false))
        {
            Ends = stage => stage.Clock > Decided(stage) + SecondsAfterwards,
        },
    ])
    {
        Meanwhile = Update,
        IsLost = stage => !IsAnyoneLeft(stage),
        Mission = new Mission("11. Mai, 5:20 Uhr. Dunst über dem Tal, der Boden ist weich.", Dahlke,
            [
                "Höhe 214 ist der letzte Berg vor der Ebene. Wer oben steht, sieht das ganze Tal bis Brückmühl. Deshalb steht ihr oben.",
                "Grabt euch auf der Kuppe ein, mit Blick nach Osten. Heute Vormittag werden sie angreifen. Wann genau, weiß ich nicht.",
                "Vorher schießen sie mit Mörsern auf die Kuppe, das machen sie jedes Mal so. Wenn die Zeit reicht, grabt am Hang dahinter einen zweiten Graben. Den können sie von unten nicht sehen.",
            ],
            [
                new MapNote("Torländer", new(372, 206), MapNoteKind.Enemy, [new(360, 204), new(290, 200), new(216, 204)]),
                new MapNote("Zweiter Zug", new(158, 176), MapNoteKind.Own),
                new MapNote("Kuppe", HoeheGround.Top),
                new MapNote("Hang dahinter", new(118, 230)),
                new MapNote("Forsthütte", HoeheGround.Hut),
            ], Squads: 7, End)
        {
            Situation = SituationOf,
            Status = Status,
        },
    };

    private static Goal DigInFront() => new($"Auf der Kuppe {TrenchWanted} Meter Graben ausheben", stage => stage.Note(Trench) >= TrenchWanted);
    private static Goal BuildNest() => new("Auf der Kuppe eine MG-Stellung bauen", stage => stage.Note(Nest) >= NestPieces);
    private static Goal DigBehind() => new($"Am Hang westlich der Kuppe {BackTrenchWanted} Meter Graben ausheben", stage => stage.Note(BackTrench) >= BackTrenchWanted) { IsOptional = true };

    private static IEnumerable<Mark> Places(Stage stage)
    {
        yield return new Mark(HoeheGround.Top, TakenReach, "Kuppe");
        if (Time(stage) is > ShellsWarned and < ShellsUntil) yield return new Mark(HoeheGround.BackSlope, 14, "Hier fallen keine Granaten");
        else if (stage.Note(BackTrench) < BackTrenchWanted) yield return new Mark(HoeheGround.BackSlope, 14, "Zweiter Graben");
    }

    /// <summary>What Dahlke has to add: who is left of the First Platoon, and whether the bridge still stands.</summary>
    private static Situation SituationOf(Platoon platoon)
    {
        var neighbours = (platoon.FirstPlatoon, platoon.Rescued) switch
        {
            (Platoon.Groups, _) => "Der Erste Zug liegt nördlich von euch am Wald, mit allen drei Gruppen. Dort kommt keiner durch, also werden sie es bei euch versuchen, von Osten und Südosten.",
            (2, _) => "Der Erste Zug liegt nördlich von euch am Wald, mit zwei Gruppen. Einen kleinen Angriff hält er dort auf, einen großen nicht.",
            (1, _) => "Vom Ersten Zug ist nur noch eine Gruppe übrig. Sie liegt nördlich von euch am Wald und wird eure Hilfe brauchen.",
            (_, 0) => "Den Ersten Zug gibt es zurzeit nicht mehr. Nördlich von euch am Wald liegt also niemand. Stellt dort selbst einen Trupp hin.",
            _ => "Vom Ersten Zug sind nur die da, die ihr in Kaltenried herausgeholt habt. Sie liegen nördlich von euch am Wald und können allein keinen Angriff aufhalten.",
        };
        if (platoon is { FirstPlatoon: > 0, Rescued: > 0 })
            neighbours += platoon.Rescued == 1
                ? " Einer der Verwundeten, die ihr in Kaltenried herausgeholt habt, ist wieder dabei."
                : " Auch die Verwundeten, die ihr in Kaltenried herausgeholt habt, sind wieder dabei.";
        return new Situation(
            [
                neighbours,
                platoon.HasBlownBridge
                    ? "Die Brücke in Brückmühl liegt im Fluss. Sie müssen mit Booten übersetzen, also kommen sie später und ohne Fahrzeuge."
                    : "Die Brücke in Brückmühl steht noch. Deshalb kommen sie früher und bringen einen Transportpanzer mit. Der muss über die Straße südlich der Kuppe. Eure Pioniere haben Panzerminen.",
            ],
            platoon.FirstPlatoon + platoon.Rescued > 0 ? [new MapNote("Erster Zug", HoeheGround.WoodEdge, MapNoteKind.Own)] : []);
    }

    private static void Deploy(Stage stage)
    {
        var platoon = stage.Platoon!;
        for (var i = 0; i < Own.Length; i++)
        {
            var men = platoon.Recruits(i);
            if (men.Count == 0) continue;
            stage.Add(Own[i].Name, Player, Own[i].Type, Own[i].Place, East, men);
            stage.GiveSmoke(Own[i].Name, platoon.Supplies.Smoke);
        }
        stage.PutDownAmmunition(Player, new Vector2(150, 206), 140);
        stage.PutDownAmmunition(Player, new Vector2(172, 214), 60);
        PlaceFirstPlatoon(stage, platoon);
    }

    /// <summary>The First Platoon has been there since yesterday, so its trench is ready.</summary>
    private static void PlaceFirstPlatoon(Stage stage, Platoon platoon)
    {
        List<(string Name, string Title, Recruit[] Men)> groups = [.. Enumerable.Range(0, platoon.FirstPlatoon).Select(i => (GroupOf(i), Titles[i],
            i == 0 ? (Recruit[])[new Recruit(Cast.Reinders, Experience.Seasoned), .. Somebody(GroupMen - 1)] : Somebody(GroupMen)))];
        if (platoon.Rescued > 0) groups.Add((Recovered, "Erster Zug, Genesene", Somebody(platoon.Rescued)));
        const float between = 14;
        for (var i = 0; i < groups.Count; i++)
        {
            var place = HoeheGround.WoodEdge + new Vector2(0, (i - (groups.Count - 1) / 2f) * between);
            for (var z = -4; z <= 4; z++) stage.Raise(Player, WorkKind.Trench, place + new Vector2(0, z));
            stage.AddAllies(groups[i].Name, groups[i].Title, SquadType.Rifle, place - new Vector2(3, 0), East, groups[i].Men);
            stage.Order(groups[i].Name, new Order(place, East, Freedom: Freedom.Tight));
        }
    }

    private static readonly string[] Titles = ["Erster Zug, 1. Gruppe", "Erster Zug, 2. Gruppe", "Erster Zug, 3. Gruppe"];

    private static string GroupOf(int number) => $"Erster {number + 1}";

    private static IEnumerable<Squad> First(Stage stage) => Enumerable.Range(0, Platoon.Groups).Select(GroupOf).Append(Recovered).Where(stage.Has).Select(name => stage[name]);

    private static bool IsBridgeUp(Stage stage) => !stage.Platoon!.HasBlownBridge;
    private static bool IsNorthClosed(Stage stage) => stage.Platoon!.FirstPlatoon == Platoon.Groups;

    private static Assault[] Enemies(Stage stage) => (IsBridgeUp(stage), IsNorthClosed(stage)) switch
    {
        (true, false) => ByBridge,
        (true, true) => ByBridgeAroundTheSouth,
        (false, false) => ByBoat,
        _ => ByBoatAroundTheSouth,
    };

    /// <summary>Seconds as the plan of the enemy counts them, the same whether he comes by the bridge or by boat.</summary>
    private static float Time(Stage stage) => stage.Clock - (IsBridgeUp(stage) ? 0 : LaterByBoat);

    private static void Update(Stage stage)
    {
        var second = (int)stage.Clock;
        if (stage.Note("Sekunde") == second) return;
        stage.Note("Sekunde", second);
        MeasureWorks(stage);
        if (!IsDecided(stage))
        {
            foreach (var enemy in Enemies(stage)) enemy.Update(stage);
            Shell(stage, second);
            WatchTop(stage, second);
        }
        Talk(stage, second);
    }

    private static bool IsDecided(Stage stage) => Decided(stage) != 0;
    private static int Decided(Stage stage) => Math.Max(stage.Note(Held), stage.Note(Lost));

    /// <summary>Counts what is finished. What was there stays counted, also when a bomb has filled it in.</summary>
    private static void MeasureWorks(Stage stage)
    {
        var works = stage.WorksOf(Player).Where(work => MathF.Abs(work.Z - HoeheGround.Top.Y) < AlongRidge).ToList();
        var (front, back) = (works.Count(work => IsTrench(work) && work.X >= BehindTop), works.Count(work => IsTrench(work) && work.X < BehindTop));
        stage.Note(Trench, Math.Max(stage.Note(Trench), front));
        stage.Note(BackTrench, Math.Max(stage.Note(BackTrench), back));
        stage.Note(Nest, Math.Max(stage.Note(Nest), works.Count(work => work.Kind == WorkKind.GunNest && work.X >= BehindTop)));

        static bool IsTrench(WorkState work) => work.Kind is WorkKind.Trench or WorkKind.Dugout;
    }

    /// <summary>The mortars know the top from the map. They aim at whoever is on it, and without anybody there at the ground itself.</summary>
    private static void Shell(Stage stage, int second)
    {
        var time = (int)Time(stage);
        if (time < ShellsFrom || time >= ShellsUntil || time % SecondsBetweenShells != 0) return;
        var random = new RandomStream((uint)(second * 31 + stage.Squads.Sum(squad => squad.Id)), Enemy);
        var men = stage.Squads.SelectMany(squad => squad.Fit).Where(man => man.Position.X > BehindTop && Vector2.Distance(man.Position, HoeheGround.Top) < AlongRidge).ToList();
        var target = men.Count > 0 && time % (3 * SecondsBetweenShells) != 0
            ? men[(int)(random.Next() * men.Count)].Position
            : HoeheGround.Top + new Vector2(8, (random.Next() - 0.5f) * 80);
        stage.Shell(Enemy, target + Formations.Direction(random.Next() * MathF.Tau) * ShellScatter * MathF.Sqrt(random.Next()));
    }

    private static void WatchTop(Stage stage, int second)
    {
        var (enemies, own) = (OnTop(stage.Enemies), OnTop(stage.Squads));
        if (enemies < MenToTake || own > 0) stage.Note(TakenSince, 0);
        else if (stage.Note(TakenSince) == 0) stage.Note(TakenSince, second);
        else if (second > stage.Note(TakenSince) + SecondsToTake)
        {
            stage.Note(Lost, second);
            return;
        }
        var time = Time(stage);
        // Both sides may lie on the top and get no further. In the end it belongs to the stronger one.
        if (time > AttackEnds + LongestStandoff && enemies > own)
        {
            stage.Note(Lost, second);
            return;
        }
        var isOver = time > AttackEnds && (enemies < MenToTake || time > AttackEnds + LongestStandoff)
            || time > LastAttack + 60 && stage.Enemies.All(squad => squad.Fit.All(man => man.Condition.Spirit == Spirit.Broken) || Vector2.Distance(squad.Centre, HoeheGround.Top) > 170);
        if (!isOver) return;
        var isEnough = FitMen(stage) >= LeastToHold;
        stage.Note(isEnough ? Held : Lost, second);
        if (!isEnough) stage.Note(TooFew, 1);
        foreach (var enemy in Enemies(stage).Where(enemy => enemy.HasCome(stage))) enemy.Withdraw(stage);
    }

    private static int FitMen(Stage stage) => stage.Squads.Sum(squad => squad.Fit.Count());

    private static int OnTop(IEnumerable<Squad> squads) =>
        squads.SelectMany(squad => squad.Fit).Count(man => man.Condition.Spirit != Spirit.Broken && Vector2.Distance(man.Position, HoeheGround.Top) < TakenReach);

    private static void Talk(Stage stage, int clock)
    {
        if (IsDecided(stage))
        {
            if (clock < Decided(stage) + 3) return;
            if (stage.Note(Held) != 0) FromCompany("held", "Sie ziehen sich den Hang hinunter zurück. Die Höhe bleibt bei uns. Kümmert euch um die Verwundeten.");
            else if (stage.Note(TooFew) != 0) FromCompany("too_few", "Ihr seid zu wenige, um die Höhe über Nacht zu halten. Nehmt eure Verwundeten mit und geht zurück an den Hang westlich davon.");
            else FromCompany("lost", "Der Gegner hat die Kuppe. Geht alle zurück an den Hang westlich davon.");
            return;
        }
        var time = Time(stage);
        if (clock > 3) FromSoltau("start", IsBridgeUp(stage)
            ? "Wir haben ungefähr fünf Minuten, bis der Gegner kommt. Grabt zuerst auf der Kuppe, dort seht ihr den ganzen Hang."
            : "Wir haben ungefähr sieben Minuten, bis der Gegner kommt. Grabt zuerst auf der Kuppe, dort seht ihr den ganzen Hang.");
        if (clock > 14) SayFrom(stage, Engineers, "engineers", "Eine MG-Stellung können nur wir Pioniere bauen. Schickt uns auf die Kuppe und sagt uns, wo sie hin soll.");
        if (clock > 28) TellAboutNorth(stage);
        if (clock > 44 && IsBridgeUp(stage)) SayFrom(stage, Engineers, "mines", "Wir haben Panzerminen dabei. Wenn wir sie südlich der Kuppe auf die Straße legen, kommt der Transportpanzer dort nicht vorbei.");
        if (stage.Note(Trench) >= TrenchWanted && stage.Note(BackTrench) < BackTrenchWanted && time < ShellsWarned)
            FromSoltau("trench", "Der Graben auf der Kuppe ist fertig. Grabt jetzt einen zweiten am Hang dahinter. Dort sind wir vor den Mörsern sicher.");
        if (stage.Note(Nest) >= NestPieces) SayFrom(stage, Engineers, "nest", "Die MG-Stellung ist fertig. Schickt unser MG hinein, das ist Trupp Charlie.");
        if (stage.IsInSight("Späher")) SayFrom(stage, Alfa, "scouts", "Gegner im Osten, unten am Hang. Es sind nur wenige, das sind Späher.");
        if (time > FirstAttack) SayFrom(stage, Bravo, "first", "Der Gegner greift an. Eine Gruppe kommt von Osten, eine von Südosten den Hang herauf.");
        if (time > ShellsWarned) FromCompany("shells", "Gleich fallen Granaten auf die Kuppe. Geht alle an den Hang westlich davon, bis es aufhört.");
        if (time > ShellsUntil + 4) FromSoltau("shells_over", "Der Beschuss ist vorbei. Alle zurück auf die Kuppe, jetzt kommt der nächste Angriff.");
        if (stage.IsInSight("Norden 1") || stage.IsInSight("Norden 2")) SayFrom(stage, Foxtrot, "north", "Gegner im Norden am Waldrand. Sie wollen von links auf die Kuppe.");
        if (stage.IsInSight("Süden 4") || stage.IsInSight("Süden 5")) SayFrom(stage, Echo, "south", "Gegner im Süden an der Straße. Sie wollen von rechts auf die Kuppe.");
        if (stage.IsInSight(Carrier)) SayFrom(stage, Echo, "carrier", "Ein Transportpanzer kommt auf der Straße von Südosten. Unsere Gewehre richten gegen ihn nichts aus, geht in Deckung.");
        if (stage.Has(Carrier) && stage[Carrier].Vehicle is null or { IsWreck: true }) SayFrom(stage, Engineers, "carrier_out", "Der Transportpanzer ist ausgeschaltet.");
        if (time > LastAttack + 20) FromCompany("last", IsNorthClosed(stage)
            ? "Sie schicken noch einmal drei Gruppen, eine von Osten und zwei von Südosten. Mehr haben sie heute nicht. Haltet die Kuppe."
            : "Sie schicken noch einmal drei Gruppen, von Norden, Osten und Südosten. Mehr haben sie heute nicht. Haltet die Kuppe.");
        if (stage.Note(TakenSince) != 0 && clock > stage.Note(TakenSince) + 3) FromSoltau("close", "Der Gegner ist auf der Kuppe, und von uns ist dort niemand mehr. Geht sofort zurück nach oben, sonst verlieren wir die Höhe.");
        if (time > ShellsUntil && FitMen(stage) < LeastToHold + 5) FromSoltau("few", "Wir haben kaum noch Leute. Mit weniger als zehn können wir die Höhe nicht halten. Holt alle in den Graben.");
        if (stage.Squads.SelectMany(squad => squad.Members).Any(man => !man.Condition.IsAlive))
            FromSoltau("first_fallen", "Einer von uns ist gefallen. Ich schreibe den Namen auf. Macht weiter.");
        if (stage.Platoon!.FirstPlatoon > 0 && First(stage).Sum(squad => squad.Fit.Count(man => man.Condition.Spirit != Spirit.Broken)) < LeastOfGroup)
            stage.Say("first_out", Company, "Der Erste Zug kann den Waldrand nicht mehr halten. Passt auf eure linke Seite auf, dort ist jetzt niemand mehr.", role: Dahlke);

        void FromSoltau(string id, string text) => stage.Say(id, Soltau, text, role: Deputy);
        void FromCompany(string id, string text) => stage.Say(id, Company, text, role: Dahlke);
    }

    private static void TellAboutNorth(Stage stage)
    {
        if (stage.Platoon!.FirstPlatoon > 0) stage.Say("neighbours", Reinders, "Hier Reinders, Erster Zug. Wir liegen links von euch am Waldrand und passen auf den Norden auf.", role: ReindersRole);
        else stage.Say("alone", Soltau, "Links von uns am Waldrand liegt kein ganzer Zug mehr. Lasst einen Trupp nach Norden schauen.", role: Deputy);
    }

    private static string Status(Stage stage)
    {
        if (stage.Note(Held) != 0) return "Der Gegner zieht sich zurück";
        if (stage.Note(TooFew) != 0) return "Ihr seid zu wenige für die Höhe";
        if (stage.Note(Lost) != 0) return "Der Gegner hat die Kuppe";
        if (stage.Note(TakenSince) != 0) return $"Der Gegner ist auf der Kuppe, noch {Math.Max(0, stage.Note(TakenSince) + SecondsToTake - (int)stage.Clock)} Sekunden";
        var time = (int)Time(stage);
        if (time < FirstAttack) return $"Der Angriff kommt in etwa {Clock(FirstAttack - time)}";
        if (time >= ShellsWarned && time < ShellsFrom) return $"Granaten auf die Kuppe in {Clock(ShellsFrom - time)}";
        if (time >= ShellsFrom && time < ShellsUntil) return "Granaten auf die Kuppe";
        return time < ShellsWarned ? "Erster Angriff" : time < LastAttack ? "Zweiter Angriff" : "Letzter Angriff";

        static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";
    }

    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Fit.Any());

    private static MissionEnding End(Stage stage)
    {
        if (!IsAnyoneLeft(stage)) return new MissionEnding(Success.Failed, "Höhe 214 ist verloren", "Vom Zug ist niemand mehr einsatzfähig.", null, []);
        var isHeld = stage.Note(Held) != 0;
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        var after = stage.Platoon!.After(men, man => isHeld || stage.Note(TooFew) != 0 || man.Position.X < BehindTop, "Höhe 214, 11. Mai");
        var hasBackTrench = stage.Note(BackTrench) >= BackTrenchWanted;
        var text = (isHeld, hasBackTrench) switch
        {
            (true, true) => "Die Höhe ist gehalten. Beide Gräben bleiben, ihr werdet sie noch brauchen.",
            (true, false) => "Die Höhe ist gehalten. Der Graben auf der Kuppe bleibt, ihr werdet ihn noch brauchen.",
            (false, true) => "Der Gegner sitzt auf der Kuppe. Ihr liegt im zweiten Graben am Hang dahinter, fünfzig Meter von ihm entfernt.",
            _ => "Der Gegner sitzt auf der Kuppe. Ihr liegt am Hang dahinter und fangt noch einmal an zu graben.",
        };
        var groups = Enumerable.Range(0, stage.Platoon.FirstPlatoon).Count(i => stage[GroupOf(i)].Fit.Count() >= LeastOfGroup);
        var seed = (uint)(307 + men.Sum(man => man.Id * (int)man.Condition.Wound) + groups);
        return new MissionEnding(isHeld ? Success.Full : Success.Partial, "Höhe 214, 11. Mai, abends", text,
            after.Replenish(seed) with { FirstPlatoon = groups, HoldsHill = isHeld, HillWorks = stage.WorksOf(Player) }, Scene(men, after, isHeld));
    }

    private static List<SceneLine> Scene(List<Soldier> men, Platoon after, bool isHeld)
    {
        var roll = Roll(men, after);
        var scene = new List<SceneLine> { new(Soltau, StrengthOf(roll)) };
        if (isHeld && IsBack(Cast.Wiebe))
        {
            scene.Add(new("Wiebe", "Von hier oben sieht man unser Dach."));
            scene.Add(new(Soltau, "Und?"));
            scene.Add(new("Wiebe", "Da hat jemand Heu gemacht. Im Mai. Das ist viel zu früh."));
        }
        if (IsBack(Cast.Ahlers))
        {
            scene.Add(new(Soltau, "Post ist da. Lorenz, für dich ein dicker Umschlag."));
            scene.Add(new("Ahlers", "Klassenarbeiten. Die Schule fragt, ob ich sie noch bewerten kann."));
            scene.Add(new(Soltau, "Und, kannst du?"));
            scene.Add(new("Ahlers", "Wenn mir einer einen roten Stift leiht."));
        }
        else scene.Add(new(Soltau, "Post ist auch da. Ich verteile sie morgen, heute schlafen alle schon."));
        return scene;

        bool IsBack(string name) => roll.Any(member => member.Name == name && member.Fate == Fate.Serving);
    }
}
