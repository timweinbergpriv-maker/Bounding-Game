using System.Collections.Concurrent;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The recordings of what the men call out. Every speaker has a folder of his own, and a soldier
/// keeps his speaker for the whole battle.
/// </summary>
public static class Shouts
{
    private const string Folder = "stimmen/de";

    private static readonly Dictionary<string, string> Names = new()
    {
        ["Kontakt!"] = "kontakt",
        ["Kontakt, MG!"] = "kontakt_mg",
        ["Sprung!"] = "sprung",
        ["Lade nach!"] = "lade_nach",
        ["Rauch!"] = "rauch",
        ["Sturm!"] = "sturm",
        ["Habe das MG!"] = "habe_das_mg",
        ["Übernehme das MG!"] = "uebernehme_das_mg",
        ["Ich hole ihn!"] = "ich_hole_ihn",
        ["Zurück, sprungweise!"] = "zurueck_sprungweise",
        ["Abbrechen, zurück!"] = "abbrechen_zurueck",
        ["Reißt euch zusammen!"] = "reisst_euch_zusammen",
        ["Ich übernehme den Trupp!"] = "ich_uebernehme_den_trupp",
        ["Front nach rechts!"] = "front_nach_rechts",
        ["Front nach links!"] = "front_nach_links",
        ["Kehrt, Front zum Feind!"] = "kehrt",
        ["Zweiter Halbtrupp umgeht!"] = "zweiter_halbtrupp_umgeht",
        ["Handgranate!"] = "handgranate",
        ["Handgranate: kein Wurf möglich!"] = "kein_wurf_moeglich",
        ["Keine Handgranaten mehr!"] = "keine_handgranaten_mehr",
        ["Wir nehmen das Haus!"] = "wir_nehmen_das_haus",
        ["Rein!"] = "rein",
        ["Raum sauber!"] = "raum_sauber",
        ["Haus sauber!"] = "haus_sauber",
        ["Eingraben!"] = "eingraben",
        ["Sandsäcke stapeln!"] = "sandsaecke_stapeln",
        ["Stellung fertig!"] = "stellung_fertig",
        ["Hier lässt sich nichts bauen!"] = "nichts_zu_bauen",
        ["Feuer! Schanzen einstellen!"] = "schanzen_einstellen",
        ["Feuerschutz steht!"] = "feuerschutz_steht",
        ["Feuer einstellen!"] = "feuer_einstellen",
        ["Panzer!"] = "panzer",
        ["Drohne ist unten!"] = "drohne_ist_unten",
        ["Drohne, Deckung!"] = "drohne_deckung",
        ["Drohne über uns!"] = "drohne_ueber_uns",
        ["Angriffsdrohne im Anflug!"] = "angriffsdrohne_im_anflug",
        ["Keine Raketen mehr!"] = "keine_raketen_mehr",
        ["Keine Granaten mehr!"] = "keine_granaten_mehr",
        ["Da sind eigene Leute!"] = "eigene_leute",
        ["Draht ziehen!"] = "draht_ziehen",
        ["Sperren aufstellen!"] = "sperren_aufstellen",
        ["Minen legen!"] = "minen_legen",
        ["Hindernis räumen!"] = "hindernis_raeumen",
        ["Weg ist frei!"] = "weg_ist_frei",
        ["Sperre steht!"] = "sperre_steht",
        ["MG-Stellung bauen!"] = "mg_stellung_bauen",
        ["Netz spannen!"] = "netz_spannen",
        ["Artillerie!"] = "artillerie",
        ["Unterstand bauen!"] = "unterstand_bauen",
        ["In den Unterstand!"] = "in_den_unterstand",
        ["Raus, an die Plätze!"] = "raus_an_die_plaetze",
        ["Gegner kommt! Raus, an die Plätze!"] = "gegner_kommt_raus",
        ["Weiterbauen!"] = "weiterbauen",
        ["Feuerschutz! Der Rest baut weiter!"] = "feuerschutz_der_rest_baut_weiter",
        ["Raus aus dem Haus!"] = "raus_aus_dem_haus",
        ["Bleib bei mir!"] = "bleib_bei_mir",
        ["Munition!"] = "munition",
        ["Magazin kommt!"] = "magazin_kommt",
    };

    private static readonly ConcurrentDictionary<(int Speaker, string Text), Sound> Known = [];
    private static readonly int Speakers = CountSpeakers();

    /// <summary>The voice of a soldier, as the number of its folder.</summary>
    public static int SpeakerOf(int soldierId) => 1 + soldierId % Speakers;

    /// <summary>Makes men who share a speaker a little higher or deeper than each other.</summary>
    public static float PitchOf(int soldierId) => 0.955f + soldierId * 7 % 10 * 0.01f;

    /// <summary>Null when nobody has recorded this shout yet.</summary>
    public static Sound? Of(string text, int soldierId)
    {
        if (Names.TryGetValue(text, out var name)) return Of(text, name, SpeakerOf(soldierId));
        GD.PushWarning($"Der Zuruf „{text}“ ist nicht vertont");
        return null;
    }

    private static Sound Of(string text, string name, int speaker) =>
        Known.GetOrAdd((speaker, text), _ => new Sound($"{Folder}/{speaker}/{name}", -5, reach: 10, pitchSpread: 0.015f));

    /// <summary>Loads every shout in every voice, so that none holds up the picture when it is heard for the first time. It may run beside the game.</summary>
    public static void LoadAll()
    {
        for (var speaker = 1; speaker <= Speakers; speaker++)
            foreach (var (text, name) in Names) _ = Of(text, name, speaker).Stream;
    }

    private static int CountSpeakers()
    {
        var count = 1;
        while (ResourceLoader.Exists($"res://audio/{Folder}/{count + 1}/kontakt_1.wav")) count++;
        return count;
    }
}
