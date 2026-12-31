using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Remembers in the user folder which lessons the player has finished.</summary>
public static class LessonProgress
{
    private const string Path = "user://progress.cfg";
    private const string Section = "done";
    private const string MetSection = "met";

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

    /// <summary>True once the player has been told in a match which lesson is about this kind of troops.</summary>
    public static bool HasMet(SquadType type) => File.GetValue(MetSection, type.ToString(), false).AsBool();

    public static void NoteMet(SquadType type) => Note(type.ToString(), MetSection);

    /// <summary>True for a lesson that a match has pointed the player to and that he has not done yet.</summary>
    public static bool IsDue(Scenario lesson) => !IsDone(lesson) && Enum.GetValues<SquadType>().Any(type => HasMet(type) && Encounters.LessonFor(type) == lesson);

    private static void Note(string key, string section = Section)
    {
        if (File.GetValue(section, key, false).AsBool()) return;
        File.SetValue(section, key, true);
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
