using System;
using System.IO;
using System.Text.Json;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Keeps in the user folder how the practice ground was set up last, so that nobody has to do it twice.</summary>
public static class SandboxFile
{
    private sealed record Kept(string Map, SandboxPlan Plan);

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, IgnoreReadOnlyProperties = true };

    private static string Path => ProjectSettings.GlobalizePath("user://practice.json");

    public static void Write(string map, SandboxPlan plan)
    {
        try
        {
            // First beside it and then moved, so that a crash halfway never costs the older state.
            var draft = Path + ".tmp";
            File.WriteAllText(draft, JsonSerializer.Serialize(new Kept(map, plan), Json));
            File.Move(draft, Path, overwrite: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Aufstellung nicht gespeichert: {problem.Message}");
        }
    }

    /// <summary>What was set up last if it was on this map, otherwise nobody.</summary>
    public static SandboxPlan Read(string map)
    {
        try
        {
            if (File.Exists(Path) && JsonSerializer.Deserialize<Kept>(File.ReadAllText(Path), Json) is { Plan.Squads: not null } kept && kept.Map == map) return kept.Plan;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning($"Aufstellung nicht gelesen: {problem.Message}");
        }
        return SandboxPlan.Empty;
    }
}
