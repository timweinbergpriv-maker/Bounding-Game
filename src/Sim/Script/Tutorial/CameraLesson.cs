using System.Numerics;

namespace Bounding.Sim;

/// <summary>Moving, turning and zooming the camera, and what stands where on the screen.</summary>
internal static class CameraLesson
{
    private const string SawMap = "Karte gesehen";
    private const float Moved = 12;
    private const float Turned = 1.2f;
    private const float Zoomed = 1.4f;

    public static Scenario Create() => Tutorial.Lesson("camera", "Kamera und Überblick",
        "Dich auf dem Schlachtfeld umsehen.",
        "Du findest dich jetzt überall zurecht. Als Nächstes bewegst du deine ersten Trupps.",
        Tutorial.DeployThree,

        new Step("welcome", "Willkommen bei Bounding. Hier probierst du in kurzen Abschnitten alles aus, was du im Gefecht brauchst. "
            + "Was du tun sollst, steht immer hier rechts. Lass dir Zeit, noch schießt niemand."),

        new Step("pan", "Zuerst die Kamera. Mit {key:pan_forward}, {key:pan_left}, {key:pan_back} und {key:pan_right} fährst du über das Gelände. "
            + "Schneller geht es oft mit der Maus: Mausrad drücken, festhalten und ziehen.",
            new Goal("Mit den Tasten über das Gelände fahren", stage => !stage.View.IsDragging && HasMoved(stage)),
            new Goal("Mit gedrücktem Mausrad ziehen", stage => stage.View.IsDragging && HasMoved(stage))),

        new Step("turn", "Mit {key:turn_left} und {key:turn_right} drehst du die Kamera um eine Vierteldrehung. "
            + "Hältst du dabei Umschalt, dreht sie sich frei, solange du drückst.",
            new Goal("Kamera drehen", stage => MathF.Abs(stage.View.Yaw - stage.ViewBefore.Yaw) > Turned)),

        new Step("zoom", "Dreh am Mausrad, um näher heranzugehen oder weiter weg. Von Weitem hast du den Überblick, "
            + "von Nahem siehst du, was jeder einzelne Mann macht.",
            new Goal("Nah heranzoomen", stage => stage.View.Distance < 30),
            new Goal("Weit herauszoomen", stage => stage.View.Distance > 30 * Zoomed * 2)),

        new Step("minimap", "Unten links liegt eine kleine Karte. Sie zeigt deine Trupps in Blau und jeden Gegner, den sie entdeckt haben, in Rot. "
            + "Der helle Rahmen zeigt, wohin du gerade schaust.") { PointsAt = ScreenPart.MiniMap },

        new Step("farm", "Im Osten steht ein Bauernhof. Er ist hier das Ziel für alles Weitere. Schau ihn dir an.",
            new Goal("Zum Bauernhof fahren und heranzoomen", stage =>
                Vector2.Distance(stage.View.Focus, PracticeGround.Farm) < 24 && stage.View.Distance < 75))
        {
            Marks = _ => [new Mark(PracticeGround.Farm, 8, "Bauernhof")],
            Hint = "Der Hof ist im Gelände mit einem Ring markiert. Liegt er außerhalb des Bildes, zeigt ein Pfeil am Rand die Richtung.",
        },

        new Step("chart", "Mit {key:toggle_map} wechselst du auf die große Lagekarte. Dort hast du alle Trupps im Blick und kannst sie genauso auswählen und losschicken. "
            + "Der Knopf über der kleinen Karte macht dasselbe.",
            new Goal("Lagekarte öffnen", stage =>
            {
                if (stage.View.IsMap) stage.Note(SawMap, 1);
                return stage.View.IsMap;
            }),
            new Goal("Zurück zur 3D-Ansicht wechseln", stage => !stage.View.IsMap && stage.Note(SawMap) == 1)) { PointsAt = ScreenPart.ViewButton },

        new Step("squads", "Oben links stehen deine Trupps. Jeder hat einen Rufnamen. Das Zeichen davor zeigt seine Art, die Zahl dahinter, wie viele Leute noch einsatzfähig sind. "
            + "Hat ein Trupp Schwierigkeiten, liest du es dort zuerst.") { PointsAt = ScreenPart.SquadList });

    internal static bool HasMoved(Stage stage) => Vector2.Distance(stage.View.Focus, stage.ViewBefore.Focus) > Moved;
}
