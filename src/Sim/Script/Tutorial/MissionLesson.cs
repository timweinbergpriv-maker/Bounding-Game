using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Missions drawn on the ground: a line to hold, changing it, and an attack the squads carry out themselves.</summary>
internal static class MissionLesson
{
    private const string Defenders = "Hof";

    private static readonly Vector2 LineStart = new(60, 54);
    private static readonly Vector2 LineEnd = new(60, 90);

    public static Scenario Create() => Lesson("missions", "Aufträge",
        "Ziele ins Gelände zeichnen, um die sich deine Trupps selbst kümmern.",
        "Der Hof gehört dir, und du hast keinen Trupp einzeln geführt. Aufträge nehmen dir die Kleinarbeit ab. Eingreifen kannst du trotzdem jederzeit.",
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Rifle, PracticeGround.Wall + new Vector2(-8, -14), East);
            stage.Add(Bravo, Player, SquadType.Rifle, PracticeGround.Wall + new Vector2(-8, 16), East);
            stage.Add(Charlie, Player, SquadType.MachineGun, PracticeGround.Wall + new Vector2(-10, 0), East);
        },

        new Step("mission_line", "Du musst nicht jeden Trupp einzeln führen. Zeichne einen Auftrag ins Gelände, dann kümmern sich alle freien Trupps "
            + "in der Nähe von selbst darum. Drück {key:mission_line} und zieh mit gedrückter Maustaste eine Linie vom einen Ring zum anderen.",
            new Goal("Eine Linie zwischen den Ringen zeichnen", stage => stage.HasDrawn(MissionKind.HoldLine, LineStart, LineEnd)),
            new Goal("Warten, bis zwei Trupps an der Linie stehen", stage => stage.InPlace(MissionKind.HoldLine) >= 2))
        {
            Marks = _ => [new Mark(LineStart, 5, "Anfang"), new Mark(LineEnd, 5, "Ende")],
            PointsAt = ScreenPart.MissionButtons,
            Hint = "Die Knöpfe „Auftrag“ unten rechts tun dasselbe wie die Tasten. Wer gerade einen direkten Befehl von dir ausführt, bleibt dabei.",
        },

        new Step("mission_card", "Jeder Auftrag hat eine Raute. Klick sie an, dann kannst du ihn verschieben, neu zeichnen, wenden oder löschen. "
            + "Lösch die Linie jetzt, damit deine Trupps wieder frei sind.",
            new Goal("Die Linie löschen", stage => !stage.HasMission(MissionKind.HoldLine))),

        new Step("mission_attack", "Am Hof sitzt ein Gegner. Drück {key:mission_attack} und klick auf den Ring. Deine Trupps teilen sich selbst auf: "
            + "Wer ein Maschinengewehr hat, gibt Feuerschutz, die anderen gehen vor.",
            new Goal("Einen Angriff auf den Hof zeichnen", stage => stage.HasDrawn(MissionKind.Attack, PracticeGround.FarmWall, beside: 20)),
            new Goal("Den Gegner am Hof ausschalten", stage => stage.IsOut(Defenders)))
        {
            Begin = stage => AddDefender(stage, Defenders, SquadType.Engineer, PracticeGround.FarmWall),
            Marks = _ => [new Mark(PracticeGround.FarmWall, 8, "Gegner")],
            Hint = "Das dauert einen Moment, die Trupps suchen sich erst ihre Stellungen. Neben der Raute steht, was gerade geschieht.",
            HintAfter = 60,
        },

        new Step("mission_more", "Ein direkter Befehl geht immer vor: Der Trupp gehört dann wieder dir allein. Mit einem Rechtsklick auf die Raute "
            + "teilst du ausgewählte Trupps wieder zu. Mit {key:mission_area} sicherst du einen Bereich rundum, zum Beispiel den Hof. "
            + "Aufträge kannst du auch in der Pause und auf der Karte zeichnen."));
}
