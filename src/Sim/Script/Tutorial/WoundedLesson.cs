using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>The radio, wounded men, and getting out when it goes wrong.</summary>
internal static class WoundedLesson
{
    private const string Attackers = "Angreifer";

    private static readonly Vector2 WoundedPlace = new(88, 62);

    public static Scenario Create() => Lesson("wounded", "Funk, Verwundete und Rückzug",
        "Meldungen verstehen, Männer retten und rechtzeitig ausweichen.",
        "Du kannst deine Leute retten und weißt, wann es genug ist.",
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Rifle, PracticeGround.Hedge + new Vector2(-4, 4), East);
            stage.Add(Bravo, Player, SquadType.Medic, PracticeGround.Start + new Vector2(6, 0), East);
        },

        new Step("radio", "Deine Truppführer melden sich über Funk. Unten links kannst du mitlesen: Zeit, Rufname und Meldung. "
            + "Ein Klick auf eine Zeile wählt den Trupp aus. Lautstärke und Stummschalten findest du in den Einstellungen unter „Ton“. "
            + "Die Trupps sprechen auch miteinander: Einer bittet um Feuerschutz oder Sanitäter, ein anderer sagt zu oder nennt den Grund, warum es nicht geht.")
        {
            PointsAt = ScreenPart.Radio,
            Begin = stage => stage.Report(Alfa, "Stellung erreicht. Kein Feind in Sicht."),
        },

        new Step("wounded", "Ein Mann von Alfa ist vor der Hecke liegen geblieben. Das Kreuz über ihm heißt: schwer verwundet. Ohne Hilfe verblutet er in wenigen Minuten. "
            + "Bravo sind Sanitäter, die helfen am schnellsten. Sind sie nah genug, kümmern sie sich von selbst um ihn.",
            new Goal("Bravo zu dem Verwundeten schicken", stage => stage.HasSent(Bravo) || stage.HasOrdered(Bravo, Deed.Recover)),
            new Goal("Den Mann versorgen", stage => !stage.Bleeding.Any()))
        {
            Begin = stage =>
            {
                var man = stage[Alfa].Members[^1];
                stage.Place(man, WoundedPlace);
                stage.Wound(man, Wound.Critical);
                stage.Report(Alfa, "Ein Mann verwundet.");
            },
            Marks = stage => [new Mark(stage[Alfa].Members[^1].Position, 3, "Verwundeter")],
            Next = stage => stage[Alfa].Members[^1].Condition.IsAlive ? "saved" : "bled",
        },

        new Step("saved", "Er wird es schaffen. Mit {key:recover} oder dem Knopf „Bergen“ unten schickst du sofort jemanden zu einem Verwundeten, "
            + "auch wenn der Trupp unter Feuer lieber noch warten würde. Das kann jeder Trupp, nicht nur die Sanitäter.")
        {
            Next = _ => "stages",
        },

        new Step("bled", "Diesmal kam die Hilfe zu spät, er ist verblutet. Schwerverwundete haben nur wenige Minuten. Halte deine Sanitäter deshalb nah hinter den anderen Trupps. "
            + "Mit {key:recover} oder dem Knopf „Bergen“ unten schickst du sofort jemanden los, auch unter Feuer."),

        new Step("stages", "Was ein Verwundeter braucht, hängt davon ab, wie schlimm es ist. Leichte Wunden verbinden die Männer sich selbst oder gegenseitig. "
            + "Bei schweren Wunden können Kameraden nur die Blutung stillen, dann wird das Kreuz gelb. Ein Sanitäter behandelt den Mann an Ort und Stelle, danach kämpft er wieder. "
            + "Wer bewusstlos ist, muss ins Sanitätszelt, das in der Operation deine Pioniere bauen. Dort gibt es Tragen. "
            + "Zwei Mann bringen ihn damit viel schneller hin, als wenn ihn einer allein zieht. Sanitäter machen das von selbst, andere Trupps nach einem Rechtsklick auf ihn."),

        new Step("retreat", "Achtung, vom Hof her kommt ein starker Gegner. Alfa ist allein und kann das nicht gewinnen. "
            + "Beim „Zurückziehen“ deckt eine Hälfte die andere, und der Trupp wirft Rauch, wenn er kann.",
            new Goal("Alfa zurückziehen", stage => stage.HasOrdered(Alfa, Deed.BreakAway)))
        {
            Begin = stage =>
            {
                stage.Add(Attackers, Enemy, SquadType.Rifle, PracticeGround.Farm + new Vector2(-6, 6), West);
                stage.Add(Attackers + " 2", Enemy, SquadType.Rifle, PracticeGround.Farm + new Vector2(-6, -8), West);
                stage.Order(Attackers, new Order(PracticeGround.Hedge + new Vector2(24, -8), West, Formation.Line));
                stage.Order(Attackers + " 2", new Order(PracticeGround.Hedge + new Vector2(24, -26), West, Formation.Line));
            },
            Hint = "Alfa auswählen, rechte Maustaste irgendwo im Gelände halten und „Zurückziehen“ wählen.",
            HintAfter = 12,
        },

        new Step("morale", "Gut so. Unter Beschuss und nach Verlusten sinkt der Mut. Wird es zu viel, geraten Männer in Panik und fliehen, das zeigen zwei Ausrufezeichen. "
            + "Mit etwas Ruhe außer Sicht fangen sie sich wieder. Rechtzeitig ausweichen ist also keine Niederlage."));
}
