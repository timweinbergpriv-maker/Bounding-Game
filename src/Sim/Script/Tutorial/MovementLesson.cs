using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Selecting squads and sending them somewhere with a click.</summary>
internal static class MovementLesson
{
    private const int GroupKey = 4;

    public static Scenario Create() => Lesson("movement", "Trupps auswählen und bewegen",
        "Auswählen, losschicken, Blickrichtung und Formation.",
        "Damit kannst du deine Trupps führen. Im nächsten Abschnitt gibst du genauere Befehle.",
        DeployThree,

        new Step("select", "Über jedem Trupp steht ein blaues Zeichen mit seinem Rufnamen. Klick mit der linken Maustaste auf das von Alfa oder auf einen seiner Männer. "
            + "Ein Klick auf Alfa oben links in der Liste geht genauso.",
            new Goal("Alfa auswählen", stage => stage.HasSelected(Alfa))) { PointsAt = ScreenPart.SquadList },

        new Step("select_key", "Jeder Trupp hat auch eine Taste. Sie steht in der Liste vor seinem Namen.",
            new Goal("Bravo mit {key:squad_2} auswählen", stage => stage.HasSelected(Bravo))),

        new Step("select_all", "Für mehrere Trupps ziehst du mit gedrückter linker Maustaste einen Rahmen um sie. "
            + "Oder du klickst sie nacheinander an und hältst dabei Umschalt.",
            new Goal("Alle drei Trupps auswählen", stage => stage.HasSelected(Alfa, Bravo, Charlie)))
        {
            Hint = "Zoom so weit heraus, dass du alle drei Trupps im Bild hast, und zieh dann den Rahmen.",
        },

        new Step("group", "Was du oft zusammen brauchst, legst du auf eine Zahlentaste: Strg halten und die Zahl drücken. Danach holt die Zahl allein die Gruppe zurück.",
            new Goal("Die drei Trupps mit Strg und {key:squad_4} speichern", HasGroup)),

        new Step("move", "Ein Rechtsklick ins Gelände schickt die ausgewählten Trupps dorthin. Eine gestrichelte Linie zeigt den Weg.",
            new Goal("Alfa zur Mauer schicken", stage => stage.HasSentTo(Alfa, PracticeGround.Wall)),
            new Goal("Warten, bis Alfa dort ist", stage => stage.IsAt(Alfa, PracticeGround.Wall, 9)))
        {
            Marks = _ => [new Mark(PracticeGround.Wall, 5, "Mauer")],
            Hint = "Wähle zuerst nur Alfa aus und klick dann rechts in den markierten Ring an der Mauer.",
        },

        new Step("target", "Was ein Rechtsklick bewirkt, hängt davon ab, worauf du zeigst. Neben der Maus steht es schon vor dem Klick. "
            + "Hinter einer Mauer geht der Trupp in Deckung, ein Haus besetzt er, eine Flagge nimmt er ein, einen Gegner greift er an, und zu einem Verwundeten schickt er Hilfe.",
            new Goal("Bravo hinter der Mauer in Deckung schicken", stage => stage.HasSentTo(Bravo, PracticeGround.SouthWall, order => order.Facing is not null)))
        {
            Marks = _ => [new Mark(PracticeGround.SouthWall, 5, "Mauer")],
            Hint = "Bravo auswählen und mit der Maus genau auf die Mauer im Ring zeigen. Steht dort „In Deckung gehen“, klick rechts.",
        },

        new Step("facing", "Du kannst auch bestimmen, wohin ein Trupp am Ziel schaut: rechts klicken, festhalten und in die Richtung ziehen. "
            + "Kleine Pfeile zeigen, wo sich jeder Mann hinstellt.",
            new Goal("Einen Trupp mit Blickrichtung losschicken", stage => stage.Heard<MoveCommand>().Any(command => command.Order.Facing is not null)))
        {
            Hint = "Zieh gleich nach dem Klick los. Wartest du kurz, geht stattdessen die Befehlskarte auf. Mit der linken Maustaste schließt du sie wieder.",
        },

        new Step("formation", "Mit {key:next_formation} wechselst du die Formation: Keil, Linie oder Reihe. Welche gerade gilt, steht unten in der Mitte. "
            + "Sie gilt ab dem nächsten Befehl.",
            new Goal("Formation wechseln", stage => stage.Heard<ConductCommand>().Any(command => command.Formation is not null)),
            new Goal("Einen Trupp in der neuen Formation losschicken", stage =>
                stage.Heard<ConductCommand>().Any(command => command.Formation is not null
                    && stage.Heard<MoveCommand>().Any(move => move.SquadIds.Intersect(command.SquadIds).Any())))) { PointsAt = ScreenPart.Men },

        new Step("fast", "Wenn es eilt, klick doppelt mit der rechten Maustaste. Dann rennt der Trupp. "
            + "Das macht müde, und aus vollem Lauf trifft kaum jemand.",
            new Goal("Bravo rennen lassen", stage => stage.HasSent(Bravo, order => order.Approach == Approach.Fast)))
        {
            Marks = _ => [new Mark(PracticeGround.Hedge, 5, "Hecke")],
        },

        new Step("queue", "Du kannst einem Trupp mehrere Befehle auf einmal geben. Halt dabei Umschalt gedrückt, dann hängt jeder neue Befehl sich hinten an, "
            + "statt den letzten zu ersetzen. Der Trupp führt sie der Reihe nach aus. Das geht mit jedem Rechtsklick und auch mit der Befehlskarte. "
            + "Ein Befehl ohne Umschalt streicht die ganze Reihe.",
            new Goal("Alfa mit Umschalt nacheinander an zwei Stellen schicken", stage => stage.Queued >= 2))
        {
            Marks = _ => [new Mark(PracticeGround.Wall, 5, "Zuerst"), new Mark(PracticeGround.Hedge, 5, "Danach")],
            Hint = "Alfa auswählen, Umschalt gedrückt halten und erst in den einen, dann in den anderen Ring rechts klicken.",
        },

        new Step("stop", "Mit {key:stop} bleiben die ausgewählten Trupps sofort stehen.",
            new Goal("Einen Trupp anhalten", stage => stage.Heard<StopCommand>().Any())));

    private static bool HasGroup(Stage stage) => stage.View.Groups.TryGetValue(GroupKey, out var squads)
        && new[] { Alfa, Bravo, Charlie }.All(name => squads.Contains(stage[name].Id));
}
