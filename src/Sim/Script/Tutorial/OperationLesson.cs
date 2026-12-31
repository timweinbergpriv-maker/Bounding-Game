using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>What an operation adds to the fighting: buildings, new squads, places to take, supply by road and how to win.</summary>
internal static class OperationLesson
{
    private const string Raiders = "Straße";

    private static readonly Vector2 Road = new(62, 68);

    public static Scenario Create() => new("tutorial_operation", "Operation",
        "Aufbauen, Trupps anfordern, Orte einnehmen und den Nachschub sichern.",
        PracticeGround.CreateWithRoadside, stage => stage.BeginOperation(Alfa, Bravo),
        [
            new Step("op_base", "In einer Operation fängst du klein an: mit deinem Hauptstützpunkt, einem Trupp Schützen und einem Trupp Pioniere. "
                + "Oben rechts steht, was du hast. Mit Nachschub bezahlst du Gebäude und neue Trupps. "
                + "Unter „Soldaten“ siehst du, wie viele du hast und wie viele du höchstens haben kannst.")
            {
                Marks = stage => [new Mark(stage.Base, 8, "Stützpunkt")],
                PointsAt = ScreenPart.Operation,
            },

            new Step("op_build", "Neue Schützen kommen aus einer Baracke, und die bauen deine Pioniere. Drück {key:build}, nimm „Baracke“ "
                + "und klick auf einen freien Platz neben dem Stützpunkt. Die Pioniere gehen dann von selbst hin.",
                new Goal("Einen Platz für die Baracke wählen", stage => stage.HasBegun(StructureKind.Barracks)))
            {
                PointsAt = ScreenPart.Operation,
                Hint = "Mit {key:turn_building} drehst du das Gebäude. Auf Straßen, zwischen Bäumen und am Hang ist kein Platz.",
            },

            new Step("op_take", "Während die Pioniere bauen, holst du dir den Hof an der Straße. Schick deine Schützen in den Ring. "
                + "Wer allein dort steht, nimmt den Ort nach kurzer Zeit ein. Jeder Ort bringt dir Nachschub und Platz für mehr Soldaten.",
                new Goal("Den Hof einnehmen", stage => stage.Holds(PracticeGround.Roadside)))
            {
                Marks = _ => [new Mark(PracticeGround.Roadside, Balance.Default.Operation.SiteRadius[SiteKind.Farm], "Hof")],
                HintAfter = 60,
                Hint = "Je mehr Soldaten im Ring stehen, desto schneller geht es.",
            },

            new Step("op_recruit", "Gebaut wird nur, solange Pioniere an der Baustelle stehen und niemand auf sie schießt. "
                + "Sobald die Baracke fertig ist, drück {key:recruit} und fordere Schützen an.",
                new Goal("Warten, bis die Baracke steht", stage => stage.HasBuilt(StructureKind.Barracks)),
                new Goal("Einen neuen Trupp Schützen bekommen", stage => stage.Squads.Count(squad => squad.Type == SquadType.Rifle) > 1))
            {
                PointsAt = ScreenPart.Operation,
                HintAfter = 45,
                Hint = "Hast du die Pioniere weggeschickt? Ein Rechtsklick auf die Baustelle bringt sie wieder an die Arbeit. Mehrere Gebäude bauen sie von selbst nacheinander.",
            },

            new Step("op_trucks", "Der Nachschub kommt mit Lastwagen, vom Kartenrand und von jedem Ort, den du hältst. "
                + "Er zählt erst, wenn sie am Stützpunkt ankommen. Steht der Gegner an der Straße, kommen sie nicht durch, "
                + "und er kann ihre Ladung erbeuten. Umgekehrt kannst du das auch."),

            new Step("op_road", "Genau das passiert jetzt: Ein gegnerischer Trupp will die Straße zwischen Hof und Stützpunkt sperren. "
                + "Schalte ihn aus, damit die Lastwagen weiter fahren können.",
                new Goal("Den Gegner an der Straße ausschalten", stage => stage.IsOut(Raiders)))
            {
                Begin = stage =>
                {
                    // Out of the wood, so that nobody sees them appear.
                    stage.Add(Raiders, Enemy, SquadType.Rifle, new Vector2(70, 26), MathF.PI / 2);
                    stage.Order(Raiders, new Order(Road, MathF.PI / 2, Formation.Line, Freedom: Freedom.Tight));
                },
                Marks = _ => [new Mark(Road, 8, "Straße")],
                HintAfter = 60,
                Hint = "Greif von zwei Seiten an: mit den Schützen am Hof und mit den neuen aus der Baracke.",
            },

            new Step("op_aid", "Je länger es dauert, desto mehr Verwundete hast du. Lass deine Pioniere deshalb ein Sanitätszelt bauen. "
                + "Dort forderst du Sanitäter an, und dort werden Bewusstlose behandelt und kommen wieder zu ihrem Trupp. "
                + "Das Zelt stellt auch Tragen bereit, mit denen zwei Mann einen Verwundeten schnell herbringen."),

            new Step("op_outpost", "Weit vorn hilft dir ein Vorposten. Deine Pioniere bauen ihn an einer Straße, ein gutes Stück vor dem Stützpunkt. "
                + "Lastwagen füllen ihn auf, und Trupps in der Nähe bekommen dort neue Munition, ohne den langen Weg zurück. "
                + "Pass auf ihn auf: Steht der Gegner allein davor, gehört er ihm, mit allem, was darin liegt.")
            {
                PointsAt = ScreenPart.Operation,
            },

            new Step("op_bridge", "Über Flüsse führen nur Brücken, und Pioniere können sie sprengen. Halt dafür die rechte Maustaste auf einer Brücke gedrückt und nimm „Sprengen“. "
                + "Die Lastwagen beider Seiten müssen dann einen anderen Weg fahren. "
                + "Mit einem Rechtsklick auf die Trümmer legen deine Pioniere eine Behelfsbrücke, wenn du den Weg selbst wieder brauchst."),

            new Step("op_artillery", "Weit hinter der Front steht Artillerie, die du mit {key:artillery} rufst. Wähl Sprenggranaten oder Rauch und klick auf das Ziel. "
                + "Es dauert, bis die ersten Granaten einschlagen, und sie treffen nur genau, wenn einer deiner Trupps oder eine Drohne das Ziel sieht. "
                + "Halte deine eigenen Leute weit weg. Hörst du selbst Granaten kommen, bring deine Trupps in ein Haus oder in einen Graben.")
            {
                PointsAt = ScreenPart.Operation,
            },

            new Step("op_replace", "Hat ein Trupp Leute verloren, stell ihn an deinen Stützpunkt oder an einen Vorposten. "
                + "Der nächste Lastwagen vom Kartenrand bringt ein paar Ersatzleute mit. Sie kosten Nachschub, Scharfschützen zum Beispiel mehr als einfache Schützen. "
                + "Die Neuen sind unerfahren, und mehr Soldaten, als du höchstens haben kannst, kommen nicht.")
            {
                PointsAt = ScreenPart.Operation,
            },

            new Step("op_win", "Du gewinnst, wenn deine Leute lange genug allein am Hauptstützpunkt des Gegners stehen. Für dich gilt dasselbe. "
                + "Vor jeder Operation kannst du einstellen, wie lange das dauert und was sie sonst noch entscheidet.")
            {
                PointsAt = ScreenPart.Operation,
            },

            new Step("op_defence", "Unter „Neues Spiel“ findest du auch die Verteidigung. Dort hältst du eine Stellung gegen Angriffe in Wellen, jede stärker als die vorige. "
                + "Oben in der Mitte steht, wann die nächste kommt, und auf der Karte zeigt ein Pfeil, von wo du sie erwarten musst. "
                + "Nutz die Zeit dazwischen zum Eingraben, für Minen und Draht und für neue Trupps. Bist du früher fertig, rufst du die Welle mit {key:call_wave}."),
        ])
        {
            WhenWon = "Bauen, Trupps anfordern, Orte einnehmen, Straßen frei halten: Damit kannst du eine Operation führen.",
        };
}
