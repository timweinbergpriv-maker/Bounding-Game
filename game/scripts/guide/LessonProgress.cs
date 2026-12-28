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

    /// <summary>True as long as no lesson has been finished.</summary>
    public static bool IsNew => !Tutorial.Lessons.Any(IsDone);

    public static bool IsDone(Scenario scenario) => File.GetValue(Section, scenario.Id, false).AsBool();

    public static void NoteDone(Scenario scenario)
    {
        if (IsDone(scenario)) return;
        File.SetValue(Section, scenario.Id, true);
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
