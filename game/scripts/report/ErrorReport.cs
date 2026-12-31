using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Puts together what helps to find an error, as one file that the player passes on. Nothing here sends anything.
/// </summary>
public static class ErrorReport
{
    private const int LongestLog = 400_000;
    private const int MostLogs = 2;

    private static string Folder => ProjectSettings.GlobalizePath("user://reports");

    /// <summary>The version of the game with the change it was built from.</summary>
    public static string Version => typeof(ErrorReport).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";

    /// <summary>The version as the player reads it, with the first letters of the change in brackets: "0.9.0 (4dd58e8)".</summary>
    public static string ShownVersion => Version.Split('+') is [var number, var change, ..] && change.Length >= 7 ? $"{number} ({change[..7]})" : Version.Split('+')[0];

    /// <summary>The report as text. The player sees exactly this before it is written.</summary>
    /// <param name="match">The running match, if there is one.</param>
    public static string Compose(string words, IGameSession? match)
    {
        var text = new StringBuilder();
        text.AppendLine("Bounding, Fehlerbericht");
        text.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        Head("Was ist passiert?");
        text.AppendLine(words.Trim().Length > 0 ? words.Trim() : "(keine Angabe)");
        if (RunLog.WasCutOff) text.AppendLine("Das Spiel wurde beim letzten Mal unerwartet beendet.");

        Head("Spiel");
        Line("Version", Version);
        Line("Spielstand-Kennung", LocalSession.StateFingerprint);
        Line("Läuft seit", TimeSpan.FromMilliseconds(Time.GetTicksMsec()).ToString(@"h\:mm\:ss"));
        if (match is not null)
        {
            var now = match.Current;
            Line("Partie", $"{(match is LocalSession ? "Einzelspiel" : "Mehrspieler")}, {(match as LocalSession)?.Script?.Scenario.Id ?? (now.Operation is null ? "Gefecht" : "Operation")}, "
                + $"Karte {match.Map.Width} x {match.Map.Depth}, Schritt {now.Tick}, {now.Soldiers.Length} Soldaten zu sehen");
        }

        Head("Rechner");
        Line("System", $"{OS.GetDistributionName()} {OS.GetVersion()}");
        Line("Prozessor", $"{OS.GetProcessorName()}, {OS.GetProcessorCount()} Kerne");
        Line("Arbeitsspeicher", $"{OS.GetMemoryInfo()["physical"].AsInt64() / (1 << 20)} MB, vom Spiel belegt {System.Environment.WorkingSet / (1 << 20)} MB");
        Line("Grafikkarte", $"{RenderingServer.GetVideoAdapterName()}, {string.Join(' ', OS.GetVideoAdapterDriverInfo())}");
        Line("Grafikschnittstelle", $"{RenderingServer.GetCurrentRenderingDriverName()} {RenderingServer.GetVideoAdapterApiVersion()}");
        Line("Bildrate", $"{Engine.GetFramesPerSecond():0} Bilder pro Sekunde");
        Line("Fenster", $"{DisplayServer.WindowGetSize()}, Bildschirm {DisplayServer.ScreenGetSize()}");

        Head("Einstellungen");
        foreach (var setting in GameSettings.Play.Concat(GameSettings.Camera).Concat(GameSettings.Orders).Concat(GameSettings.Graphics)) Line(setting.Key, setting.Options[setting.Choice]);

        if (RunLog.LastWords is { Length: > 0 } last)
        {
            Head("Absturz");
            text.AppendLine(last);
        }
        Head("Fehler seit dem Start");
        if (RunLog.Errors.Count == 0) text.AppendLine("(keine)");
        foreach (var (first, error, times) in RunLog.Errors) text.AppendLine($"{first:HH:mm:ss}, {times}-mal: {error}");
        return Hide(text.ToString());

        void Head(string title) => text.AppendLine().AppendLine(title).AppendLine(new string('-', title.Length));
        void Line(string name, string value) => text.AppendLine($"{name}: {value}");
    }

    /// <summary>Writes the report with the latest logs and, if wanted, a match. Returns the path of the file.</summary>
    public static string Write(string report, Action<Stream>? match)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, $"Bounding-Fehlerbericht-{DateTime.Now:yyyy-MM-dd-HHmmss}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        Add("Bericht.txt", report);
        foreach (var log in Logs()) Add($"Protokolle/{log.Name}", Hide(EndOf(log)));
        if (match is not null)
        {
            using var file = zip.CreateEntry("Spielstand.bounding", CompressionLevel.NoCompression).Open();
            match(file);
        }
        return path;

        void Add(string name, string content)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            writer.Write(content);
        }
    }

    private static IEnumerable<FileInfo> Logs()
    {
        var folder = new DirectoryInfo(ProjectSettings.GlobalizePath("user://logs"));
        return folder.Exists ? folder.GetFiles("*.log").OrderByDescending(file => file.LastWriteTimeUtc).Take(MostLogs) : [];
    }

    private static string EndOf(FileInfo log)
    {
        try
        {
            // The engine still has the present one open.
            using var file = new FileStream(log.FullName, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > LongestLog) file.Seek(-LongestLog, SeekOrigin.End);
            return new StreamReader(file).ReadToEnd();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return $"Nicht lesbar: {problem.Message}";
        }
    }

    private static string Hide(string text) =>
        Discretion.Hide(text, System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), System.Environment.UserName);
}
