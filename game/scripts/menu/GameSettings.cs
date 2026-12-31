using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A setting with a few named alternatives.</summary>
/// <param name="help">What the setting is about, shown when the mouse rests on it.</param>
/// <param name="optionHelp">What each alternative means, where the name does not say it.</param>
public sealed class Setting(string key, string label, string[] options, int standard, string help = "", string[]? optionHelp = null)
{
    public string Key => key;
    public string Label => label;
    public string Help => help;
    public IReadOnlyList<string> Options => options;
    /// <summary>What holds until the player chooses, and again after a reset. The computer that the game runs on can suggest another one.</summary>
    public int Standard { get; set; } = standard;
    public int Choice { get; set; } = standard;

    /// <summary>How many of the alternatives can be picked. Those after them only name a state that comes about by itself.</summary>
    public int Offered { get; init; } = options.Length;

    public string HelpFor(int option) => optionHelp?[option] ?? help;

    /// <summary>The value that belongs to the chosen alternative.</summary>
    public T Pick<T>(params T[] values) => values[Choice];

    /// <summary>The same alternatives with a choice of its own.</summary>
    public Setting Copy() => new(key, label, options, Standard, help, optionHelp) { Choice = Choice, Offered = Offered };
}

/// <summary>The player's settings: stored in the user folder and applied to the window and the sound.</summary>
public static class GameSettings
{
    private const string Path = "user://settings.cfg";
    private const string Section = "settings";

    /// <summary>Every language is called by its own name, so that anybody finds theirs.</summary>
    public static readonly Setting Language = new("language", "Sprache", ["Deutsch", "English"], 0, "Die Sprache aller Texte im Spiel. Was noch nicht übersetzt ist, steht auf Deutsch da. Gesprochen wird immer Deutsch.");

    public static readonly Setting CameraSpeed = new("camera_speed", "Kamera verschieben", ["Langsam", "Normal", "Schnell"], 1, "Wie schnell die Kamera über das Gelände fährt.");
    public static readonly Setting TurnSpeed = new("turn_speed", "Kamera drehen", ["Langsam", "Normal", "Schnell"], 1, "Wie schnell sich die Kamera dreht.");
    public static readonly Setting ZoomSpeed = new("zoom_speed", "Zoomen", ["Langsam", "Normal", "Schnell"], 1, "Wie weit das Mausrad mit jedem Schritt zoomt.");
    public static readonly Setting EdgeScroll = new("edge_scroll", "Kamera am Bildrand verschieben", ["An", "Aus"], 1, "Die Kamera fährt los, wenn du die Maus an den Rand des Bildes schiebst.");
    public static readonly Setting PauseInBackground = new("pause_in_background", "Pause beim Verlassen des Fensters", ["An", "Aus"], 0, "Hält das Gefecht an, sobald du zu einem anderen Programm wechselst.");
    public static readonly Setting AutoSave = new("auto_save", "Automatisch sichern", ["Aus", "Alle 2 Minuten", "Alle 5 Minuten", "Alle 10 Minuten"], 2,
        "Sichert Operationen und Einsätze von selbst, auch wenn du sie verlässt. Die letzten drei Stände findest du unter „Spielstände“.");
    public static readonly Setting ShowIntro = new("show_intro", "Intro beim Start", ["An", "Aus"], 0, "Zeigt beim Start des Spiels den kurzen Film. Jede Taste überspringt ihn.");
    public static readonly Setting LessonHints = new("lesson_hints", "Hinweise auf Übungen", ["An", "Aus"], 0, "Taucht im Gefecht eine Truppenart zum ersten Mal auf, steht unter der Uhr, welche Übung sie erklärt.");
    public static readonly Setting TextSize = new("text_size", "Schriftgröße", ["Klein", "Normal", "Groß"], 1, "Macht alle Texte und Anzeigen kleiner oder größer.");

    public static readonly Setting OrderApproach = new("order_approach", "Vorgehen", ["Schnell", "Vorsichtig", "Schleichend"], 1, "Wie sich die Trupps auf dem Weg verhalten.",
    [
        "Die Trupps rennen zum Ziel und nehmen keine Rücksicht auf den Gegner.",
        "Die Trupps gehen zügig und nutzen Deckung, sobald sie auf den Gegner treffen.",
        "Die Trupps gehen geduckt. Das ist langsam, aber schwer zu sehen.",
    ]);
    public static readonly Setting OrderFreedom = new("order_freedom", "Eigenständigkeit", ["Gering", "Normal", "Hoch"], 1, "Wie viel die Truppführer selbst entscheiden.",
    [
        "Der Trupp tut nur, was du befiehlst, und zieht sich erst zurück, wenn alle in Panik sind.",
        "Der Trupp sucht sich selbst den besten Weg, umgeht den Gegner und weicht zurück, wenn es zu gefährlich wird.",
        "Wie „Normal“, aber der Trupp gibt einen Angriff schneller auf, wenn er nicht weiterkommt.",
    ]);
    public static readonly Setting OrderFireRule = new("order_fire_rule", "Schießen", ["Frei", "Nur auf Sicht", "Nur erwidern", "Gar nicht"], 0, "Wann die Soldaten schießen dürfen.",
    [
        "Die Soldaten schießen auf jeden Gegner, auch dorthin, wo sie einen vermuten.",
        "Die Soldaten schießen nur auf Gegner, die sie gerade sehen. Das spart Munition.",
        "Die Soldaten schießen erst, wenn sie selbst beschossen werden.",
        "Die Soldaten schießen nicht, auch nicht zurück. So bleiben sie länger unentdeckt.",
    ]);

    public static readonly Setting OrderFormation = new("order_formation", "Formation", ["Keil", "Linie", "Reihe"], 0, "Wie sich der Trupp am Ziel aufstellt. Gilt ab dem nächsten Befehl.",
    [
        "Vorn einer, die anderen seitlich dahinter. Gut nach allen Seiten.",
        "Alle nebeneinander. Nach vorn kann jeder schießen.",
        "Alle hintereinander. Gut auf engen Wegen, nach vorn aber schwach.",
    ]);

    public static readonly Setting Display = new("display", "Anzeige", ["Fenster", "Vollbild"], 0, "Zeigt das Spiel in einem Fenster oder auf dem ganzen Bildschirm.");
    /// <summary>The screens in the order of the engine, after the choice to leave it to the system.</summary>
    public static readonly Setting Screen = new("screen", "Bildschirm", ["Automatisch", .. Enumerable.Range(0, DisplayServer.GetScreenCount()).Select(NameOfScreen)], 0,
        "Auf welchem Bildschirm das Spiel erscheint. Bei „Automatisch“ bleibt es dort, wo es gestartet ist oder wohin du es geschoben hast.");
    public static readonly Setting VSync = new("vsync", "VSync", ["An", "Aus"], 0, "Verhindert, dass das Bild bei Bewegung zerreißt. Ausgeschaltet reagiert die Maus etwas schneller.");
    public static readonly Setting FrameLimit = new("frame_limit", "Bilder pro Sekunde", ["60", "120", "Unbegrenzt"], 2, "Begrenzt die Bildrate. Weniger Bilder halten den Rechner kühler und leiser.");
    public static readonly Setting Quality = new("quality", "Grafik", ["Niedrig", "Mittel", "Hoch", "Eigene Wahl"], 2, "Stellt die Einzelheiten darunter alle auf einmal ein.",
    [
        "Für Rechner ohne eigene Grafikkarte. Das Gelände wirkt unscharf, dafür läuft das Spiel so flüssig wie möglich.",
        "Etwas weniger scharf, dafür flüssiger.",
        "Alles in voller Schärfe. Braucht eine eigene Grafikkarte.",
        "Du hast die Einzelheiten selbst eingestellt.",
    ]) { Offered = 3 };
    public static readonly Setting Resolution = new("resolution", "Auflösung der 3D-Ansicht", ["67 %", "80 %", "100 %"], 2, "Ein kleinerer Wert macht das Gefecht flüssiger, aber unschärfer. Texte bleiben scharf.");
    public static readonly Setting Smoothing = new("smoothing", "Kantenglättung", ["Aus", "Niedrig", "Hoch"], 2, "Glättet treppenförmige Kanten. Kostet etwas Leistung.");
    public static readonly Setting Shadows = new("shadows", "Schatten", ["Niedrig", "Mittel", "Hoch"], 2, "Bestimmt, wie fein die Schatten sind. Niedrig läuft flüssiger.");

    /// <summary>In the order of <see cref="SidePalette"/>.</summary>
    public static readonly Setting OwnColor = new("own_color", "Deine Seite", ["Blau", "Violett", "Grün"], 0, "In welcher Farbe du die Zeichen deiner Seite siehst. Gilt nur auf deinem Bildschirm. Das Tutorial spricht weiter von Blau und Rot.",
    [
        "Gut zu unterscheiden, auch bei einer Farbsehschwäche.",
        "Gut zu unterscheiden, auch bei einer Farbsehschwäche.",
        "Bei einer Rot-Grün-Schwäche schwer von den Farben des Gegners zu unterscheiden.",
    ]);
    /// <summary>In the order of <see cref="SidePalette"/>.</summary>
    public static readonly Setting EnemyColor = new("enemy_color", "Gegner", ["Rot", "Orange", "Gelb"], 0, "In welcher Farbe du die Zeichen des Gegners siehst. Gilt nur auf deinem Bildschirm. Warnungen bleiben rot, und das Tutorial spricht weiter von Blau und Rot.");

    public static readonly Setting CornerShade = new("corner_shade", "Schatten in Ecken", ["An", "Aus"], 0, "Dunkelt Ecken und Ritzen leicht ab, wenn du nah am Boden bist. Kostet einiges an Leistung.");

    public static readonly Setting ShowFrameRate = new("show_frame_rate", "Bildrate anzeigen", ["An", "Aus"], 1, "Zeigt im Gefecht oben neben der Uhr, wie viele Bilder pro Sekunde dein Rechner schafft.");

    public static readonly Setting MasterVolume = Volume("master_volume", "Gesamtlautstärke", "Macht alles zusammen leiser oder lauter.");
    public static readonly Setting BattleVolume = Volume("battle_volume", "Gefecht", "Schüsse, Einschläge und Rufe der Soldaten.");
    public static readonly Setting RadioVolume = Volume("radio_volume", "Funk", "Meldungen, die dir die Truppführer über Funk schicken.");
    public static readonly Setting GuideVolume = Volume("guide_volume", "Sprecher", "Die Stimme, die dir die Texte im Tutorial vorliest. Bei 0 % ist sie aus.");
    public static readonly Setting AmbienceVolume = Volume("ambience_volume", "Umgebung", "Wind, Vögel und andere Geräusche der Landschaft.");
    public static readonly Setting InterfaceVolume = Volume("interface_volume", "Menüs", "Geräusche beim Klicken in den Menüs.");

    public static readonly Setting RadioSound = new("radio_sound", "Funk hören", ["An", "Stumm"], 0, "Schaltet den Ton des Funks aus. Mitlesen kannst du ihn trotzdem, im Gefecht unten links.");

    public static readonly IReadOnlyList<Setting> Play = [Language, TextSize, AutoSave, PauseInBackground, LessonHints, ShowIntro];
    public static readonly IReadOnlyList<Setting> Camera = [CameraSpeed, TurnSpeed, ZoomSpeed, EdgeScroll];
    public static readonly IReadOnlyList<Setting> Orders = [OrderApproach, OrderFreedom, OrderFireRule, OrderFormation];
    public static readonly IReadOnlyList<Setting> Graphics = [Display, Screen, VSync, FrameLimit, Quality, Resolution, Smoothing, Shadows, CornerShade, ShowFrameRate, OwnColor, EnemyColor];
    public static readonly IReadOnlyList<Setting> Sound = [MasterVolume, BattleVolume, GuideVolume, AmbienceVolume, InterfaceVolume];
    public static readonly IReadOnlyList<Setting> Radio = [RadioSound, RadioVolume];

    // Whoever has never chosen begins with the easy opponent and few men. A stored choice always stays as it is.
    public static readonly Setting Opponent = new("opponent", "Können", ["Leicht", "Normal", "Schwer"], 0, "Wie gut der Computer spielt. Er sieht nur, was seine Leute sehen. Wie viel Nachschub er bekommt, stellst du darunter ein.",
    [
        "Der Computer lässt sich Zeit, fordert selten neue Trupps an und benutzt keine Panzer.",
        "Der Computer baut zügig auf und kämpft um jeden Ort.",
        "Der Computer ist schnell bei den Orten, bringt früh viele Schützen und lässt dir wenig Zeit.",
    ]);

    /// <summary>How much of the usual supply the computer gets. It plays no better for it, but has more or fewer squads.</summary>
    public static readonly Setting OpponentSupply = new("opponent_supply", "Nachschub", ["50 %", "75 %", "100 %", "125 %", "150 %", "200 %"], 2, "Wie viel Nachschub der Computer im Vergleich zu dir bekommt, am Anfang und während der Partie.",
    [
        "Der Computer bekommt halb so viel Nachschub, wie dir für dieselben Orte zusteht.",
        "Der Computer bekommt ein Viertel weniger Nachschub, als dir für dieselben Orte zusteht.",
        "Beide Seiten bekommen für dieselben Orte gleich viel.",
        "Der Computer bekommt ein Viertel mehr Nachschub, als dir für dieselben Orte zusteht.",
        "Der Computer bekommt anderthalbmal so viel Nachschub, wie dir für dieselben Orte zusteht.",
        "Der Computer bekommt doppelt so viel Nachschub, wie dir für dieselben Orte zusteht.",
    ]);

    /// <summary>In percent.</summary>
    public static int EnemySupply => OpponentSupply.Pick(50, 75, 100, 125, 150, 200);

    /// <summary>Whom two players who meet over the network play against.</summary>
    public static readonly Setting Rival = new("host_rival", "Gegner", ["Mitspieler", "Computer (gemeinsam)", "2 gegen 2"], 0, "Gegen wen ihr spielt.",
    [
        "Ihr spielt gegeneinander. Jeder führt eine Seite.",
        "Ihr führt zusammen eine Seite gegen den Computer. Die Trupps sind zwischen euch aufgeteilt.",
        "Jede Seite hat zwei Plätze, und die beiden teilen sich ihre Trupps. Bleibt ein Platz frei, führt der andere seine Seite allein. Eine Seite ohne Spieler führt der Computer.",
    ]);

    /// <summary>What the two play together against the computer.</summary>
    public static readonly Setting SharedMode = new("host_mode", "Spielart", ["Operation", "Verteidigung"], 0, "Was ihr zusammen spielt.",
    [
        "Ihr baut euren Stützpunkt auf, nehmt Orte ein und sichert den Nachschub. Der Computer tut dasselbe.",
        "Ihr haltet einen Stützpunkt. Der Computer greift in Wellen an, jede stärker als die vorige.",
    ]);

    /// <summary>What the page for a new game sets up.</summary>
    public static readonly Setting Mode = new("new_mode", "Spielart", ["Operation", "Verteidigung", "Eigenes Gefecht"], 0, "Was du spielst.",
    [
        "Stützpunkt aufbauen, Orte einnehmen",
        "Stellung gegen Angriffswellen halten",
        "Beide Seiten selbst aufstellen",
    ]);

    /// <summary>A map made by chance, or one of those made by hand.</summary>
    public static readonly Setting MapChoice = new("map_choice", "Karte", ["Zufällig", .. MapCatalog.All.Select(map => map.Name)], 0, "Eine zufällig erzeugte Karte oder eine von Hand gestaltete.",
    [
        "Jedes Mal eine andere. Größe, Gelände, Orte und Bewuchs stellst du selbst ein.",
        .. MapCatalog.All.Select(map => map.Description),
    ]);

    public static bool IsMapRandom => MapChoice.Choice == 0;

    /// <summary>What a match passes on to say which map is played.</summary>
    public static string MapCode => IsMapRandom ? Map.ToCode() : MapCatalog.All[MapChoice.Choice - 1].Code;

    public static readonly Setting Force = new("force", "Soldaten je Seite", ["Klein, ab 24", "Mittel, ab 45", "Groß, ab 70"], 0, "Wie viele Soldaten jede Seite aufstellen kann.",
    [
        "Am Anfang bis zu 24 Soldaten je Seite, für jeden Ort 8 mehr.",
        "Am Anfang bis zu 45 Soldaten je Seite, für jeden Ort 14 mehr. Der Nachschub wächst mit.",
        "Am Anfang bis zu 70 Soldaten je Seite, für jeden Ort 20 mehr, höchstens 150. Der Nachschub wächst mit. Braucht einen schnellen Rechner und am besten eine große Karte.",
    ]);
    /// <summary>What decides an operation. The other three only show where they matter.</summary>
    public static readonly Setting Victory = new("victory", "Du gewinnst durch", ["Stützpunkt", "Rückhalt", "Letzter Mann", "Ohne Ende"], 0, "Wodurch eine Operation entschieden wird.",
    [
        "Es gewinnt, wer den Hauptstützpunkt des Gegners lange genug hält. Sonst beendet nichts die Partie.",
        "Wie „Stützpunkt“. Außerdem verliert, wer zu lange weniger Orte hält als der Gegner.",
        "Der Stützpunkt allein genügt nicht. Ist er gefallen, bekommt der Gegner keinen Nachschub mehr, und du musst auch seine letzten Trupps ausschalten.",
        "Niemand gewinnt vorzeitig. Die Partie läuft, bis du sie verlässt oder das Zeitlimit endet.",
    ]);
    public static readonly Setting BaseHold = new("victory_base", "Stützpunkt halten", ["1 min", "3 min", "5 min", "10 min"], 1, "So lange müssen Soldaten allein am gegnerischen Hauptstützpunkt stehen, bis er fällt. Je länger, desto mehr Zeit bleibt, ihn zurückzuholen.");
    public static readonly Setting SupportTime = new("victory_support", "Rückhalt reicht für", ["15 min", "30 min", "60 min"], 1, "So lange hält eine Seite durch, die viel weniger Orte hat. Ist der Unterschied klein, dauert es länger. Wer mehr Orte hält, gewinnt Rückhalt zurück.");
    public static readonly Setting TimeLimit = new("victory_limit", "Zeitlimit", ["Keins", "30 min", "60 min", "90 min"], 0, "Ist die Zeit um, gewinnt, wer mehr Orte hält. Bei Gleichstand geht es weiter, bis eine Seite vorn liegt.");

    private static VictoryGoal VictoryGoal => Victory.Pick(VictoryGoal.Base, VictoryGoal.BaseOrSupport, VictoryGoal.LastMan, VictoryGoal.Endless);

    public static VictoryRules VictoryRules => new(VictoryGoal, BaseHold.Pick(60, 180, 300, 600), SupportTime.Pick(15, 30, 60), TimeLimit.Pick(0, 30, 60, 90));

    /// <summary>What there is to choose about the end of an operation, as far as it matters for the chosen way to win.</summary>
    public static Setting[] VictoryChoices => VictoryGoal switch
    {
        VictoryGoal.BaseOrSupport => [Victory, BaseHold, SupportTime, TimeLimit],
        VictoryGoal.Endless => [Victory, TimeLimit],
        _ => [Victory, BaseHold, TimeLimit],
    };

    public static readonly Setting MapLength = new("map_length", "Größe", ["200 m", "400 m", "600 m", "800 m"], 1, "Wie lang eine Seite der Karte ist. Auf 200 m liegen die Stützpunkte in Schussweite, es geht sofort los. Auf großen Karten dauert eine Operation länger.");
    public static readonly Setting MapRelief = new("map_relief", "Gelände", ["Flach", "Hügelig", "Steil"], 1, "Wie hoch und steil die Hügel sind.");
    public static readonly Setting MapTowns = Count("map_towns", "Städte", MapSettings.Default.Towns, limits => limits.Towns, "Viele Häuser dicht an dicht. Jede Stadt ist ein Punkt zum Einnehmen.");
    public static readonly Setting MapVillages = Count("map_villages", "Dörfer", MapSettings.Default.Villages, limits => limits.Places, "Jedes Dorf ist ein Punkt zum Einnehmen. Ist die Karte voll, weichen dafür Höfe.");
    public static readonly Setting MapFarms = Count("map_farms", "Höfe", MapSettings.Default.Farms, limits => limits.Places, "Einzelne Höfe mit wenigen Gebäuden. Jeder ist ein Punkt zum Einnehmen.");
    public static readonly Setting MapRivers = Count("map_rivers", "Flüsse", MapSettings.Default.Rivers, limits => limits.Rivers, "Über einen Fluss kommen Soldaten nur auf Brücken. Weitere Flüsse münden in den ersten.");
    public static readonly Setting MapStreams = Count("map_streams", "Bäche", MapSettings.Default.Streams, limits => limits.Streams, "Durch einen Bach können Soldaten überall waten.");
    public static readonly Setting MapWoods = Count("map_wood_count", "Wälder", MapSettings.Default.Woods, limits => limits.Woods, "Wie viele Wälder es gibt. Wald gibt Sichtschutz. Stehen sie dicht, wachsen sie zusammen.");
    public static readonly Setting MapWoodSize = new("map_wood_size", "Größe der Wälder", ["Klein", "Mittel", "Groß"], 1, "Wie weit sich ein einzelner Wald ausdehnt.");
    public static readonly Setting MapFields = new("map_crops", "Felder", ["Keine", "Wenig", "Mittel", "Viel"], 2, "Wie viele Getreidefelder es gibt. Wer darin liegt, ist schwer zu sehen.");
    public static readonly Setting MapHedges = new("map_hedges", "Hecken und Baumreihen", ["Keine", "Wenig", "Mittel", "Viel"], 2, "Sie säumen Felder und Wiesen und verdecken die Sicht.");

    public static readonly Setting Waves = new("defence_waves", "Wellen", ["5", "8", "12", "Ohne Ende"], 1, "So viele Angriffe musst du abwehren. Jeder ist stärker als der vorige.",
    [
        "Fünf Angriffe. Die schweren Panzer kommen dabei noch nicht.",
        "Acht Angriffe. Die letzten bringen Panzer mit.",
        "Zwölf Angriffe. Ohne ausgebaute Stellung und Nachschub hältst du nicht bis zum Schluss.",
        "Die Angriffe hören nicht auf. Es zählt, wie viele du abwehrst.",
    ]);

    public static readonly Setting Attackers = new("defence_level", "Angreifer", ["Leicht", "Normal", "Schwer"], 1, "Wie stark die Wellen sind.",
    [
        "Jede Welle hat etwa ein Drittel weniger Soldaten.",
        "Die Wellen wachsen von rund 15 auf über 50 Soldaten.",
        "Jede Welle hat etwa ein Drittel mehr Soldaten.",
    ]);

    /// <summary>How the next defence is set up.</summary>
    public static DefenceOptions Defence => new(Waves.Pick(5, 8, 12, 0), Attackers.Pick(BotLevel.Easy, BotLevel.Normal, BotLevel.Hard));

    public static readonly Setting TimeOfDay = new("time_of_day", "Tageszeit", ["Tag", "Dämmerung", "Nacht"], 0, "Wie hell es während der Partie ist.",
    [
        "Freie Sicht.",
        "Man sieht nicht mehr ganz so weit wie am Tag. Schritte und Motoren sind etwas weiter zu hören.",
        "Ohne Wärmebild erkennt man niemanden, der weiter als 100 Meter weg ist. Wer schießt, verrät sich durch das Mündungsfeuer. Fahrzeuge, Drohnen und Scharfschützen sehen auch im Dunkeln.",
    ]);
    public static readonly Setting Weather = new("weather", "Wetter", ["Klar", "Regen", "Nebel", "Schnee", "Sandsturm", "Wechselhaft"], 0, "Bei „Wechselhaft“ ändert sich das Wetter während der Partie, sonst bleibt es gleich.",
    [
        "Freie Sicht.",
        "Regen nimmt etwas Sicht. Vor allem übertönt er Schritte und Motoren, so kommt man näher heran.",
        "Man sieht kaum 100 Meter weit. Auch Wärmebild hilft nicht.",
        "Schneefall halbiert die Sicht und schluckt Geräusche.",
        "Man sieht nicht einmal 100 Meter weit, auch mit Wärmebild nicht, und Drohnen können nicht fliegen. Gibt es nur auf Wüstenkarten, sonst ist es klar.",
        "Beginnt klar. Alle paar Minuten schlägt das Wetter um: Regen und Nebel, im Winter Schneefall, in der Wüste Sandstürme. Etwa eine Minute vorher siehst du oben im Bild, was kommt.",
    ]);

    /// <summary>The last choice of all: not a weather, but that it changes.</summary>
    private static readonly int ChangingWeather = Enum.GetValues<Bounding.Sim.Weather>().Length;

    public static Conditions Conditions => Weather.Choice == ChangingWeather
        ? new((Daylight)TimeOfDay.Choice, IsChanging: true) : new((Daylight)TimeOfDay.Choice, (Bounding.Sim.Weather)Weather.Choice);

    /// <summary>What a generated map is made of. These belong to a match, so a reset of the settings leaves them.</summary>
    public static readonly IReadOnlyList<Setting> Landscape =
        [MapLength, MapRelief, MapTowns, MapVillages, MapFarms, MapRivers, MapStreams, MapWoods, MapWoodSize, MapFields, MapHedges];

    /// <summary>The map as it was last put together. Another size starts from it, so trying out sizes changes nothing for good.</summary>
    private static MapSettings _wish = MapSettings.Default;

    private const string MapNumberKey = "map_number";

    /// <summary>Two maps with the same choices differ by this number.</summary>
    public static uint MapNumber { get; private set; } = 1;

    private const string HostAddressKey = "host_address";
    private const string PlayerNameKey = "player_name";

    /// <summary>What the player calls himself towards others in a network match. He types it himself; empty until then.</summary>
    public static string PlayerName { get; private set; } = "";


    /// <summary>The address last joined, so that it need not be typed again for the next match.</summary>
    public static string HostAddress { get; private set; } = "";

    private static IEnumerable<Setting> Stored => All.Append(Mode).Append(MapChoice).Append(Rival).Append(SharedMode).Append(Opponent).Append(OpponentSupply).Append(Force).Append(Victory).Append(BaseHold).Append(SupportTime).Append(TimeLimit).Append(Waves).Append(Attackers).Append(TimeOfDay).Append(Weather).Concat(Landscape);

    private static IEnumerable<Setting> All => Play.Concat(Camera).Concat(Orders).Concat(Graphics).Concat(Sound).Concat(Radio);

    /// <summary>Raised after any change, for what shows a setting outside the settings screen.</summary>
    public static event Action? Changed;

    public static void Load(Window window)
    {
        PictureQuality.SetStandards();
        var file = new ConfigFile();
        var isFirstStart = !FileAccess.FileExists(Path);
        // Whoever has played before the game knew other languages has it in German.
        Language.Standard = 0;
        if (file.Load(Path) == Error.Ok)
        {
            foreach (var setting in Stored)
            {
                var choice = file.GetValue(Section, setting.Key, setting.Standard).AsInt32();
                setting.Choice = choice >= 0 && choice < setting.Options.Count ? choice : setting.Standard;
            }
            MapNumber = (uint)Mathf.Clamp(file.GetValue(Section, MapNumberKey, 1).AsInt64(), 0, uint.MaxValue);
            HostAddress = file.GetValue(Section, HostAddressKey, "").AsString();
            PlayerName = Bounding.Net.Member.Clean(file.GetValue(Section, PlayerNameKey, "").AsString());
        }
        else if (isFirstStart)
        {
            Language.Choice = Game.Language.OfSystem;
            Reset(Graphics);
        }
        Language.Standard = Game.Language.OfSystem;
        PictureQuality.Gather();
        Map = _wish = Map.Fitted();
        Controls.Load(file);
        Fold.Load(file);
        Hints.Style();
        Apply(window);
        // The language of the first start stays, even if that of the computer changes.
        if (isFirstStart) Save();
    }

    public static void ChangeHostAddress(string address)
    {
        HostAddress = address;
        Save();
    }

    public static void ChangePlayerName(string name)
    {
        name = Bounding.Net.Member.Clean(name);
        if (name == PlayerName) return;
        PlayerName = name;
        Save();
    }

    public static void ChangeMap(uint number)
    {
        MapNumber = number;
        Save();
    }

    /// <summary>What the landscape choices and the number stand for.</summary>
    public static MapSettings Map
    {
        get => new(
            MapLength.Pick(MapSize.Small, MapSize.Medium, MapSize.Large, MapSize.Huge), (Relief)MapRelief.Choice,
            MapTowns.Choice, MapVillages.Choice, MapFarms.Choice, MapRivers.Choice, MapStreams.Choice,
            MapWoods.Choice, (WoodSize)MapWoodSize.Choice, (Amount)MapFields.Choice, (Amount)MapHedges.Choice, MapNumber);
        private set
        {
            (MapTowns.Choice, MapVillages.Choice, MapFarms.Choice) = (value.Towns, value.Villages, value.Farms);
            (MapRivers.Choice, MapStreams.Choice, MapWoods.Choice) = (value.Rivers, value.Streams, value.Woods);
        }
    }

    /// <summary>The highest choice of a number that the size of the map and the other places leave room for. Null for other settings.</summary>
    public static int? MostOf(Setting setting)
    {
        var limits = MapLimits.Of(Map.Size);
        return setting == MapTowns ? limits.Towns
            : setting == MapVillages ? limits.Places - MapTowns.Choice
            : setting == MapFarms ? limits.Places - MapTowns.Choice - MapVillages.Choice
            : setting == MapRivers ? limits.Rivers
            : setting == MapStreams ? limits.Streams
            : setting == MapWoods ? limits.Woods
            : null;
    }

    /// <summary>Changes the landscape and adjusts what no longer finds room.</summary>
    public static void ChangeLandscape(Window window, Setting setting, int choice)
    {
        setting.Choice = choice;
        if (setting == MapLength)
        {
            Map = _wish.On(Map.Size);
        }
        else
        {
            Map = Map.Fitted();
            _wish = Map;
        }
        Change(window, setting, setting.Choice);
    }

    private static Setting Count(string key, string label, int standard, Func<MapLimits, int> most, string help) =>
        new(key, label, [.. Enumerable.Range(0, most(MapLimits.Of(MapSize.Huge)) + 1).Select(number => number.ToString())], standard, help);

    public static void Change(Window window, Setting setting, int choice)
    {
        setting.Choice = choice;
        if (setting == Quality) PictureQuality.Spread();
        PictureQuality.Gather();
        Apply(window);
        Save();
        Changed?.Invoke();
    }

    /// <summary>To be called after something changed that is stored here but kept elsewhere, such as a key or a folded plate.</summary>
    public static void Keep()
    {
        Save();
        Changed?.Invoke();
    }

    public static void Reset(Window window, IEnumerable<Setting> settings)
    {
        Reset(settings);
        PictureQuality.Gather();
        Apply(window);
        Save();
        Changed?.Invoke();
    }

    private static void Reset(IEnumerable<Setting> settings)
    {
        foreach (var setting in settings) setting.Choice = setting.Standard;
    }

    private static string NameOfScreen(int screen)
    {
        var size = DisplayServer.ScreenGetSize(screen);
        return $"{screen + 1} ({size.X} × {size.Y})";
    }

    /// <summary>Only when the choice is new, so that a window which the player has moved stays where it is.</summary>
    private static void ApplyScreen(Window window)
    {
        if (Screen.Choice == _screen) return;
        _screen = Screen.Choice;
        if (_screen > 0 && window.CurrentScreen != _screen - 1) window.CurrentScreen = _screen - 1;
    }

    private static void Save()
    {
        var file = new ConfigFile();
        foreach (var setting in Stored) file.SetValue(Section, setting.Key, setting.Choice);
        file.SetValue(Section, MapNumberKey, (long)MapNumber);
        file.SetValue(Section, HostAddressKey, HostAddress);
        file.SetValue(Section, PlayerNameKey, PlayerName);
        Controls.Save(file);
        Fold.Save(file);
        var error = file.Save(Path);
        if (error != Error.Ok) GD.PushWarning($"Einstellungen nicht gespeichert: {error}");
    }

    private static int _screen;

    private static void Apply(Window window)
    {
        Game.Language.Apply(window, Language.Choice);
        ApplyScreen(window);

        // Setting the mode again would undo a window that the player has maximised.
        var fullscreen = Display.Pick(false, true);
        if (fullscreen != (window.Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen))
            window.Mode = fullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;

        window.ContentScaleFactor = TextSize.Pick(0.9f, 1f, 1.15f);
        window.Scaling3DScale = Resolution.Pick(0.67f, 0.8f, 1f);
        window.Msaa3D = Smoothing.Pick(Viewport.Msaa.Disabled, Viewport.Msaa.Msaa2X, Viewport.Msaa.Msaa4X);
        DisplayServer.WindowSetVsyncMode(VSync.Pick(DisplayServer.VSyncMode.Enabled, DisplayServer.VSyncMode.Disabled));
        Engine.MaxFps = FrameLimit.Pick(60, 120, 0);
        RenderingServer.DirectionalShadowAtlasSetSize(Shadows.Pick(1024, 2048, 4096), is16Bits: true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(Shadows.Pick(
            RenderingServer.ShadowQuality.SoftVeryLow, RenderingServer.ShadowQuality.SoftLow, RenderingServer.ShadowQuality.SoftHigh));

        ApplyVolume("Master", MasterVolume);
        ApplyVolume("Battle", BattleVolume);
        ApplyVolume("Radio", RadioVolume, isMuted: RadioSound.Pick(false, true));
        ApplyVolume("Guide", GuideVolume);
        ApplyVolume("Ambience", AmbienceVolume);
        ApplyVolume("Interface", InterfaceVolume);
    }

    private static Setting Volume(string key, string label, string help) =>
        new(key, label, [.. Enumerable.Range(0, 11).Select(step => $"{step * 10} %")], 10, help);

    private static void ApplyVolume(string busName, Setting setting, bool isMuted = false)
    {
        var bus = AudioServer.GetBusIndex(busName);
        var share = setting.Choice / (float)(setting.Options.Count - 1);
        AudioServer.SetBusMute(bus, isMuted || share == 0);
        // Squared, so that every step sounds about equally large.
        if (share > 0) AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(share * share));
    }
}
