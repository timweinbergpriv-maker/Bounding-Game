using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The first morning: hold the road through the village until four of six trucks have left the depot,
/// then get away to the sawmill. Whoever stays longer saves more and gets away with more trouble.
/// </summary>
internal static class OberlauveMission
{
    private const int Player = 0;
    private const float East = 0;

    private const string Alfa = "Alfa";
    private const string Bravo = "Bravo";
    private const string Charlie = "Charlie";
    private const string Delta = "Delta";

    private const string Company = "Kompanie";
    private const string Dahlke = "Oberleutnant Dahlke";
    private const string Soltau = "Soltau";
    private const string Deputy = "deine Stellvertreterin";
    private const string Thaler = "Thaler";

    private const int Wanted = 4;
    private const int LeastForPartial = 2;

    /// <summary>When each truck is loaded and gone, in seconds.</summary>
    private static readonly float[] Trucks = [240, 370, 520, 630, 750, 870];

    private const string Closed = "Straße zu";
    private const int MenToClose = 3;
    private const float RoadReach = 30;

    /// <summary>Nobody carries a wounded man away with an enemy as near as this.</summary>
    private const float OutOfReach = 40;
    private const string Loaded = "Verwundete auf dem Wagen";

    /// <summary>On the road at the western end of the village, where the fire from the dam does not reach.</summary>
    public static readonly Vector2 Crates = new(214, 206);
    private const int MagazinesInCrates = 120;

    /// <summary>Not noted in matches saved before there were crates.</summary>
    private const string HasCrates = "Munitionskisten";

    private const float SawmillReach = 38;

    /// <summary>Whoever is this close when the others leave is taken along.</summary>
    private const float TakenAlong = 45;

    private const string Scouts = "Spähtrupp";
    private const string Hillside = "Hang";
    private const string LastOnRoad = "Straße 3";
    private const string LastOnHillside = "Hang 2";
    private const string LastOnMeadows = "Wiesen";
    private const string ScoutsGone = "Spähtrupp weicht aus";
    private const float LongestScouting = 75;

    private static readonly Assault[] Enemies =
    [
        new(Scouts, SquadType.Rifle, 5, 95, new(384, 140), [new(334, 203), new(308, 202)]),
        new("Straße 1", SquadType.Rifle, 6, 270, new(388, 132), [new(330, 206), new(292, 203), OberlauveGround.Village, new(200, 208), OberlauveGround.RoadOut]),
        new(Hillside, SquadType.Rifle, 5, 285, new(388, 112), [new(318, 74), new(262, 98), OberlauveGround.TrackEnd, new(178, 200), OberlauveGround.RoadOut]),
        new("MG 1", SquadType.MachineGun, 3, 470, new(390, 126), [new(336, 196), new(300, 204)]),
        new("Straße 2", SquadType.Rifle, 5, 480, new(388, 134), [new(330, 214), new(284, 228), new(222, 260), new(150, 216), OberlauveGround.RoadOut]),
        new(LastOnRoad, SquadType.Rifle, 8, 655, new(388, 132), [new(330, 200), OberlauveGround.Village, new(160, 214), OberlauveGround.RoadOut]),
        new(LastOnHillside, SquadType.Rifle, 8, 675, new(388, 112), [new(318, 74), new(262, 98), OberlauveGround.TrackEnd, new(130, 208), OberlauveGround.RoadOut]),
        new(LastOnMeadows, SquadType.Rifle, 6, 690, new(382, 210), [new(320, 244), new(250, 262), new(170, 250), OberlauveGround.RoadOut]),
        new("MG 2", SquadType.MachineGun, 3, 680, new(390, 126), [new(310, 202), new(232, 206), new(170, 212)]),
    ];

    public static Scenario Create() => new("mission_oberlauve", "Oberlauve", "Die Straße halten, bis das Depot geräumt ist.", OberlauveGround.Create, Deploy,
    [
        new Step("hold", "Im Depot westlich vom Dorf werden sechs Lastwagen beladen. Haltet den Gegner auf, bis vier davon weg sind. "
                + "Stehen drei Gegner an der Straße zum Depot, kommt kein Wagen mehr durch. Verbundene Schwerverwundete fahren mit jedem Wagen mit.",
            new Goal("Die Straße halten, bis vier Wagen weg sind", stage => TrucksOut(stage) >= Wanted) { IsFailed = IsClosed })
        {
            Marks = stage => [new Mark(OberlauveGround.RoadOut, 8, "Straße zum Depot"), .. CratesMark(stage)],
            Ends = stage => TrucksOut(stage) >= Wanted || IsClosed(stage) && TrucksOut(stage) >= LeastForPartial,
        },
        new Step("withdraw", "Geht zurück zum Sägewerk im Südwesten und nehmt alle mit. Solange die Straße frei ist, könnt ihr noch auf die letzten Wagen warten. "
                + "Der Gegner kommt jetzt aber mit deutlich mehr Leuten.",
            new Goal("Alle zum Sägewerk bringen", stage => HasArrived(stage)),
            new Goal("Warten, bis der fünfte Wagen weg ist", stage => TrucksOut(stage) >= 5) { IsOptional = true, IsFailed = IsClosed },
            new Goal("Warten, bis der sechste Wagen weg ist", stage => TrucksOut(stage) >= 6) { IsOptional = true, IsFailed = IsClosed })
        {
            Marks = stage => [new Mark(OberlauveGround.Sawmill, SawmillReach, "Sägewerk"), .. CratesMark(stage)],
            Ends = HasArrived,
        },
    ])
    {
        Meanwhile = Update,
        IsLost = stage => !IsAnyoneLeft(stage) || IsClosed(stage) && TrucksOut(stage) < LeastForPartial,
        Mission = new Mission("14. März, 5:40 Uhr. Nebel.", "Oberleutnant Dahlke",
            [
                "Morgen. Seit halb vier sind Torländer auf dem Damm. Wie viele, weiß ich nicht. Die Wache dort meldet sich nicht mehr.",
                "Unser Depot liegt hinter Oberlauve, an der Straße. Sechs Wagen, die gerade beladen werden. Vier davon brauche ich unbedingt, "
                    + "das sind Munition und Verbandszeug für die ganze Kompanie.",
                "Ihr haltet die Straße, bis der vierte Wagen raus ist. Dann geht ihr zurück zum Sägewerk. Wenn ihr länger könnt, gut. "
                    + "Wenn nicht, will ich darüber keine Diskussion.",
                "Munition stellen wir euch in Kisten auf die Straße, hinten im Dorf. Verstärkung habe ich keine. Fragen?",
            ],
            [
                new MapNote("Torländer", new(372, 150), MapNoteKind.Enemy, OberlauveGround.Road[1..7]),
                new MapNote("Zweiter Zug", new(290, 236), MapNoteKind.Own),
                new MapNote("Munition", Crates),
                new MapNote("Zum Depot", OberlauveGround.RoadOut),
                new MapNote("Sägewerk", OberlauveGround.Sawmill),
                new MapNote("Damm", new(376, 250)),
            ], Squads: 4, End)
        {
            Status = Status,
            CanLeave = stage => stage.Squads.SelectMany(squad => squad.Fit).Any(IsAtSawmill) && (TrucksOut(stage) >= Wanted || IsClosed(stage)),
        },
    };

    private static void Deploy(Stage stage)
    {
        Add(0, Alfa, SquadType.Rifle, new(294, 172));
        Add(1, Bravo, SquadType.Rifle, new(300, 230));
        Add(2, Charlie, SquadType.MachineGun, new(280, 204));
        Add(3, Delta, SquadType.Medic, new(236, 206));
        stage.PutDownAmmunition(Player, Crates, MagazinesInCrates);
        stage.Note(HasCrates, 1);

        void Add(int number, string name, SquadType type, Vector2 place)
        {
            // Whoever is still in hospital is missing here, so a squad can be smaller or not there at all.
            var men = stage.Platoon!.Recruits(number);
            if (men.Count > 0) stage.Add(name, Player, type, place, East, men);
        }
    }

    /// <summary>Empty crates are of no use to anyone, so nothing points at them any more.</summary>
    private static IEnumerable<Mark> CratesMark(Stage stage) => stage.AmmunitionAt(Crates) > 0 ? [new Mark(Crates, 4, "Munition")] : [];

    private static void Update(Stage stage)
    {
        foreach (var enemy in Enemies) enemy.Update(stage);
        SendScoutsBack(stage);
        DriveTrucks(stage);
        Talk(stage);
    }

    /// <summary>They only want to know where the road is held. The first shots tell them.</summary>
    private static void SendScoutsBack(Stage stage)
    {
        if (!stage.Has(Scouts) || stage.Note(ScoutsGone) != 0) return;
        var hasFound = stage[Scouts].IsInCombat || stage.Clock > Enemies[0].At + LongestScouting;
        if (!hasFound) return;
        stage.Note(ScoutsGone, (int)stage.Clock);
        Enemies[0].Withdraw(stage);
    }

    private static void DriveTrucks(Stage stage)
    {
        if (IsClosed(stage)) return;
        var enemies = stage.Enemies.SelectMany(squad => squad.Fit)
            .Count(man => man.Condition.Spirit != Spirit.Broken && Vector2.Distance(man.Position, OberlauveGround.RoadOut) < RoadReach);
        if (enemies >= MenToClose && TrucksOut(stage) < Trucks.Length)
        {
            stage.Note(Closed, 1);
            stage.Say("road_lost", Company, TrucksOut(stage) < Wanted
                ? "Der Gegner steht auf der Straße zum Depot, es kommt kein Wagen mehr durch. Geht zurück zum Sägewerk."
                : "Der Gegner steht auf der Straße zum Depot. Die letzten Wagen sprengen wir. Geht zurück zum Sägewerk.",
                role: Dahlke);
            return;
        }
        if (enemies > 0 && TrucksOut(stage) < Wanted)
            stage.Say("road_threatened", Company, "Gegner an der Straße zum Depot. Vertreibt sie, sonst kommt kein Wagen mehr durch.", role: Dahlke);
        if (TrucksOut(stage) == Trucks.Length || stage.Clock < Trucks[TrucksOut(stage)]) return;
        stage.Note("Wagen", TrucksOut(stage) + 1);
        LoadWounded(stage);
    }

    /// <summary>A truck takes along who can no longer walk, is bandaged and does not lie among the enemy.</summary>
    private static void LoadWounded(Stage stage)
    {
        var enemies = stage.Enemies.SelectMany(squad => squad.Fit).Select(man => man.Position).ToList();
        foreach (var man in stage.Squads.SelectMany(squad => squad.Members).Where(IsHelpless).Where(man => !man.Condition.IsBleeding))
        {
            if (enemies.Any(enemy => Vector2.Distance(enemy, man.Position) < OutOfReach)) continue;
            stage.Evacuate(man);
            stage.Note(Loaded, 1);
        }
    }

    private static void Talk(Stage stage)
    {
        var clock = stage.Clock;
        var trucks = TrucksOut(stage);
        if (clock > 3) FromSoltau("start", "Wir sind 21 Leute. Die Torländer kommen von Osten über die Straße. Geht in die Häuser und wartet dort auf sie.");
        if (clock > 40) SayFrom(stage, Alfa, "fog", "Im Nebel sehen wir nur rund hundert Meter weit. Achtet auf Geräusche.");

        if (stage.Note(HasCrates) != 0 && clock > 60) FromSoltau("ammunition", "Hinten im Dorf stehen Kisten mit Munition auf der Straße. Wer wenig hat, holt sich dort neue.");
        if (stage.Note(HasCrates) != 0 && stage.AmmunitionAt(Crates) == 0) FromSoltau("ammunition_gone", "Die Munitionskisten sind leer. Mehr haben wir nicht, geht sparsam damit um.");

        if (stage.IsInSight(Scouts) && stage.IsFirst("Spähtrupp gesehen"))
        {
            stage.Note("Gesehen um", (int)clock);
            SayFrom(stage, Bravo, "scouts", "Gegner auf der Straße, sie kommen von Osten. Vier oder fünf Leute.");
        }
        if (stage.HasSaid("scouts") && clock > stage.Note("Gesehen um") + 5) FromSoltau("scouts_answer", "Das ist nur ein Spähtrupp. Der richtige Angriff kommt danach.");
        if (stage.HasSaid("scouts_answer") && stage.Note(ScoutsGone) is > 0 and var gone && clock > gone + 14 && !stage.IsInSight(Scouts))
            SayFrom(stage, Alfa, "scouts_gone", "Der Spähtrupp ist weg. Jetzt wissen sie, wo wir stehen.");

        if (stage.IsInSight(Hillside))
            SayFrom(stage, Alfa, "hillside", "Gegner im Wald nördlich vom Dorf. Von dort führt ein Weg bis hinter unsere Häuser.");
        if (stage.IsInSight(LastOnRoad) || stage.IsInSight(LastOnHillside) || stage.IsInSight(LastOnMeadows))
            SayFrom(stage, Bravo, "many", "Das sind viel mehr als vorhin. Lange können wir das Dorf nicht mehr halten.");

        if (trucks >= 1) FromCompany("truck_1", "Der erste Wagen ist weg. Noch drei, dann könnt ihr gehen.");
        if (trucks >= 2) FromCompany("truck_2", "Der zweite Wagen ist weg. Beim dritten springt der Motor nicht an, der braucht länger.");
        if (trucks >= 3) FromCompany("truck_3", "Der dritte Wagen ist weg. Noch einer, dann könnt ihr gehen.");
        if (trucks >= 4) FromCompany("truck_4", "Der vierte Wagen ist weg. Das reicht uns. Geht zurück zum Sägewerk.");
        if (trucks >= 5) FromCompany("truck_5", "Der fünfte Wagen ist weg. Einer steht noch hier.");
        if (trucks >= 6) FromCompany("truck_6", "Alle sechs Wagen sind weg. Geht jetzt sofort zurück zum Sägewerk.");

        if (stage.Note(Loaded) != 0) FromCompany("wounded_loaded", "Eure Schwerverwundeten sind mit dem Wagen weg und in Sicherheit.");

        if (stage.Squads.SelectMany(squad => squad.Members).Any(man => !man.Condition.IsAlive))
            FromSoltau("first_fallen", "Wir haben den ersten Toten. Ich schreibe den Namen auf. Macht weiter.");

        if (trucks < Wanted && !IsClosed(stage)) return;
        var isLeaving = stage.Heard<MoveCommand>().Any(command => Vector2.Distance(command.Order.Target, OberlauveGround.Sawmill) < 60);
        if (isLeaving) SayFrom(stage, Alfa, "leaving", "Wir gehen zurück. Die einen laufen, die anderen geben ihnen Feuerschutz.");
        else if (trucks == Wanted && !IsClosed(stage) && clock > Trucks[Wanted - 1] + 60 && !stage.HasSaid("leaving"))
            SayFrom(stage, Bravo, "waiting", "Der vierte Wagen ist weg. Gehen wir zurück zum Sägewerk, oder warten wir auf die letzten?");
        if (!stage.HasSaid("sawmill") && !stage.HasSaid("sawmill_without_kolb") && stage.Squads.Any(squad => squad.Fit.Any(IsAtSawmill)))
        {
            // One of them can no longer be there to look after the others.
            var isKolbHere = stage.Squads.SelectMany(squad => squad.Fit).Any(man => man.Name == Cast.Kolb);
            FromSoltau(isKolbHere ? "sawmill" : "sawmill_without_kolb", isKolbHere
                ? "Die Ersten sind am Sägewerk. Wer verwundet ist, geht zu Kolb, unserer Sanitäterin."
                : "Die Ersten sind am Sägewerk. Wer verwundet ist, meldet sich bei mir.");
        }

        void FromSoltau(string id, string text) => stage.Say(id, Soltau, text, role: Deputy);
        void FromCompany(string id, string text) => stage.Say(id, Company, text, role: Dahlke);
    }

    /// <summary>Where the loading stands, and how long the player still has to hold out.</summary>
    private static string Status(Stage stage)
    {
        var trucks = TrucksOut(stage);
        if (trucks == Trucks.Length) return "Alle 6 Wagen sind weg";
        if (IsClosed(stage)) return $"{trucks} von 6 Wagen weg, die Straße ist gesperrt";
        var left = Math.Max(0, (int)MathF.Ceiling(Trucks[trucks] - stage.Clock));
        return $"{trucks} von 6 Wagen weg, der nächste fährt in {left / 60}:{left % 60:00}";
    }

    /// <summary>The leader of the squad says it, whoever that is by now. If nobody there is left, another squad does.</summary>
    private static void SayFrom(Stage stage, string name, string id, string text)
    {
        if (stage.HasSaid(id)) return;
        foreach (var squad in new[] { name, Alfa, Bravo, Charlie, Delta }.Where(stage.Has).Select(each => stage[each]))
        {
            if (squad.Leader is not { Condition: { IsConscious: true, Spirit: not Spirit.Broken } } leader) continue;
            stage.Say(id, Surname(leader.Name!), text, squad);
            return;
        }
    }

    /// <summary>Whoever only runs away may still come to his senses, so he counts.</summary>
    private static bool IsAnyoneLeft(Stage stage) => stage.Squads.Any(squad => squad.Fit.Any());

    private static int TrucksOut(Stage stage) => stage.Note("Wagen");
    private static bool IsClosed(Stage stage) => stage.Note(Closed) != 0;
    private static bool IsAtSawmill(Soldier man) => Vector2.Distance(man.Position, OberlauveGround.Sawmill) < SawmillReach;

    /// <summary>Nobody is left out there, neither on his feet nor lying wounded. Otherwise the player decides when to go.</summary>
    private static bool HasArrived(Stage stage) =>
        stage.Squads.SelectMany(squad => squad.Members).Where(man => man.Condition is { IsAlive: true, IsEvacuated: false }).ToList() is { Count: > 0 } men && men.All(IsAtSawmill);
    private static bool IsHelpless(Soldier man) => man.Condition is { IsAlive: true, IsEvacuated: false, Wound: >= Wound.Severe };

    private static string Surname(string name) => name[(name.LastIndexOf(' ') + 1)..];

    private static MissionEnding End(Stage stage)
    {
        var trucks = TrucksOut(stage);
        if (trucks < LeastForPartial || !IsAnyoneLeft(stage))
        {
            return new MissionEnding(Success.Failed, "Oberlauve ist verloren", trucks < LeastForPartial
                ? "Die Straße war zu früh zu. Das Depot steht noch, wo es stand."
                : "Vom Zug kommt niemand am Sägewerk an.", null, []);
        }

        var men = stage.Squads.SelectMany(squad => squad.Members).ToList();
        var after = stage.Platoon!.After(men, man => Vector2.Distance(man.Position, OberlauveGround.Sawmill) < TakenAlong, "Oberlauve, 14. März");
        var supplies = new Supplies(Smoke: trucks < Wanted ? 0 : trucks == Wanted ? 1 : 2, Dressings: trucks < Wanted ? 0 : trucks < 6 ? 1 : 2);
        var seed = (uint)(1 + men.Sum(man => man.Id * (int)man.Condition.Wound) + trucks);
        var text = trucks switch
        {
            6 => "Alle sechs Wagen sind durch. Rauch und Verbandszeug reichen für die nächsten Tage.",
            5 => "Fünf Wagen sind durch. Vom Rauch gibt es mehr als erwartet.",
            4 => "Vier Wagen sind durch. Es reicht.",
            _ => $"Nur {InWords(trucks)} Wagen sind durch. Rauch und Verbandszeug sind für die nächsten Tage knapp.",
        };
        return new MissionEnding(trucks < Wanted ? Success.Partial : Success.Full, "Sägewerk, 14. März, mittags", text,
            after.Replenish(seed) with { Supplies = supplies }, Scene(men, after));
    }

    private static List<SceneLine> Scene(List<Soldier> men, Platoon after)
    {
        var deployed = men.Select(man => man.Name).ToHashSet();
        var roll = after.Members.Where(member => deployed.Contains(member.Name)).ToList();
        var fallen = roll.Count(member => member.Fate == Fate.Fallen);
        var missing = roll.Count(member => member.Fate == Fate.Missing);
        var wounded = roll.Count(member => member is { Fate: Fate.Serving, Away: > 0 });
        var present = roll.Count - fallen - missing;
        var strength = fallen + missing + wounded == 0
            ? "Niemand fehlt. Schreib ich trotzdem auf."
            : string.Join(" ", new[]
            {
                present switch { 0 => "Keiner ist da.", 1 => "Einer ist da.", _ => $"{Capital(InWords(present))} sind da." },
                wounded > 0 ? $"{Capital(InWords(wounded))} verwundet." : "",
                fallen > 0 ? $"{Capital(InWords(fallen))} gefallen." : "",
                missing > 0 ? $"{Capital(InWords(missing))} vermisst." : "",
            }.Where(part => part.Length > 0));
        var scene = new List<SceneLine> { new(Soltau, strength) };
        // The gallery comes up again later, so whoever plays on has to know what it is.
        scene.Add(new(Thaler, "Unter dem Damm liegt der Stollen, aus dem das ganze Tal sein Trinkwasser hat. Ich war heute früh noch dort und hätte ihn zudrehen können."));
        scene.Add(new(Soltau, "Und warum hast du nicht?"));
        scene.Add(new(Thaler, "Die Kompanie hat Nein gesagt. Da trinken Leute draus."));
        if (IsHere(Cast.Wiebe))
        {
            scene.Add(new("Wiebe", "Hast du früher in der Spedition auch alles so genau gezählt?"));
            scene.Add(new(Soltau, "Paletten. Ja."));
            scene.Add(new("Wiebe", "Morgen sind wir in Kaltenried."));
            scene.Add(new(Soltau, "Ich weiß, wo du wohnst, Janek."));
        }
        else if (IsHere(Cast.Ahlers))
        {
            scene.Add(new("Ahlers", "Morgen sind wir in Kaltenried. Da kommt Janek her."));
            scene.Add(new(Soltau, "Ich weiß. Ich geh zu seinem Bruder, wenn der noch da ist."));
        }
        return scene;

        bool IsHere(string name) => roll.Any(member => member.Name == name && member.Fate == Fate.Serving);
    }

    private static string InWords(int number) => number switch
    {
        0 => "keiner", 1 => "einer", 2 => "zwei", 3 => "drei", 4 => "vier", 5 => "fünf", 6 => "sechs", 7 => "sieben", 8 => "acht", 9 => "neun",
        10 => "zehn", 11 => "elf", 12 => "zwölf", 13 => "dreizehn", 14 => "vierzehn", 15 => "fünfzehn", 16 => "sechzehn", 17 => "siebzehn",
        18 => "achtzehn", 19 => "neunzehn", 20 => "zwanzig", 21 => "einundzwanzig", _ => number.ToString(),
    };

    private static string Capital(string word) => char.ToUpper(word[0]) + word[1..];
}
