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
    private const string Soltau = "Soltau";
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

    private const float SawmillReach = 38;

    /// <summary>Whoever is this close when the others leave is taken along.</summary>
    private const float TakenAlong = 45;

    private const string Scouts = "Spähtrupp";
    private const string Hillside = "Hang";
    private const string ScoutsGone = "Spähtrupp weicht aus";
    private const float LongestScouting = 75;

    private static readonly Assault[] Enemies =
    [
        new(Scouts, SquadType.Rifle, 5, 95, new(384, 140), [new(334, 203), new(308, 202)]),
        new("Straße 1", SquadType.Rifle, 6, 270, new(388, 132), [new(330, 206), new(292, 203), OberlauveGround.Village, new(200, 208), OberlauveGround.RoadOut]),
        new(Hillside, SquadType.Rifle, 5, 285, new(388, 112), [new(318, 74), new(262, 98), OberlauveGround.TrackEnd, new(178, 200), OberlauveGround.RoadOut]),
        new("MG 1", SquadType.MachineGun, 3, 470, new(390, 126), [new(336, 196), new(300, 204)]),
        new("Straße 2", SquadType.Rifle, 5, 480, new(388, 134), [new(330, 214), new(284, 228), new(222, 260), new(150, 216), OberlauveGround.RoadOut]),
        new("Straße 3", SquadType.Rifle, 8, 655, new(388, 132), [new(330, 200), OberlauveGround.Village, new(160, 214), OberlauveGround.RoadOut]),
        new("Hang 2", SquadType.Rifle, 8, 675, new(388, 112), [new(318, 74), new(262, 98), OberlauveGround.TrackEnd, new(130, 208), OberlauveGround.RoadOut]),
        new("Wiesen", SquadType.Rifle, 6, 690, new(382, 210), [new(320, 244), new(250, 262), new(170, 250), OberlauveGround.RoadOut]),
        new("MG 2", SquadType.MachineGun, 3, 680, new(390, 126), [new(310, 202), new(232, 206), new(170, 212)]),
    ];

    public static Scenario Create() => new("mission_oberlauve", "Oberlauve", "Die Straße halten, bis das Depot geräumt ist.", OberlauveGround.Create, Deploy,
    [
        new Step("hold", "Haltet die Straße, bis der vierte Wagen raus ist. Jeder Wagen nimmt eure Verwundeten mit, wenn sie verbunden sind.",
            new Goal("Die Straße halten, bis vier Wagen raus sind", stage => TrucksOut(stage) >= Wanted) { IsFailed = IsClosed })
        {
            Marks = _ => [new Mark(OberlauveGround.RoadOut, 8, "Zum Depot")],
            Ends = stage => TrucksOut(stage) >= Wanted || IsClosed(stage) && TrucksOut(stage) >= LeastForPartial,
        },
        new Step("withdraw", "Geht zurück zum Sägewerk. Nehmt alle mit.",
            new Goal("Alle zum Sägewerk bringen", stage => HasArrived(stage)),
            new Goal("Bleiben, bis der fünfte Wagen raus ist", stage => TrucksOut(stage) >= 5) { IsOptional = true, IsFailed = IsClosed },
            new Goal("Bleiben, bis der sechste Wagen raus ist", stage => TrucksOut(stage) >= 6) { IsOptional = true, IsFailed = IsClosed })
        {
            Marks = _ => [new Mark(OberlauveGround.Sawmill, SawmillReach, "Sägewerk")],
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
                "Verstärkung habe ich keine. Fragen?",
            ],
            [
                new MapNote("Torländer", new(372, 150), MapNoteKind.Enemy, OberlauveGround.Road[1..7]),
                new MapNote("Zweiter Zug", new(290, 236), MapNoteKind.Own),
                new MapNote("Zum Depot", OberlauveGround.RoadOut),
                new MapNote("Sägewerk", OberlauveGround.Sawmill),
                new MapNote("Damm", new(376, 250)),
            ], Squads: 4, End)
        {
            Status = stage => IsClosed(stage) ? $"{TrucksOut(stage)} von 6 Wagen raus, die Straße ist zu" : $"{TrucksOut(stage)} von 6 Wagen raus",
            CanLeave = stage => stage.Squads.SelectMany(squad => squad.Fit).Any(IsAtSawmill) && (TrucksOut(stage) >= Wanted || IsClosed(stage)),
        },
    };

    private static void Deploy(Stage stage)
    {
        Add(0, Alfa, SquadType.Rifle, new(294, 172));
        Add(1, Bravo, SquadType.Rifle, new(300, 230));
        Add(2, Charlie, SquadType.MachineGun, new(280, 204));
        Add(3, Delta, SquadType.Medic, new(236, 206));

        void Add(int number, string name, SquadType type, Vector2 place)
        {
            // Whoever is still in hospital is missing here, so a squad can be smaller or not there at all.
            var men = stage.Platoon!.Recruits(number);
            if (men.Count > 0) stage.Add(name, Player, type, place, East, men);
        }
    }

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
                ? "Die Straße ist zu. Wir sprengen, was noch hier steht. Geht zurück."
                : "Die Straße ist zu. Den Rest sprengen wir.");
            return;
        }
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
        if (clock > 3) stage.Say("start", Soltau, "Alle auf Empfang. Wir sind einundzwanzig, zählt eure Leute noch mal durch.");
        if (clock > 40) SayFrom(stage, Alfa, "fog", "Man sieht keine hundert Meter. Hören tut man sie aber.");

        if (stage.IsInSight(Scouts) && stage.IsFirst("Spähtrupp gesehen"))
        {
            stage.Note("Gesehen um", (int)clock);
            SayFrom(stage, Bravo, "scouts", "Bewegung auf der Straße. Vier, fünf Mann. Sind das sicher keine von uns?");
        }
        if (stage.HasSaid("scouts") && clock > stage.Note("Gesehen um") + 5) stage.Say("scouts_answer", Soltau, "Von uns ist da keiner mehr.");
        if (stage.HasSaid("scouts_answer") && stage.Note(ScoutsGone) is > 0 and var gone && clock > gone + 14 && !stage.IsInSight(Scouts))
            SayFrom(stage, Alfa, "scouts_gone", "Die sind weg. Die wollten nur wissen, wo wir liegen.");

        if (stage.IsInSight(Hillside))
            SayFrom(stage, Alfa, "hillside", "Die kommen oben durch den Wald. Da geht ein Rückeweg runter bis hinter die Häuser.");

        if (trucks >= 1) stage.Say("truck_1", Company, "Erster Wagen ist raus.");
        if (trucks >= 2)
        {
            stage.Say("truck_2", Company, "Zweiter ist raus. Beim dritten springt der Motor nicht an, das dauert.");
            if (clock > Trucks[1] + 25) stage.Say("thaler", Thaler, "Kompanie, Thaler. Ich steh noch am Schieberhaus. Soll ich den Stollen zumachen?");
            if (clock > Trucks[1] + 33) stage.Say("thaler_answer", Company, "Nein. Der bleibt offen, da trinken Leute draus. Kommen Sie da weg.");
        }
        if (trucks >= 3) stage.Say("truck_3", Company, "Dritter ist raus. Der läuft jetzt.");
        if (trucks >= 4) stage.Say("truck_4", Company, "Vierter ist raus. Zwoter Zug, ihr könnt gehen.");
        if (trucks >= 5) stage.Say("truck_5", Company, "Fünfter ist raus.");
        if (trucks >= 6) stage.Say("truck_6", Company, "Das waren alle sechs. Das hätte ich nicht gedacht. Jetzt raus da.");

        if (stage.Note(Loaded) != 0) stage.Say("wounded_loaded", Company, "Eure Verwundeten haben wir mit drauf.");

        if (stage.Squads.SelectMany(squad => squad.Members).Any(man => !man.Condition.IsAlive))
            stage.Say("first_fallen", Soltau, "Name an mich. Den Rest macht ihr später.");

        if (trucks < Wanted && !IsClosed(stage)) return;
        var isLeaving = stage.Heard<MoveCommand>().Any(command => Vector2.Distance(command.Order.Target, OberlauveGround.Sawmill) < 60);
        if (isLeaving) SayFrom(stage, Alfa, "leaving", "Zwei gehen, zwei schießen. Keiner rennt auf der Straße.");
        else if (trucks == Wanted && !IsClosed(stage) && clock > Trucks[Wanted - 1] + 60 && !stage.HasSaid("leaving"))
            SayFrom(stage, Bravo, "waiting", "War das nicht der vierte? Worauf warten wir?");
        if (!stage.HasSaid("sawmill") && !stage.HasSaid("sawmill_without_kolb") && stage.Squads.Any(squad => squad.Fit.Any(IsAtSawmill)))
        {
            // One of them can no longer be there to look after the others.
            var isKolbHere = stage.Squads.SelectMany(squad => squad.Fit).Any(man => man.Name == Cast.Kolb);
            stage.Say(isKolbHere ? "sawmill" : "sawmill_without_kolb", Soltau, isKolbHere
                ? "Setzt euch. Trinken. Wer blutet, geht zu Kolb, auch wenn es nur ein bisschen ist."
                : "Setzt euch. Trinken. Wer blutet, sagt es mir, auch wenn es nur ein bisschen ist.");
        }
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
        if (IsHere(Cast.Wiebe))
        {
            scene.Add(new("Wiebe", "Hast du das bei der Spedition auch so gemacht?"));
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
