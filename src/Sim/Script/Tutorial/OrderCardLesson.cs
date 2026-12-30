using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>How a squad moves, when it fires and how much it decides itself, and the card at the target with its direct orders.</summary>
internal static class OrderCardLesson
{
    private static readonly Vector2 SmokePlace = PracticeGround.Wall + new Vector2(22, 0);

    public static Scenario Create() => Lesson("order_card", "Verhalten und Befehlskarte",
        "Festlegen, wie ein Trupp vorgeht, und direkte Befehle geben.",
        "Jetzt kennst du jeden Befehl. Als Nächstes planst du in Ruhe mit mehreren Trupps.",
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Rifle, PracticeGround.Start, East);
            stage.Add(Bravo, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(-2, 26), East);
        },

        new Step("approach", "Wie ein Trupp vorgeht, stellst du an ihm selbst ein. Drück {key:order_card} oder klick unten auf „Verhalten“. "
            + "Schleichende Trupps sind langsam, werden aber viel später entdeckt. Danach genügt ein Rechtsklick, und Alfa schleicht los.",
            new Goal("Alfa schleichend zur Mauer schicken", stage => stage.HasSentTo(Alfa, PracticeGround.Wall, order => order.Approach == Approach.Stealthy)))
        {
            Marks = _ => [new Mark(PracticeGround.Wall, 5, "Mauer")],
            PointsAt = ScreenPart.CardButton,
            Hint = "Alfa auswählen, unten auf „Verhalten“ klicken, bei „Vorgehen“ auf „Schleichend“ und dann rechts auf die Mauer.",
        },

        new Step("fire", "Unter „Schießen“ steht, wann deine Leute feuern dürfen. Wer unentdeckt bleiben soll, schießt besser nur zurück oder gar nicht.",
            new Goal("Bravo losschicken und „Schießen“ auf „Nur erwidern“ oder „Gar nicht“ stellen", stage =>
                stage.HasSent(Bravo, order => order.FireRule is FireRule.ReturnFire or FireRule.Hold))),

        new Step("freedom", "Mit „Eigenständigkeit“ bestimmst du, wie viel der Truppführer selbst entscheidet. "
            + "Bei „Normal“ sucht er gedeckte Wege, umgeht den Gegner und weicht aus, wenn es zu gefährlich wird. Bei „Gering“ tut er nur, was du sagst. "
            + "Womit neue Trupps anfangen, stellst du in den Einstellungen unter „Spiel“ ein."),

        new Step("keep", "Was du hier einstellst, behält der Trupp für alle weiteren Befehle, bis du es wieder änderst. "
            + "Bravo würde also auch später nicht von selbst schießen.",
            new Goal("Bei Bravo „Schießen“ wieder auf „Frei“ stellen", stage => stage[Bravo].Conduct.FireRule == FireRule.Free))
        {
            PointsAt = ScreenPart.CardButton,
            Hint = "Bravo auswählen, unten auf „Verhalten“ klicken und bei „Schießen“ auf „Frei“ klicken.",
        },

        new Step("open", "Ein Rechtsklick genügt für die meisten Wege. Willst du es genauer haben, halt die rechte Maustaste am Ziel kurz gedrückt. Dann öffnet sich die Befehlskarte.",
            new Goal("Alfa auswählen", stage => stage.HasSelected(Alfa)),
            new Goal("Befehlskarte öffnen", stage => stage.View.IsCardOpen))
        {
            Marks = _ => [new Mark(PracticeGround.Wall, 5, "Mauer")],
            Hint = "Halt die rechte Maustaste ruhig, ohne die Maus zu bewegen.",
        },

        new Step("deeds", "Auf der Karte steht, was der Trupp an genau dieser Stelle tun kann, etwa Niederhalten, Rauch legen, Stürmen oder eine Handgranate werfen. "
            + "Ist die Karte offen, gehen auch die Tasten davor. Rauchgranaten fliegen etwa 30 Meter weit.",
            new Goal("Alfa an die Mauer schicken", stage => stage.IsAt(Alfa, PracticeGround.Wall, 9)),
            new Goal("Alfa im Ring Rauch legen lassen", stage => stage.HasOrdered(Alfa, Deed.Smoke)))
        {
            Marks = _ => [new Mark(SmokePlace, 5, "Rauch")],
            Hint = "Schleicht Alfa noch, dauert es dir vielleicht zu lang: Schick den Trupp mit einem Rechts-Doppelklick an die Mauer.",
            HintAfter = 15,
        },

        new Step("smoke", "Gleich steigt dort Rauch auf. Er nimmt beiden Seiten die Sicht und verzieht sich nach etwa einer Minute. "
            + "Leg ihn zwischen dich und den Gegner, bevor deine Leute über offenes Gelände müssen.")
        {
            Marks = _ => [new Mark(SmokePlace, 5)],
            Hint = "Öffnest du die Karte an einem Gegner, stehen ganz oben drei Arten anzugreifen: Vorarbeiten mit {key:attack_bounds}, Überrennen mit {key:attack_storm} "
                + "und Feuerkampf mit {key:attack_fire}. Was sie bedeuten, steht im Nachschlagewerk unter „Angriffsarten“.",
            HintAfter = 5,
        });
}
