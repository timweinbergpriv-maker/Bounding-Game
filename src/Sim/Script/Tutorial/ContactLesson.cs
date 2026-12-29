using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>The first enemy: finding him, keeping his head down, smoke and the assault.</summary>
internal static class ContactLesson
{
    private const string Defenders = "Hof";

    private static readonly Vector2 GunPlace = new(73, 66);
    private static readonly Vector2 SmokePlace = new(103, 80);

    public static Scenario Create() => Lesson("contact", "Der erste Gegner",
        "Niederhalten, Rauch legen und stürmen.",
        "Der Hof gehört dir. Einer hält den Gegner nieder, der andere greift an: So funktioniert fast jeder Angriff.",
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Rifle, PracticeGround.Hedge + new Vector2(-10, 0), East);
            stage.Add(Bravo, Player, SquadType.Rifle, PracticeGround.Hedge + new Vector2(-26, 4), East);
            stage.Add(Charlie, Player, SquadType.MachineGun, PracticeGround.Wall + new Vector2(-4, -6), East);
        },

        new Step("signs", "Vor dem Hof hat sich ein kleiner Trupp des Gegners eingerichtet. Du siehst nur, was deine Leute sehen: "
            + "Eine rote Raute steht für einen oder mehrere Gegner nah beieinander. Ist sie gestrichelt, werden sie dort nur vermutet. "
            + "Steht ein Ausrufezeichen über einem von deinen Männern, liegt er unter Feuer fest."),

        new Step("find", "Charlie hat ein Maschinengewehr. Bring den Trupp nach vorn, von dort hat er freie Sicht auf den Hof.",
            new Goal("Charlie in den Ring schicken", stage => stage.HasSentTo(Charlie, GunPlace)),
            new Goal("Warten, bis Charlie den Gegner sieht", stage => stage.SeesEnemy(Charlie)))
        {
            Begin = stage => AddDefender(stage, Defenders, SquadType.Engineer, PracticeGround.FarmWall),
            Marks = _ => [new Mark(GunPlace, 5, "Stellung für Charlie")],
        },

        new Step("reach", "Halt {key:show_reach} gedrückt und zeig mit der Maus auf den Hof. Die helle Linie umrandet, was Charlie von hier aus treffen kann. "
            + "An der Maus steht, wie weit es ist und ob das Schussfeld frei ist.",
            new Goal("Charlie auswählen und das Schussfeld ansehen", stage => stage.View.ShowsReach && stage.View.Selected.Contains(stage[Charlie].Id)))
        {
            PointsAt = ScreenPart.ReachButton,
        },

        new Step("suppress", "Wer beschossen wird, nimmt den Kopf runter und trifft kaum noch. Dafür ist „Niederhalten“ da: "
            + "Charlie schießt auf die Stelle, auch wenn dort gerade niemand zu sehen ist.",
            new Goal("Charlie den Gegner niederhalten lassen", stage => stage.HasOrdered(Charlie, Deed.Suppress)))
        {
            Marks = _ => [new Mark(PracticeGround.FarmWall, 6, "Gegner")],
            Hint = "Charlie auswählen, rechte Maustaste auf dem Gegner halten und „Niederhalten“ wählen.",
        },

        new Step("smoke", "Zwischen Alfa und dem Hof liegt offenes Feld. Leg Rauch davor, dann sieht der Gegner deine Leute nicht kommen.",
            new Goal("Alfa Rauch legen lassen", stage => stage.HasOrdered(Alfa, Deed.Smoke)))
        {
            Marks = _ => [new Mark(SmokePlace, 5, "Rauch")],
            Hint = "Meldet Alfa „zu weit“, schick den Trupp ein Stück näher heran. Rauchgranaten fliegen etwa 30 Meter.",
        },

        new Step("storm", "Jetzt der Angriff. Beim „Stürmen“ läuft immer eine Hälfte des Trupps, die andere gibt ihr Deckung. "
            + "Lass Charlie dabei weiter schießen.",
            new Goal("Alfa oder Bravo den Hof stürmen lassen", stage => stage.HasOrdered(Alfa, Deed.Storm) || stage.HasOrdered(Bravo, Deed.Storm)),
            new Goal("Den Gegner am Hof ausschalten", stage => stage.IsOut(Defenders)),
            new Goal("Die Mauer am Hof erreichen", stage => stage.IsAt(Alfa, PracticeGround.FarmWall, 12) || stage.IsAt(Bravo, PracticeGround.FarmWall, 12)))
        {
            Marks = _ => [new Mark(PracticeGround.FarmWall, 6, "Gegner")],
            Hint = "Bleibt der Angriff liegen, lass Charlie noch einmal niederhalten und schick den zweiten Trupp hinterher.",
            HintAfter = 60,
        });
}
