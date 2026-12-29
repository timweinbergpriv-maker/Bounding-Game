using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// A scripted match: a lesson of the tutorial or a mission. It is written once in code and never
/// changes while it is played, so it may hold functions. What does change is in <see cref="ScenarioRun"/>.
/// </summary>
/// <param name="Id">The name in saved matches, in the list of finished lessons and of the spoken texts. It must stay the same for good.</param>
/// <param name="Summary">One sentence for the list in the menu.</param>
/// <param name="Deploy">Puts the forces on the map.</param>
public sealed record Scenario(
    string Id, string Title, string Summary, Func<GameMap> CreateMap, Action<Stage> Deploy, IReadOnlyList<Step> Steps)
{
    /// <summary>When this is true, the match is lost whatever step it is at.</summary>
    public Func<Stage, bool> IsLost { get; init; } = stage => stage.IsOut(stage.Squads);

    /// <summary>What the player reads when it is lost.</summary>
    public string WhenLost { get; init; } = "Deine Trupps sind ausgefallen. Das passiert, versuch es einfach noch einmal.";

    /// <summary>What the player reads at the end.</summary>
    public string WhenWon { get; init; } = "";

    /// <summary>What goes on beside the steps, such as an enemy who comes at his time. Called again and again, so it has to note what it has done.</summary>
    public Action<Stage>? Meanwhile { get; init; }

    /// <summary>Set when this is a mission of the campaign.</summary>
    public Mission? Mission { get; init; }

    public int IndexOf(string step)
    {
        for (var i = 0; i < Steps.Count; i++)
            if (Steps[i].Id == step) return i;
        throw new ArgumentException($"{Id} has no step {step}.");
    }
}

/// <summary>
/// One thing at a time: a text and what the player is to do. Several goals are open together, and the
/// step ends when all that count are met. Without goals the player reads and goes on himself.
/// </summary>
/// <param name="Id">Unique in its scenario and, like its name, for good.</param>
/// <param name="Text">
/// What is said. <c>{key:pause}</c> stands for the key of that shortcut, whatever the player has chosen.
/// </param>
public sealed record Step(string Id, string Text, params Goal[] Goals)
{
    /// <summary>What happens when the step begins, such as an enemy who appears.</summary>
    public Action<Stage>? Begin { get; init; }

    /// <summary>Places on the ground the player should look at.</summary>
    public Func<Stage, IEnumerable<Mark>>? Marks { get; init; }

    /// <summary>The part of the screen the text is about.</summary>
    public ScreenPart? PointsAt { get; init; }

    /// <summary>More help for whoever is still at this step after <see cref="HintAfter"/> seconds.</summary>
    public string? Hint { get; init; }

    public float HintAfter { get; init; } = 25;

    /// <summary>The match stands still during this step, for a text to be read in face of the enemy.</summary>
    public bool HoldsMatch { get; init; }

    /// <summary>The squad that speaks, by its name on the stage. Without one it is the voice of the game.</summary>
    public string? Speaker { get; init; }

    /// <summary>The step that follows, to branch. Without it, or when it returns null, it is the next one in the list.</summary>
    public Func<Stage, string?>? Next { get; init; }

    /// <summary>
    /// When the step ends, if not simply with its goals. The goals then only tell the player how he is
    /// doing, and one that fails does not lose the match.
    /// </summary>
    public Func<Stage, bool>? Ends { get; init; }
}

/// <summary>Something the player is to reach. Once met it stays met.</summary>
public sealed record Goal(string Text, Func<Stage, bool> IsMet)
{
    /// <summary>An optional goal does not keep the step from ending.</summary>
    public bool IsOptional { get; init; }

    /// <summary>When this comes true first, the goal can no longer be met. If it is not optional, the match is lost.</summary>
    public Func<Stage, bool>? IsFailed { get; init; }
}

/// <summary>A place on the ground, shown by a ring.</summary>
public readonly record struct Mark(Vector2 Place, float Radius = 4, string? Name = null);

/// <summary>Parts of the overlay a text can point at.</summary>
public enum ScreenPart : byte
{
    SquadList,
    MiniMap,
    Radio,
    Men,
    PlansButton,
    ReachButton,
    ViewButton,
    MissionButtons,
    CardButton,

    /// <summary>Supply, strength and support, and the lists to build and to send for squads.</summary>
    Operation,
}

/// <summary>All scripted matches of the game, to find the one a saved match belongs to.</summary>
public static class ScenarioCatalog
{
    public static IReadOnlyList<Scenario> All { get; } = [.. Tutorial.Lessons, .. Campaign.Missions];

    public static Scenario? Find(string id) => All.FirstOrDefault(scenario => scenario.Id == id);
}
