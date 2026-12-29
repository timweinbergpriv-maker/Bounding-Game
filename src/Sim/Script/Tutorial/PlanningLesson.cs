using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Holding the match, giving several orders at once, seeing the plans and saving.</summary>
internal static class PlanningLesson
{
    public static Scenario Create() => Lesson("planning", "Pause, Pläne und Speichern",
        "Das Gefecht anhalten und mehrere Trupps zugleich losschicken.",
        "Alles unter Kontrolle. Jetzt wird es ernst: Auf dem Hof wartet der erste Gegner.",
        DeployThree,

        new Step("hold", "Du musst nicht schnell klicken. Mit {key:pause} hältst du das Gefecht jederzeit an.",
            new Goal("Gefecht anhalten", stage => stage.View.IsHeld)),

        new Step("orders", "In der Pause kannst du alles in Ruhe befehlen. Deine Trupps merken es sich und legen alle gleichzeitig los, sobald es weitergeht.",
            new Goal("Alfa zum Waldrand schicken", stage => stage.HasSentTo(Alfa, PracticeGround.Wood)),
            new Goal("Bravo zur Hecke schicken", stage => stage.HasSentTo(Bravo, PracticeGround.Hedge)),
            new Goal("Charlie zur Mauer schicken", stage => stage.HasSentTo(Charlie, PracticeGround.Wall)))
        {
            Marks = _ =>
            [
                new Mark(PracticeGround.Wood, 5, "Waldrand"), new Mark(PracticeGround.Hedge, 5, "Hecke"), new Mark(PracticeGround.Wall, 5, "Mauer"),
            ],
        },

        new Step("plans", "Halt {key:show_plans} gedrückt, dann siehst du die Pläne aller deiner Trupps. Der Knopf über der kleinen Karte macht dasselbe.",
            new Goal("Pläne ansehen", stage => stage.View.ShowsPlans)) { PointsAt = ScreenPart.PlansButton },

        new Step("go_on", "Der Plan steht. Drück noch einmal {key:pause}, dann geht es los.",
            new Goal("Gefecht fortsetzen", stage => !stage.View.IsHeld),
            new Goal("Warten, bis Charlie an der Mauer ist", stage => stage.IsAt(Charlie, PracticeGround.Wall, 12))),

        new Step("save", "Mit Esc öffnest du das Menü. Dort kannst du speichern und später genau hier weitermachen, auch mitten im Tutorial. "
            + "Nach dem Laden ist das Gefecht erst einmal angehalten.",
            new Goal("Mit Esc das Menü öffnen und speichern", stage => stage.View.Saves > stage.ViewBefore.Saves)));
}
