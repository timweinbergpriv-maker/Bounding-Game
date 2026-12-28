using System;
using System.IO;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Keeps in the user folder how far the player has come in the campaign.</summary>
public static class CampaignFile
{
    private static string Path => ProjectSettings.GlobalizePath("user://campaign.json");

    /// <summary>Null as long as no mission has been finished.</summary>
    public static Campaign? Current { get; private set; } = Read();

    /// <summary>The ending of the mission just played, until the menu has shown it.</summary>
    public static (Scenario Mission, Platoon Before, MissionEnding Ending)? Latest { get; set; }

    /// <summary>The platoon as it goes into a mission.</summary>
    public static Platoon Before(int mission) => (Current ?? Campaign.Begin()).Stations[mission];

    public static void Finish(Scenario mission, Platoon before, Platoon after)
    {
        Current = (Current ?? Campaign.Begin()).After(Campaign.IndexOf(mission), before, after);
        try
        {
            // First beside it and then moved, so that a crash halfway never costs the older state.
            var draft = Path + ".tmp";
            File.WriteAllText(draft, Current.ToJson());
            File.Move(draft, Path, overwrite: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Kampagne nicht gespeichert: {problem.Message}");
        }
    }

    /// <summary>Forgets everything, to begin from the first mission.</summary>
    public static void Restart()
    {
        Current = null;
        File.Delete(Path);
    }

    private static Campaign? Read()
    {
        try
        {
            return File.Exists(Path) ? Campaign.FromJson(File.ReadAllText(Path)) : null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Kampagne nicht gelesen: {problem.Message}");
            return null;
        }
    }
}
