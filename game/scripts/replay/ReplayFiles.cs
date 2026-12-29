using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A recorded match on its way to the screen.</summary>
/// <param name="View">Camera and selection from before a jump. At the beginning there is none.</param>
/// <param name="Speed">Which step of <see cref="BattleSpeed"/> goes on, or null for the usual one.</param>
/// <param name="IsHeld">Whether it stands still at first.</param>
public sealed record ReplayLaunch(ReplaySession Session, ViewState? View = null, int? Speed = null, bool IsHeld = false);

/// <summary>One file in the list. Without <see cref="Info"/> it could not be read.</summary>
public sealed record RecordedGame(string Path, RecordingInfo? Info, DateTime ChangedAt);

/// <summary>The recorded matches in the user folder. The game writes them by itself and keeps the last few.</summary>
public static class ReplayFiles
{
    /// <summary>So many are kept. Each takes from a third of a megabyte to about five, depending on the size of the map.</summary>
    public const int Most = 20;

    private const string Ending = ".replay";

    private static string Folder => ProjectSettings.GlobalizePath("user://replays");

    public static bool Any => Files().Any();

    /// <summary>All recorded matches, the latest first.</summary>
    public static List<RecordedGame> List() => [.. Files().Select(Describe).OrderByDescending(game => game.Info?.RecordedAt ?? game.ChangedAt)];

    /// <summary>Writes a match and takes away the oldest ones beyond <see cref="Most"/>.</summary>
    public static RecordedGame Write(MatchRecording recording)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, $"{recording.Info.RecordedAt:yyyy-MM-dd-HHmmss-fff}{Ending}");
        var draft = path + ".tmp";
        using (var file = File.Create(draft)) recording.Write(file);
        File.Move(draft, path, overwrite: true);
        // The names begin with the date.
        foreach (var old in Files().OrderByDescending(file => file.Name, StringComparer.Ordinal).Skip(Most)) old.Delete();
        return new RecordedGame(path, recording.Info, DateTime.Now);
    }

    public static void Delete(RecordedGame game) => File.Delete(game.Path);

    /// <summary>Reads a match up to its beginning. Throws a <see cref="SaveException"/> or an <see cref="IOException"/> when that fails.</summary>
    public static ReplaySession Open(string path)
    {
        using var file = File.OpenRead(path);
        var reel = new ReplayReel(MatchRecording.Read(file));
        // Whoever watches a match again mostly wants to know what the other side was doing.
        return reel.Open(reel.FirstTick, seesAll: true);
    }

    /// <summary>Goes over to a recorded match. Throws like <see cref="Open"/>, and then everything stays as it is.</summary>
    public static void Watch(SceneTree tree, RecordedGame game)
    {
        MatchLaunch.Next = MatchLaunch.Next with { Kind = MatchKind.Local, Loaded = null, Replay = new ReplayLaunch(Open(game.Path)) };
        tree.Paused = false;
        tree.ChangeSceneToFile(Main.Scene);
    }

    /// <summary>Why a recording cannot be shown, for the player.</summary>
    public static string Explain(Exception problem) => problem switch
    {
        SaveException { Problem: SaveProblem.OtherVersion } => "Das Gefecht wurde mit einer anderen Spielversion aufgezeichnet und lässt sich in dieser nicht mehr ansehen.",
        SaveException => "Die Datei ist beschädigt.",
        IOException or UnauthorizedAccessException => "Auf die Datei kann nicht zugegriffen werden.",
        _ => "Es ist ein unerwarteter Fehler aufgetreten.",
    };

    private static IEnumerable<FileInfo> Files()
    {
        var folder = new DirectoryInfo(Folder);
        return folder.Exists ? folder.GetFiles("*" + Ending) : [];
    }

    private static RecordedGame Describe(FileInfo file)
    {
        try
        {
            using var stream = file.OpenRead();
            return new RecordedGame(file.FullName, MatchRecording.ReadInfo(stream), file.LastWriteTime);
        }
        catch (Exception problem) when (problem is SaveException or IOException or UnauthorizedAccessException)
        {
            return new RecordedGame(file.FullName, null, file.LastWriteTime);
        }
    }
}
