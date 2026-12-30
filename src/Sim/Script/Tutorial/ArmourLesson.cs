using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Armoured vehicles: a squad rides in the carrier, and the tank fires its cannon at a house.</summary>
internal static class ArmourLesson
{
    private const string InHouse = "Im Haus";

    /// <summary>On the road, past the wall.</summary>
    private static readonly Vector2 Goal = new(70, 73.5f);

    public static Scenario Create() => new("tutorial_armour", "Panzerfahrzeuge",
        "Einen Trupp im Transportpanzer nach vorn bringen und mit dem Kampfpanzer ein Haus beschießen.", HeavyLesson.CreateMap,
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(-10, 2), East);
            stage.Add(Bravo, Player, SquadType.Carrier, PracticeGround.Start + new Vector2(6, 8), East);
            stage.Add(Charlie, Player, SquadType.Tank, new Vector2(56, 58), East);
            foreach (var squad in new[] { Alfa, Bravo, Charlie })
                stage.Order(squad, new Order(stage[squad].Centre, East, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
            stage.Add(InHouse, Enemy, SquadType.Rifle, HeavyLesson.Room, West);
            stage.Order(InHouse, new Order(HeavyLesson.Room, West, Formation.Line, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        },
        [
            new Step("board", "Bravo ist ein Transportpanzer. Gewehre und Maschinengewehre können ihm nichts anhaben, und er nimmt einen Trupp mit. "
                + "Wähl Alfa aus und klick mit der rechten Maustaste auf den Panzer.",
                new Goal("Alfa in den Transportpanzer schicken", stage => stage.HasOrdered(Alfa, Deed.Board)),
                new Goal("Warten, bis alle eingestiegen sind", stage => stage[Alfa].Fit.All(man => man.Vehicle is not null)))
            {
                Marks = stage => [new Mark(stage[Bravo].Centre, 6, "Transportpanzer")],
                Hint = "Neben der Maus steht „Aufsitzen“, wenn du auf den Panzer zeigst und Alfa ausgewählt ist.",
                HintAfter = 30,
            },

            new Step("ride", "Jetzt fährt Alfa mit. Wähl Bravo aus und schick den Panzer zum Ring auf der Straße.",
                new Goal("Bravo zum Ring schicken", stage => stage.HasSentTo(Bravo, Goal)),
                new Goal("Ankommen", stage => stage.IsAt(Bravo, Goal, 8)))
            {
                Marks = _ => [new Mark(Goal, 6, "Hierher")],
                Hint = "Klick auf den Panzer oder auf Bravo in der Liste links oben. Danach reicht ein Rechtsklick auf den Ring.",
                HintAfter = 30,
            },

            new Step("dismount", "Ausgestiegen wird hinten. Lass Bravo ausgewählt und drück {key:dismount} oder klick unten auf „Absitzen“.",
                new Goal("Alfa absitzen lassen", stage => stage[Alfa].Ride is null && stage[Alfa].Fit.All(man => man.Vehicle is null)))
            {
                Hint = "Es geht auch einfacher: Schick Alfa irgendwohin, dann steigt der Trupp von selbst aus und geht los.",
                HintAfter = 30,
            },

            new Step("cannon", "Charlie ist ein Kampfpanzer. Seine Kanone schießt durch Hauswände. Wähl Charlie aus, halt die rechte Maustaste auf dem Haus am Ring gedrückt "
                + "und drück auf der Befehlskarte {key:bombard}.",
                new Goal("Charlie das Haus beschießen lassen", stage => stage.HasOrdered(Charlie, Deed.Bombard)),
                new Goal("Warten, bis er schießt", stage => stage[Charlie].Members[0].Gear is { } gun ? gun.Left < gun.Values.Supply : true))
            {
                Marks = _ => [new Mark(HeavyLesson.Room, 5, "Gegner im Haus")],
                Hint = "Nach jedem Schuss lädt die Besatzung sieben Sekunden nach. Stehen eigene Leute neben dem Ziel, schießt sie nicht.",
                HintAfter = 40,
            },

            new Step("flanks", "Ohne Befehl schießt er auf Panzer, Maschinengewehre, Häuser mit Gegnern darin und auf Gruppen. Vorn ist seine Panzerung am dicksten. "
                + "Raketen von der Seite oder von hinten treffen ihn schwer. Fahr deshalb nie allein in ein Dorf, sondern schick Schützen mit."),

            new Step("repair", "In einer Operation kommen beide Panzer aus der Waffenkammer. Stell sie am Stützpunkt oder in einem deiner Orte ab, "
                + "dann werden sie gegen Nachschub repariert und bekommen neue Munition."),

            new Step("between", "Zwischen den beiden steht der Schützenpanzer. Er nimmt wie der Transportpanzer einen Trupp mit und schießt mit seiner Maschinenkanone auf Soldaten, Häuser und leichte Panzer. "
                + "Gegen die dicke Front eines Kampfpanzers richtet er nichts aus. Lass ihn deshalb hinter seinem Trupp stehen und ihm Feuerschutz geben."),
        ])
        {
            WhenWon = "Der Transportpanzer bringt deine Leute sicher nach vorn, der Kampfpanzer schießt ihnen den Weg frei. Gegen feindliche Panzer hast du außerdem die Panzerabwehr mit ihren Raketen.",
        };
}
