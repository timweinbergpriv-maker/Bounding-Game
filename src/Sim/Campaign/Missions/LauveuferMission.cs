using System.Numerics;
using static Bounding.Sim.Fighting;
using static Bounding.Sim.Telling;

namespace Bounding.Sim;

/// <summary>
/// One night in January on the frozen Lauve. A drone team of the enemy sits in one of three farms on the other bank. The own
/// drones look for it, then the platoon goes over the ice, puts it out of action and is back before it gets light.
/// Scouts of the Third Platoon wait over there to be fetched.
/// </summary>
internal static class LauveuferMission
{
    private const int Player = 0;
    private const int Enemy = 1;
    private const float East = 0;
    private const float West = MathF.PI;

    private const string Alfa = "Alfa";
    private const string Hotel = "Hotel";

    private static readonly (string Name, SquadType Type, Vector2 Place)[] Own =
    [
        (Alfa, SquadType.Rifle, new(128, 184)),
        ("Bravo", SquadType.Rifle, new(128, 246)),
        ("Charlie", SquadType.MachineGun, new(126, 215)),
        ("Delta", SquadType.Medic, new(112, 230)),
        ("Echo", SquadType.Rifle, new(126, 160)),
        ("Foxtrot", SquadType.Rifle, new(126, 272)),
        ("Golf", SquadType.Engineer, new(116, 194)),
    ];

    private static readonly Vector2 HotelPlace = new(98, 215);

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Sievers = "Sievers";
    private const string SieversRole = "Führer des Spähtrupps";
    private const string PilotRole = "dein Drohnentrupp";

    private const string Scouts = "Spähtrupp";
    private const int ScoutMen = 5;

    private const string Pilots = "Drohnenteam";
    private const int PilotMen = 3;
    private const string Guards = "Wache";
    private const int GuardMen = 3;

    /// <summary>So many more are there when the outpost was lost, among the guards and in the group that comes to help.</summary>
    private const int MoreWithoutOutpost = 2;
    private const string Patrol = "Streife";
    private const int PatrolMen = 4;
    private const string Reserve = "Verstärkung";
    private const int ReserveMen = 4;

    /// <summary>Sentries on the far bank, most of them in the middle. Halfway between two of them the wood comes down to the ice.</summary>
    private static readonly (string Name, SquadType Type, int Men, Vector2 Place)[] Posts =
    [
        ("Posten Nord", SquadType.Rifle, 3, new(246, 34)),
        ("Posten Mitte", SquadType.MachineGun, 3, new(248, 215)),
        ("Graben Mitte", SquadType.Rifle, 5, new(248, 222)),
        ("Posten Süd", SquadType.Rifle, 3, new(246, 398)),
    ];

    private static readonly string[] Names = ["bei den Fischerhütten im Nordosten", "am Sägewerk im Osten", "in der Gärtnerei im Südosten"];

    private const string Hideout = "Versteck";
    private const string Found = "Gefunden seit";
    private const string Silenced = "Ausgeschaltet seit";
    private const string Alarm = "Alarm seit";
    private const string Following = "Spähtrupp folgt";
    private const string Home = "Spähtrupp zurück";
    private const string Crossed = "Drüben gewesen";
    private const string Ended = "Einsatz zu Ende";

    private const int NightSeconds = 1080;
    private const int DawnSeconds = 60;
    private const int SecondsWarned = 180;
    private const int SecondsAfterwards = 15;

    private const int DronesFrom = 45;
    private const int SecondsPerWatch = 95;
    private const int SecondsPerStrike = 25;
    private const int SecondsFresh = 8;
    private static readonly Vector2[] Watched = [new(158, 215), new(196, 122), new(196, 308)];

    private const int ReserveAfter = 150;
    private const int SecondsPerFlare = 90;
    private const int MostFlares = 3;
    private const int SecondsBetweenBombs = 6;
    private const int SecondsPerPatrol = 90;

    private const float ScoutReach = 16;
    private const float FollowReach = 45;

    /// <summary>With more than this many left over there it was no clean return.</summary>
    private const int MostLeftBehind = 2;

    public static Scenario Create() => new("mission_lauveufer_januar", "Lauveufer, Januar", "Ein Drohnenteam am anderen Ufer finden und ausschalten.", LauveuferGround.Create, Deploy,
    [
        new Step("find", "Findet das Drohnenteam am anderen Ufer. Es sitzt auf einem der markierten Höfe. Wählt Hotel, euren Drohnentrupp, und schickt die Aufklärungsdrohne über einen Hof nach dem anderen.",
            new Goal("Das Drohnenteam finden", stage => stage.Note(Found) != 0) { IsFailed = stage => stage.Note(Ended) != 0 && stage.Note(Found) == 0 },
            FetchScouts())
        {
            Marks = Places,
            Ends = stage => stage.Note(Found) != 0 || stage.Note(Ended) != 0,
            Next = stage => stage.Note(Ended) != 0 ? "after" : null,
        },
        new Step("strike", "Das Drohnenteam ist gefunden, sein Hof ist markiert. Geht in einem der beiden Waldstreifen über das Eis und schaltet es aus. "
                + "Lasst Trupps am eigenen Ufer, die euch den Rückweg decken.",
            new Goal("Das Drohnenteam ausschalten", stage => stage.Note(Silenced) != 0) { IsFailed = stage => stage.Note(Ended) != 0 && stage.Note(Silenced) == 0 },
            FetchScouts())
        {
            Marks = Places,
            Ends = stage => stage.Note(Silenced) != 0 || stage.Note(Ended) != 0,
            Next = stage => stage.Note(Ended) != 0 ? "after" : null,
        },
        new Step("home", "Das Drohnenteam ist ausgeschaltet. Kommt alle zurück über das Eis, bevor es hell wird. Wer dann noch drüben ist, kommt nicht mehr herüber.",
            new Goal("Alle an das eigene Ufer zurückbringen", stage => stage.Note(Ended) != 0 && OverThere(stage) == 0) { IsFailed = stage => stage.Note(Ended) != 0 && OverThere(stage) > 0 },
            FetchScouts())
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
        Mission = new Mission("14. Januar, 03:40 Uhr. Schneefall, elf Grad unter null.", Dahlke,
            [
                "Die Lauve ist zugefroren, das Eis trägt. Am anderen Ufer sitzt ein Drohnenteam des Gegners, das bei uns in einer Woche elf Leute getroffen hat. Findet es und schaltet es aus.",
                "Zuerst sucht ihr es mit der Aufklärungsdrohne von eurem Drohnentrupp, Rufname Hotel. Über dem Team hängen Netze, Angriffsdrohnen allein reichen deshalb kaum.",
                "Dann geht ihr über das Eis, am besten in einem der zwei Waldstreifen. In der Mitte hat der Gegner einen Graben mit einem Maschinengewehr, geht dort nicht hinüber.",
                "Sobald er euch bemerkt, schießt er Leuchtkugeln. Etwa zweieinhalb Minuten später kommt Verstärkung von Osten.",
                "Drüben wartet ein Spähtrupp vom Dritten Zug, fünf Leute unter Sievers. Geht ein Trupp von euch zu ihnen, folgen sie ihm zurück. Das ist kein Muss. In achtzehn Minuten wird es hell, dann müsst ihr alle wieder hier sein.",
            ],
            [
                new MapNote("Zweiter Zug", new(108, 180), MapNoteKind.Own),
                new MapNote("Waldstreifen Nord", new(140, 98), Way: [new(150, 122), new(184, 122), new(236, 122), new(262, 122)]),
                new MapNote("Waldstreifen Süd", new(140, 334), Way: [new(150, 308), new(184, 308), new(236, 308), new(262, 308)]),
                new MapNote("Feindlicher Graben", new(252, 254), MapNoteKind.Enemy),
                new MapNote("Spähtrupp", LauveuferGround.Thicket + new Vector2(0, -8), MapNoteKind.Own),
                new MapNote("Fischerhütten", LauveuferGround.Hideouts[0] + new Vector2(0, -14)),
                new MapNote("Sägewerk", LauveuferGround.Hideouts[1] + new Vector2(0, 10)),
                new MapNote("Gärtnerei", LauveuferGround.Hideouts[2] + new Vector2(0, 12)),
            ], Squads: 7, End)
        {
            Situation = SituationOf,
            Status = Status,
            Actions =
            [
                new MissionAction("Einsatz beenden", "Alle sind am eigenen Ufer. Der Einsatz ist damit vorbei.",
                    stage => stage.Note(Ended) == 0 && stage.Note(Crossed) + stage.Note(Silenced) != 0 && OverThere(stage) == 0,
                    stage => stage.Note(Ended, (int)stage.Clock))
                {
                    Doubt = stage => stage.Note(Silenced) == 0 ? "Das Drohnenteam ist noch nicht ausgeschaltet."
                        : stage.Note(Following) != 0 && stage[Scouts].Fit.Any() ? "Der Spähtrupp ist noch nicht zurück." : null,
                },
            ],
        },
    };

    private static Goal FetchScouts() => new("Den Spähtrupp zurückholen", stage => stage.Note(Home) > 0) { IsOptional = true, IsFailed = stage => stage.Note(Home) == 0 && !stage[Scouts].Fit.Any() };

    /// <summary>Whoever held the outpost has watched the other bank from there all winter.</summary>
    private static Situation SituationOf(Platoon platoon) => new(
        [
            platoon.HoldsOutpost
                ? "Vom Außenposten aus, den ihr im November gehalten habt, sieht man den Süden des anderen Ufers. In der Gärtnerei ist niemand. Sucht bei den Fischerhütten und am Sägewerk."
                : "Seit der Außenposten im November verloren ging, sehen wir nicht mehr, was der Gegner drüben macht. Das Team kann auf jedem der drei Höfe sein, und am Ufer geht eine Streife. Rechnet mit mehr Wachen.",
        ], []);

    private static void Deploy(Stage stage)
    {
        var platoon = stage.Platoon!;
        for (var i = 0; i < Own.Length; i++)
        {
            // Harms has learned to fly in the meantime.
            Recruit[] men = [.. platoon.Recruits(i).Where(man => man.Name != Cast.Harms)];
            if (men.Length == 0) continue;
            stage.Add(Own[i].Name, Player, Own[i].Type, Own[i].Place, East, men);
            stage.GiveSmoke(Own[i].Name, Math.Max(platoon.Supplies.Smoke, 2));
            // Otherwise both banks fire at every sound for the whole night.
            stage.SetFireRule(stage[Own[i].Name], FireRule.OnSight);
        }
        var harms = Enumerable.Range(0, Own.Length).SelectMany(platoon.Recruits).Where(man => man.Name == Cast.Harms).ToList();
        stage.Add(Hotel, Player, SquadType.Drone, HotelPlace, East, [.. harms, .. Somebody(PilotMen - harms.Count)]);
        // They fly where the player sends them and do not betray themselves by shooting.
        stage.Order(Hotel, new Order(HotelPlace, East, Freedom: Freedom.Tight, FireRule: FireRule.ReturnFire));
        // Only over the house where they are. Whoever stands in front of it can be seen from above.
        for (var z = 210; z <= 220; z += 5)
            foreach (var x in new[] { 94, 99 }) stage.Raise(Player, WorkKind.DroneNet, new Vector2(x, z));
        stage.PutDownAmmunition(Player, new Vector2(120, 222), 200);

        stage.AddAllies(Scouts, "Spähtrupp, Dritter Zug", SquadType.Rifle, LauveuferGround.Thicket, West, [new Recruit(Sievers, Experience.Seasoned), .. Somebody(ScoutMen - 1)]);
        stage.Order(Scouts, new Order(LauveuferGround.Thicket, West, Freedom: Freedom.Tight, FireRule: FireRule.ReturnFire));

        var hideout = (int)(new RandomStream(stage.Seed, 8).Next() * (platoon.HoldsOutpost ? 2 : LauveuferGround.Hideouts.Length));
        stage.Note(Hideout, hideout);
        var yard = LauveuferGround.Hideouts[hideout];
        foreach (var x in new[] { -4, 1, 6 })
            foreach (var z in new[] { -3, 2, 7 }) stage.Raise(Enemy, WorkKind.DroneNet, yard + new Vector2(x, z));
        Stand(Pilots, SquadType.Drone, PilotMen, yard, FireRule.Hold);
        Stand(Guards, SquadType.Rifle, GuardMen + More(platoon), yard + new Vector2(-24, 0), FireRule.OnSight);
        // Straight ahead, where everybody expects somebody to come, he has dug in.
        for (var z = 206; z <= 230; z++) stage.Raise(Enemy, WorkKind.Trench, new Vector2(248, z));
        foreach (var (name, type, men, place) in Posts) Stand(name, type, men, place, FireRule.OnSight);
        if (!platoon.HoldsOutpost) Stand(Patrol, SquadType.Rifle, PatrolMen, new(262, 180), FireRule.OnSight);

        void Stand(string name, SquadType type, int men, Vector2 place, FireRule rule)
        {
            stage.Add(name, Enemy, type, place, West, Somebody(men));
            stage.Order(name, new Order(place, West, Formation.Line, Freedom: Freedom.Tight, FireRule: rule));
        }
    }

    private static int More(Platoon platoon) => platoon.HoldsOutpost ? 0 : MoreWithoutOutpost;
    private static Vector2 Yard(Stage stage) => LauveuferGround.Hideouts[stage.Note(Hideout)];
    private static bool IsOverThere(Vector2 place) => place.X > LauveuferGround.WestBank + 8;
    private static int OverThere(Stage stage) => stage.Squads.SelectMany(squad => squad.Fit).Count(man => IsOverThere(man.Position));

    private static void Update(Stage stage)
    {
        var second = (int)stage.Clock;
        if (stage.Note("Sekunde") == second) return;
        stage.Note("Sekunde", second);
        if (stage.Note(Ended) == 0)
        {
            Watch(stage, second);
            LeadDrones(stage, second);
            LeadEnemy(stage, second);
            LeadScouts(stage, second);
            if (second >= NightSeconds + DawnSeconds) stage.Note(Ended, second);
        }
        Talk(stage, second);
    }

    private static void Watch(Stage stage, int second)
    {
        if (OverThere(stage) > 0) stage.Note(Crossed, 1);
        if (stage.Note(Silenced) == 0 && !stage[Pilots].Fit.Any(man => man.Condition.Spirit != Spirit.Broken)) stage.Note(Silenced, second);
        if (stage.Note(Found) == 0 && (stage.Note(Silenced) != 0 || stage.IsKnown(Pilots, 2) || stage.IsKnown(Guards, 2))) stage.Note(Found, second);
        if (stage.Note(Alarm) == 0 && stage.Enemies.Any(squad => squad.Fit.Any(man => man.Knowledge.Contacts.Any(contact => contact.IsVisible && contact.Position.X > LauveuferGround.WestBank))
            && squad.Type != SquadType.Drone))
        {
            stage.Note(Alarm, second);
            // Now there is nothing left to hide.
            foreach (var squad in stage.Squads.Where(squad => squad.Type != SquadType.Drone && squad.Conduct.FireRule == FireRule.OnSight)) stage.SetFireRule(squad, FireRule.Free);
        }
    }

    /// <summary>They look at the own bank and at the two places where somebody might come over, and strike at whoever they see.</summary>
    private static void LeadDrones(Stage stage, int second)
    {
        if (!stage[Pilots].Fit.Any() || second < DronesFrom) return;
        if ((second - DronesFrom) % SecondsPerWatch == 0) stage.Do(Pilots, Deed.Scout, Watched[(second - DronesFrom) / SecondsPerWatch % Watched.Length]);
        if (second % SecondsPerStrike == 0 && stage.KnownTo(Pilots, SecondsFresh).Cast<Vector2?>().FirstOrDefault() is { } target) stage.Do(Pilots, Deed.DroneStrike, target);
    }

    private static void LeadEnemy(Stage stage, int second)
    {
        if (stage.Has(Patrol) && second % SecondsPerPatrol == 1 && stage.Note(Alarm) == 0)
            stage.Order(Patrol, new Order(new(262, second / SecondsPerPatrol % 2 == 0 ? 250 : 180), West, Formation.Column, Freedom: Freedom.Tight));
        if (stage.Note(Alarm) is var alarm and not 0)
        {
            var since = second - alarm;
            if (since >= 10 && (since - 10) % SecondsPerFlare == 0 && (since - 10) / SecondsPerFlare < MostFlares) stage.Flare(MiddleOfPlayer(stage));
            if (since >= ReserveAfter && !stage.Has(Reserve))
            {
                stage.Add(Reserve, Enemy, SquadType.Rifle, new(430, 218), West, Somebody(ReserveMen + More(stage.Platoon!)));
                stage.Order(Reserve, new Order(Yard(stage), West, Freedom: Freedom.Free));
            }
        }
        // As soon as it gets light his mortars see everybody on the ice.
        if (second >= NightSeconds && second % SecondsBetweenBombs == 0 && stage.Squads.SelectMany(squad => squad.Fit).Any(man => LauveuferGround.IsOnIce(man.Position)))
            Mortars(stage, second, LauveuferGround.IsOnIce, default, byMap: false);
    }

    /// <summary>Over those who are on the ice or beyond it.</summary>
    private static Vector2 MiddleOfPlayer(Stage stage)
    {
        var men = stage.Squads.SelectMany(squad => squad.Fit).Where(man => IsOverThere(man.Position)).Select(man => man.Position).ToList();
        return men.Count == 0 ? new Vector2(210, 215) : men.Aggregate(Vector2.Zero, (sum, place) => sum + place) / men.Count;
    }

    /// <summary>They go along with the squad that has come for them, or with another one that is near.</summary>
    private static void LeadScouts(Stage stage, int second)
    {
        var scouts = stage[Scouts];
        foreach (var man in scouts.Members.Where(man => man.Condition is { IsAlive: true, IsEvacuated: false } && man.Position.X < LauveuferGround.WestBank).ToList())
        {
            stage.Note(Home, stage.Note(Home) + 1);
            stage.Evacuate(man);
        }
        if (!scouts.Fit.Any()) return;
        var reach = stage.Note(Following) == 0 ? ScoutReach : FollowReach;
        var guide = stage.Squads.Where(squad => squad.Fit.Any() && Vector2.Distance(squad.Centre, scouts.Centre) < reach).MinBy(squad => Vector2.Distance(squad.Centre, scouts.Centre));
        if (guide is null) return;
        if (stage.Note(Following) == 0) stage.Note(Following, second);
        // Once at the river they know the way themselves.
        var goal = scouts.Centre.X < LauveuferGround.EastBank + 8 ? new Vector2(LauveuferGround.WestBank - 14, scouts.Centre.Y) : guide.Centre;
        if (second % 5 == 0 && Vector2.Distance(scouts.Centre, goal) > 9)
            stage.Order(Scouts, new Order(goal, West, Formation.Column, Approach.Fast, Freedom.Tight, FireRule: FireRule.ReturnFire));
    }

    private static IEnumerable<Mark> Places(Stage stage)
    {
        if (stage.Note(Silenced) == 0)
        {
            if (stage.Note(Found) != 0) yield return new Mark(Yard(stage), 14, "Drohnenteam");
            else
                for (var i = 0; i < (stage.Platoon!.HoldsOutpost ? 2 : LauveuferGround.Hideouts.Length); i++) yield return new Mark(LauveuferGround.Hideouts[i], 14, "Hier suchen");
        }
        if (stage[Scouts].Fit.Any()) yield return new Mark(stage[Scouts].Centre, ScoutReach, "Spähtrupp");
        foreach (var z in LauveuferGround.Crossings) yield return new Mark(new Vector2(LauveuferGround.WestBank - 8, z), 10, "Übergang");
    }

    private static void Talk(Stage stage, int second)
    {
        if (stage.Note(Ended) is var ended and not 0)
        {
            if (second < ended + 2) return;
            if (stage.Note(Silenced) == 0) FromCompany("ended", "Es wird hell, und das Drohnenteam fliegt noch. Bleibt in den Häusern, bis es wieder dunkel ist.");
            else FromCompany("done", "Von drüben startet keine Drohne mehr. Gute Arbeit, geht in die Häuser.");
            return;
        }
        if (second > 3) FromHotel("start", stage.Platoon!.HoldsOutpost
            ? "Die Drohne ist bereit. Sagt mir, wo ich zuerst suchen soll, bei den Fischerhütten im Nordosten oder am Sägewerk im Osten."
            : "Die Drohne ist bereit. Sagt mir, auf welchem der drei Höfe drüben ich zuerst suchen soll.");
        if (second > 16) FromScouts("scouts", "Hier Sievers mit dem Spähtrupp. Wir liegen im Wäldchen, 180 Meter östlich vom Ufer. Allein kommen wir nicht an den Posten vorbei.");
        if (second > DronesFrom + 12 && stage.Note(Silenced) == 0) FromSoltau("drones", "Sie lassen eine Drohne starten. Bleibt in den Häusern oder unter den Bäumen.");
        if (stage.Note(Found) != 0 && stage.Note(Silenced) == 0) FromHotel("found", $"Ich habe sie. Wachen vor dem Hof und Netze darüber: Das Drohnenteam sitzt {Names[stage.Note(Hideout)]}. Der Hof ist jetzt markiert.");
        if (stage.Note(Alarm) is var alarm and not 0)
        {
            if (second > alarm + 3) FromSoltau("alarm", "Der Gegner hat uns bemerkt. Gleich schießt er Leuchtkugeln, und in zweieinhalb Minuten kommt Verstärkung von Osten.");
            if (stage.Has(Reserve)) FromSoltau("reserve", "Die Verstärkung ist da, eine Gruppe von Osten. Sie geht auf den Hof des Drohnenteams zu.");
        }
        if (stage.Note(Silenced) != 0) FromSoltau("silenced", "Das Drohnenteam ist ausgeschaltet. Jetzt alle zurück über das Eis.");
        if (stage.Note(Following) != 0) FromScouts("following", "Gut, dass ihr da seid. Wir gehen mit eurem Trupp mit, bis wir über den Fluss sind.");
        if (stage.Note(Home) > 0) FromSoltau("scouts_home", "Der Spähtrupp ist wieder auf unserer Seite.");
        if (second > NightSeconds - SecondsWarned && OverThere(stage) > 0) FromSoltau("dawn", "In drei Minuten wird es hell. Wer noch drüben ist, muss jetzt zurück über das Eis.");
        if (second >= NightSeconds && OverThere(stage) > 0) FromSoltau("light", "Es wird hell, ihre Mörser sehen das Eis. Ihr habt noch eine Minute.");
        if (stage.Squads.SelectMany(squad => squad.Members).Any(man => !man.Condition.IsAlive)) FromSoltau("first_fallen", "Einer von uns ist gefallen. Ich schreibe den Namen auf. Macht weiter.");

        void FromSoltau(string id, string text) => stage.Say(id, Soltau, text, role: Deputy);
        void FromCompany(string id, string text) => stage.Say(id, Company, text, role: Dahlke);
        void FromHotel(string id, string text)
        {
            if (stage[Hotel].Fit.Any()) stage.Say(id, IsHere(stage, Cast.Harms) ? "Harms" : Hotel, text, stage[Hotel], PilotRole);
            else FromSoltau(id, text);
        }
        void FromScouts(string id, string text)
        {
            if (stage[Scouts].Fit.Any()) stage.Say(id, Sievers, text, stage[Scouts], SieversRole);
        }
    }

    private static string Status(Stage stage)
    {
        if (stage.Note(Ended) != 0) return "Der Einsatz ist zu Ende";
        var left = NightSeconds - (int)stage.Clock;
        var time = left > 0 ? $"Hell in {left / 60}:{left % 60:00}" : "Es wird hell";
        return $"{time}, Leute drüben oder auf dem Eis: {OverThere(stage)}";
    }

    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Type != SquadType.Drone && squad.Fit.Any());

    private static MissionEnding End(Stage stage)
    {
        if (!IsAnyoneLeft(stage)) return new MissionEnding(Success.Failed, "Niemand kam zurück", "Vom Zug ist niemand mehr einsatzfähig.", null, []);
        var isSilenced = stage.Note(Silenced) != 0;
        var home = stage.Note(Home);
        var men = stage.Squads.SelectMany(squad => squad.Members).Where(man => man.Name is not null).ToList();
        var after = stage.Platoon!.After(men, man => !IsOverThere(man.Position), "Lauveufer, 14. Januar");
        var left = OverThere(stage);
        var text = isSilenced ? "Das Drohnenteam am anderen Ufer ist ausgeschaltet." : "Das Drohnenteam am anderen Ufer fliegt weiter.";
        if (home > 0) text += home == 1 ? " Einer vom Spähtrupp ist zurück." : $" {home} Leute vom Spähtrupp sind zurück.";
        else text += " Vom Spähtrupp ist niemand zurückgekommen.";
        if (left > 0) text += left == 1 ? " Einer von euch war noch drüben, als es hell wurde." : $" {left} von euch waren noch drüben, als es hell wurde.";
        var seed = (uint)(1009 + men.Sum(man => man.Id * (int)man.Condition.Wound) + home);
        return new MissionEnding(isSilenced && left <= MostLeftBehind ? Success.Full : Success.Partial, "Lauveufer, 14. Januar, morgens", text,
            after.Replenish(seed) with { SilencedDrones = isSilenced, ScoutsHome = home }, Scene(men, after, home > 0));
    }

    private static List<SceneLine> Scene(List<Soldier> men, Platoon after, bool areScoutsHome)
    {
        var roll = Roll(men, after);
        var scene = new List<SceneLine> { new(Soltau, StrengthOf(roll)) };
        if (IsBack(Cast.Wiebe))
        {
            scene.Add(new("Wiebe", "Mein Großvater ist mit dem Pferdewagen über das Eis gefahren."));
            scene.Add(new(Soltau, "Und?"));
            scene.Add(new("Wiebe", "Einmal ist es gebrochen. Das Pferd kam raus, der Wagen liegt noch unten."));
        }
        if (IsBack(Cast.Harms))
        {
            scene.Add(new("Harms", "Meine Finger spüre ich erst seit eben wieder."));
            scene.Add(new(Soltau, areScoutsHome ? "Sievers hat Tee. Sag, ich hätte dich geschickt." : "In der Küche steht Tee. Nimm dir zwei Becher."));
        }
        else if (IsBack(Cast.Kolb))
        {
            scene.Add(new("Kolb", "Wer nasse Socken hat, zieht sie aus. Jetzt, nicht nachher."));
            scene.Add(new(Soltau, "Ihr habt sie gehört."));
        }
        return scene;

        bool IsBack(string name) => roll.Any(member => member.Name == name && member.Fate == Fate.Serving);
    }
}
