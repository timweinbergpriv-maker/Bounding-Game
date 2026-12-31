using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Night and weather: how little there is to see, who still sees, and what gives a man away.</summary>
internal static class NightLesson
{
    private const string Guard = "Wache";

    /// <summary>On the meadow beyond the farm, too far to be made out in the dark.</summary>
    private static readonly Vector2 GuardPlace = new(172, 40);

    /// <summary>One of the few places from where even a man lying down sees them.</summary>
    private static readonly Vector2 Lookout = new(54, 46);

    public static Scenario Create() => new("tutorial_night", "Nacht und Wetter",
        "Im Dunkeln den Gegner finden und wissen, was dich verrät.", CreateMap,
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Marksman, PracticeGround.Start + new Vector2(0, 30), East);
            stage.Add(Bravo, Player, SquadType.MachineGun, Lookout + new Vector2(-6, 6), East);
            stage.Add(Guard, Enemy, SquadType.Rifle, GuardPlace, West);
            stage.Order(Guard, new Order(GuardPlace, West, Formation.Line, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        },
        [
            new Step("night_sight", "Es ist Nacht. Oben im Bild steht, wie weit deine Leute jetzt noch sehen: etwa 100 Meter. "
                + "Dem Gegner geht es genauso. Dafür hört man nachts weiter, also schleich, wenn du nah heranwillst."),

            new Step("night_find", "Alfa sind Scharfschützen mit Wärmebildgerät. Damit sehen sie auch im Dunkeln weit, aber nur, wenn sie stillhalten. "
                + "Schick Alfa zum Ring auf der Wiese.",
                new Goal("Alfa zum Ring schicken", stage => stage.HasSentTo(Alfa, Lookout)),
                new Goal("Warten, bis Alfa den Gegner findet", stage => stage.IsInSight(Guard) || stage.IsOut(Guard)))
            {
                Marks = _ => [new Mark(Lookout, 5, "Ausguck")],
                Hint = "Liegt Alfa im Ring und schaut nach Osten, dauert es noch einen Moment.",
                HintAfter = 75,
            },

            new Step("night_fire", "Was Alfa sieht, wissen über Funk alle. Lass Bravo auf die Stelle schießen: "
                + "Wähl Bravo aus, halt die rechte Maustaste am Ring gedrückt und nimm {key:suppress} auf der Befehlskarte.",
                new Goal("Bravo den Gegner niederhalten lassen", stage => stage.HasOrdered(Bravo, Deed.Suppress)))
            {
                Marks = _ => [new Mark(GuardPlace, 7, "Gegner")],
            },

            new Step("night_flash", "Mündungsfeuer sieht man nachts, so weit der Blick reicht. Wer schießt, verrät sich also. "
                + "Schieß im Dunkeln nur, wenn es sich lohnt, und wechsle danach die Stellung."),

            new Step("night_flares", "In einer Operation kann die Artillerie nachts Leuchtgeschosse schießen. Sie erhellen eine Stelle für gut eine Minute, "
                + "und wer darin steht, ist für alle weit zu sehen. Lass sie über dem Gegner aufgehen, nicht über deinen eigenen Leuten."),

            new Step("weather", "Auch das Wetter zählt. Im Nebel sieht niemand weit, auch kein Wärmebildgerät. "
                + "Regen und Schnee nehmen Sicht, schlucken Geräusche und machen Schüsse ungenauer. So kommst du leichter unbemerkt heran. "
                + "Tageszeit und Wetter stellst du ein, wenn du eine Partie einrichtest."),

            new Step("changing_weather", "Du kannst das Wetter auch auf „Wechselhaft“ stellen. Dann schlägt es während der Partie um, und etwa eine Minute vorher steht oben im Bild, was kommt. "
                + "Nutz Regen, Nebel oder einen Sandsturm in der Wüste, um ungesehen vorzurücken. Im Sandsturm fliegt keine Drohne."),

            new Step("snow", "Liegt Schnee, kommen deine Leute abseits der Straßen langsamer voran. Plan dafür mehr Zeit ein, vor allem auf freiem Feld. "
                + "Auf Straßen und auf zugefrorenen Seen geht es so schnell wie sonst, aber dort gibt es kaum Deckung."),
        ])
    {
        WhenWon = "Jetzt findest du dich auch nachts zurecht. Vergiss nicht: Was dir die Sicht nimmt, nimmt sie auch dem Gegner.",
    };

    private static GameMap CreateMap()
    {
        var map = PracticeGround.Create();
        map.Conditions = new(Daylight.Night, Weather.Clear);
        return map;
    }
}
