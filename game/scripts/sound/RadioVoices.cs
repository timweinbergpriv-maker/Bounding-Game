using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

public enum Mood
{
    Calm,
    Tense,
    Shouting,
}

/// <summary>The recordings of the radio traffic. They already sound like a radio; see tools/audio/build_radio.py.</summary>
public static class RadioVoices
{
    private const string Folder = "res://audio/funk/";

    private static readonly Dictionary<string, string> Names = new()
    {
        ["Feindkontakt"] = "feindkontakt",
        ["Feindliches MG"] = "feindliches_mg",
        ["Stehen unter Feuer"] = "stehen_unter_feuer",
        ["Liegen fest"] = "liegen_fest",
        ["Munition knapp"] = "munition_knapp",
        ["Verstanden"] = "verstanden",
        ["Stellung erreicht"] = "stellung_erreicht",
        ["Kein Schussfeld"] = "kein_schussfeld",
        ["Brauchen neue Stellung"] = "brauchen_neue_stellung",
        ["Feuerschutz steht"] = "feuerschutz_steht",
        ["Umgehen jetzt, erbitten Feuerschutz"] = "umgehen_jetzt",
        ["Stürmen jetzt"] = "stuermen_jetzt",
        ["Angriff abgebrochen"] = "angriff_abgebrochen",
        ["Weichen aus"] = "weichen_aus",
        ["Ein Mann verwundet"] = "ein_mann_verwundet",
        ["Mehrere Verwundete"] = "mehrere_verwundete",
        ["Verwundeter geborgen"] = "verwundeter_geborgen",
        ["Niemand zu bergen"] = "niemand_zu_bergen",
        ["Ein Mann gefallen"] = "ein_mann_gefallen",
        ["Truppführer ausgefallen, übernehme"] = "truppfuehrer_ausgefallen",
        ["Kein Rauch mehr"] = "kein_rauch_mehr",
        ["Rauch nicht möglich, zu weit"] = "rauch_nicht_moeglich",
        ["Rücken vor"] = "ruecken_vor",
        ["Halten Stellung"] = "halten_stellung",
        ["Kein Feind in Sicht"] = "kein_feind_in_sicht",
        ["Erbitten Feuerschutz"] = "erbitten_feuerschutz",
        ["Kommen nicht weiter"] = "kommen_nicht_weiter",
        ["Negativ"] = "negativ",
        ["Liegen selbst fest"] = "liegen_selbst_fest",
        ["Haben Feuerverbot"] = "haben_feuerverbot",
        ["Greifen selbst an"] = "greifen_selbst_an",
        ["Geben schon Feuerschutz"] = "geben_schon_feuerschutz",
        ["Eigener Auftrag geht vor"] = "eigener_auftrag_geht_vor",
        ["Verlegen Feuer"] = "verlegen_feuer",
        ["Stellen Feuerschutz ein"] = "stellen_feuerschutz_ein",
        ["Erbitten Sanitäter"] = "erbitten_sanitaeter",
        ["Sanitäter kommt"] = "sanitaeter_kommt",
        ["Sanitäter bricht ab"] = "sanitaeter_bricht_ab",
        ["Versorgen noch Verwundete"] = "versorgen_noch_verwundete",
        ["Erbitten Munition"] = "erbitten_munition",
        ["Munition kommt"] = "munition_kommt",
        ["Munition übergeben"] = "munition_uebergeben",
        ["Munition kommt nicht"] = "munition_kommt_nicht",
        ["Bringen schon Munition"] = "bringen_schon_munition",
        ["Feindlicher Panzer"] = "feindlicher_panzer",
        ["Sitzen auf"] = "sitzen_auf",
        ["Sind an Bord"] = "sind_an_bord",
        ["Sitzen ab"] = "sitzen_ab",
        ["Kein Platz mehr"] = "kein_platz_mehr",
        [From] = "von",
        ["Hof gesichert"] = "hof_gesichert",
        ["Dorf gesichert"] = "dorf_gesichert",
        ["Stadt gesichert"] = "stadt_gesichert",
        ["Baracke steht"] = "baracke_steht",
        ["Waffenkammer steht"] = "waffenkammer_steht",
        ["Sanitätszelt steht"] = "sanitaetszelt_steht",
        ["Baracke ist repariert"] = "baracke_repariert",
        ["Waffenkammer ist repariert"] = "waffenkammer_repariert",
        ["Sanitätszelt ist repariert"] = "sanitaetszelt_repariert",
        ["Stützpunkt ist repariert"] = "stuetzpunkt_repariert",
        ["Das Haus ist eingestürzt"] = "haus_eingestuerzt",
        ["Das Haus hält nicht mehr lange"] = "haus_haelt_nicht_mehr",
        ["Erbitten Rauch"] = "erbitten_rauch",
        ["Rauch kommt"] = "rauch_kommt",
        ["Erbitten Verstärkung"] = "erbitten_verstaerkung",
        ["Verstärkung kommt"] = "verstaerkung_kommt",
        ["Verstärkung bricht ab"] = "verstaerkung_bricht_ab",
        ["Sind schon als Verstärkung unterwegs"] = "schon_als_verstaerkung_unterwegs",
        ["Drohne ist in der Luft"] = "drohne_in_der_luft",
        ["Angriffsdrohne unterwegs"] = "angriffsdrohne_unterwegs",
        ["Drohne über uns"] = "drohne_ueber_uns",
        ["Drohne verloren"] = "drohne_verloren",
        ["Drohne gestört, kein Bild mehr"] = "drohne_gestoert_kein_bild",
        ["Drohne gestört, kommt zurück"] = "drohne_gestoert_kommt_zurueck",
        ["Störsender läuft"] = "stoersender_laeuft",
        ["Keine Aufklärungsdrohne mehr"] = "keine_aufklaerungsdrohne_mehr",
        ["Keine Angriffsdrohnen mehr"] = "keine_angriffsdrohnen_mehr",
        ["Sind auf Minen gestoßen"] = "sind_auf_minen_gestossen",
        ["Minen entdeckt"] = "minen_entdeckt",
        ["Hier gibt es nichts zu räumen"] = "nichts_zu_raeumen",
        ["Nachschub reicht nicht zum Bauen"] = "nachschub_reicht_nicht",
        ["Drohne hängt im Netz"] = "drohne_haengt_im_netz",
        ["Vorposten steht"] = "vorposten_steht",
        ["Vorposten ist repariert"] = "vorposten_repariert",
        ["Einschlag gesehen"] = "einschlag_gesehen",
        ["Wir korrigieren"] = "wir_korrigieren",
        ["Einschlag liegt gut"] = "einschlag_liegt_gut",
        ["Wirkungsfeuer"] = "wirkungsfeuer",
        ["Nord"] = "nord",
        ["Nordost"] = "nordost",
        ["Ost"] = "ost",
        ["Südost"] = "suedost",
        ["Süd"] = "sued",
        ["Südwest"] = "suedwest",
        ["West"] = "west",
        ["Nordwest"] = "nordwest",
    };

    /// <summary>The word between the name of the squad that is called and the name of the caller.</summary>
    public const string From = "von";

    private static readonly HashSet<string> Routine = ["Verstanden", "Rücken vor", "Halten Stellung", "Stellung erreicht", "Kein Feind in Sicht"];

    static RadioVoices()
    {
        foreach (var name in CallSigns.Names) Names[name] = name.ToLowerInvariant();
    }

    public static AudioStream KeyDown { get; } = GD.Load<AudioStream>(Folder + "taste.wav");
    public static AudioStream KeyUp { get; } = GD.Load<AudioStream>(Folder + "ende.wav");
    public static AudioStream Hiss { get; } = Endless("rauschen.wav");

    public static Sound Rifle { get; } = new("funk/schuss", 0);
    public static Sound MachineGun { get; } = new("funk/mg", 0, pitchSpread: 0.015f);
    public static Sound Crack { get; } = new("funk/knall", 0, pitchSpread: 0.1f);
    public static Sound HitGround { get; } = new("funk/einschlag", 0, pitchSpread: 0.12f);
    public static Sound HitStone { get; } = new("funk/einschlag_stein", 0, pitchSpread: 0.12f);

    /// <summary>True for a sentence that nobody misses when there is more important traffic.</summary>
    public static bool IsRoutine(string sentence) => Routine.Contains(sentence);

    /// <summary>One sentence in the voice of a soldier, or null when nobody has recorded it.</summary>
    /// <param name="isOptional">True for what the message also works without.</param>
    public static AudioStream? Of(string sentence, int soldierId, Mood mood, bool isOptional = false)
    {
        if (Names.TryGetValue(sentence, out var name))
        {
            // Not every sentence can be said calmly.
            Mood[] moods = [mood, Mood.Tense];
            foreach (var each in moods)
            {
                var path = $"{Folder}de/{Shouts.SpeakerOf(soldierId)}/{FolderOf(each)}/{name}.wav";
                if (ResourceLoader.Exists(path)) return GD.Load<AudioStream>(path);
            }
        }
        if (!isOptional) GD.PushWarning($"Der Funkspruch „{sentence}“ ist nicht vertont");
        return null;
    }

    private static string FolderOf(Mood mood) => mood switch
    {
        Mood.Calm => "ruhig",
        Mood.Tense => "angespannt",
        Mood.Shouting => "geschrien",
        _ => throw new ArgumentOutOfRangeException(nameof(mood)),
    };

    private static AudioStream Endless(string file)
    {
        var stream = GD.Load<AudioStream>(Folder + file);
        if (stream is AudioStreamWav wave)
        {
            wave.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wave.LoopEnd = (int)(wave.GetLength() * wave.MixRate);
        }
        return stream;
    }
}
