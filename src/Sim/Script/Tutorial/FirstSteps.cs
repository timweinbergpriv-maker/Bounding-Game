using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>
/// The short way in: just enough of the camera, of moving squads and of an attack to lead a fight. The steps
/// are those of the full lessons, so that a text and its recording exist only once.
/// </summary>
internal static class FirstSteps
{
    public static Scenario Create()
    {
        var (camera, movement, card, contact) = (CameraLesson.Create(), MovementLesson.Create(), OrderCardLesson.Create(), ContactLesson.Create());
        return Lesson("first_steps", "Erste Schritte",
            "Kamera, Trupps bewegen und der erste Angriff.",
            contact.WhenWon,
            stage =>
            {
                stage.Add(Alfa, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(6, -12), East);
                stage.Add(Bravo, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(8, 10), East);
                stage.Add(Charlie, Player, SquadType.MachineGun, PracticeGround.Start + new Vector2(16, -26), East);
            },
            Take(camera, "pan") with { Goals = [new Goal("Über das Gelände fahren", CameraLesson.HasMoved)] },
            Take(camera, "zoom"),
            Take(movement, "select"),
            Take(movement, "move"),
            Take(movement, "target"),
            Take(card, "open") with { Marks = _ => [new Mark(PracticeGround.Hedge, 5, "Hecke")] },
            Take(contact, "signs"),
            Take(contact, "find"),
            // The card is new to whoever comes this way, so he is told at once how to get there.
            Take(contact, "suppress") with { HintAfter = 4 },
            Take(contact, "storm") with { HintAfter = 40 });
    }

    private static Step Take(Scenario lesson, string step) => lesson.Steps[lesson.IndexOf(step)];
}
