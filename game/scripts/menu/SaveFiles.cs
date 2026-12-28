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
public sealed record ViewState(CameraPlace Camera, Formation Formation, int[] Selected, Dictionary<int, int[]> Groups);

/// <summary>A match that has been read and is ready to go on.</summary>
public sealed record LoadedMatch(LocalSession Session, ViewState? View);

/// <summary>One file in the list. Without <see cref="Info"/> it could not be read.</summary>
public sealed record SavedGame(string Path, SaveInfo? Info, DateTime ChangedAt)
{
    public string Name => Info?.Name ?? System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>The saved matches in the user folder.</summary>
public static class SaveFiles
{
    private const string Ending = ".bounding";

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
        var now = DateTime.Now;
        Directory.CreateDirectory(Folder);
        var path = replaced?.Path ?? Path.Combine(Folder, $"{now:yyyy-MM-dd-HHmmss-fff}{Ending}");
        // First beside it and then moved, so that a crash halfway never costs the older match.
        var draft = path + ".tmp";
        using (var file = File.Create(draft)) session.Save(file, name, now, JsonSerializer.Serialize(view));
        File.Move(draft, path, overwrite: true);
    }

    /// <summary>Reads a match. Throws a <see cref="SaveException"/> or an <see cref="IOException"/> when that fails.</summary>
    public static LoadedMatch Load(SavedGame game)
    {
        using var file = File.OpenRead(game.Path);
        var (session, info) = LocalSession.Load(file);
        return new LoadedMatch(session, ReadView(info.View));
    }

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
