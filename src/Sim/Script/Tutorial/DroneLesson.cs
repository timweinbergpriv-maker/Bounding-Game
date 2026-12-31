using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Drones and what helps against them: looking from above, striking, and a jammer over the own men.</summary>
internal static class DroneLesson
{
    private const string Watched = "Versteckt";
    private const string Pilots = "Drohnen";

    /// <summary>Behind the northern house of the farm, out of sight from the start.</summary>
    private static readonly Vector2 Hidden = new(150, 52);

    /// <summary>Behind Bravo, close enough for the field to reach over it.</summary>
    private static readonly Vector2 JammerPlace = new(40, 84);

    /// <summary>Behind the eastern house of the farm, from where the enemy flies.</summary>
    private static readonly Vector2 EnemyPilots = new(170, 64);

    public static Scenario Create() => Lesson("drones", "Drohnen und Störsender",
        "Mit Drohnen aufklären und angreifen und die eigenen Leute davor schützen.",
        "Jetzt kennst du Drohnen und was gegen sie hilft. Lass deine Leute nie lange im Freien stehen, wenn es über ihnen surrt.",
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Drone, PracticeGround.Start + new Vector2(0, -8), East);
            stage.Add(Bravo, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(20, 14), East);
            stage.Add(Charlie, Player, SquadType.Jammer, PracticeGround.Start + new Vector2(-14, 44), East);
            // What they would do by themselves the player is to order here.
            stage.Order(Alfa, new Order(stage[Alfa].Centre, East, Freedom: Freedom.Tight));
            stage.Add(Watched, Enemy, SquadType.Engineer, Hidden, West);
            stage.Order(Watched, new Order(Hidden, West, Formation.Line, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        },
        new Step("scout", "Alfa ist ein Drohnentrupp. Lass ihn nachsehen, wer hinter dem Haus sitzt: Wähl Alfa aus, halt die rechte Maustaste am Ring gedrückt "
            + "und drück auf der Befehlskarte {key:scout}. Der Trupp bleibt dabei, wo er ist.",
            new Goal("Alfa hinter dem Haus aufklären lassen", stage => stage.HasOrdered(Alfa, Deed.Scout)),
            new Goal("Warten, bis die Drohne Gegner findet", stage => HasFound(stage)))
        {
            Marks = _ => [new Mark(Hidden, 7, "Hinter dem Haus")],
            Hint = "Die Zeile „Drohnen“ steht nur auf der Befehlskarte, wenn ein Drohnentrupp ausgewählt ist und du sie an einem Ziel öffnest.",
            HintAfter = 40,
        },

        new Step("above", "Was die Drohne sieht, wissen über Funk alle deine Trupps. Der Kreis zeigt, wie weit sie schaut. Unter Bäumen und Dächern sieht sie niemanden. "
            + "Ist der Akku leer, kommt sie zurück und fliegt danach wieder los. Mit etwas Glück schießt der Gegner sie vorher ab."),

        new Step("strike", "Alfa hat auch Drohnen mit Sprengladung. Wähl Alfa aus und klick mit rechts auf die Gegner hinter dem Haus. "
            + "Oder nimm {key:drone_strike} auf der Befehlskarte.",
            new Goal("Alfa eine Angriffsdrohne schicken lassen", stage => stage.HasOrdered(Alfa, Deed.DroneStrike)),
            new Goal("Abwarten, ob sie trifft", stage => IsStrikeOver(stage, Alfa)))
        {
            Marks = _ => [new Mark(Hidden, 7, "Gegner")],
            Hint = "Viele Angriffsdrohnen gehen daneben oder zünden nicht. Schick ruhig noch eine hinterher.",
            HintAfter = 40,
        },

        new Step("jammer", "Der Gegner hat auch Drohnen. Dagegen hilft Charlie: Der Trupp trägt einen Störsender, der Drohnen im Umkreis von etwa 60 Metern "
            + "den Funk nimmt. Schick Charlie zum Ring, damit Bravo geschützt ist.",
            new Goal("Charlie zum Ring schicken", stage => stage.HasSentTo(Charlie, JammerPlace)),
            new Goal("Warten, bis Charlie da ist", stage => stage.IsAt(Charlie, JammerPlace, 12)))
        {
            Marks = _ => [new Mark(JammerPlace, 4, "Störsender")],
        },

        new Step("attack", "Da kommt eine. Den Störsender schaltet Charlie selbst ein, sobald jemand die Drohne hört. Sieh zu, was passiert.",
            new Goal("Die feindliche Drohne abwarten", stage => IsStrikeOver(stage, Pilots)))
        {
            Begin = stage =>
            {
                stage.Add(Pilots, Enemy, SquadType.Drone, EnemyPilots, West);
                stage.Order(Pilots, new Order(EnemyPilots, West, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
                stage.Do(Pilots, Deed.DroneStrike, stage[Bravo].Centre);
            },
        },

        new Step("cover", "Ein Störsender trifft auch deine eigenen Drohnen, also flieg nicht mitten hindurch. Und wer sendet, den kann der Gegner anpeilen. "
            + "Ohne Störsender laufen deine Leute unter Bäume oder in ein Haus und schießen auf die Drohne. In einer Operation kommen beide Trupps aus der Waffenkammer. "
            + "Neue Drohnen bekommt der Trupp gegen Nachschub am Stützpunkt und in deinen Orten."),

        new Step("gun", "Hast du genug Nachschub, hol dir in einer Operation einen Flugabwehrpanzer. Sein Radar findet Drohnen lange, bevor jemand sie hört, und er schießt sie ab. "
            + "Deine eigenen Drohnen stört er nicht. Stell ihn frei hin, ein Stück hinter deine Leute, denn seine Panzerung ist dünn."));

    /// <summary>Whether someone of the player knows closely where one of the hidden men is.</summary>
    private static bool HasFound(Stage stage)
    {
        var men = stage[Watched].Members.Select(man => man.Id).ToHashSet();
        return stage[Alfa].Fit.Any(man => man.Knowledge.Contacts.Any(contact => men.Contains(contact.EnemyId) && contact.Uncertainty < 5));
    }

    /// <summary>Whether a strike drone of the team has been sent and is down again, however it ended.</summary>
    private static bool IsStrikeOver(Stage stage, string team) =>
        // A drone of the player can catch the enemy pilots before they fly.
        stage.IsOut(team) || stage.DronesOf(team) is { Sent: > 0, Flying: 0 };
}
