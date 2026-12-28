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
        ["Kein Schussfeld!"] = "kein_schussfeld",
        ["Habe das MG!"] = "habe_das_mg",
        ["Übernehme das MG!"] = "uebernehme_das_mg",
        ["Ich hole ihn!"] = "ich_hole_ihn",
        ["Niemand zu bergen!"] = "niemand_zu_bergen",
        ["Kein Rauch mehr!"] = "kein_rauch_mehr",
        ["Rauch: zu weit!"] = "rauch_zu_weit",
        ["Feuerschutz steht!"] = "feuerschutz_steht",
        ["Zurück, sprungweise!"] = "zurueck_sprungweise",
        ["Abbrechen, zurück!"] = "abbrechen_zurueck",
        ["Reißt euch zusammen!"] = "reisst_euch_zusammen",
        ["Ich übernehme den Trupp!"] = "ich_uebernehme_den_trupp",
        ["Wir umgehen, gebt Feuerschutz!"] = "wir_umgehen",
        ["Zweiter Halbtrupp umgeht!"] = "zweiter_halbtrupp_umgeht",
    };

    private static readonly Dictionary<(int Speaker, string Text), Sound> Known = [];
    private static readonly int Speakers = CountSpeakers();

    /// <summary>The voice of a soldier, as the number of its folder.</summary>
    public static int SpeakerOf(int soldierId) => 1 + soldierId % Speakers;

    /// <summary>Makes men who share a speaker a little higher or deeper than each other.</summary>
    public static float PitchOf(int soldierId) => 0.955f + soldierId * 7 % 10 * 0.01f;

    /// <summary>Null when nobody has recorded this shout yet.</summary>
    public static Sound? Of(string text, int soldierId)
    {
        var key = (SpeakerOf(soldierId), text);
        if (Known.TryGetValue(key, out var known)) return known;
        if (Names.TryGetValue(text, out var name))
            return Known[key] = new Sound($"{Folder}/{key.Item1}/{name}", -5, reach: 10, pitchSpread: 0.015f);
        GD.PushWarning($"Der Zuruf „{text}“ ist nicht vertont");
        return null;
    }

    private static int CountSpeakers()
    {
        var count = 1;
        while (ResourceLoader.Exists($"res://audio/{Folder}/{count + 1}/kontakt_1.wav")) count++;
        return count;
    }
}
