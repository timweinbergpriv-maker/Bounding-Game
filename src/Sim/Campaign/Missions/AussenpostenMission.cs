using System.Numerics;
using static Bounding.Sim.Fighting;
using static Bounding.Sim.Telling;

namespace Bounding.Sim;

/// <summary>
/// An outpost in front of the own line that can only be reached at night. For two nights the platoon carries crates there,
/// in the third it relieves the men. The enemy looks for whoever is out with drones, and lies in wait where the
/// player went the night before.
/// </summary>
internal static class AussenpostenMission
{
    private const int Player = 0;
    private const int Enemy = 1;
    private const float East = 0;
    private const float West = MathF.PI;

    private const string Alfa = "Alfa";
    private const string Bravo = "Bravo";
    private const string Echo = "Echo";
    private const string Jammer = "Hotel";

    private static readonly (string Name, SquadType Type, Vector2 Place)[] Own =
    [
        (Alfa, SquadType.Rifle, new(94, 202)),
        (Bravo, SquadType.Rifle, new(94, 222)),
        ("Charlie", SquadType.MachineGun, new(98, 212)),
        ("Delta", SquadType.Medic, new(74, 224)),
        (Echo, SquadType.Rifle, new(88, 176)),
        ("Foxtrot", SquadType.Rifle, new(90, 254)),
        ("Golf", SquadType.Engineer, new(66, 206)),
        (Jammer, SquadType.Jammer, new(84, 206)),
    ];

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Sievers = "Sievers";
    private const string SieversRole = "Führer des Außenpostens";

    private const string Garrison = "Posten";
    private const int GarrisonMen = 8;

    private const int Nights = 3;
    private const int LastNight = 3;
    private const string Night = "Nacht";
    private const string NightSince = "Nacht seit";
    private const int NightSeconds = 540;
    private const int DawnSeconds = 45;
    private const int SecondsWarned = 120;

    private const int CratesPerNight = 3;
    private const int LeastCrates = 4;
    private const int LeastCarriers = 2;
    private const float DepotReach = 14;
    private const float CrateReach = 8;
    private const float OutpostReach = 20;
    private const string Delivered = "Kisten gesamt";

    /// <summary>For every crate that is missing in the morning so many of the outpost are out of action by the evening.</summary>
    private const int LossesPerCrate = 2;
    private const int LeastGarrison = 2;
    private const int MagazinesPerCrate = 40;

    /// <summary>More people than this out in the open are heard, and the enemy's mortars find them.</summary>
    private const int MostOutside = 20;
    private const int SecondsUntilHeard = 25;
    private const int SecondsBetweenBombs = 5;
    private const string LoudSince = "Zu laut seit";

    private const float NearOutpost = 268;

    /// <summary>Halfway, where it shows which way somebody takes.</summary>
    private const float Halfway = 200;

    private enum Way : byte
    {
        Wood,
        Road,
        Ditch,
    }

    /// <summary>Where the enemy lies in wait on each of the ways, and where he looks from there.</summary>
    private static readonly Vector2[] Ambushes = [new(212, 104), new(222, 206), new(224, 300)];

    private const float WoodEnds = 150;
    private const float DitchBegins = 256;
    private const string WayBefore = "Weg letzte Nacht";
    private const string WayNow = "Weg diese Nacht";
    private const int AmbushMen = 6;
    private const int SecondAmbushMen = 4;

    /// <summary>Whoever takes the same way night after night finds more of them there each time.</summary>
    private const string SameWay = "Nächte auf demselben Weg";
    private const int MorePerNight = 3;

    private static readonly Vector2 Pilots = new(430, 120);
    private const int DronesFrom = 60;
    private const int SecondsPerWatch = 105;
    private const int SecondsPerStrike = 20;
    private const int SecondsFresh = 8;
    private static readonly Vector2[] Watched = [new(180, 202), new(214, 302), new(196, 100)];

    private const int AttackAt = 330;
    private const int AttackMen = 5;
    private const int AfterRelief = 70;
    private const int LongestAttack = 220;
    private const int LeastOfSquad = 3;

    private const int LeastRelief = 5;
    private const int LeastHolding = 3;
    private const string Relief = "Abgelöst seit";
    private const string Lost = "Posten verloren";
    private const string LostSince = "Gegner am Posten seit";
    private const int SecondsToLose = 25;
    private const string Held = "Posten gehalten";
    private const string Home = "Vom Posten zurück";
    private const string Ended = "Einsatz zu Ende";
    private const int SecondsAfterwards = 20;

    public static Scenario Create() => new("mission_aussenposten_november", "Außenposten, November", "Einen abgeschnittenen Posten drei Nächte lang versorgen und ablösen.", AussenpostenGround.Create, Deploy,
    [
        Carry("first", 1, "Erste Nacht. Bringt drei Kisten vom Hof zum Außenposten in der alten Ziegelei, 200 Meter östlich von euch. "
            + "Schickt einen Trupp zu den Kisten am Hof, er nimmt dort eine mit. Geht mit höchstens zwanzig Leuten hinaus, sonst hört euch der Gegner."),
        Carry("second", 2, "Zweite Nacht. Der Posten braucht wieder drei Kisten. Der Gegner hat gemerkt, wo ihr gestern gegangen seid, und wartet dort heute wahrscheinlich. "
            + "Nehmt einen anderen Weg."),
        new Step("third", "Dritte Nacht. Heute löst ihr die Leute auf dem Posten ab. Bringt einen Trupp mit mindestens fünf Einsatzfähigen hin und drückt dann „Posten ablösen“. "
                + "Die Abgelösten gehen auf dem Weg zurück, auf dem ihr gekommen seid. Haltet ihn frei.",
            new Goal("Den Posten ablösen", stage => stage.Note(Relief) != 0) { IsFailed = stage => stage.Note(Ended) != 0 && stage.Note(Relief) == 0 },
            new Goal("Den Posten bis zum Morgen halten", stage => stage.Note(Held) != 0) { IsFailed = stage => stage.Note(Ended) != 0 && stage.Note(Held) == 0 })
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
        Mission = new Mission("18. November, 22:10 Uhr. Klar und kalt, kein Mond.", Dahlke,
            [
                "Vor unserer Linie liegt eine alte Ziegelei. Darin sitzen acht Leute vom Dritten Zug unter Sievers. Von dort sieht man, wenn der Gegner etwas vorhat, deshalb wollen wir sie behalten.",
                "Am Tag kommt niemand hin, die Drohnen sehen jeden, der sich bewegt. Ihr geht nachts. Zwei Nächte lang bringt ihr je drei Kisten mit Munition, Wasser und Essen hin. In der dritten Nacht löst ihr Sievers und die anderen ab.",
                "Es gibt drei Wege. Durch den Wald im Norden sehen euch die Drohnen nicht, aber er ist lang. Die Straße in der Mitte ist kurz und ganz offen. Im Süden führt ein trockener Graben hin, darin seid ihr halb verdeckt.",
                "Der Gegner merkt sich, wo ihr geht. Nehmt nicht zweimal denselben Weg. Und nehmt nicht alle mit: Mehr als zwanzig Leute hört man über das ganze Feld, dann schießen seine Mörser.",
                "Ihr bekommt zwei Leute mit einem Störsender dazu, Rufname Hotel. Im Umkreis von sechzig Metern um sie stürzen Drohnen ab. Bei Tagesanbruch müsst ihr wieder hier sein oder auf dem Posten.",
            ],
            [
                new MapNote("Zweiter Zug", new(70, 222), MapNoteKind.Own),
                new MapNote("Ziegelei", AussenpostenGround.Outpost + new Vector2(4, 12), MapNoteKind.Own),
                new MapNote("Wald", new(178, 84), Way: AussenpostenGround.WoodTrack),
                new MapNote("Straße", new(176, 186), Way: [new(100, 210), new(200, 197), new(278, 194)]),
                new MapNote("Trockener Graben", new(176, 324), Way: AussenpostenGround.Ditch),
                new MapNote("Torländer", new(410, 190), MapNoteKind.Enemy),
            ], Squads: 7, End)
        {
            Situation = SituationOf,
            Status = Status,
            Actions =
            [
                new MissionAction("Bis zur nächsten Nacht warten", "Ihr ruht euch am Tag aus. Weiter geht es, wenn es wieder dunkel ist.",
                    stage => stage.Note(Night) < LastNight && Seconds(stage) < NightSeconds && CratesOf(stage) == CratesPerNight && Outside(stage) == 0,
                    stage => EndNight(stage, (int)stage.Clock)),
                new MissionAction("Posten ablösen", "Euer Trupp bleibt auf dem Posten. Sievers und die anderen gehen zurück.",
                    stage => stage.Note(Night) == LastNight && stage.Note(Relief) == 0 && stage.Note(Ended) == 0 && ReliefSquad(stage) is not null,
                    stage => stage.Note(Relief, (int)stage.Clock)),
            ],
        },
    };

    private static Step Carry(string id, int night, string text) => new(id, text,
        new Goal("Drei Kisten zum Posten bringen", stage => stage.Note(Night) == night && CratesOf(stage) == CratesPerNight) { IsFailed = stage => stage.Note(Night) != night },
        new Goal("Vor dem Hellwerden zurück am Hof oder auf dem Posten sein", stage => stage.Note(Night) != night) { IsOptional = true })
    {
        Marks = Places,
        Ends = stage => stage.Note(Night) != night || stage.Note(Ended) != 0,
        Next = stage => stage.Note(Ended) != 0 ? "after" : null,
    };

    private static Situation SituationOf(Platoon platoon) => new(
        [
            platoon.VillageTaken switch
            {
                3 => "Weil ihr im September ganz Kaltenried genommen habt, ist der Gegner hier weit weg. Rechnet mit einer Gruppe, die euch auflauert.",
                2 => "Der Gegner sitzt noch im Osten von Kaltenried und schickt von dort Leute vor. Rechnet ab der zweiten Nacht mit zwei Gruppen, die euch auflauern.",
                _ => "Der Gegner hat fast ganz Kaltenried und kommt nachts bis an unsere Linie. Rechnet jede Nacht mit zwei starken Gruppen, die euch auflauern.",
            },
        ], []);

    private static void Deploy(Stage stage)
    {
        var platoon = stage.Platoon!;
        for (var i = 0; i < Own.Length; i++)
        {
            var men = Own[i].Name == Jammer ? Somebody(2) : platoon.Recruits(i);
            if (men.Count == 0) continue;
            stage.Add(Own[i].Name, Player, Own[i].Type, Own[i].Place, East, men);
            stage.GiveSmoke(Own[i].Name, Math.Max(platoon.Supplies.Smoke, 1));
        }
        for (var z = 184; z <= 200; z++) stage.Raise(Player, WorkKind.Trench, new Vector2(310, z));
        for (var z = 181; z <= 201; z += 5) stage.Raise(Player, WorkKind.DroneNet, new Vector2(309, z));
        stage.AddAllies(Garrison, "Außenposten, Dritter Zug", SquadType.Rifle, AussenpostenGround.Outpost + new Vector2(16, -10), East, [new Recruit(Sievers, Experience.Seasoned), .. Somebody(GarrisonMen - 1)]);
        stage.Order(Garrison, new Order(new Vector2(309, 194), East, Freedom: Freedom.Tight));
        stage.PutDownAmmunition(Player, AussenpostenGround.Depot, 260);
        stage.Note(WayBefore, (int)Way.Road + 1);
        BeginNight(stage, 1, 0);
    }

    private static int Seconds(Stage stage) => (int)stage.Clock - stage.Note(NightSince);
    private static string AmbushOf(int night, int number) => $"Hinterhalt {night}.{number}";
    private static string GunOf(int night) => $"MG {night}";
    private static string PilotsOf(int night) => $"Drohnen {night}";
    private static string AttackOf(int night) => $"Angriff {night}";

    private static void BeginNight(Stage stage, int night, int second)
    {
        stage.Note(Night, night);
        stage.Note(NightSince, second);
        stage.Note(LoudSince, 0);
        for (var i = 0; i < CratesPerNight; i++)
        {
            stage.Note(CarrierOf(i), 0);
            stage.Note(PlaceOf(i), 0);
            stage.Note(IsThere(i), 0);
        }

        var before = stage.Note(WayBefore) - 1;
        LieInWait(AmbushOf(night, 1), before, AmbushMen + stage.Note(SameWay) * MorePerNight);
        // From the second night on he knows for certain that somebody comes there.
        if (night > 1)
        {
            stage.Add(GunOf(night), Enemy, SquadType.MachineGun, Ambushes[before] + new Vector2(10, 6), West, Somebody(3));
            stage.Order(GunOf(night), new Order(Ambushes[before] + new Vector2(10, 6), West, Freedom: Freedom.Tight));
        }
        // The second group takes one of the other two ways, so that one of them is always free.
        if (stage.Platoon!.VillageTaken < 2 || stage.Platoon.VillageTaken == 2 && night > 1) LieInWait(AmbushOf(night, 2), (before + (night % 2 == 0 ? 1 : 2)) % Ambushes.Length, stage.Platoon.VillageTaken < 2 ? AmbushMen : SecondAmbushMen);
        stage.Note(WayNow, 0);

        void LieInWait(string name, int way, int men)
        {
            stage.Add(name, Enemy, SquadType.Rifle, Ambushes[way], West, Somebody(men));
            stage.Order(name, new Order(Ambushes[way], West, Formation.Line, Freedom: Freedom.Tight));
        }
    }

    private static string CarrierOf(int crate) => $"Kiste {crate} Träger";
    private static string PlaceOf(int crate) => $"Kiste {crate} liegt";
    private static string IsThere(int crate) => $"Kiste {crate} da";
    private static int CratesOf(Stage stage) => Enumerable.Range(0, CratesPerNight).Count(crate => stage.Note(IsThere(crate)) != 0);

    /// <summary>Where a crate lies that has been left behind, or null.</summary>
    private static Vector2? LyingAt(Stage stage, int crate) =>
        stage.Note(PlaceOf(crate)) is var place and not 0 ? new Vector2(place % AussenpostenGround.Size, place / AussenpostenGround.Size) : null;

    private static Squad? CarrierNow(Stage stage, int crate) => stage.Note(CarrierOf(crate)) is var id and not 0 ? stage.Squads.First(squad => squad.Id == id - 1) : null;

    private static bool IsOutside(Vector2 place) => place.X is > AussenpostenGround.OwnLine and < NearOutpost;
    private static int Outside(Stage stage) => stage.Squads.SelectMany(squad => squad.Fit).Count(man => IsOutside(man.Position));

    private static Way WayAt(Vector2 place) => place.Y < WoodEnds ? Way.Wood : place.Y > DitchBegins ? Way.Ditch : Way.Road;

    private static void Update(Stage stage)
    {
        var second = (int)stage.Clock;
        if (stage.Note("Sekunde") == second) return;
        stage.Note("Sekunde", second);
        if (stage.Note(Ended) == 0)
        {
            MoveCrates(stage);
            if (stage.Note(Relief) == 0) WatchWays(stage);
            Listen(stage, second);
            LeadEnemy(stage, second);
            if (stage.Note(Relief) != 0) LeadHome(stage, second);
            Judge(stage, second);
        }
        Talk(stage, second);
    }

    /// <summary>Whoever comes by takes a crate along. Is there nobody left to carry it, it lies where they were.</summary>
    private static void MoveCrates(Stage stage)
    {
        if (stage.Note(Night) == LastNight) return;
        for (var crate = 0; crate < CratesPerNight; crate++)
        {
            if (stage.Note(IsThere(crate)) != 0) continue;
            if (CarrierNow(stage, crate) is { } carrier)
            {
                if (carrier.Fit.Count() < LeastCarriers) Drop(stage, crate, carrier);
                else if (Vector2.Distance(carrier.Centre, AussenpostenGround.Outpost) < OutpostReach) Deliver(stage, crate, carrier);
                continue;
            }
            var place = LyingAt(stage, crate) ?? AussenpostenGround.Depot;
            var reach = LyingAt(stage, crate) is null ? DepotReach : CrateReach;
            var taker = stage.Squads.Where(squad => squad.Type is not (SquadType.Medic or SquadType.Jammer) && squad.Fit.Count() >= LeastCarriers && !IsCarrying(stage, squad))
                .Where(squad => Vector2.Distance(squad.Centre, place) < reach).OrderBy(squad => Vector2.Distance(squad.Centre, place)).FirstOrDefault();
            if (taker is null) continue;
            stage.Note(CarrierOf(crate), taker.Id + 1);
            stage.Note(PlaceOf(crate), 0);
            stage.Announce(taker, "Wir haben eine Kiste.");
        }
    }

    private static bool IsCarrying(Stage stage, Squad squad) => Enumerable.Range(0, CratesPerNight).Any(crate => stage.Note(CarrierOf(crate)) == squad.Id + 1);

    private static void Drop(Stage stage, int crate, Squad carrier)
    {
        var last = carrier.Fit.Any() ? carrier.Centre : carrier.Members.OrderByDescending(man => man.Position.X).First().Position;
        stage.Note(CarrierOf(crate), 0);
        stage.Note(PlaceOf(crate), Math.Max(1, (int)last.Y * AussenpostenGround.Size + (int)last.X));
        stage.Note("Kiste verloren", 1);
    }

    private static void Deliver(Stage stage, int crate, Squad carrier)
    {
        stage.Note(CarrierOf(crate), 0);
        stage.Note(IsThere(crate), 1);
        stage.Note(Delivered, stage.Note(Delivered) + 1);
        stage.PutDownAmmunition(Player, AussenpostenGround.Outpost + new Vector2(8, -6 + crate * 2), MagazinesPerCrate);
        stage.Announce(carrier, "Die Kiste ist auf dem Posten.");
    }

    /// <summary>The enemy notices which way is used, and the last one counts.</summary>
    private static void WatchWays(Stage stage)
    {
        var passing = stage.Squads.Where(squad => squad.Fit.Count() >= LeastCarriers && MathF.Abs(squad.Centre.X - Halfway) < 6).ToList();
        if (passing.Count > 0) stage.Note(WayNow, (int)WayAt(passing.MaxBy(squad => squad.Fit.Count())!.Centre) + 1);
    }

    /// <summary>His mortars fire at a crowd in the open at night, and at everybody once it gets light.</summary>
    private static void Listen(Stage stage, int second)
    {
        var isDawn = Seconds(stage) >= NightSeconds;
        if (Outside(stage) <= MostOutside) stage.Note(LoudSince, 0);
        else if (stage.Note(LoudSince) == 0) stage.Note(LoudSince, second);
        var isHeard = stage.Note(LoudSince) is var since and not 0 && second > since + SecondsUntilHeard;
        if ((isDawn || isHeard) && Outside(stage) > 0 && second % SecondsBetweenBombs == 0) Mortars(stage, second, IsOutside, default, byMap: false);
    }

    private static void LeadEnemy(Stage stage, int second)
    {
        var night = stage.Note(Night);
        if (Seconds(stage) >= DronesFrom && !stage.Has(PilotsOf(night)))
        {
            stage.Add(PilotsOf(night), Enemy, SquadType.Drone, Pilots, West, Somebody(3));
            stage.Order(PilotsOf(night), new Order(Pilots, West, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        }
        if (stage.Has(PilotsOf(night))) LeadDrones(stage, PilotsOf(night));
        if (AttackBegins(stage) is { } at) Attack(night, at).Update(stage);
    }

    /// <summary>
    /// They look at one way after the other and strike at whoever they see out there. Under the trees nobody is seen from above.
    /// The outpost has nets and is left alone.
    /// </summary>
    private static void LeadDrones(Stage stage, string pilots)
    {
        var seconds = Seconds(stage) - DronesFrom - 1;
        if (seconds < 0 || !stage[pilots].Fit.Any()) return;
        if (seconds % SecondsPerWatch == 0) stage.Do(pilots, Deed.Scout, Watched[seconds / SecondsPerWatch % Watched.Length]);
        if (seconds % SecondsPerStrike == 0 && stage.KnownTo(pilots, SecondsFresh).Where(IsOutside).Cast<Vector2?>().FirstOrDefault() is { } target) stage.Do(pilots, Deed.DroneStrike, target);
    }

    /// <summary>In the last night he waits until the new men are there.</summary>
    private static int? AttackBegins(Stage stage) => stage.Note(Night) != LastNight ? stage.Note(NightSince) + AttackAt
        : stage.Note(Relief) != 0 ? stage.Note(Relief) + AfterRelief : null;

    private static Assault Attack(int night, int at) => new(AttackOf(night), SquadType.Rifle, night == 1 ? AttackMen - 1 : AttackMen, at, new(432, 214), [new(372, 208), new(338, 202), new(312, 200)]);

    private static Squad? ReliefSquad(Stage stage) => stage.Squads.Where(squad => squad.Fit.Count() >= LeastRelief && Vector2.Distance(squad.Centre, AussenpostenGround.Outpost) < OutpostReach + 6)
        .MaxBy(squad => squad.Fit.Count());

    /// <summary>The men of the outpost go back by the way the others have come.</summary>
    private static void LeadHome(Stage stage, int second)
    {
        var garrison = stage[Garrison];
        foreach (var man in garrison.Members.Where(man => man.Condition is { IsAlive: true, IsEvacuated: false } && man.Position.X < AussenpostenGround.OwnLine).ToList())
        {
            stage.Note(Home, stage.Note(Home) + 1);
            stage.Evacuate(man);
        }
        if (!garrison.Fit.Any() || (second - stage.Note(Relief)) % 8 != 0) return;
        Vector2[] way = ((Way)Math.Max(0, stage.Note(WayNow) - 1)) switch
        {
            Way.Wood => AussenpostenGround.WoodTrack,
            Way.Ditch => AussenpostenGround.Ditch,
            _ => [new(100, 210), new(150, 202), new(200, 197), new(250, 194), new(280, 194)],
        };
        var leg = stage.Note("Heimweg");
        if (leg == 0) leg = way.Length - 1;
        else if (leg > 1 && Vector2.Distance(garrison.Centre, way[leg - 1]) < 14) leg--;
        else return;
        stage.Note("Heimweg", leg);
        stage.Order(Garrison, new Order(leg == 1 ? new Vector2(90, 212) : way[leg - 1], West, Formation.Column, leg == 1 ? Approach.Fast : Approach.Careful, Freedom.Tight, FireRule: FireRule.ReturnFire));
    }

    private static void Judge(Stage stage, int second)
    {
        var enemies = MenAt(stage.Enemies, AussenpostenGround.Outpost, OutpostReach + 6);
        var own = MenAt(stage.Squads, AussenpostenGround.Outpost, OutpostReach + 6) + (stage.Note(Relief) == 0 ? MenAt([stage[Garrison]], AussenpostenGround.Outpost, OutpostReach + 20) : 0);
        if (enemies == 0 || own > 0) stage.Note(LostSince, 0);
        else if (stage.Note(LostSince) == 0) stage.Note(LostSince, second);
        if (stage.Note(LostSince) is var lost and not 0 && second > lost + SecondsToLose)
        {
            stage.Note(Lost, 1);
            stage.Note(Ended, second);
            return;
        }

        var isDay = Seconds(stage) >= NightSeconds + DawnSeconds;
        if (stage.Note(Night) != LastNight)
        {
            if (isDay) EndNight(stage, second);
            return;
        }
        var isQuiet = stage.Note(Relief) != 0 && !stage[Garrison].Fit.Any(man => !man.Condition.IsEvacuated) && stage.Has(AttackOf(LastNight))
            && (stage[AttackOf(LastNight)].Fit.Count() < LeastOfSquad || second > stage.Note(Relief) + AfterRelief + LongestAttack);
        if (!isDay && !isQuiet) return;
        if (stage.Note(Relief) != 0 && MenAt(stage.Squads, AussenpostenGround.Outpost, OutpostReach + 14) >= LeastHolding) stage.Note(Held, 1);
        stage.Note(Ended, second);
    }

    /// <summary>
    /// The day goes by. Whoever is at the farm or on the outpost comes together at the farm, the wounded are taken to the rear,
    /// and whoever can walk comes in from outside. The others lie where they are and can be fetched the next night.
    /// </summary>
    private static void EndNight(Stage stage, int second)
    {
        var night = stage.Note(Night);
        foreach (var man in stage.Enemies.SelectMany(squad => squad.Members).Where(man => man.Condition is { IsAlive: true, IsEvacuated: false }).ToList()) stage.Evacuate(man);

        var missing = CratesPerNight - CratesOf(stage);
        var garrison = stage[Garrison].Fit.ToList();
        foreach (var man in garrison.Skip(1).Take(Math.Min(missing * LossesPerCrate, garrison.Count - LeastGarrison))) stage.Evacuate(man);
        foreach (var man in stage[Garrison].Members.Where(man => man.Condition is { IsAlive: true, IsEvacuated: false } && !stage[Garrison].Fit.Contains(man)).ToList()) stage.Evacuate(man);
        stage.Note($"Kisten fehlten {night}", missing);

        foreach (var (name, _, place) in Own.Where(own => stage.Has(own.Name)))
        {
            var number = 0;
            foreach (var man in stage[name].Members.Where(man => man.Condition is { IsAlive: true, IsEvacuated: false }).ToList())
            {
                if (!CanWalk(man) && IsOutside(man.Position)) continue;
                if (!CanWalk(man) || man.Condition.Wound >= Wound.Severe)
                {
                    stage.Treat(man);
                    stage.Evacuate(man);
                    continue;
                }
                stage.Place(man, place + new Vector2(number / 3 * -2, number++ % 3 * 3 - 3));
            }
            if (stage[name].Fit.Any()) stage.Order(name, new Order(place, East));
        }
        if (stage.Note(WayNow) != 0)
        {
            stage.Note(SameWay, stage.Note(WayNow) == stage.Note(WayBefore) ? stage.Note(SameWay) + 1 : 0);
            stage.Note(WayBefore, stage.Note(WayNow));
        }
        BeginNight(stage, night + 1, second);
    }

    private static IEnumerable<Mark> Places(Stage stage)
    {
        yield return new Mark(AussenpostenGround.Outpost, OutpostReach, "Außenposten");
        if (stage.Note(Night) == LastNight)
        {
            if (stage.Note(Relief) != 0) yield return new Mark(AussenpostenGround.Depot, DepotReach, "Ziel der Abgelösten");
            yield break;
        }
        var atDepot = 0;
        for (var crate = 0; crate < CratesPerNight; crate++)
        {
            if (stage.Note(IsThere(crate)) != 0) continue;
            if (CarrierNow(stage, crate) is { } carrier)
            {
                if (carrier.Fit.Any()) yield return new Mark(carrier.Centre, 5, "Kiste");
                continue;
            }
            if (LyingAt(stage, crate) is { } place) yield return new Mark(place, CrateReach, "Liegen gebliebene Kiste");
            else atDepot++;
        }
        if (atDepot > 0) yield return new Mark(AussenpostenGround.Depot, DepotReach, "Kisten");
    }

    private static void Talk(Stage stage, int clock)
    {
        var night = stage.Note(Night);
        var seconds = Seconds(stage);
        if (stage.Note(Ended) != 0)
        {
            if (clock < stage.Note(Ended) + 3) return;
            if (stage.Note(Lost) != 0) FromCompany("lost", "Der Posten in der Ziegelei meldet sich nicht mehr, der Gegner ist drin. Kommt alle zurück an den Hof.");
            else if (stage.Note(Held) != 0) FromCompany("held", "Gut. Der Posten ist abgelöst und bleibt in unserer Hand. Alle anderen kommen zurück an den Hof.");
            else FromCompany("ended", "Es wird hell, der Posten ist nicht sicher in unserer Hand. Kommt zurück an den Hof.");
            return;
        }
        if (night == 1)
        {
            if (seconds > 3) FromSoltau("start", "Die Kisten stehen hier am Hof. Jeder Trupp kann eine tragen. Entscheide, wer geht und auf welchem Weg.");
            if (seconds > 14) FromPosten("posten", "Hier Sievers auf dem Außenposten in der Ziegelei. Wir haben noch Munition für eine Stunde. Auf der Straße zwischen euch und uns habe ich vorhin Leute gehört.");
        }
        if (night == 2)
        {
            if (seconds > 3) FromSoltau("second", "Es ist wieder dunkel. Drei neue Kisten stehen am Hof. Geht heute einen anderen Weg als gestern.");
            if (seconds > 12) Morning(1);
        }
        if (night == LastNight)
        {
            if (seconds > 3) FromSoltau("third", "Dritte Nacht, heute lösen wir den Posten ab. Such den Trupp aus, der dort bleibt, und gib ihm Leute zum Sichern mit.");
            if (seconds > 12) Morning(2);
        }
        if (seconds > DronesFrom + 10) FromSoltau("drones", "Der Gegner lässt seine Drohnen im Osten starten. Bleibt unter den Bäumen oder nah bei Hotel mit dem Störsender.");
        if (Enumerable.Range(1, night).Any(each => stage.Has(AmbushOf(each, 1)) && stage.IsInSight(AmbushOf(each, 1)) || stage.Has(AmbushOf(each, 2)) && stage.IsInSight(AmbushOf(each, 2))))
            FromSoltau("ambush", "Da liegt eine Gruppe vom Gegner am Weg. Haltet sie nieder oder geht im Bogen um sie herum.");
        if (stage.Note(LoudSince) is var loud and not 0 && clock > loud + 5) FromSoltau("loud", "Es sind zu viele von uns auf dem Feld, das hört der Gegner. Schick einen Trupp zurück, sonst schießen gleich die Mörser.");
        if (stage.Note("Kiste verloren") != 0) FromSoltau("dropped", "Eine Kiste ist auf dem Feld liegen geblieben. Schick einen anderen Trupp hin, der sie mitnimmt.");
        if (night < LastNight && CratesOf(stage) == CratesPerNight) FromPosten($"all_{night}", night == 1 ? "Alle drei Kisten sind da. Danke. Geht zurück, bevor es hell wird." : "Wieder alle drei Kisten. Damit kommen wir bis morgen Nacht aus.");
        if (night < LastNight && stage.Has(AttackOf(night)) && stage.IsInSight(AttackOf(night))) FromPosten($"attack_{night}", "Gegner von Osten, eine Gruppe. Sie wollen in die Ziegelei. Wir schießen.");
        if (stage.Note(Relief) != 0)
        {
            FromPosten("relief", "Wir gehen jetzt zurück, auf dem Weg, auf dem ihr gekommen seid. Schießt nicht auf uns.");
            if (stage.Has(AttackOf(LastNight))) FromSoltau("last_attack", "Von Osten kommt eine Gruppe auf den Posten zu. Der Trupp dort muss ihn halten.");
            if (stage.Note(Home) > 0) FromSoltau("home", "Die Ersten vom Posten sind am Hof angekommen.");
        }
        if (seconds > NightSeconds - SecondsWarned) FromSoltau($"dawn_{night}", "In zwei Minuten wird es hell. Wer dann noch auf dem Feld ist, wird gesehen. Zurück zum Hof oder auf den Posten.");
        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        if (men.Any(man => !man.Condition.IsAlive)) FromSoltau("first_fallen", "Einer von uns ist gefallen. Ich schreibe den Namen auf. Macht weiter.");

        void Morning(int before)
        {
            if (stage.Note($"Kisten fehlten {before}") == 0) FromPosten($"day_{before}_good", "Hier Sievers. Der Tag war ruhig, die Kisten haben gereicht.");
            else FromPosten($"day_{before}_bad", "Hier Sievers. Uns hat am Tag die Munition gefehlt, und wir haben Verwundete. Heute brauchen wir euch wirklich.");
        }

        void FromSoltau(string id, string text) => stage.Say(id, Soltau, text, role: Deputy);
        void FromCompany(string id, string text) => stage.Say(id, Company, text, role: Dahlke);
        void FromPosten(string id, string text)
        {
            if (stage[Garrison].Fit.Any()) stage.Say(id, Sievers, text, stage[Garrison], SieversRole);
        }
    }

    private static string Status(Stage stage)
    {
        if (stage.Note(Ended) != 0) return "Der Einsatz ist zu Ende";
        var left = NightSeconds - Seconds(stage);
        var time = left > 0 ? $"hell in {left / 60}:{left % 60:00}" : "es wird hell";
        if (stage.Note(Night) == LastNight) return stage.Note(Relief) == 0 ? $"Nacht 3 von 3, {time}" : $"Abgelöst, {stage.Note(Home)} sind zurück, {time}";
        return $"Nacht {stage.Note(Night)} von 3, {time}, Kisten auf dem Posten: {CratesOf(stage)} von 3, Leute auf dem Feld: {Outside(stage)}";
    }

    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Fit.Any());

    private static bool CanWalk(Soldier man) => man.Condition is { IsConscious: true, IsCaptive: false, Wound: < Wound.Severe };

    private static MissionEnding End(Stage stage)
    {
        if (!IsAnyoneLeft(stage)) return new MissionEnding(Success.Failed, "Der Posten ist verloren", "Vom Zug ist niemand mehr einsatzfähig.", null, []);
        var isHeld = stage.Note(Held) != 0;
        var crates = stage.Note(Delivered);
        var home = stage.Note(Home);
        var men = stage.Squads.SelectMany(squad => squad.Members).Where(man => man.Name is not null).ToList();
        var after = stage.Platoon!.After(men, man => !IsOutside(man.Position) && (isHeld || man.Position.X < NearOutpost) || CanWalk(man), "Ziegelei bei Kaltenried, 21. November");
        var text = isHeld
            ? home > 1 ? $"Der Außenposten ist abgelöst. {home} Leute vom Dritten Zug sind zurück." : "Ihr haltet den Außenposten. Von den Leuten, die vorher dort waren, ist kaum jemand zurückgekommen."
            : "Der Außenposten ist aufgegeben. Der Gegner kann jetzt nachts bis an den Hof heran.";
        var isFull = isHeld && crates >= LeastCrates && home > 1;
        if (isHeld && crates < LeastCrates) text += " Es sind zu wenige Kisten angekommen, dafür haben die Leute dort bezahlt.";
        var seed = (uint)(907 + men.Sum(man => man.Id * (int)man.Condition.Wound) + crates);
        return new MissionEnding(isFull ? Success.Full : Success.Partial, "Hof bei Kaltenried, 21. November, morgens", text,
            after.Replenish(seed) with { HoldsOutpost = isHeld }, Scene(men, after));
    }

    private static List<SceneLine> Scene(List<Soldier> men, Platoon after)
    {
        var roll = Roll(men, after);
        var scene = new List<SceneLine> { new(Soltau, StrengthOf(roll)) };
        if (IsBack(Cast.Ahlers))
        {
            scene.Add(new("Ahlers", "Ich habe Post bekommen. Meine Klasse fragt, ob ich zu Weihnachten da bin."));
            scene.Add(new(Soltau, "Was schreibst du?"));
            scene.Add(new("Ahlers", "Dass sie die Hausaufgaben trotzdem machen sollen."));
        }
        if (IsBack(Cast.Harms))
        {
            scene.Add(new("Harms", "Wie lange schläft man hier eigentlich am Stück?"));
            scene.Add(new(Soltau, "Bis einer dich weckt. Leg dich hin."));
        }
        else if (IsBack(Cast.Thaler))
        {
            scene.Add(new("Thaler", "In der Ziegelei steht noch ein Ofen. Mit etwas Blech bekäme ich den an."));
            scene.Add(new(Soltau, "Den Rauch sehen sie bis Torland."));
        }
        return scene;

        bool IsBack(string name) => roll.Any(member => member.Name == name && member.Fate == Fate.Serving);
    }
}
