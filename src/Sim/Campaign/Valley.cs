using System.Numerics;

namespace Bounding.Sim;

/// <summary>A place on the drawing of the valley, with those of the platoon who did not come back from there.</summary>
/// <param name="Position">Shares of the drawing from its upper left corner, west to the left.</param>
/// <param name="IsBelow">Its name stands below the sign and not above it.</param>
public sealed record ValleyPlace(string Name, Vector2 Position, bool IsBelow, IReadOnlyList<Fighter> Lost);

/// <summary>What is shown when the campaign is over: the valley and who stayed in it. It says what happened and judges nothing.</summary>
public static class Valley
{
    /// <summary>What stands behind the name of whoever fell on the last day.</summary>
    internal const string LastPlace = "Höhe 231, 9. März";

    /// <summary>The Lauve from the lake in the east to the town in the west.</summary>
    public static IReadOnlyList<Vector2> River { get; } =
        [new(0.93f, 0.42f), new(0.84f, 0.5f), new(0.74f, 0.46f), new(0.64f, 0.55f), new(0.54f, 0.48f), new(0.44f, 0.53f), new(0.32f, 0.47f), new(0.2f, 0.54f), new(0.08f, 0.49f), new(-0.02f, 0.52f)];

    /// <summary>The missions write their places in front of the day. The longer name comes first where one contains the other.</summary>
    private static readonly (string Name, Vector2 Position, bool IsBelow)[] Places =
    [
        ("Oberlauve", new(0.86f, 0.56f), true),
        ("Ziegelei bei Kaltenried", new(0.5f, 0.72f), true),
        ("Kaltenried", new(0.62f, 0.64f), true),
        ("Höhe 231", new(0.7f, 0.28f), false),
        ("Lauveufer", new(0.54f, 0.42f), false),
        ("Brückmühl", new(0.4f, 0.56f), true),
        ("Höhe 214", new(0.29f, 0.32f), false),
    ];

    /// <summary>The days of the missions one after the other. Their place alone would not do, because the platoon came to some of them twice.</summary>
    private static readonly string[] Months = ["März", "April", "Mai", "Juli", "September", "November", "Januar"];

    /// <summary>Sorts what stands behind the names of the lost by the day on which it happened.</summary>
    public static int OrderOf(string lastPlace)
    {
        if (lastPlace == LastPlace) return Months.Length * 100;
        var month = Array.FindIndex(Months, lastPlace.EndsWith);
        var day = lastPlace[(lastPlace.LastIndexOf(", ") + 2)..].Split('.')[0];
        return month * 100 + (int.TryParse(day, out var number) ? number : 0);
    }

    public static IReadOnlyList<ValleyPlace> LossesOf(Platoon platoon) =>
        [.. Places.Select(place => new ValleyPlace(place.Name, place.Position, place.IsBelow, [.. platoon.Members.Where(member => member.LastPlace is { } last && last.StartsWith(place.Name))]))];

    /// <summary>What has become of the valley and of those who have a part in the story, as far as they are still there.</summary>
    public static IReadOnlyList<string> Afterwards(Platoon platoon)
    {
        var lines = new List<string>
        {
            platoon.LastDay switch
            {
                LastDay.HillTaken => "Höhe 231 liegt westlich der neuen Grenze und gehört zu Vessen.",
                LastDay.LineLost => "Höhe 231 und der Hof davor liegen östlich der neuen Grenze und gehören zu Torland.",
                _ => "Höhe 231 liegt östlich der neuen Grenze und gehört zu Torland.",
            },
            "Der neue Wasservertrag unterscheidet sich vom alten in zwei Absätzen.",
        };
        foreach (var (name, line) in new[]
        {
            (Cast.Wiebe, platoon.VillageTaken > 0 ? "Janek Wiebe räumt im April seinen Hof in Kaltenried auf. Gesät wird erst im nächsten Jahr." : "Janek Wiebe pachtet Land bei Lauvenburg. Sein Hof in Kaltenried liegt hinter der Grenze."),
            (Cast.Ahlers, "Lorenz Ahlers unterrichtet ab August wieder an der Berufsschule."),
            (Cast.Thaler, "Ruben Thaler prüft den Stollen am Damm, zusammen mit zwei Ingenieuren aus Torland."),
            (Cast.Kolb, "Birgit Kolb arbeitet wieder in der Tierarztpraxis."),
            (Cast.Harms, "Enno Harms wird im Sommer einundzwanzig."),
        })
            if (platoon.Members.Any(member => member.Name == name && member.Fate == Fate.Serving)) lines.Add(line);
        lines.Add("Grit Soltau hat die Zugliste behalten.");
        return lines;
    }
}
