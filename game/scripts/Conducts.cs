using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;

namespace Bounding.Game;

/// <summary>How the own squads go about their orders, and how the settings of the game show it.</summary>
public static class Conducts
{
    // In the order in which the settings list them.
    private static readonly Approach[] Approaches = [Approach.Fast, Approach.Careful, Approach.Stealthy];
    private static readonly Freedom[] Freedoms = [Freedom.Tight, Freedom.Normal, Freedom.Free];
    private static readonly FireRule[] FireRules = [FireRule.Free, FireRule.OnSight, FireRule.ReturnFire, FireRule.Hold];
    private static readonly Formation[] FormationList = [Formation.Wedge, Formation.Line, Formation.Column];

    private static readonly Setting FormationSetting = new("formation", "Formation", ["Keil", "Linie", "Reihe"], 0, "Wie sich der Trupp am Ziel aufstellt. Gilt ab dem nächsten Befehl.",
    [
        "Vorn einer, die anderen seitlich dahinter. Gut nach allen Seiten.",
        "Alle nebeneinander. Nach vorn kann jeder schießen.",
        "Alle hintereinander. Gut auf engen Wegen, nach vorn aber schwach.",
    ]);

    /// <summary>What a squad goes by, including changes that still wait for the match to go on.</summary>
    public static Conduct ConductOf(this IGameSession session, int squad)
    {
        var known = session.Current.Squads.FirstOrDefault(state => state.Id == squad).Conduct ?? Conduct.Standard;
        return session.Waiting.OfType<ConductCommand>().Where(command => command.SquadIds.Contains(squad))
            .Aggregate(known, (conduct, command) => command.Change(conduct));
    }

    /// <summary>What the player has chosen in the settings for squads that join a match.</summary>
    public static Conduct Preset => Conduct.Standard with
    {
        Approach = Approaches[GameSettings.OrderApproach.Choice],
        Freedom = Freedoms[GameSettings.OrderFreedom.Choice],
        FireRule = FireRules[GameSettings.OrderFireRule.Choice],
    };

    /// <summary>Every setting with what the squads have in common, and the command that changes it. Where they differ, nothing is chosen.</summary>
    public static IEnumerable<(Setting Setting, System.Func<int, ConductCommand> Change)> Choices(int[] squads, IReadOnlyList<Conduct> conducts)
    {
        yield return (Shown(GameSettings.OrderApproach, Approaches, conducts.Select(conduct => conduct.Approach)), choice => new(squads, Approach: Approaches[choice]));
        yield return (Shown(GameSettings.OrderFreedom, Freedoms, conducts.Select(conduct => conduct.Freedom)), choice => new(squads, Freedom: Freedoms[choice]));
        yield return (Shown(GameSettings.OrderFireRule, FireRules, conducts.Select(conduct => conduct.FireRule)), choice => new(squads, FireRule: FireRules[choice]));
        yield return (Shown(FormationSetting, FormationList, conducts.Select(conduct => conduct.Formation)), choice => new(squads, Formation: FormationList[choice]));
    }

    /// <summary>All settings in one line, such as "Vorgehen: Vorsichtig".</summary>
    public static string Describe(IReadOnlyList<Conduct> conducts) => string.Join("   ", Choices([], conducts)
        .Select(choice => Words.Of($"{choice.Setting.Label}: {(choice.Setting.Choice < 0 ? "gemischt" : choice.Setting.Options[choice.Setting.Choice])}")));

    private static Setting Shown<T>(Setting setting, T[] values, IEnumerable<T> chosen)
    {
        var shown = setting.Copy();
        shown.Choice = chosen.Distinct().ToArray() is [var common] ? System.Array.IndexOf(values, common) : -1;
        return shown;
    }
}
