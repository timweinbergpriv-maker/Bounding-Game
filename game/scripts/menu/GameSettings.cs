using System;
using System.Collections.Generic;
using System.Linq;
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
    public int Standard { get; } = standard;
    public int Choice { get; set; } = standard;

    public string HelpFor(int option) => optionHelp?[option] ?? help;

    /// <summary>The value that belongs to the chosen alternative.</summary>
    public T Pick<T>(params T[] values) => values[Choice];

    /// <summary>The same alternatives with a choice of its own.</summary>
    public Setting Copy() => new(key, label, options, Standard, help, optionHelp) { Choice = Choice };
}

/// <summary>The player's settings: stored in the user folder and applied to the window and the sound.</summary>
public static class GameSettings
{
    private const string Path = "user://settings.cfg";
    private const string Section = "settings";

    public static readonly Setting CameraSpeed = new("camera_speed", "Kamera verschieben", ["Langsam", "Normal", "Schnell"], 1, "Wie schnell die Kamera über das Gelände fährt.");
    public static readonly Setting TurnSpeed = new("turn_speed", "Kamera drehen", ["Langsam", "Normal", "Schnell"], 1, "Wie schnell sich die Kamera dreht.");
    public static readonly Setting ZoomSpeed = new("zoom_speed", "Zoomen", ["Langsam", "Normal", "Schnell"], 1, "Wie weit das Mausrad mit jedem Schritt zoomt.");
    public static readonly Setting EdgeScroll = new("edge_scroll", "Kamera am Bildrand verschieben", ["An", "Aus"], 1, "Die Kamera fährt los, wenn du die Maus an den Rand des Bildes schiebst.");
    public static readonly Setting PauseInBackground = new("pause_in_background", "Pause beim Verlassen des Fensters", ["An", "Aus"], 0, "Hält das Gefecht an, sobald du zu einem anderen Programm wechselst.");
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

    public static readonly Setting Display = new("display", "Anzeige", ["Fenster", "Vollbild"], 0, "Zeigt das Spiel in einem Fenster oder auf dem ganzen Bildschirm.");
    public static readonly Setting VSync = new("vsync", "VSync", ["An", "Aus"], 0, "Verhindert, dass das Bild bei Bewegung zerreißt. Ausgeschaltet reagiert die Maus etwas schneller.");
    public static readonly Setting FrameLimit = new("frame_limit", "Bilder pro Sekunde", ["60", "120", "Unbegrenzt"], 2, "Begrenzt die Bildrate. Weniger Bilder halten den Rechner kühler und leiser.");
    public static readonly Setting Resolution = new("resolution", "Auflösung der 3D-Ansicht", ["67 %", "80 %", "100 %"], 2, "Ein kleinerer Wert macht das Gefecht flüssiger, aber unschärfer. Texte bleiben scharf.");
    public static readonly Setting Smoothing = new("smoothing", "Kantenglättung", ["Aus", "Niedrig", "Hoch"], 2, "Glättet treppenförmige Kanten. Kostet etwas Leistung.");
    public static readonly Setting Shadows = new("shadows", "Schatten", ["Niedrig", "Mittel", "Hoch"], 2, "Bestimmt, wie fein die Schatten sind. Niedrig läuft flüssiger.");

    public static readonly Setting MasterVolume = Volume("master_volume", "Gesamtlautstärke", "Macht alles zusammen leiser oder lauter.");
    public static readonly Setting BattleVolume = Volume("battle_volume", "Gefecht", "Schüsse, Einschläge und Rufe der Soldaten.");
    public static readonly Setting RadioVolume = Volume("radio_volume", "Funk", "Meldungen, die dir die Truppführer über Funk schicken.");
    public static readonly Setting AmbienceVolume = Volume("ambience_volume", "Umgebung", "Wind, Vögel und andere Geräusche der Landschaft.");
    public static readonly Setting InterfaceVolume = Volume("interface_volume", "Menüs", "Geräusche beim Klicken in den Menüs.");

    public static readonly Setting RadioSound = new("radio_sound", "Funk hören", ["An", "Stumm"], 0, "Schaltet den Ton des Funks aus. Mitlesen kannst du ihn trotzdem.");
    public static readonly Setting RadioText = new("radio_text", "Funk mitlesen", ["An", "Aus"], 0, "Zeigt die Funkmeldungen im Gefecht unten links als Text.");

    public static readonly IReadOnlyList<Setting> Play = [CameraSpeed, TurnSpeed, ZoomSpeed, EdgeScroll, PauseInBackground, TextSize];
    public static readonly IReadOnlyList<Setting> Orders = [OrderApproach, OrderFreedom, OrderFireRule];
    public static readonly IReadOnlyList<Setting> Graphics = [Display, VSync, FrameLimit, Resolution, Smoothing, Shadows];
    public static readonly IReadOnlyList<Setting> Sound = [MasterVolume, BattleVolume, RadioVolume, AmbienceVolume, InterfaceVolume];
    public static readonly IReadOnlyList<Setting> Radio = [RadioSound, RadioText];

    private static IEnumerable<Setting> All => Play.Concat(Orders).Concat(Graphics).Concat(Sound).Concat(Radio);

    /// <summary>Raised after any change, for what shows a setting outside the settings screen.</summary>
    public static event Action? Changed;

    public static void Load(Window window)
    {
        var file = new ConfigFile();
        if (file.Load(Path) == Error.Ok)
        {
            foreach (var setting in All)
            {
                var choice = file.GetValue(Section, setting.Key, setting.Standard).AsInt32();
                setting.Choice = choice >= 0 && choice < setting.Options.Count ? choice : setting.Standard;
            }
        }
        Controls.Load(file);
        Hints.Style();
        Apply(window);
    }

    public static void Change(Window window, Setting setting, int choice)
    {
        setting.Choice = choice;
        Apply(window);
        Save();
        Changed?.Invoke();
    }

    /// <summary>To be called after a shortcut has got another key.</summary>
    public static void KeysChanged()
    {
        Save();
        Changed?.Invoke();
    }

    public static void Reset(Window window, IEnumerable<Setting> settings)
    {
        foreach (var setting in settings) setting.Choice = setting.Standard;
        Apply(window);
        Save();
        Changed?.Invoke();
    }

    private static void Save()
    {
        var file = new ConfigFile();
        foreach (var setting in All) file.SetValue(Section, setting.Key, setting.Choice);
        Controls.Save(file);
        var error = file.Save(Path);
        if (error != Error.Ok) GD.PushWarning($"Einstellungen nicht gespeichert: {error}");
    }

    private static void Apply(Window window)
    {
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
