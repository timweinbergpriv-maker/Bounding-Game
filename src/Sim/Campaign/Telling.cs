using System.Numerics;

namespace Bounding.Sim;

/// <summary>What the missions of the campaign have in common when somebody speaks.</summary>
internal static class Telling
{
    /// <summary>The squads of the platoon as the missions call them, in the order of its roll.</summary>
    private static readonly string[] Squads = ["Alfa", "Bravo", "Charlie", "Delta", "Echo", "Foxtrot", "Golf"];

    /// <summary>The leader of the squad says it, whoever that is by now. If nobody there is left, another squad does.</summary>
    public static void SayFrom(Stage stage, string name, string id, string text)
    {
        if (stage.HasSaid(id)) return;
        foreach (var squad in Squads.Prepend(name).Where(stage.Has).Select(each => stage[each]))
        {
            if (squad.Leader is not { Condition: { IsConscious: true, Spirit: not Spirit.Broken } } leader) continue;
            stage.Say(id, Surname(leader.Name!), text, squad);
            return;
        }
    }

    /// <summary>People of whom nobody knows the names, because they belong to another platoon.</summary>
    public static Recruit[] Somebody(int men) => [.. Enumerable.Repeat(new Recruit(null, Experience.Settled), men)];

    /// <summary>Has allies hurry somewhere. They fight only when they are shot at.</summary>
    public static void Send(Stage stage, string squad, Vector2 place) =>
        stage.Order(squad, new Order(place, Formation: Formation.Column, Approach: Approach.Fast, Freedom: Freedom.Tight, FireRule: FireRule.ReturnFire));

    /// <summary>Whether one of the people of the story is on his feet in this mission.</summary>
    public static bool IsHere(Stage stage, string name) => stage.Squads.SelectMany(squad => squad.Fit).Any(man => man.Name == name);

    /// <summary>Those who took part, with what has become of them.</summary>
    public static List<Fighter> Roll(IEnumerable<Soldier> men, Platoon after)
    {
        var deployed = men.Select(man => man.Name).ToHashSet();
        return [.. after.Members.Where(member => deployed.Contains(member.Name))];
    }

    /// <summary>How Soltau reads out after a mission who has come back. Every sentence is a recording of its own.</summary>
    public static string StrengthOf(List<Fighter> roll)
    {
        var fallen = roll.Count(member => member.Fate == Fate.Fallen);
        var missing = roll.Count(member => member.Fate == Fate.Missing);
        var wounded = roll.Count(member => member is { Fate: Fate.Serving, Away: > 0 });
        var present = roll.Count - fallen - missing;
        return fallen + missing + wounded == 0
            ? "Niemand fehlt. Schreib ich trotzdem auf."
            : string.Join(" ", new[]
            {
                present switch { 0 => "Keiner ist da.", 1 => "Einer ist da.", _ => $"{InWords(present)} sind da." },
                wounded > 0 ? $"{InWords(wounded)} verwundet." : "",
                fallen > 0 ? $"{InWords(fallen)} gefallen." : "",
                missing > 0 ? $"{InWords(missing)} vermisst." : "",
            }.Where(part => part.Length > 0));
    }

    private static string Surname(string name) => name[(name.LastIndexOf(' ') + 1)..];

    /// <summary>Written out one by one, so that every word can be translated.</summary>
    private static readonly string[] Numbers =
    [
        "Keiner", "Einer", "Zwei", "Drei", "Vier", "Fünf", "Sechs", "Sieben", "Acht", "Neun",
        "Zehn", "Elf", "Zwölf", "Dreizehn", "Vierzehn", "Fünfzehn", "Sechzehn", "Siebzehn", "Achtzehn", "Neunzehn",
        "Zwanzig", "Einundzwanzig", "Zweiundzwanzig", "Dreiundzwanzig", "Vierundzwanzig", "Fünfundzwanzig", "Sechsundzwanzig", "Siebenundzwanzig", "Achtundzwanzig", "Neunundzwanzig",
        "Dreißig", "Einunddreißig", "Zweiunddreißig", "Dreiunddreißig", "Vierunddreißig", "Fünfunddreißig", "Sechsunddreißig", "Siebenunddreißig", "Achtunddreißig", "Neununddreißig",
        "Vierzig", "Einundvierzig", "Zweiundvierzig", "Dreiundvierzig", "Vierundvierzig",
    ];

    private static string InWords(int number) => number < Numbers.Length ? Numbers[number] : number.ToString();
}
