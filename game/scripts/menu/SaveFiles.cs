using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

public readonly record struct CameraPlace(float X, float Z, float Yaw, float Distance);

/// <summary>What the player left on the screen and finds again after loading.</summary>
/// <param name="Map">Which map it is, as in <see cref="MatchLaunch"/>, to begin anew on the same one. Older files do not say.</param>
public sealed record ViewState(CameraPlace Camera, int[] Selected, Dictionary<int, int[]> Groups, string? Map = null);

/// <summary>A match that has been read and is ready to go on.</summary>
public sealed record LoadedMatch(LocalSession Session, ViewState? View);

/// <summary>How a saved match came about.</summary>
public enum SaveKind
{
    /// <summary>Under a name that the player gave it.</summary>
    Named,

    /// <summary>With one key, always in the same place.</summary>
    Quick,

    /// <summary>By the game itself, which keeps the last few.</summary>
    Automatic,
}

/// <summary>One file in the list. Without <see cref="Info"/> it could not be read.</summary>
public sealed record SavedGame(string Path, SaveInfo? Info, DateTime ChangedAt)
{
    public SaveKind Kind => SaveFiles.KindOf(Path);

    public string Name => Kind switch
    {
        SaveKind.Quick => Words.Of("Schnellspeicher"),
        SaveKind.Automatic => Words.Of("Automatisch gesichert"),
        _ => Info?.Name ?? System.IO.Path.GetFileNameWithoutExtension(Path),
    };
}

/// <summary>The saved matches in the user folder.</summary>
public static class SaveFiles
{
    private const string Ending = ".bounding";
    private const string QuickName = "quick";
    private const string AutomaticName = "auto-";

    /// <summary>So many automatic ones are kept, so that a match that has taken a bad turn can be taken up earlier.</summary>
    private const int Automatics = 3;

    private static readonly object Writing = new();

    private static string Folder => ProjectSettings.GlobalizePath("user://saves");

    /// <summary>All saved matches, the latest first.</summary>
    public static List<SavedGame> List()
    {
        var folder = new DirectoryInfo(Folder);
        if (!folder.Exists) return [];
        return [.. folder.GetFiles("*" + Ending).Select(Describe).OrderByDescending(game => game.Info?.SavedAt ?? game.ChangedAt)];
    }

    /// <summary>Saves a match, in place of an older one if given. Throws an <see cref="IOException"/> or the like when that fails.</summary>
    public static void Write(LocalSession session, string name, ViewState view, SavedGame? replaced)
    {
        var match = Capture(session, name, view);
        Write(match, replaced?.Path ?? Path.Combine(Folder, $"{match.Info.SavedAt:yyyy-MM-dd-HHmmss-fff}{Ending}"));
    }

    /// <summary>Holds on to a match in order to write it later, or on another thread.</summary>
    public static CapturedMatch Capture(LocalSession session, string name, ViewState view) => session.Capture(name, DateTime.Now, JsonSerializer.Serialize(view));

    public static void WriteQuick(CapturedMatch match) => Write(match, QuickPath);

    /// <summary>Takes the place of the oldest automatic one. This may happen on any thread.</summary>
    public static void WriteAutomatic(CapturedMatch match)
    {
        lock (Writing)
        {
            var places = Enumerable.Range(1, Automatics).Select(number => Path.Combine(Folder, $"{AutomaticName}{number}{Ending}"));
            // A file that does not exist counts as very old.
            Write(match, places.MinBy(File.GetLastWriteTimeUtc)!);
        }
    }

    /// <summary>The match saved with one key, if there is one.</summary>
    public static SavedGame? Quick => File.Exists(QuickPath) ? Describe(new FileInfo(QuickPath)) : null;

    private static string QuickPath => Path.Combine(Folder, QuickName + Ending);

    internal static SaveKind KindOf(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name == QuickName ? SaveKind.Quick : name.StartsWith(AutomaticName, StringComparison.Ordinal) ? SaveKind.Automatic : SaveKind.Named;
    }

    private static void Write(CapturedMatch match, string path)
    {
        lock (Writing)
        {
            Directory.CreateDirectory(Folder);
            // First beside it and then moved, so that a crash halfway never costs the older match.
            var draft = path + ".tmp";
            using (var file = File.Create(draft))
            {
                match.Write(file);
                file.Flush(flushToDisk: true);
            }
            File.Move(draft, path, overwrite: true);
        }
    }

    /// <summary>Reads a match. Throws a <see cref="SaveException"/> or an <see cref="IOException"/> when that fails.</summary>
    public static LoadedMatch Load(SavedGame game)
    {
        using var file = File.OpenRead(game.Path);
        var (session, info) = LocalSession.Load(file);
        return new LoadedMatch(session, ReadView(info.View));
    }

    /// <summary>Loads a match and goes over to it. Throws like <see cref="Load"/>, and then everything stays as it is.</summary>
    public static void GoOn(SceneTree tree, SavedGame game)
    {
        MatchLaunch.Next = MatchLaunch.Next with { Kind = MatchKind.Local, Loaded = Load(game) };
        tree.Paused = false;
        tree.ChangeSceneToFile(Main.Scene);
    }

    /// <summary>What went wrong while saving or loading, for the player.</summary>
    public static string Explain(Exception problem) => problem switch
    {
        SaveException { Problem: SaveProblem.OtherVersion } => "Der Spielstand stammt aus einer anderen Spielversion und lässt sich in dieser nicht fortsetzen.",
        SaveException => "Die Datei ist beschädigt.",
        IOException or UnauthorizedAccessException => "Auf die Datei kann nicht zugegriffen werden. Ist genug Platz auf der Festplatte?",
        _ => "Es ist ein unerwarteter Fehler aufgetreten.",
    };

    public static void Delete(SavedGame game) => File.Delete(game.Path);

    private static SavedGame Describe(FileInfo file)
    {
        try
        {
            using var stream = file.OpenRead();
            return new SavedGame(file.FullName, LocalSession.ReadInfo(stream), file.LastWriteTime);
        }
        catch (Exception problem) when (problem is SaveException or IOException or UnauthorizedAccessException)
        {
            return new SavedGame(file.FullName, null, file.LastWriteTime);
        }
    }

    /// <summary>The match is worth more than the camera: without a readable view it starts with the usual one.</summary>
    private static ViewState? ReadView(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<ViewState>(text) is { Selected: not null, Groups: not null } view ? view : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
