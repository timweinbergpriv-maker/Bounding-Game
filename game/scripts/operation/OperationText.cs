using System;
using System.Linq;
using Bounding.Sim;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>The words of an operation: what buildings and sites are called, and what the player is told.</summary>
public static class OperationText
{
    public static string NameOf(StructureKind kind) => kind switch
    {
        StructureKind.Base => "Hauptstützpunkt",
        StructureKind.Barracks => "Baracke",
        StructureKind.Armoury => "Waffenkammer",
        StructureKind.Outpost => "Vorposten",
        _ => "Sanitätszelt",
    };

    public static string HelpOf(StructureKind kind) => kind switch
    {
        StructureKind.Base => "Hier kommt dein Nachschub an. Verlierst du ihn, ist die Operation verloren.",
        StructureKind.Barracks => "Aus der Baracke kommen neue Schützentrupps.",
        StructureKind.Armoury => "Aus der Waffenkammer kommen Trupps mit schweren Waffen.",
        StructureKind.Outpost => "Ein Lager vorn an der Straße, weit weg vom Stützpunkt. Lastwagen füllen es auf. Trupps und Fahrzeuge in der Nähe bekommen daraus Munition, und daneben darf ein Sanitätszelt stehen. Steht der Gegner allein davor, nimmt er es ein.",
        _ => "Aus dem Sanitätszelt kommen Sanitäter. Hier werden Bewusstlose behandelt, und hier stehen Tragen, mit denen zwei Mann einen Verwundeten schnell herbringen.",
    };

    public static string NameOf(FireKind kind) => kind switch
    {
        FireKind.Smoke => "Rauchgranaten",
        FireKind.Flare => "Leuchtgeschosse",
        _ => "Sprenggranaten",
    };

    public static string HelpOf(FireKind kind)
    {
        var rules = Balance.Default.Artillery;
        var shells = rules.Calls[kind].Shells;
        if (kind == FireKind.Flare)
            return Words.Of($"{shells} Leuchtgeschosse sinken am Fallschirm herab und erhellen das Gelände etwa {rules.Flare.Seconds:0} Sekunden lang. Wer in ihrem Licht steht, ist für beide Seiten weit zu sehen. Schieß sie deshalb über den Gegner, nicht über deine eigenen Leute. Bis zum ersten Licht dauert es etwa {rules.PrepareSeconds + rules.FlightSeconds:0} Sekunden.");
        return kind == FireKind.Smoke
            ? Words.Of($"{shells} Rauchgranaten nehmen dem Gegner die Sicht, zum Beispiel vor einem Angriff über freies Feld. Bis zum ersten Einschlag dauert es etwa {rules.PrepareSeconds + rules.FlightSeconds:0} Sekunden.")
            : Words.Of($"Erst kommen ein bis zwei Granaten zum Einschießen, dann {shells} auf einmal. Bis zum ersten Einschlag dauert es etwa {rules.PrepareSeconds + rules.FlightSeconds:0} Sekunden. Genau trifft die Artillerie nur, wenn einer deiner Trupps oder eine Drohne das Ziel sieht. Deine eigenen Leute müssen mindestens {rules.OwnMenClearance:0} Meter weg sein.");
    }

    /// <summary>How far a call for fire has come.</summary>
    public static string Of(FireMissionState call)
    {
        var seconds = (int)MathF.Ceiling(call.Seconds);
        return call.IsHeld ? "wartet, eigene Leute am Ziel"
            : call.Phase == FirePhase.ForEffect ? call.Left > 0 ? Words.Of($"feuert, noch {call.Left} Granaten") : "letzte Granaten in der Luft"
            : call.Phase == FirePhase.Ranging ? Words.Of("schießt sich ein")
            : Words.Of($"erster Einschlag in {seconds} s");
    }

    public static string Explain(FireProblem problem) => problem switch
    {
        FireProblem.OutsideMap => "Das liegt außerhalb der Karte.",
        FireProblem.NotReady => "Die Artillerie ist noch nicht wieder bereit.",
        FireProblem.Daylight => "Bei Tag bringen Leuchtgeschosse nichts.",
        FireProblem.OwnMen => "Zu nah an deinen eigenen Leuten.",
        _ => "",
    };

    public static string NameOf(SquadType type) => type switch
    {
        SquadType.Rifle => "Schützen",
        SquadType.MachineGun => "MG-Trupp",
        SquadType.Engineer => "Pioniere",
        SquadType.Medic => "Sanitäter",
        SquadType.AntiTank => "Panzerabwehr",
        SquadType.Drone => "Drohnen",
        SquadType.Jammer => "Störtrupp",
        SquadType.Mortar => "Mörsertrupp",
        SquadType.Marksman => "Scharfschützen",
        SquadType.Carrier => "Transportpanzer",
        SquadType.Tank => "Kampfpanzer",
        SquadType.FightingVehicle => "Schützenpanzer",
        SquadType.AntiAir => "Flugabwehrpanzer",
        _ => type.ToString(),
    };

    /// <summary>What a squad is good for, said where the player sends for it.</summary>
    public static string HelpOf(SquadType type) => type switch
    {
        SquadType.Rifle => "Greifen an, halten Orte und räumen Häuser.",
        SquadType.MachineGun => "Hält den Gegner nieder, während andere vorrücken.",
        SquadType.Engineer => "Bauen Gebäude und Stellungen und reparieren sie.",
        SquadType.Medic => "Holen Verwundete und versorgen sie.",
        SquadType.Marksman => "Schütze und Beobachter. Sehen weiter als andere und treffen auf große Entfernung. Gegen einen ganzen Trupp in der Nähe sind sie verloren.",
        SquadType.Mortar => "Schießt über Hügel und Häuser hinweg auf Gegner, die andere Trupps melden. Bleibt am besten weit hinten.",
        SquadType.AntiTank => "Schießt Raketen auf Panzer, auf Lastwagen und auf Gegner in Häusern und hinter Deckung.",
        SquadType.Carrier => "Gepanzert, schnell und mit einem Maschinengewehr auf dem Dach. Gewehre können ihm nichts anhaben, Raketen und Sprengdrohnen schon. Am Stützpunkt und in deinen Orten wird er gegen Nachschub repariert.",
        SquadType.Tank => "Schwer gepanzert, mit Kanone und Maschinengewehr. Schießt auf Panzer, Häuser und Gruppen. Von vorn hält er viel aus, von der Seite und von hinten treffen ihn Raketen schwer. Er braucht Trupps, die ihn begleiten.",
        SquadType.FightingVehicle => "Bringt einen Trupp nach vorn und unterstützt ihn mit seiner Maschinenkanone. Stark gegen Soldaten, Häuser und Transportpanzer. Gegen einen Kampfpanzer richtet er von vorn nichts aus.",
        SquadType.AntiAir => "Findet Drohnen mit seinem Radar und schießt sie ab, bevor sie deine Leute erreichen. Deine eigenen Drohnen fliegen ungestört weiter. Seine Panzerung ist dünn, vor Raketen und Kampfpanzern musst du ihn schützen.",
        SquadType.Drone => "Klären aus der Luft auf und greifen mit Sprengdrohnen an. Am Stützpunkt und in deinen Orten bekommen sie gegen Nachschub neue Drohnen.",
        SquadType.Jammer => "Trägt einen Störsender. In seinem Umkreis fallen Drohnen aus, auch deine eigenen.",
        _ => "",
    };

    public static string NameOf(SiteKind kind) => kind switch
    {
        SiteKind.Farm => "Hof",
        SiteKind.Village => "Dorf",
        _ => "Stadt",
    };

    /// <summary>That many places of a kind.</summary>
    public static string Count(SiteKind kind, int count) => (kind, count) switch
    {
        (SiteKind.Farm, 1) => "1 Hof",
        (SiteKind.Farm, _) => Words.Of($"{count} Höfe"),
        (SiteKind.Village, 1) => "1 Dorf",
        (SiteKind.Village, _) => Words.Of($"{count} Dörfer"),
        (_, 1) => "1 Stadt",
        _ => Words.Of($"{count} Städte"),
    };

    /// <summary>With the article that "zum" and "zur" bring along.</summary>
    private static string WayTo(SiteKind kind) => kind == SiteKind.Town ? "zur Stadt" : kind == SiteKind.Village ? "zum Dorf" : "zum Hof";

    private static string A(SiteKind kind) => kind == SiteKind.Town ? "eine Stadt" : kind == SiteKind.Village ? "ein Dorf" : "einen Hof";

    /// <summary>The point of the compass that lies there, as in "aus Nordosten". North is up on the map.</summary>
    public static string Direction(SimVector from, SimVector to)
    {
        var way = to - from;
        return (((int)MathF.Round(MathF.Atan2(way.X, -way.Y) / (MathF.PI / 4)) + 8) % 8) switch
        {
            0 => "Norden",
            1 => "Nordosten",
            2 => "Osten",
            3 => "Südosten",
            4 => "Süden",
            5 => "Südwesten",
            6 => "Westen",
            _ => "Nordwesten",
        };
    }

    /// <summary>Where the next wave is expected to come from, seen from the base.</summary>
    public static string Origin(DefenceState defence, OperationState operation)
    {
        var home = operation.Structures.FirstOrDefault(structure => structure.Kind == StructureKind.Base);
        return defence.Axes.Length == 0 ? "" : Direction(Middle(home), defence.Axes[0]);
    }

    public static string Explain(BuildProblem problem) => problem switch
    {
        BuildProblem.TooFar => "Das ist zu weit weg von deinem Stützpunkt.",
        BuildProblem.Steep => "Hier ist das Gelände zu steil.",
        BuildProblem.Blocked => "Hier ist kein Platz.",
        BuildProblem.NoRoad => "Ein Vorposten muss an einer Straße stehen, sonst kommt kein Lastwagen hin.",
        BuildProblem.TooClose => "Das ist zu nah an deinem Stützpunkt oder an einem anderen Vorposten.",
        BuildProblem.TooMany => "Mehr Vorposten kannst du nicht versorgen.",
        _ => "",
    };

    /// <summary>
    /// How many sites a side holds. Nobody tells the player what the enemy takes out of his sight, so with sites he does
    /// not see the number is only the least there can be, and none at all is not known.
    /// </summary>
    public static string SitesOf(OperationState operation, bool isEnemy, int player)
    {
        var owner = isEnemy ? 1 - player : player;
        var count = operation.Sites.Count(site => site.Owner == owner);
        var isSure = !isEnemy || !operation.Sites.Any(site => site is { Owner: < 0, IsWatched: false });
        return !isSure ? count == 0 ? "? Orte" : Words.Of($"{count}+ Orte") : count == 1 ? "1 Ort" : Words.Of($"{count} Orte");
    }

    /// <summary>The own sites that no supply gets through from.</summary>
    public static SiteState[] CutOff(OperationState operation, int player) => [.. operation.Sites.Where(site => site.Owner == player && !site.IsLinked)];

    /// <summary>What sites without a way to the base cost, or nothing when there are none.</summary>
    public static string Of(SiteState[] cut, OperationState operation)
    {
        if (cut.Length == 0) return "";
        var supply = cut.Sum(site => operation.InflowOf(site.Kind));
        var men = cut.Length * Balance.Default.Operation.Forces[operation.Force].MenPerSite;
        return cut.Length == 1 ? Words.Of($"{NameOf(cut[0].Kind)} abgeschnitten: {supply:0} Nachschub je Minute und {men} Soldaten weniger")
            : Words.Of($"{cut.Length} Orte abgeschnitten: {supply:0} Nachschub je Minute und {men} Soldaten weniger");
    }

    /// <summary>Only the first sentence, for the narrow list of messages. What follows from it stands in the middle of the screen.</summary>
    public static string InShort(NewsEvent news, OperationState operation)
    {
        var text = Of(news, operation);
        var end = text.IndexOf(' ', Math.Max(0, text.IndexOfAny(['.', '!'])));
        return end < 0 ? text : text[..end];
    }

    /// <summary>One line for something that has happened, in the words of the player's staff.</summary>
    public static string Of(NewsEvent news, OperationState operation)
    {
        var site = SiteAt(operation, news.Place);
        var structure = StructureAt(operation, news.Place);
        return news.News switch
        {
            News.SiteTaken => Words.Of($"{NameOf(site ?? SiteKind.Village)} eingenommen."),
            News.SiteLost => Words.Of($"Du hast {A(site ?? SiteKind.Village)} verloren."),
            News.Built => Words.Of($"{NameOf(structure ?? StructureKind.Barracks)} ist fertig."),
            News.SquadReady => "Ein neuer Trupp ist da.",
            News.RoadCut when site is { } cut => Words.Of($"Der Weg {WayTo(cut)} ist gesperrt! Du bekommst weniger Nachschub und kannst weniger Soldaten haben."),
            News.RoadCut when structure == StructureKind.Outpost => "Der Weg zu einem Vorposten ist gesperrt. Er bekommt keinen Nachschub mehr.",
            News.RoadFree when structure == StructureKind.Outpost => "Der Weg zu deinem Vorposten ist wieder frei.",
            News.RoadCut => "Dein Stützpunkt ist abgeschnitten. Es kommen kein Nachschub und keine neuen Trupps mehr.",
            News.RoadFree when site is { } free => Words.Of($"Der Weg {WayTo(free)} ist wieder frei."),
            News.RoadFree => "Der Weg zu deinem Stützpunkt ist wieder frei.",
            News.TruckLost => "Der Gegner hat einen deiner Lastwagen erbeutet.",
            News.TruckTaken => "Du hast einen Lastwagen des Gegners erbeutet.",
            News.TruckWrecked => "Einer deiner Lastwagen ist zerstört. Seine Ladung ist verloren.",
            News.StructureHit when structure == StructureKind.Base => "Dein Hauptstützpunkt ist getroffen. Vorräte sind verbrannt, Pioniere müssen ihn reparieren.",
            News.StructureHit when structure == StructureKind.Outpost => "Dein Vorposten ist getroffen. Pioniere müssen ihn reparieren.",
            News.StructureHit => Words.Of($"{NameOf(structure ?? StructureKind.Barracks)} ist getroffen. Pioniere müssen {(structure == StructureKind.AidStation ? "es" : "sie")} reparieren."),
            News.OutpostLost => "Du hast einen Vorposten verloren.",
            News.OutpostTaken => "Du hast einen Vorposten des Gegners eingenommen. Sein Vorrat gehört jetzt dir.",
            News.OutpostEmpty => "Ein Vorposten hat keinen Vorrat mehr.",
            News.MenArrived => "Ersatzleute sind angekommen und gehen zu ihren Trupps.",
            News.StructureLost => "Ein Gebäude deines Stützpunkts ist zerstört.",
            News.Healed => "Ein Verwundeter ist behandelt und geht zu seinem Trupp zurück.",
            News.GaveUp => "Einer deiner Soldaten hat sich ergeben.",
            News.Captured => "Ein Gegner hat sich ergeben und geht in Gefangenschaft.",
            News.Freed => "Einer deiner Soldaten ist aus der Gefangenschaft befreit.",
            News.CaptiveLost => "Der Gegner hat einen Gefangenen befreit, den niemand bewacht hat.",
            News.LeftBehind => "Der Transportpanzer ist ohne alle Männer losgefahren. Die Zurückgebliebenen kommen zu Fuß nach.",
            News.Repaired => Words.Of($"{NameOf(structure ?? StructureKind.Barracks)} ist repariert."),
            News.BridgeBlown => "Eine Brücke ist gesprengt. Trupps und Lastwagen müssen einen anderen Weg nehmen.",
            News.BridgeMended => "Die Brücke ist repariert und trägt wieder alles.",
            News.ArtilleryReady => "Die Artillerie ist bereit.",
            News.ArtilleryBlind => "Niemand sieht, wo die Granaten einschlagen. Die Artillerie schießt nach Karte und trifft schlechter.",
            News.ArtilleryHeld => "Die Artillerie wartet. Deine eigenen Leute sind zu nah am Ziel.",
            News.ArtilleryStopped => "Die Artillerie hat das Feuer eingestellt.",
            News.WaveComes when operation.Defence is { } defence => Words.Of($"Welle {defence.Wave} greift an, vermutlich aus {Origin(defence, operation)}."),
            News.WaveBeaten when operation.Defence is { Phase: WavePhase.Lull } defence => Words.Of($"Welle {defence.Wave - 1} ist abgewehrt. Ein Lastwagen mit Nachschub ist unterwegs."),
            News.WaveBeaten => "Die letzte Welle ist abgewehrt.",
            _ => "Der Gegner steht in deinem Stützpunkt!",
        };
    }

    /// <summary>Bad news stand out.</summary>
    public static bool IsAlarm(News news) => news is News.SiteLost or News.RoadCut or News.TruckLost or News.TruckWrecked or News.StructureHit or News.StructureLost or News.BaseAttacked
        or News.OutpostLost or News.OutpostEmpty or News.GaveUp or News.CaptiveLost or News.ArtilleryHeld or News.ArtilleryBlind or News.WaveComes or News.LeftBehind;

    /// <summary>What the player has to do something about soon. It stays longer, goes into the radio log as well and shows the place when it is clicked.</summary>
    public static bool IsUrgent(News news) => news is News.SiteLost or News.RoadCut or News.BaseAttacked or News.OutpostLost or News.StructureLost or News.LeftBehind or News.BridgeBlown;

    private static SiteKind? SiteAt(OperationState operation, SimVector place)
    {
        foreach (var site in operation.Sites)
            if (SimVector.Distance(site.Position, place) < 1) return site.Kind;
        return null;
    }

    private static StructureKind? StructureAt(OperationState operation, SimVector place)
    {
        foreach (var structure in operation.Structures)
            if (SimVector.Distance(Middle(structure), place) < 1) return structure.Kind;
        return null;
    }

    public static SimVector Middle(in StructureState structure) => new(structure.X + structure.Width / 2f, structure.Z + structure.Depth / 2f);
}
