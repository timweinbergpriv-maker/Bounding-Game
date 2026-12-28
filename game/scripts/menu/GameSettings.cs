using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>A setting with a few named alternatives.</summary>
public sealed class Setting(string key, string label, string[] options, int standard)
{
    public string Key => key;
    public string Label => label;
    public IReadOnlyList<string> Options => options;
    public int Standard { get; } = standard;
    public int Choice { get; set; } = standard;

    /// <summary>The value that belongs to the chosen alternative.</summary>
    public T Pick<T>(params T[] values) => values[Choice];

    /// <summary>The same alternatives with a choice of its own.</summary>
    public Setting Copy() => new(key, label, options, Standard) { Choice = Choice };
}

/// <summary>The player's settings: stored in the user folder and applied to the window and the sound.</summary>
public static class GameSettings
{
    private const string Path = "user://settings.cfg";
    private const string Section = "settings";

    public static readonly Setting CameraSpeed = new("camera_speed", "Kamera verschieben", ["Langsam", "Normal", "Schnell"], 1);
    public static readonly Setting TurnSpeed = new("turn_speed", "Kamera drehen", ["Langsam", "Normal", "Schnell"], 1);
    public static readonly Setting ZoomSpeed = new("zoom_speed", "Zoomen", ["Langsam", "Normal", "Schnell"], 1);
    public static readonly Setting EdgeScroll = new("edge_scroll", "Am Bildrand verschieben", ["An", "Aus"], 1);
    public static readonly Setting PauseInBackground = new("pause_in_background", "Pause beim Verlassen des Fensters", ["An", "Aus"], 0);
    public static readonly Setting TextSize = new("text_size", "Schriftgröße", ["Klein", "Normal", "Groß"], 1);

    public static readonly Setting OrderApproach = new("order_approach", "Vorgehen", ["Schnell", "Vorsichtig", "Schleichend"], 1);
    public static readonly Setting OrderFreedom = new("order_freedom", "Freiraum", ["Eng", "Normal", "Frei"], 1);
    public static readonly Setting OrderFireRule = new("order_fire_rule", "Feuer", ["Frei", "Auf Sicht", "Erwidern", "Verbot"], 0);

    public static readonly Setting Display = new("display", "Anzeige", ["Fenster", "Vollbild"], 0);
    public static readonly Setting VSync = new("vsync", "Bild synchronisieren", ["An", "Aus"], 0);
    public static readonly Setting FrameLimit = new("frame_limit", "Bilder pro Sekunde", ["60", "120", "Unbegrenzt"], 2);
    public static readonly Setting Resolution = new("resolution", "Auflösung der Landschaft", ["67 %", "80 %", "100 %"], 2);
    public static readonly Setting Smoothing = new("smoothing", "Kantenglättung", ["Aus", "Niedrig", "Hoch"], 2);
    public static readonly Setting Shadows = new("shadows", "Schatten", ["Niedrig", "Mittel", "Hoch"], 2);

    public static readonly Setting MasterVolume = Volume("master_volume", "Gesamtlautstärke");
    public static readonly Setting BattleVolume = Volume("battle_volume", "Gefecht");
    public static readonly Setting RadioVolume = Volume("radio_volume", "Funk");
    public static readonly Setting AmbienceVolume = Volume("ambience_volume", "Umgebung");
    public static readonly Setting InterfaceVolume = Volume("interface_volume", "Menüs");

    public static readonly Setting RadioSound = new("radio_sound", "Funk hören", ["An", "Stumm"], 0);
    public static readonly Setting RadioText = new("radio_text", "Funk mitlesen", ["An", "Aus"], 0);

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
        Apply(window);
    }

    public static void Change(Window window, Setting setting, int choice)
    {
        setting.Choice = choice;
        Apply(window);
        Save();
        Changed?.Invoke();
    }

    public static void Reset(Window window)
    {
        foreach (var setting in All) setting.Choice = setting.Standard;
        Apply(window);
        Save();
        Changed?.Invoke();
    }

    private static void Save()
    {
        var file = new ConfigFile();
        foreach (var setting in All) file.SetValue(Section, setting.Key, setting.Choice);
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

    private static Setting Volume(string key, string label) =>
        new(key, label, [.. Enumerable.Range(0, 11).Select(step => $"{step * 10} %")], 10);

    private static void ApplyVolume(string busName, Setting setting, bool isMuted = false)
    {
        var bus = AudioServer.GetBusIndex(busName);
        var share = setting.Choice / (float)(setting.Options.Count - 1);
        AudioServer.SetBusMute(bus, isMuted || share == 0);
        // Squared, so that every step sounds about equally large.
        if (share > 0) AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(share * share));
    }
}
