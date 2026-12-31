using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;

namespace Bounding.Game;

/// <summary>A map symbol with what it stands for.</summary>
public sealed record ManualSign(TacticalSign Sign, string Name, string Help);

/// <summary>One page of the manual.</summary>
/// <param name="Topic">What the page is about, a kind of the simulation or a name. Other pages point to it with this.</param>
/// <param name="Text">Its paragraphs.</param>
public sealed record ManualPage(object Topic, string Title, params string[] Text)
{
    /// <summary>The map symbol beside the title.</summary>
    public TacticalSign? Sign { get; init; }

    /// <summary>The key that does it, always the present one.</summary>
    public Shortcut? Key { get; init; }

    public IEnumerable<ManualFact> Facts { get; init; } = [];

    /// <summary>A second table under a caption of its own.</summary>
    public (string Caption, IEnumerable<ManualFact> Facts)? More { get; init; }

    public IReadOnlyList<ManualSign> Signs { get; init; } = [];

    /// <summary>The topics of pages that belong to it.</summary>
    public object[] Links { get; init; } = [];
}

public sealed record ManualChapter(string Name, string Help, IReadOnlyList<ManualPage> Pages);

/// <summary>
/// What stands in the manual. New kinds of squads, weapons, buildings and works get their page by themselves,
/// the figures come from <see cref="ManualFacts"/>, keys and commands from <see cref="Controls"/>. Only what
/// is worth saying beyond that is written here.
/// </summary>
public static class Manual
{
    /// <summary>Topics that are no kind of the simulation.</summary>
    private enum Topic
    {
        Lorry, HandGrenade, SmokeGrenade, Jammer, RightClick, Card, Conduct, Cover, Suppression, Morale, Stamina, Wounded, Sight, Weather, Houses,
        Alone, Radio, Supply, Sites, Men, Refill, Victory, Waves, SquadSigns, EnemySigns, MarkSigns, Experience,
        Online, Together, Pairs, Chat, PointOut, WorkUnderFire, DrawnLine, Queue, AttackWays, Practice, Bridges,
    }

    /// <summary>Put together anew each time, because keys and language may have changed.</summary>
    public static IReadOnlyList<ManualChapter> Write() =>
    [
        new("Truppen", "Alle Trupps zu Fuß.", [.. Enum.GetValues<SquadType>().Where(type => Balance.Default.Squads[type].Vehicle is null).Select(Page)]),
        new("Fahrzeuge", "Panzer und Lastwagen.",
        [
            .. Enum.GetValues<SquadType>().Where(type => Balance.Default.Squads[type].Vehicle is not null).Select(Page),
            new(Topic.Lorry, "Lastwagen", "Lastwagen bringen deinen Nachschub vom Kartenrand und von deinen Orten zum Hauptstützpunkt. Sie fahren von selbst, Befehle kannst du ihnen nicht geben.",
                "Vor einer gesperrten Straße warten sie. Steht der Gegner allein am Lastwagen, erbeutet er die Ladung. Umgekehrt kannst du auch die Lastwagen des Gegners abfangen.") { Links = [Topic.Supply, StructureKind.Outpost] },
        ]),
        new("Waffen", "Gewehre, schwere Waffen, Granaten, Drohnen und Artillerie.",
        [
            .. Enum.GetValues<WeaponType>().Select(Page),
            new(Topic.HandGrenade, "Handgranate", "Jeder Soldat hat welche. Von selbst wirft er sie auf Gegner in der Nähe und vor dem Säubern in ein Haus. Mit „Handgranate“ auf der Befehlskarte bestimmst du die Stelle.",
                "Wer eine neben sich landen sieht, springt weg oder wirft sich hin. In Räumen wirkt sie stärker.",
                "Ins Obergeschoss kommt sie von draußen nur durch ein Fenster und nur aus der Nähe. Nicht jeder Wurf geht hinein: Was die Wand trifft, fällt vor das Haus zurück. Von selbst wirft ein Soldat deshalb nur so, wenn keiner seiner Kameraden vor dem Haus steht. Auf deinen Befehl wirft er immer, wenn er an das Fenster herankommt.")
                { Facts = ManualFacts.OfHandGrenade(), Links = [Deed.Grenade, Topic.Houses] },
            new(Topic.SmokeGrenade, "Rauchgranate", "Rauch nimmt beiden Seiten die Sicht. Trupps werfen ihn von selbst, wenn sie sich zurückziehen oder Verwundete holen, und auf Befehl dorthin, wo du ihn brauchst.",
                "Wer durch Rauch läuft, wird erst auf wenige Schritte gesehen.") { Facts = ManualFacts.OfSmokeGrenade(), Links = [Deed.Smoke, FireKind.Smoke] },
            .. Enum.GetValues<GearType>().Where(type => type != GearType.None).Select(Page),
            .. Enum.GetValues<DroneKind>().Select(Page),
            new(Topic.Jammer, "Störsender", "Der Störsender nimmt allen Drohnen im Umkreis den Funk, dann fallen sie herunter. Das trifft auch deine eigenen.",
                "Der Störtrupp schaltet ihn selbst ein, sobald jemand eine Drohne meldet. Wer sendet, den kann der Gegner anpeilen.")
                { Facts = [new("Wirkung", Words.Of($"{Balance.Default.Drones.JammerRadius:0} m im Umkreis"))], Links = [SquadType.Jammer, DroneKind.Strike] },
            .. Enum.GetValues<FireKind>().Select(Page),
        ]),
        new("Gebäude", "Was Pioniere am Stützpunkt und an der Straße bauen.", [.. Enum.GetValues<StructureKind>().Select(Page)]),
        new("Stellungen", "Gräben, Unterstände und andere Deckung.",
        [
            .. Enum.GetValues<WorkKind>().Where(kind => !kind.IsObstacle()).Select(Page),
            Command(Deed.Entrench, Controls.Entrench, WorkKind.Trench, WorkKind.Dugout, StructureKind.Outpost, SquadType.Engineer),
            new(Topic.DrawnLine, "Stellungen ziehen",
                "Was deine Trupps bauen, ziehst du selbst: Wähl auf der Befehlskarte aus, was entstehen soll, und zieh dann mit gedrückter linker Maustaste die Linie, im Gelände oder auf der Lagekarte. Ein einfacher Klick baut die übliche Länge.",
                "Lässt du mit Umschalt los, setzt du eine Ecke und ziehst weiter. Die Rücktaste nimmt die letzte Ecke zurück, ein Rechtsklick bricht ab.",
                "Die kurzen Striche zeigen, wohin die Stellung schaut. Bei der MG-Stellung legt das Ziehen nur die Richtung fest.",
                "Was noch nicht gebaut ist, bleibt mit Absperrband markiert, auch wenn der Trupp weggeht. Weitere Trupps bauen nach einem Rechtsklick darauf mit, dann geht es schneller. Hindernisse, Netze, Dächer und MG-Stellungen bauen nur Pioniere.",
                "Arbeitet niemand mehr daran, wird das Band rot-weiß und ein Schild zeigt, was unfertig ist. Ein Klick auf „Weiterbauen“ schickt die ausgewählten Trupps hin, sonst den nächsten freien.",
                "Halt die rechte Maustaste auf der Baustelle gedrückt, um den Plan aufzugeben. Was schon steht, bleibt.",
                "Neben der Maus stehen Länge und Dauer, in einer Operation auch die Kosten. Rot ist, wo nicht gebaut werden kann. Sind mehrere Trupps ausgewählt, teilen sie sich die Linie.")
                { Key = Controls.TurnBuilding, Facts = [new("Länge", Words.Of($"Höchstens {Balance.Default.Works.LongestLine:0} m auf einmal"))], Links = [WorkKind.Trench, WorkKind.GunNest, WorkKind.DroneNet, WorkKind.Wire] },
            new(Topic.WorkUnderFire, "Bauen unter Beschuss",
                "Ein Bauauftrag geht nicht verloren. Taucht ein Gegner auf oder wird der Trupp beschossen, legt er die Spaten weg und wehrt sich. Beim Trupp steht dann, dass der Stellungsbau unterbrochen ist.",
                "Hat der Trupp den Gegner im Griff, gibt die Hälfte Feuerschutz und die anderen bauen weiter. Wer dabei gräbt, tut es liegend und langsamer. Ist das Gefecht vorbei, bauen wieder alle. Wer die Nerven verloren hat, kommt später dazu und hält die anderen nicht auf.",
                "Erst ein neuer Befehl von dir beendet die Arbeit.") { Links = [Topic.Cover, Topic.Suppression] },
        ]),
        new("Hindernisse", "Was den Gegner aufhält.",
        [
            .. Enum.GetValues<WorkKind>().Where(kind => kind.IsObstacle()).Select(Page),
            Command(Deed.Clear, Controls.ClearObstacles, SquadType.Engineer),
            new(Topic.Bridges, "Brücken",
                "Über einen Fluss kommt man nur auf Brücken. Pioniere können sie sprengen und wieder reparieren. Halt dafür die rechte Maustaste auf der Brücke gedrückt, dann steht beides auf der Befehlskarte.",
                Words.Of($"Zum Sprengen bringt der Trupp vom Ufer aus Ladungen an und geht dann in Deckung. Die Brücke fliegt in die Luft, sobald alle deine Leute mindestens {Balance.Default.Bridges.ClearMetres:0} m weg sind. Wer dann noch darauf steht, ist verloren, auch Panzer und Lastwagen des Gegners. Den Knall hören beide Seiten."),
                "Ohne die Brücke suchen sich Trupps und Lastwagen einen anderen Weg. Gibt es keinen, kommt auf der anderen Seite kein Nachschub mehr an.",
                "Zum Reparieren reicht ein Rechtsklick auf die Trümmer. Die Pioniere legen eine Behelfsbrücke über die Lücke, die alles trägt. Dass eine Brücke wieder steht, weiß der Gegner erst, wenn er sie sieht.",
                "Unterbrochene Arbeit bleibt liegen, und andere Pioniere können sie fortsetzen. Unter Beschuss arbeitet niemand. In der Verteidigung muss die letzte Brücke stehen bleiben, und in den Missionen der Kampagne geht beides nicht. Der Computergegner repariert Brücken und sprengt auch welche, auf „Leicht“ nicht. Einen Weg hinüber lässt er immer stehen.")
                {
                    Facts =
                    [
                        new("Sprengen", Words.Of($"{Balance.Default.Bridges.ChargeSeconds:0} Sekunden mit {Balance.Default.Bridges.FullCrew} Pionieren, kostet {Balance.Default.Bridges.ChargeCost:0} Nachschub")),
                        new("Reparieren", Words.Of($"{Balance.Default.Bridges.MendSeconds:0} Sekunden mit {Balance.Default.Bridges.FullCrew} Pionieren, kostet {Balance.Default.Bridges.MendCost:0} Nachschub")),
                    ],
                    Links = [SquadType.Engineer, Topic.Lorry, Topic.Supply, Topic.Card],
                },
        ]),
        new("Befehle", "Was du deinen Trupps sagen kannst.", [.. Commands()]),
        new("Gefecht", "Wie deine Leute sehen, schießen, Deckung suchen und durchhalten.", [.. Battle()]),
        new("Operation", "Nachschub, Orte, Soldaten und Sieg.", [.. Operation()]),
        new("Zeichen", "Was die Zeichen im Gelände und auf der Lagekarte bedeuten.", [.. Signs()]),
        new("Mehrspieler", "Gegeneinander und zusammen über das Internet spielen.", [.. Multiplayer()]),
    ];

    private static IEnumerable<ManualPage> Multiplayer()
    {
        yield return new(Topic.Online, "Online spielen",
            "Einer eröffnet das Spiel unter „Mehrspieler“ und schickt den anderen seine Einladung, einen kurzen Text. Wer beitritt, fügt sie ein. Alle brauchen dieselbe Fassung des Spiels.",
            "Kommt jemand nicht von allein herein, zeigt ihm sein Spiel eine Antwort. Die schickt er zurück, und wer eröffnet hat, fügt sie ein.",
            "In der Einladung steckt die Adresse deines Internetanschlusses, kein Zufall. Darum bleibt sie gleich, solange dein Anschluss dieselbe Adresse hat. Gib sie nur Leuten, mit denen du spielen willst.",
            "Eine Pause gibt es mit anderen nicht. Öffnest du mit Esc das Menü, läuft das Gefecht dahinter für alle weiter.",
            "Bricht eine Verbindung ab, hält die Partie an, und die Spiele versuchen zwei Minuten lang von allein, wieder zusammenzukommen. Schließt der, der eröffnet hat, sein Spiel, ist die Partie für alle zu Ende.",
            "Unter „Mehrspieler“ trägst du auch deinen Namen ein. So sehen dich die anderen. Ohne Namen heißt du „Host“ oder „Spieler 2“.")
        {
            Links = [Topic.Together, Topic.Pairs, Topic.Chat],
        };
        yield return new(Topic.Together, "Zusammen gegen den Computer",
            "Zwei führen eine Seite zusammen, in der Operation oder in der Verteidigung. Die Trupps sind zwischen ihnen aufgeteilt: Jeder führt seine eigenen, und nur ihnen kann er Befehle geben.",
            "Die Trupps deines Mitspielers erkennst du am Zeichen: Es ist dunkel mit hellem Rand statt hell mit dunklem Rand, im Gelände, auf der Lagekarte und in der Truppliste. Dort stehen sie außerdem blasser, und ihre Soldaten haben einen blasseren Ring. Bauen, Trupps anfordern und Artillerie rufen können beide, der Nachschub gehört euch gemeinsam. Ein neuer Trupp gehört dem, der ihn angefordert hat.",
            "„Übergeben“ gibt die ausgewählten Trupps an deinen Mitspieler ab. Wer allein spielt, führt alle Trupps.")
        {
            Key = Controls.HandOver, Links = [Topic.Online, Topic.Pairs, Topic.PointOut],
        };
        yield return new(Topic.Pairs, "Zwei gegen zwei",
            "Jede Seite hat zwei Plätze. Wer beitritt, kommt auf die Seite mit weniger Spielern, bei Gleichstand zu dem, der eröffnet hat. Vor dem Beginn kann jeder Mitspieler die Seite wechseln, solange drüben ein Platz frei ist.",
            "Die Partie beginnt, wenn der, der eröffnet hat, „Jetzt beginnen“ wählt. Plätze dürfen frei bleiben: Wer allein auf seiner Seite ist, führt sie allein, und eine Seite ohne Spieler führt der Computer.",
            "Zwei auf einer Seite teilen sich die Trupps wie im Spiel zusammen gegen den Computer.")
        {
            Links = [Topic.Together, Topic.Online, Topic.Chat],
        };
        yield return new(Topic.Chat, "Nachrichten schreiben",
            "Im Mehrspieler öffnet die Taste eine Zeile unten rechts. Schreib deine Nachricht und schick sie mit der Eingabetaste ab. Esc bricht ab. Die Partie läuft dabei weiter.",
            "Spielt ihr zwei gegen zwei und hast du einen Mitspieler auf deiner Seite, geht die Nachricht zuerst nur an deine Seite. Mit Tab wechselst du zu „An alle“. Sonst lesen sie immer alle.",
            "Neue Nachrichten stehen ein paar Sekunden über den Knöpfen unten rechts: deine eigenen weiß, die deiner Mitspieler und die der Gegner in der Farbe ihrer Seite. Hinter dem Namen steht „(Seite)“, wenn nur die eigene Seite mitliest. Während du schreibst, siehst du die letzten Nachrichten noch einmal.",
            "Dort steht auch, wer dazugekommen oder gegangen ist.")
        {
            Key = Controls.Chat, Links = [Topic.PointOut, Topic.Online],
        };
        yield return new(Topic.PointOut, "Stelle zeigen",
            "Halte die Maus auf eine Stelle im Gelände oder auf der Lagekarte und drück die Taste. Bei deinem Mitspieler auf deiner Seite leuchtet die Stelle ein paar Sekunden lang auf, mit deinem Namen darunter, auch auf der kleinen Karte.",
            "Liegt die Stelle außerhalb seines Bildes, zeigt ein Pfeil am Bildrand in ihre Richtung. Die Gegner sehen davon nichts.",
            "Das geht nur, wenn ihr eine Seite zu zweit führt: zusammen gegen den Computer oder zwei gegen zwei.")
        {
            Key = Controls.PointOut, Links = [Topic.Chat, Topic.Together],
        };
    }

    private static ManualPage Page(SquadType type)
    {
        string[] more = type switch
        {
            SquadType.Rifle => ["Der Trupp geht in zwei Gruppen vor: Eine läuft, die andere gibt Feuerschutz. Er kann Häuser säubern, Orte einnehmen und sich eingraben.",
                "Fällt der Truppführer, übernimmt nach kurzer Zeit der Nächste."],
            SquadType.MachineGun => ["Such ihm einen Platz mit freier Sicht. Im Laufen trifft er schlecht, und er stürmt nicht.", "Fällt der Schütze, nimmt ein anderer das Maschinengewehr."],
            SquadType.Engineer => ["Sie graben und bauen doppelt so schnell wie andere. Nur sie bauen MG-Stellungen, Unterstände, Drohnennetze und Hindernisse, und nur sie räumen Minen."],
            SquadType.Medic => ["Schwer Verwundete behandeln sie an Ort und Stelle, Bewusstlose bringen sie auf einer Trage ins Sanitätszelt. Lass sie nah hinter den anderen Trupps bleiben."],
            SquadType.AntiTank => ["Von selbst schießt der Trupp nur, wenn es sich lohnt, und nie in die Nähe eigener Leute. Panzer trifft er am besten von der Seite oder von hinten."],
            SquadType.Drone => ["Der Trupp klärt von selbst auf und schickt Angriffsdrohnen auf Gegner, die er sicher erkannt hat. Lass ihn weit hinten und unter Deckung."],
            SquadType.Jammer => ["Den Sender schaltet er selbst ein, sobald eine Drohne gemeldet wird. Stell ihn dorthin, wo viele deiner Leute im Freien stehen."],
            SquadType.Mortar => ["Die ersten Granaten streuen. Sieht einer deiner Trupps das Ziel, liegt jede weitere näher. Gegen Leute in Häusern hilft er wenig, und unter einem Dach lässt er sich nicht aufbauen."],
            SquadType.Marksman => ["Was sie sehen, melden sie über Funk allen anderen. Sie schießen selten, aber genau."],
            SquadType.Carrier => ["Ein Trupp zu Fuß kann mitfahren: Rechtsklick auf den Panzer. Aus dem Panzer heraus lässt sich kein Ort einnehmen.",
                "Ab der Hälfte des Schadens fährt er langsamer und weicht zurück. Brennt er aus, kommt etwa jeder Zweite heraus.",
                "Durch Häuser kommt er nicht. Niedrige Mauern, Hecken und Bäume drückt er nieder, das bremst ihn."],
            SquadType.Tank => ["Er dreht sich im Stand zu dem, was ihm gefährlich ist, denn vorn ist seine Panzerung am dicksten.",
                "Durch Häuser kommt er nicht. Niedrige Mauern, Hecken und Bäume drückt er nieder, das bremst ihn."],
            SquadType.FightingVehicle => ["Ein Trupp zu Fuß kann mitfahren: Rechtsklick auf den Panzer. Nach dem Absitzen bleibt der Panzer am besten hinter dem Trupp und gibt ihm Feuerschutz.",
                "Vor Kampfpanzern und Panzerabwehr braucht er Abstand oder Deckung. Seine Granaten durchschlagen einen Kampfpanzer nur von der Seite und von hinten, und auch dort braucht er viele Treffer.",
                "Durch Häuser kommt er nicht. Niedrige Mauern, Hecken und Bäume drückt er nieder, das bremst ihn."],
            SquadType.AntiAir => ["Was das Radar findet, sehen alle deine Trupps, auch nachts und bei Nebel. Hinter Häuser und Hügel schaut es nicht, also stell ihn frei hin, ein Stück hinter die Leute, die er schützen soll.",
                "Angriffsdrohnen gehen vor. Auf Aufklärungsdrohnen schießt die Besatzung nur, solange sie keinen Gegner am Boden sieht und feuern darf. Kommen viele Drohnen auf einmal, schafft er nicht alle.",
                Words.Of($"Er schießt auch auf Soldaten, aber schwächer als ein Schützenpanzer. Die letzten {Balance.Default.Vehicles[VehicleType.AntiAir].AirDefence!.Reserve} Granaten hebt er für Drohnen auf, außer du befiehlst es anders.")],
            _ => [],
        };
        var values = Balance.Default.Squads[type];
        object[] links = values.Vehicle is not null ? [WeaponType.MachineGun] : [values.Weapon];
        if (values.Gear != GearType.None) links = [values.Gear, .. links];
        if (values.Vehicle is { } armed && Balance.Default.Vehicles[armed].Cannon is { } cannon) links = [cannon.Gear, .. links];
        links = type switch
        {
            SquadType.Rifle => [.. links, Topic.HandGrenade, Topic.SmokeGrenade],
            SquadType.Engineer => [.. links, WorkKind.GunNest, WorkKind.Wire, WorkKind.TankMine],
            SquadType.Medic => [Topic.Wounded, .. links],
            SquadType.Drone => [DroneKind.Scout, DroneKind.Strike, .. links],
            SquadType.Jammer => [Topic.Jammer, SquadType.AntiAir, .. links],
            SquadType.AntiAir => [DroneKind.Strike, DroneKind.Scout, SquadType.Jammer, .. links],
            SquadType.Carrier or SquadType.FightingVehicle => [Deed.Dismount, .. links],
            _ => links,
        };
        if (Balance.Default.Operation.Squads.TryGetValue(type, out var recruit)) links = [.. links, recruit.From];
        return new(type, OperationText.NameOf(type), [OperationText.HelpOf(type), .. more])
        {
            Sign = TacticalSign.OfSquad(type),
            Facts = ManualFacts.Of(type),
            More = values.Vehicle is { } vehicle ? ("Schaden durch einen Treffer im Schnitt", ManualFacts.ArmourOf(vehicle)) : null,
            Links = links,
        };
    }

    private static ManualPage Page(WeaponType type) => new(type, ManualFacts.NameOf(type), type switch
    {
        WeaponType.MachineGun => ["Schießt in Feuerstößen. Es trifft nicht jedes Mal, zwingt aber alle im Umkreis in Deckung.", "Gegen gepanzerte Fahrzeuge richtet es nichts aus."],
        WeaponType.Marksman => ["Für einzelne gezielte Schüsse auf große Entfernung. Dafür dauert es lange bis zum nächsten."],
        _ => ["Die Waffe der meisten Soldaten. Gegen gepanzerte Fahrzeuge richtet sie nichts aus."],
    })
    {
        Facts = ManualFacts.Of(type),
        Links = [.. Enum.GetValues<SquadType>().Where(squad => type != WeaponType.Rifle && Balance.Default.Squads[squad].Weapon == type).Cast<object>(), Topic.Suppression, Topic.Cover],
    };

    private static ManualPage Page(GearType type) => new(type, ManualFacts.NameOf(type), type switch
    {
        GearType.Launcher => ["Für Panzer, Häuser und Stellungen. Eine Rakete geht durch die Außenwand und im Raum dahinter hoch. Der Schütze muss das Ziel sehen.", "Fällt er, nimmt ein anderer das Rohr."],
        GearType.Mortar => ["Schießt in hohem Bogen über alles hinweg und braucht jemanden, der das Ziel sieht oder gemeldet hat. Wer das Pfeifen hört, wirft sich hin."],
        GearType.Autocannon => ["Die Waffe des Schützenpanzers. Sie schießt kurze Feuerstöße aus kleinen Sprenggranaten, von selbst auf jeden Gegner, den die Besatzung sieht. Über Soldaten im Freien zündet jede Granate in der Luft.", "Durch Hauswände geht sie hindurch, an der Front eines Kampfpanzers prallt sie ab."],
        GearType.AirGun => ["Die Waffe des Flugabwehrpanzers, zwei schnelle Rohre links und rechts am Turm. Ihre Granaten zünden neben der Drohne in der Luft und schaden niemandem darunter."],
        _ => ["Die Kanone des Kampfpanzers. Von selbst schießt sie auf Panzer, Maschinengewehre, Gegner in Häusern und Gruppen, auf Befehl auch auf eine Stelle im Gelände."],
    })
    {
        Facts = ManualFacts.Of(type),
        Links = [type switch { GearType.Launcher => SquadType.AntiTank, GearType.Mortar => SquadType.Mortar, GearType.Autocannon => SquadType.FightingVehicle, GearType.AirGun => SquadType.AntiAir, _ => SquadType.Tank }, Deed.Bombard, Topic.Refill],
    };

    private static ManualPage Page(DroneKind kind) => new(kind, ManualFacts.NameOf(kind), kind switch
    {
        DroneKind.Scout => ["Schwebt über einer Stelle und zeigt allen deinen Trupps, wer dort ist. Unter Bäumen und Dächern sieht sie niemanden. Ist der Akku leer, kommt sie zurück."],
        _ => ["Trägt eine Sprengladung und stürzt sich auf ihr Ziel. Viele gehen daneben oder zünden nicht.", "Dagegen helfen Störsender, Flugabwehrpanzer, Drohnennetze, Bäume und Dächer. Soldaten hören sie kommen, laufen in Deckung und schießen darauf."],
    })
    {
        Facts = ManualFacts.Of(kind),
        Links = [SquadType.Drone, Topic.Jammer, SquadType.AntiAir, WorkKind.DroneNet, kind == DroneKind.Scout ? Deed.Scout : Deed.DroneStrike],
    };

    private static ManualPage Page(FireKind kind) => new(kind, kind switch { FireKind.Smoke => "Artillerie: Rauch", FireKind.Flare => "Artillerie: Leuchtgeschosse", _ => "Artillerie: Sprenggranaten" },
        "Die Geschütze stehen außerhalb der Karte. Du rufst sie in einer Operation und in der Verteidigung und bezahlst mit Nachschub.", OperationText.HelpOf(kind))
    {
        Key = Controls.Artillery, Facts = ManualFacts.Of(kind), Links = kind == FireKind.Flare ? [Topic.Weather, Topic.Supply] : [WorkKind.Dugout, Topic.Supply],
    };

    private static ManualPage Page(StructureKind kind) => new(kind, OperationText.NameOf(kind),
    [
        OperationText.HelpOf(kind),
        .. kind == StructureKind.Base ? Array.Empty<string>() : ["Setzt du mehrere Gebäude, baut ein Trupp sie der Reihe nach. Ein neues Gebäude holt niemanden von der Arbeit weg. Soll es zuerst drankommen, schick den Trupp mit einem Rechtsklick dorthin."],
        kind == StructureKind.Base
            ? "Treffer verbrennen Vorräte, aber ganz zerstören lässt er sich nicht."
            : "Pioniere bauen, solange sie dort stehen und nicht beschossen werden. Explosionen beschädigen das Gebäude. Dann müssen Pioniere es reparieren, bevor es wieder etwas nützt.",
    ])
    {
        Key = kind == StructureKind.Base ? null : Controls.Build,
        Facts = ManualFacts.Of(kind),
        Links = [.. Balance.Default.Operation.Squads.Where(squad => squad.Value.From == kind).Select(squad => (object)squad.Key), .. kind switch
        {
            StructureKind.AidStation => [Topic.Wounded],
            StructureKind.Outpost => [Topic.Refill, StructureKind.AidStation],
            StructureKind.Base => [Topic.Supply, Topic.Victory],
            _ => Array.Empty<object>(),
        }],
    };

    private static ManualPage Page(WorkKind kind)
    {
        var shortcut = OrderCard.ShortcutOf(kind);
        return new(kind, shortcut.Label, shortcut.Help)
        {
            Key = shortcut,
            Facts = ManualFacts.Of(kind),
            Links = kind switch
            {
                WorkKind.Foxhole => [WorkKind.Trench, Topic.Cover],
                WorkKind.Trench => [WorkKind.Dugout, Topic.Cover],
                WorkKind.Sandbags => [Topic.Cover],
                WorkKind.GunNest => [SquadType.MachineGun, SquadType.Engineer],
                WorkKind.Dugout => [WorkKind.Trench, FireKind.Explosive, SquadType.Engineer],
                WorkKind.DroneNet => [DroneKind.Strike, SquadType.Engineer],
                WorkKind.TankMine or WorkKind.TankTrap => [SquadType.Tank, SquadType.FightingVehicle, SquadType.Carrier, SquadType.AntiAir, SquadType.Engineer, Deed.Clear],
                _ => [SquadType.Engineer, Deed.Clear],
            },
        };
    }

    private static ManualPage Command(Deed deed, Shortcut shortcut, params object[] links) => new(deed, shortcut.Label, shortcut.Help) { Key = shortcut, Links = links };

    private static ManualPage Choice(Setting setting) => new(setting.Key, setting.Label, setting.Help,
        "Du stellst es auf der Trupptafel unten ein, unter „Verhalten“. Der Trupp behält es für alle weiteren Befehle.")
    {
        Facts = setting.Options.Select((option, i) => new ManualFact(option, setting.HelpFor(i))),
        Links = [Topic.Conduct],
    };

    private static IEnumerable<ManualPage> Commands()
    {
        yield return new(Topic.RightClick, "Rechtsklick",
            "Ein Rechtsklick schickt die ausgewählten Trupps los. Was sie dort tun, hängt davon ab, worauf du klickst. Es steht schon vorher neben der Maus.",
            "Doppelklick mit rechts: Die Trupps rennen. Mit Alt schleichen sie. Im Gefecht ist das Schleichen vorbei: Wer sich unter Feuer vorarbeitet, rennt seine Sprünge. Kreise zeigen dir kurz, dass der Befehl angekommen ist. Rechts klicken und ziehen legt fest, wohin sie am Ziel schauen.")
        {
            Facts =
            [
                new("Freies Gelände", "Hingehen, so wie es für den Trupp eingestellt ist"),
                .. from kind in Enum.GetValues<TargetKind>()
                   let place = kind switch
                   {
                       TargetKind.Enemy => "Gegner",
                       TargetKind.Wounded => "Verwundeter",
                       TargetKind.Construction => "Baustelle",
                       TargetKind.Base => "Gegnerischer Stützpunkt",
                       TargetKind.Site => "Flagge",
                       TargetKind.House => "Haus",
                       TargetKind.Works => "Graben oder Sandsäcke",
                       TargetKind.Mission => "Raute eines Auftrags",
                       TargetKind.Vehicle => "Eigener Transportpanzer",
                       TargetKind.Obstacle => "Hindernis des Gegners",
                       TargetKind.Bridge => "Zerstörte Brücke",
                       TargetKind.WorkSite => "Geplante oder halbfertige Stellung",
                       _ => "Mauer",
                   }
                   select new ManualFact(place, TargetHint.NameOf(new OrderTarget(kind, default), 0)),
            ],
            Links = [Topic.Card, Topic.Queue, Topic.AttackWays],
        };
        yield return new(Topic.Queue, "Befehle aneinanderreihen",
            "Hältst du Umschalt gedrückt, während du einen Befehl gibst, ersetzt er den letzten nicht, sondern kommt danach an die Reihe. So schickst du einen Trupp über mehrere Stellen, lässt ihn erst Rauch werfen und dann stürmen oder Pioniere nacheinander mehrere Dinge bauen.",
            "Das geht mit dem Rechtsklick, mit der Befehlskarte und beim Bauen, im Gelände und auf der Lagekarte. Bei Stellungen zählt, ob du Umschalt beim Auswählen auf der Befehlskarte hältst, denn beim Ziehen setzt es Ecken. Neben der Maus steht dann „Danach“. Was noch kommt, siehst du mit Nummern im Gelände, solange der Trupp ausgewählt ist.",
            "Ein Befehl ohne Umschalt streicht die ganze Reihe, Anhalten auch. An einer Flagge wartet der Trupp, bis sie eingenommen ist. Scheitert ein Sturm, entfallen die Befehle danach. Kommt er an eine Stelle nicht heran, macht er mit der nächsten weiter.")
        {
            Links = [Topic.RightClick, Topic.Card, Topic.DrawnLine],
        };
        yield return new(Topic.Card, "Befehlskarte",
            "Halt im Gelände die rechte Maustaste gedrückt, dann öffnet sie sich an dieser Stelle. Darauf steht alles, was die ausgewählten Trupps dort tun können.",
            "Was kein Ziel braucht, etwa Bergen oder Zurückziehen, steht auf der Trupptafel unten in der Mitte.")
        {
            Links = [Topic.AttackWays, Deed.Suppress, Deed.Storm, Deed.BreakAway],
        };
        yield return new(Topic.AttackWays, "Angriffsarten",
            "Einen Gegner greifst du auf drei Arten an. Sie stehen oben auf der Befehlskarte, wenn du sie an seiner Stelle öffnest. In jedem Fall folgen ihm die Trupps, wenn er sich bewegt, und Maschinengewehre gehen dorthin, wo sie ihn sehen.",
            "Vorarbeiten: Die Truppführer entscheiden selbst. Sie arbeiten sich sprungweise mit Feuerschutz vor, gehen um die Seite herum oder warten auf Hilfe, wenn der Gegner zu stark ist. Das dauert, kostet aber die wenigsten Leute, vor allem gegen Mauern und Häuser. So greifen die Trupps auch nach einem Rechtsklick auf den Gegner an.",
            "Überrennen: Die Schützen rennen ohne Halt auf ihn zu. Über freies Feld ist das Gefecht so am schnellsten vorbei. Gegen einen Gegner in Deckung kostet es viele Leute. Feuerkampf: Die Trupps suchen sich Plätze mit Sicht und Deckung und beschießen ihn von dort, ohne näher heranzugehen. Das kostet kaum Leute, aber viel Munition, und hinter einer Mauer hält der Gegner lange aus.")
        {
            Facts =
            [
                new ManualFact("Vorarbeiten", Controls.AttackInBounds.KeyName),
                new ManualFact("Überrennen", Controls.AttackByStorm.KeyName),
                new ManualFact("Feuerkampf", Controls.AttackByFire.KeyName),
            ],
            Links = [Topic.Card, Topic.RightClick, Deed.Storm, Deed.Suppress, Topic.Cover],
        };
        yield return new(Topic.Conduct, Controls.OpenCard.Label, Controls.OpenCard.Help) { Key = Controls.OpenCard, Links = [Topic.Card] };
        foreach (var setting in new[] { GameSettings.OrderApproach, GameSettings.OrderFreedom, GameSettings.OrderFireRule, GameSettings.OrderFormation }) yield return Choice(setting);
        yield return Command(Deed.Suppress, Controls.Suppress, SquadType.MachineGun, Topic.Suppression);
        yield return Command(Deed.Smoke, Controls.Smoke, Topic.SmokeGrenade);
        yield return Command(Deed.Storm, Controls.Storm, SquadType.Rifle, Topic.Houses);
        yield return Command(Deed.Recover, Controls.Recover, Topic.Wounded, SquadType.Medic);
        yield return Command(Deed.BreakAway, Controls.BreakAway, Topic.Morale);
        yield return Command(Deed.Grenade, Controls.Grenade, Topic.HandGrenade) with { Title = "Handgranate werfen" };
        yield return Command(Deed.Bombard, Controls.Bombard, GearType.Launcher, GearType.Mortar, GearType.Cannon, GearType.Autocannon, GearType.AirGun);
        yield return Command(Deed.Dismount, Controls.Dismount, SquadType.Carrier, SquadType.FightingVehicle);
        yield return Command(Deed.Scout, Controls.Scout, DroneKind.Scout, SquadType.Drone);
        yield return Command(Deed.DroneStrike, Controls.DroneStrike, DroneKind.Strike, SquadType.Drone) with { Title = "Angriffsdrohne losschicken" };
        foreach (var (kind, shortcut) in new[] { (MissionKind.HoldLine, Controls.MissionLine), (MissionKind.SecureArea, Controls.MissionArea), (MissionKind.Attack, Controls.MissionAttack) })
            yield return new(kind, shortcut.Label, shortcut.Help, "Ein direkter Befehl nimmt einen Trupp aus dem Auftrag heraus. Mit einem Rechtsklick auf die Raute des Auftrags teilst du ihn wieder zu.") { Key = shortcut };
        foreach (var shortcut in new[] { Controls.Stop, Controls.ShowReach, Controls.ShowPlans, Controls.Pause, Controls.ToggleMap, Controls.HandOver })
            yield return new(shortcut.Id, shortcut.Label, shortcut.Help) { Key = shortcut };
    }

    private static IEnumerable<ManualPage> Battle()
    {
        yield return new(Topic.Alone, "Was Trupps von selbst tun",
            "Jeder Trupp hat einen Führer, der selbst entscheidet, wie er deinen Befehl ausführt. Was der Trupp gerade tut, steht unter seinem Rufnamen.",
            "Wie viel er allein entscheidet, stellst du mit der Eigenständigkeit ein.",
            "Bleibt von einem Trupp nur ein Mann übrig, der noch kämpfen kann, schließt er sich nach kurzer Zeit dem nächsten Trupp in der Nähe an, dem selbst Leute fehlen. Er meldet das über Funk und gehört von da an zu diesem Trupp. Bei Eigenständigkeit „Gering“ bleibt er, wo er ist. Er bleibt auch, solange neben ihm ein Kamerad verblutet, und am Stützpunkt oder Vorposten, wo Ersatz für seinen Trupp ankommt.")
        {
            Facts = from drill in Enum.GetValues<Drill>()
                    where TacticsView.DrillName(drill) is not null
                    select new ManualFact(TacticsView.DrillName(drill)!, TacticsView.DrillHelp(drill) ?? ""),
            Links = [GameSettings.OrderFreedom.Key, Topic.Radio],
        };
        yield return new(Topic.Radio, "Funk",
            "Deine Truppführer melden, was sie sehen und was sie brauchen. Unten links kannst du mitlesen. Ein Klick auf eine Meldung wählt den Trupp aus. Rot steht dort, was dir selbst gemeldet wird, etwa ein gesperrter Weg. Der Klick darauf zeigt dir die Stelle.",
            "Die Trupps helfen sich auch untereinander: Einer bittet um Feuerschutz, Rauch, Munition, Verstärkung oder Sanitäter. Wer am besten steht, sagt zu.");
        yield return new(Topic.Sight, "Sehen und hören",
            "Du siehst nur, was deine Leute sehen. Wer steht oder rennt, fällt schneller auf als jemand, der still am Boden liegt. Schüsse verraten den Schützen.",
            "Nach hinten sieht ein Soldat fast nichts. Schritte, Motoren und Schüsse hört er aber, dann vermutet er dort einen Gegner.")
        {
            Links = [Topic.Weather, Topic.EnemySigns, SquadType.Marksman, DroneKind.Scout],
        };
        yield return new(Topic.Weather, "Nacht und Wetter", "Tageszeit und Wetter stellst du ein, wenn du eine Partie einrichtest. Sie gelten für beide Seiten. Oben im Bild steht, wie weit deine Leute gerade sehen.",
            "Wärmebildgeräte sehen durch die Dunkelheit, aber nicht durch Nebel. Mündungsfeuer ist auch nachts weit zu sehen. Mit Leuchtgeschossen der Artillerie machst du die Nacht für eine Weile hell.",
            "Ist das Wetter wechselhaft, schlägt es alle paar Minuten um. Etwa eine Minute vorher steht oben im Bild, was kommt. Regen, Nebel und Sandstürme sind eine gute Gelegenheit, ungesehen näher heranzugehen.",
            "Sandstürme gibt es nur in der Wüste. Man sieht darin kaum etwas, auch nicht mit Wärmebild. Drohnen kehren um und bleiben am Boden, bis der Sturm vorbei ist.",
            "Liegt Schnee, kommen Soldaten abseits der Straßen langsamer voran. Auf Straßen und auf dem Eis gehen sie so schnell wie sonst, stehen dort aber ohne Deckung.")
        {
            Facts = ManualFacts.OfConditions(), Links = [Topic.Sight, SquadType.Marksman, FireKind.Flare, DroneKind.Scout],
        };
        yield return new(Topic.Cover, "Deckung",
            "Mauern, Häuser, Sandsäcke und Gräben halten Kugeln ab. Hecken und Büsche verstecken nur, hindurchgeschossen wird trotzdem.",
            "Deine Leute suchen sich Deckung von selbst, sobald geschossen wird. Das tun sie auch, wenn sie den Schützen noch nicht ausgemacht haben. Ist nichts in der Nähe und das Feuer lässt nach, laufen sie in ein Haus in der Nähe, in dem sie keinen Gegner kennen.",
            "Mit einem Rechtsklick auf eine Mauer, ein Haus oder einen Graben schickst du sie gezielt dorthin.",
            "Hinter Sandsäcken und niedrigen Mauern stellt sich jeder direkt an die Kante und schaut darüber. Zum Schießen kommt er hoch, dazwischen duckt er sich dahinter. Flach hinlegen würde ihm dort nichts nützen, denn im Liegen kann niemand über die Kante schießen. Im Graben steht er am Rand, am Fenster an der Fensterbank. Jeder Platz gehört einem Mann. Sind mehr Leute da, als die Stellung Plätze hat, warten die übrigen ein paar Schritte dahinter und rücken nach, wenn vorn einer ausfällt. Ein Trupp, den du ohne Blickrichtung hinter Sandsäcke oder eine Mauer schickst, schaut von selbst darüber.")
        {
            Links = [WorkKind.Trench, WorkKind.Sandbags, Topic.Houses],
        };
        yield return new(Topic.Houses, "Häuser",
            "Ein Trupp im Haus besetzt die Fenster und hält dort viel länger durch als auf freiem Feld. Was neben einem Fenster in die Mauer schlägt, hält den Mann dahinter kaum nieder. Zeigt sich der Gegner auf einer Seite, wechseln die Leute von den anderen Fenstern dorthin und schießen auch aus dem Raum heraus über die Fensterbank. Wer gerade nicht schießt, bleibt unter der Fensterbank, auch wer weiter hinten im Raum steht. Im Gefecht geht im Haus niemand aufrecht an den Fenstern vorbei: Wer das Fenster wechselt oder einen Verwundeten holt, läuft gebückt unter den Fensterbänken, und wer ihn wegzieht oder verbindet, hockt dabei ebenso tief. Nur vor einer offenen Tür zur Feindseite schützt das nicht: Durch sie sieht der Gegner bis auf den Boden. Deshalb sucht sich im Haus niemand einen Platz in diesem Blick, und niemand wechselt die Stellung quer hindurch. Jeder behält sein Fenster, auch wenn ihn das Feuer dort eine Weile festhält. Fällt einer aus, rückt der Mann nach, der am nächsten steht und selbst kein Fenster hat. Nach dem Gefecht gehen alle zurück an ihre Fenster. Sitzt der Gegner im Haus, wirft der Trupp erst eine Handgranate hinein und säubert dann Raum für Raum. Dazu sammelt er sich neben der Tür, wo ihn aus dem Raum nichts trifft. Auf den Ruf „Handgranate!“ bleibt jeder hinter seiner Wand, bis sie explodiert ist. In einen Raum, in dem eigene Leute sind, wirft niemand.",
            "Schickst du mehrere Trupps in dasselbe Haus, teilen sie sich die Fenster: Der erste nimmt die Seite, in die er schauen soll, die nächsten die übrigen Seiten. Wer kein Fenster bekommt, wartet dort, wo Platz ist, auch im Nebenraum. Fällt ein Mann am Fenster aus, zieht ihn der Nächste beiseite und übernimmt den Platz.",
            "Häuser mit zwei Stockwerken haben innen eine Treppe. Der Trupp verteilt sich von selbst auf beide Stockwerke, das Maschinengewehr geht nach oben. Von dort reicht der Blick über Mauern und Hecken, dafür wird man leichter gesehen. Beim Stürmen kommt erst das Erdgeschoss dran, dann fliegt eine Handgranate die Treppe hinauf.",
            "Niedrige Lehmhäuser mit flachem Dach, wie in Ain Sahra, haben innen eine Treppe aufs Dach. Das Dach zählt wie ein Obergeschoss: Ein Trupp im Haus besetzt auch die Brüstung, über jedem Fenster ist ein Platz. Wer dort kniet, ist so gut gedeckt wie am Fenster und sieht weiter. Über das Dach gehen deine Leute im Gefecht gebückt, unterhalb der Brüstung. Eine Decke gibt es dort nicht: Drohnen sehen jeden auf dem Dach, Mörser und Artillerie treffen ihn ungeschützt, und aus einem höheren Haus daneben schaut der Gegner von oben hinein. Eine Handgranate fliegt von draußen leichter auf ein Dach als durch ein Fenster.",
            "Häuser lassen sich zerstören. Treffer reißen Löcher in die Wände, und wenn es zu viele werden, stürzt das Haus ein und begräbt, wer darin ist.",
            "Gegen einen Panzer ist ein Haus eine Falle. Trifft seine Kanone das Haus, verlassen es deine Leute von selbst und gehen hinter ihm oder in der Nähe in Deckung. Dein Befehl bleibt bestehen: Ist der Panzer weg, gehen sie zurück an die Fenster.")
        {
            Links = [Deed.Storm, Topic.HandGrenade, GearType.Launcher],
        };
        yield return new(Topic.Suppression, "Unter Feuer",
            "Kugeln und Splitter in der Nähe drücken einen Soldaten zu Boden, auch wenn sie ihn nicht treffen. Er zielt schlechter, dann bleibt er liegen, zuletzt ist er starr vor Angst.",
            "Deckung, Kameraden in der Nähe und der Truppführer helfen. Ist es ruhig, erholt er sich in wenigen Sekunden. Darum gilt: Einer hält den Gegner nieder, der andere geht vor.",
            "Befehle nimmt ein Trupp auch unter Feuer an. Nach vorn ins Feuer geht keiner, der festliegt. An einen Platz, der nicht näher am Gegner liegt, kriecht er. Zurück geht es fast immer: Schickst du den Trupp nach hinten oder befiehlst „Zurückziehen“, gibt der Truppführer das auch liegend weiter. Der Trupp wirft Rauch, wenn er welchen hat, und weicht in zwei Hälften aus, eine deckt die andere. Aus einem Haus geht er hinter das Haus. Ein paar Schritte aus guter Deckung ins Freie lehnt er ab.",
            "Am Trupp steht, was er gerade versucht und was ihm helfen würde: Feuerschutz von einem anderen Trupp, Rauch oder „Zurückziehen“.")
        {
            Links = [Deed.Suppress, WeaponType.MachineGun, Topic.Morale],
        };
        yield return new(Topic.Morale, "Mut",
            "Verluste, ein gefallener Truppführer und Beschuss von der Seite nehmen den Leuten den Mut. Ausgeschaltete Gegner und Ruhe geben ihn zurück. Tote Kameraden wirken bis zum Ende nach.",
            "Wer den Mut verliert, gerät in Panik und flieht. Ein Trupp in Panik hört nur noch auf „Zurückziehen“. Hol einen Trupp rechtzeitig zurück, dann fängt er sich wieder. Ein ruhiger Kamerad neben ihm redet ihm zu, auch einer aus einem anderen Trupp, und wer neben anderen liegt, fühlt sich nicht allein. Steht der Gegner schon dicht vor ihm und ist kein standhafter Kamerad mehr in der Nähe, ergibt er sich: Er hebt die Hände, wird nicht mehr beschossen und geht in Gefangenschaft. Das gilt auch für den Gegner.",
            "Ein Gefangener geht von selbst nach hinten zum Gegner und ist dort für dich verloren. Wer schwer verwundet ist, bleibt liegen, wo er sich ergeben hat. Bis dahin kannst du ihn zurückholen: Kommt ein standhafter Soldat von dir zu Fuß dicht an ihn heran und hat ihn kein standhafter Gegner aus der Nähe im Blick, ist er frei. Er geht zurück zu seinem Trupp, ein Schwerverwundeter wird wieder von deinen Sanitätern versorgt. Am Trupp steht, dass ein Mann gefangen ist. Umgekehrt heißt das: Willst du Gefangene behalten, lass jemanden bei ihnen, bis sie abgeführt sind, vor allem bei denen, die liegen.",
            "Weicht ein Trupp von selbst zurück, behält er sein Ziel. Er sammelt sich und geht wieder los, sobald er sich gefangen hat. Steht der Gegner, der ihn zurückgeworfen hat, noch an seinem Weg und ist ihm zu stark, wartet er auf Unterstützung. Das steht dann am Trupp. Ein Gegner weit abseits des Wegs hält ihn nicht auf. Ein neuer Befehl von dir gilt sofort.")
        {
            Links = [Deed.BreakAway, Topic.Suppression],
        };
        var breath = Balance.Default.Stamina;
        var runMetres = (100 - breath.Tired) / -breath.Run * Balance.Default.Movement.Speeds[Approach.Fast];
        yield return new(Topic.Stamina, "Ausdauer", Words.Of($"Rennen macht müde. Nach rund {runMetres:0} m ist ein Mann außer Atem: Er geht im Schritt weiter und trifft schlechter, bis er wieder Luft hat. Im Gehen dauert das etwa {(breath.Fresh - breath.Tired) / breath.Walk:0} Sekunden, im Stehen und Liegen nur {(breath.Fresh - breath.Tired) / breath.Rest:0}. Danach rennt er von selbst weiter. Am Trupp steht solange „Außer Atem, rennt gleich weiter“. Den Balken siehst du unten bei den Figuren, wenn genau ein Trupp ausgewählt ist."))
        {
            Links = [GameSettings.OrderApproach.Key],
        };
        yield return new(Topic.Experience, "Erfahrung", "Deine Leute sammeln Erfahrung: im Gefecht mit jeder Minute, die sie unter Feuer stehen oder selbst schießen, und in der Kampagne von Einsatz zu Einsatz. Was ein Mann im Gefecht dazugelernt hat, behält er in der Kampagne, auch die angefangene Zeit bis zur nächsten Stufe. Wer viel hinter sich hat, bleibt unter Feuer ruhiger, sieht Gegner früher und trifft etwas besser. Neue sind nervöser. Wie erfahren ein Mann ist, steht bei ihm, wenn du seinen Trupp auswählst. Für den ganzen Trupp zeigt die Truppliste hinter der Mannzahl kleine Winkel: keiner für neu, einer für eingelebt, zwei für erfahren, drei für sehr erfahren. Gezählt wird der Schnitt der Leute, die noch im Gefecht sind. Ersatzleute fangen als Neue an: Ein Trupp, der seine alten Leute behält, ist mehr wert als ein aufgefüllter.");
        yield return new(Topic.Wounded, "Verwundete", "Was ein Verwundeter braucht, hängt davon ab, wie schlimm es ist. Mit „Bergen“ oder einem Rechtsklick auf ihn schickst du sofort Hilfe.",
            "Um die eigenen Leute kümmert sich der Truppführer. Liegt ein Bewusstloser aus einem anderen Trupp in der Nähe und blutet, geht der nächste freie Mann von selbst hin, zieht ihn aus der Schusslinie und stillt die Blutung. Er tut das nur, solange kein Gegner, von dem er weiß, die Stelle einsieht. Sonst hilft Rauch oder dein Befehl.")
        {
            Facts =
            [
                new("Leicht verwundet", "Verbindet er selbst oder ein Kamerad. Danach kämpft er normal weiter."),
                new("Schwer verwundet", Words.Of($"Kann nicht gehen und verblutet nach {Minutes(Balance.Default.Wounds.SevereDeathSeconds)} Minuten. Kameraden stillen die Blutung, ein Sanitäter bringt ihn wieder auf die Beine.")),
                new("Bewusstlos", Words.Of($"Verblutet schon nach {Minutes(Balance.Default.Wounds.CriticalDeathSeconds)} Minuten. Auch mit Verband kommt er nur im Sanitätszelt wieder zu sich.")),
            ],
            Links = [SquadType.Medic, StructureKind.AidStation, Deed.Recover, Topic.MarkSigns],
        };
    }

    private static string Minutes(float[] seconds) => Words.Of($"{seconds[0] / 60:0} bis {seconds[1] / 60:0}");

    private static IEnumerable<ManualPage> Operation()
    {
        var rules = Balance.Default.Operation;
        yield return new(Topic.Supply, "Nachschub",
            "Mit Nachschub bezahlst du Trupps, Gebäude, Hindernisse, Munition und Artillerie. Lastwagen bringen ihn, und erst am Hauptstützpunkt zählt er.",
            "Steht der Gegner an einer Straße, ist sie gesperrt. Von dort kommt dann nichts mehr an. Achte auch auf die Straße zum Kartenrand, sonst ist dein Stützpunkt abgeschnitten. Ist ein Ort abgeschnitten, steht oben rechts, was dir das kostet. Ein Klick darauf zeigt dir die Sperre.",
            "Gegen den Computer stellst du vor der Partie ein, wie viel Nachschub er im Vergleich zu dir bekommt.")
        {
            Facts = ManualFacts.OfSupply(), Links = [Topic.Sites, Topic.Lorry, Topic.Refill],
        };
        yield return new(Topic.Sites, "Orte", "Höfe, Dörfer und Städte nimmt ein, wer allein dort steht. Schwer Verwundete zählen dabei nicht. Jeder Ort bringt Nachschub und erlaubt dir mehr Soldaten, solange die Straße zu deinem Stützpunkt frei ist.",
            "In verbundenen Orten bekommen deine Trupps auch Munition, und Fahrzeuge werden repariert.",
            "Der Computer sitzt an seinen Orten gern in den Häusern nahe der Mitte, auf „Leicht“ nicht. Kommst du mit Fahrzeugen, rechne mit Panzerabwehr neben der Straße. Schau dich erst mit Leuten zu Fuß oder einer Drohne um.")
        {
            Facts = ManualFacts.OfSites(), Links = [Topic.Supply, Topic.Men, Topic.Victory],
        };
        yield return new(Topic.Men, "Soldaten je Seite", "So viele Soldaten darfst du höchstens haben. Wie groß die Armeen werden, wählst du vor der Partie. Mehr Orte erlauben mehr Soldaten.",
            Words.Of($"Über {rules.MostMen} Soldaten kommt keine Seite. Geschwächte Trupps am Stützpunkt füllen Ersatzleute wieder auf, die mit den Lastwagen kommen."))
        {
            Facts = ManualFacts.OfForces(), Links = [Topic.Sites, Topic.Refill],
        };
        yield return new(Topic.Refill, "Munition und Ersatz",
            Words.Of($"Jeder Soldat trägt nur ein paar Magazine. Am Hauptstützpunkt, in verbundenen Orten und an einem Vorposten bekommt er neue, wenn er höchstens {rules.RefillRange:0} m entfernt ist. Das geht von selbst und kostet Nachschub."),
            Words.Of($"Hat ein Trupp viel verschossen, schickt er in einer Feuerpause von selbst einen Mann los. Der holt am nächsten Platz mit Munition Magazine für alle, höchstens {Balance.Default.Ammunition.FetchRange:0} m weit. Bei Eigenständigkeit „Gering“ geht niemand."),
            "Ohne Munition nützt der beste Trupp nichts. Ein Vorposten weiter vorn spart den langen Weg zurück. Untereinander helfen sich die Leute selbst: Wer auf dem letzten Magazin ist, ruft „Munition!“, und der Nachbar wirft ihm eins herüber. In einer ruhigen Minute holt sich, wer knapp ist, die Magazine eines Ausgefallenen.")
        {
            Facts = ManualFacts.OfRefills(), Links = [StructureKind.Outpost, Topic.Supply],
        };
        yield return new(Topic.Victory, "Sieg und Niederlage",
            "Wodurch eine Operation endet, stellst du vorher unter „Du gewinnst durch“ ein. Üblich ist der Stützpunkt: Es gewinnt, wer lange genug allein am Hauptstützpunkt des Gegners steht.",
            "Mit „Rückhalt“ verliert außerdem, wer zu lange weniger verbundene Orte hält als der andere. Wer mehr hält, gewinnt Rückhalt zurück. Beide Werte stehen oben in der Mitte neben der Uhr.",
            Words.Of($"Mit „Letzter Mann“ schneidet der Fall des Stützpunkts eine Seite nur vom Nachschub ab. Verloren hat sie, wenn höchstens {rules.LastMen} Soldaten noch kämpfen können. Holt sie den Stützpunkt zurück, geht es weiter."),
            "Mit einem Zeitlimit gewinnt am Ende, wer mehr Orte hält. Ist die Partie entschieden, kannst du trotzdem weiterspielen. Im Mehrspieler geht es weiter, sobald alle Spieler „Weiterspielen“ gewählt haben. Danach entscheidet nichts mehr.")
        {
            Links = [Topic.Sites, StructureKind.Base],
        };
        yield return new(Topic.Waves, "Verteidigung",
            "In dieser Spielart hältst du eine Stellung, und der Computer greift in Wellen an. Jede ist stärker als die vorige. Später kommen Mörser, Drohnen und Panzer dazu.",
            "Baust du Hindernisse, bringt der Gegner Pioniere mit. Sie räumen im Nebel eine Lücke, wenn der ganze Weg versperrt ist. Behalte deine Hindernisse also im Schussfeld.",
            Words.Of($"Eine Welle ist abgewehrt, wenn höchstens {Balance.Default.Defence.BrokenShare * 100:0} % der Angreifer noch kämpfen können. Danach hast du {Balance.Default.Defence.LullSeconds:0} Sekunden Zeit, oder du rufst die nächste sofort."),
            "Verloren hast du, wenn der Gegner deinen Hauptstützpunkt einnimmt.")
        {
            Key = Controls.CallWave, Links = [WorkKind.Trench, WorkKind.Wire, FireKind.Explosive],
        };
        yield return new(Topic.Practice, "Eigenes Gefecht",
            "Hier stellst du beide Seiten selbst auf und siehst zu, wie das Gefecht ausgeht, oder führst deine Trupps selbst. Bis du „Übung beginnen“ drückst, steht alles still.",
            "Unter „Trupps“ wählst du, wen du aufstellst, unter „Stellungen“ Gräben, Sandsäcke, Draht, Minen und alles andere, was schon fertig dastehen soll. Die Linien ziehst du wie im Gefecht. Das kostet nichts und dauert nicht.",
            "Ein Trupp, den du auf einen Graben oder direkt hinter Sandsäcke stellst, ist von Anfang an dort in Stellung.",
            "Was schon steht, klickst du an und verschiebst es, drehst es oder nimmst es weg. Das Spiel merkt sich deine letzte Aufstellung.")
        {
            Key = Controls.RemoveSquad, Links = [Topic.DrawnLine, WorkKind.Trench, WorkKind.GunNest, WorkKind.Mine],
        };
    }

    private static IEnumerable<ManualPage> Signs()
    {
        yield return new(Topic.SquadSigns, "Eigene Trupps", "Ein Rechteck ist ein eigener Trupp, das Zeichen darin seine Art. Ein Punkt darüber steht für einen großen Trupp, ein durchgestrichener Kreis für einen kleinen.",
            "Hat der Trupp Ausfälle, zeigt ein Balken darunter, wie viele noch kämpfen können: grün, gelb, rot.",
            "Ein dunkles Rechteck mit hellem Rand gehört zu deiner Seite, aber jemand anders führt den Trupp: dein Mitspieler oder ein Verbündeter. Ihm kannst du keine Befehle geben.",
            "In welchen Farben du deine Seite und den Gegner siehst, wählst du in den Einstellungen unter „Bild“.")
        {
            Signs =
            [
                .. Enum.GetValues<SquadType>().Select(type => new ManualSign(TacticalSign.OfSquad(type), OperationText.NameOf(type), "")),
                new(TacticalSign.OfSquad(SquadType.Rifle) with { IsLed = false }, "Trupp des Mitspielers", "Gehört zu deiner Seite, folgt aber jemand anderem."),
            ],
        };
        yield return new(Topic.EnemySigns, "Gegner", "Rauten sind Gegner. Stehen mehrere nah beieinander, haben sie ein gemeinsames Zeichen. Die Zeichen darin sind dieselben wie bei deinen Trupps.")
        {
            Signs =
            [
                new(new(false, SignFrame.Unit, SignContent.Infantry), "In Sicht", "Mindestens einer der Gegner ist gerade zu sehen."),
                new(new(false, SignFrame.Suspected, SignContent.Infantry), "Vermutet", "Hier wurden sie zuletzt gesehen, gehört oder gemeldet."),
                new(new(false, SignFrame.Suspected, SignContent.None), "Art unbekannt", "Jemand ist dort, aber niemand weiß, was es ist."),
            ],
            Links = [Topic.Sight],
        };
        yield return new(Topic.MarkSigns, "Einzelne Soldaten", "Über einzelnen Soldaten stehen Zeichen, wenn etwas nicht stimmt. Ein weißer Ring am Boden ist ein eigener Soldat, einer in der Farbe des Gegners ein Gegner in Sicht. Ein blasser Ring in der Farbe deiner Seite gehört zu einem Trupp deiner Seite, den jemand anders führt.")
        {
            Facts =
            [
                new("!", "Liegt unter Feuer fest"),
                new("!!", "In Panik, flieht"),
                new("+ rot", "Schwer verwundet oder bewusstlos, blutet"),
                new("+ gelb", "Die Blutung ist gestillt, er braucht noch einen Sanitäter oder das Sanitätszelt"),
            ],
            Links = [Topic.Suppression, Topic.Morale, Topic.Wounded],
        };
    }
}
