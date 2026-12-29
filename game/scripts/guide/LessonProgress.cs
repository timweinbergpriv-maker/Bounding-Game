using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Remembers in the user folder which lessons the player has finished.</summary>
public static class LessonProgress
{
    private const string Path = "user://progress.cfg";
    private const string Section = "done";

    private static readonly ConfigFile File = Load();

    /// <summary>Not a lesson, but remembered in the same place.</summary>
    private const string FirstOperationKey = "first_operation";

    /// <summary>True as long as no lesson has been finished.</summary>
    public static bool IsNew => !Tutorial.Lessons.Any(IsDone);

    /// <summary>True once an operation against the computer has been played to its end, whoever won.</summary>
    public static bool HasPlayedOperation => File.GetValue(Section, FirstOperationKey, false).AsBool();

    /// <summary>The next lesson on the way in, or null when only the first operation is left.</summary>
    public static Scenario? NextOnPath => Tutorial.Path.FirstOrDefault(lesson => !IsDone(lesson));

    public static bool IsDone(Scenario scenario) => File.GetValue(Section, scenario.Id, false).AsBool();

    public static void NoteDone(Scenario scenario) => Note(scenario.Id);

    public static void NotePlayedOperation() => Note(FirstOperationKey);

    private static void Note(string key)
    {
        if (File.GetValue(Section, key, false).AsBool()) return;
        File.SetValue(Section, key, true);
        var error = File.Save(Path);
        if (error != Error.Ok) GD.PushWarning($"Fortschritt nicht gespeichert: {error}");
    }

    private static ConfigFile Load()
    {
        var file = new ConfigFile();
        // At the very first start there is none yet.
        file.Load(Path);
        return file;
    }
}
