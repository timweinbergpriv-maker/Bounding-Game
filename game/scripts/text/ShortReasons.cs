using System.Collections.Generic;

namespace Bounding.Game;

/// <summary>
/// What a squad has to say about itself in the few words that the list of squads and its sign have room for. The whole
/// sentence stands where there is more room: in the tooltip, and at the sign of a selected squad.
/// </summary>
/// <remarks>Free of the engine, so that the tests can use it.</remarks>
public static class ShortReasons
{
    /// <summary>More letters than that do not fit into the list.</summary>
    public const int MostLetters = 22;

    private static readonly Dictionary<string, string> Known = new()
    {
        ["Kommt allein nicht ans Ziel, wartet auf Unterstützung"] = "Braucht Unterstützung",
        ["Truppführer ausgefallen"] = "Ohne Truppführer",
        ["Aufgelöst, der letzte Mann ist beim Nachbartrupp"] = "Trupp aufgelöst",
        ["Ein Mann ist gefangen: Eigene Leute bei ihm befreien ihn"] = "Ein Mann gefangen",
        ["Nur noch Schwerverwundete, brauchen einen Sanitäter"] = "Nur Schwerverwundete",
        ["Liegt unter Feuer, kriecht aus der Schusslinie"] = "Kriecht aus dem Feuer",
        ["Stellungsbau unterbrochen, geht nach dem Gefecht weiter"] = "Bau unterbrochen",
        ["Baut unter Feuerschutz weiter"] = "Baut mit Feuerschutz",
        ["Bau abgebrochen: zu wenig Nachschub"] = "Zu wenig Nachschub",
        ["Sammelt sich und nimmt das Ziel dann wieder auf"] = "Sammelt sich",
        ["Geht in Stellung gegen ein Panzerfahrzeug"] = "Stellung gegen Panzer",
        ["Findet keinen Weg zum Ziel"] = "Findet keinen Weg",
        ["Findet keinen Weg dorthin"] = "Findet keinen Weg",
        ["Kein Weg zum letzten Ziel, macht mit dem nächsten Befehl weiter"] = "Kein Weg zum Ziel",
        ["Mehr Befehle auf einmal gehen nicht"] = "Zu viele Befehle",
        ["Keine Aufklärungsdrohne mehr"] = "Keine Drohne mehr",
        ["Keine Angriffsdrohnen mehr"] = "Keine Drohnen mehr",
        ["Ein Störsender hält die Drohne ab"] = "Drohne gestört",
        ["Im Sandsturm kann keine Drohne fliegen"] = "Kein Flug im Sturm",
        ["Hat keine schwere Waffe"] = "Keine schwere Waffe",
        ["Niemand da für die schwere Waffe"] = "Schütze fehlt",
        ["Sitzt in keinem Fahrzeug"] = "In keinem Fahrzeug",
        ["Sitzt schon in einem Fahrzeug"] = "Sitzt schon auf",
        ["Dort steht kein eigenes Fahrzeug"] = "Kein Fahrzeug dort",
        ["Kein Platz mehr im Fahrzeug"] = "Fahrzeug ist voll",
        ["Schwerverletzte können nicht einsteigen"] = "Nur Schwerverletzte",
        ["Männer zurückgeblieben, kommen zu Fuß nach"] = "Männer fehlen noch",
        ["Schwerverletzter zurückgeblieben, braucht einen Sanitäter"] = "Verletzter fehlt",
        ["Geht nicht mit einem Fahrzeug"] = "Nicht mit Fahrzeug",
        ["Zu weit weg zum Schießen"] = "Zu weit weg",
        ["Kein freies Schussfeld dorthin"] = "Kein Schussfeld",
        ["Eigene Leute zu nah am Ziel"] = "Eigene Leute zu nah",
        ["Das können nur Pioniere"] = "Nur für Pioniere",
        ["Hier gibt es nichts mehr zu bauen"] = "Nichts mehr zu bauen",
        ["Hier lässt sich nichts bauen"] = "Bauen geht hier nicht",
        ["Hier gibt es nichts zu räumen"] = "Nichts zu räumen",
        ["Das geht in dieser Mission nicht"] = "Geht hier nicht",
        ["Die Brücke ist schon zerstört"] = "Schon zerstört",
        ["Die letzte Brücke muss stehen bleiben"] = "Letzte Brücke bleibt",
        ["Zu wenig Nachschub für die Brücke"] = "Zu wenig Nachschub",
        ["Baut die Brücke wieder auf"] = "Repariert die Brücke",
        ["Bringt Sprengladungen an"] = "Legt Sprengladungen",
        ["Ladungen liegen, eigene Leute sind noch zu nah"] = "Wartet mit Sprengung",
        ["Keine Handgranaten mehr"] = "Keine Handgranaten",
        ["Zu weit für eine Handgranate"] = "Zu weit zum Werfen",
        ["Kein freier Wurf dorthin"] = "Kein freier Wurf",
        ["Keine Rauchgranaten mehr"] = "Kein Rauch mehr",
        ["Zu weit für eine Rauchgranate"] = "Zu weit zum Werfen",
    };

    /// <summary>All sentences with a short form, for the test that they are still said.</summary>
    public static IEnumerable<string> Sentences => Known.Keys;

    /// <summary>The short form, already in the language of the player. Without one of its own the sentence ends at its first comma or colon.</summary>
    public static string Of(string reason) => Words.Of(Known.TryGetValue(reason, out var few) ? few : reason).Split(',', ':')[0];
}
