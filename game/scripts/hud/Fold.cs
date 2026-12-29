using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>Whether the player has folded a plate of the battle display. It stays so for the next match.</summary>
/// <param name="id">The name in the settings file. It must stay the same for good.</param>
public sealed class Fold(string id)
{
    private const string Section = "folded";

    public static readonly Fold Squads = new("squads");
    public static readonly Fold Standing = new("standing");
    public static readonly Fold Supply = new("supply");
    public static readonly Fold Radio = new("radio");
    public static readonly Fold Map = new("map");
    public static readonly Fold Plate = new("plate");
    public static readonly Fold Missions = new("missions");

    private static readonly IReadOnlyList<Fold> All = [Squads, Standing, Supply, Radio, Map, Plate, Missions];

    /// <summary>True while only the most important part of the plate shows.</summary>
    public bool IsShut { get; private set; }

    public void Toggle()
    {
        IsShut = !IsShut;
        GameSettings.Keep();
    }

    public static void Load(ConfigFile file)
    {
        foreach (var fold in All) fold.IsShut = file.GetValue(Section, fold.Id, false).AsBool();
    }

    public static void Save(ConfigFile file)
    {
        foreach (var fold in All) file.SetValue(Section, fold.Id, fold.IsShut);
    }

    private string Id => id;
}
