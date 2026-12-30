using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Houses and fieldworks: going into a house, hand grenades, clearing a held house and digging in.</summary>
internal static class PositionsLesson
{
    private const string Defenders = "Haus";

    private const int Width = 10;
    private const int Depth = 8;

    /// <summary>The north-west corner of the player's house.</summary>
    private static readonly Vector2 Own = new(54, 56);

    /// <summary>The same of the house across the meadow, in which an enemy sits later.</summary>
    private static readonly Vector2 Held = new(92, 56);

    private static readonly Vector2 GrenadePlace = Middle(Own) + new Vector2(22, 0);
    private static readonly Vector2 DigPlace = new(36, 98);

    /// <summary>Where the trench may begin, in front of the holes.</summary>
    private static readonly Vector2 TrenchFrom = new(9, 0);

    public static Scenario Create() => new("tutorial_positions", "Häuser und Stellungen",
        "Ein Haus besetzen und stürmen, Handgranaten werfen und Stellungen graben.", CreateMap,
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(0, -6), East);
            stage.Add(Bravo, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(-2, 24), East);
        },
        [
            new Step("house", "In ein Haus mit Tür können deine Trupps hinein. Schick Alfa mit einem Rechtsklick mitten ins Haus. "
                + "Der Trupp geht durch die Tür und besetzt die Fenster auf beiden Stockwerken.",
                new Goal("Alfa ins Haus schicken", stage => stage.HasSentTo(Alfa, Middle(Own), order => IsIn(Own, order.Target))),
                new Goal("Warten, bis der Trupp im Haus ist", stage => Inside(stage, Alfa, Own) >= 5))
            {
                Marks = _ => [new Mark(Middle(Own), 7, "Haus")],
                Hint = "Wähl Alfa aus und klick mit rechts ins Haus, nicht daneben. Wer neben ein Haus geschickt wird, bleibt draußen.",
            },

            new Step("inside", "Sind deine Leute drin, siehst du ohne Dach ins Haus. Eine Treppe führt ins Obergeschoss. Von oben sehen deine Leute über Mauern und Hecken hinweg, "
                + "werden aber auch leichter gesehen. Die Wände halten Kugeln ab. An den Fenstern legen die Soldaten "
                + "das Gewehr auf und ducken sich zwischen den Schüssen weg. Zuerst besetzen sie die Fenster in Blickrichtung. "
                + "Wohin der Trupp schaut, bestimmst du wie immer: rechts klicken, festhalten und ziehen."),

            new Step("grenade", "Jeder Soldat hat zwei Handgranaten. Sie fliegen etwa 25 Meter weit und treffen auch, wer hinter einer Mauer oder in einem Loch liegt. "
                + "Halt die rechte Maustaste am Ring gedrückt und drück auf der Befehlskarte {key:grenade}.",
                new Goal("Alfa eine Handgranate in den Ring werfen lassen", stage => stage.HasOrdered(Alfa, Deed.Grenade)))
            {
                Marks = _ => [new Mark(GrenadePlace, 4, "Handgranate")],
                Hint = "Ist ein Gegner nah genug, werfen deine Leute auch von selbst. Wer eine Handgranate kommen sieht, springt weg und wirft sich hin.",
            },

            new Step("clear", "Im Haus gegenüber sitzt jetzt ein Gegner. Lass Alfa stürmen: Befehlskarte am Haus öffnen und {key:storm} drücken. "
                + "Der Trupp wirft zuerst Handgranaten durch Tür und Fenster und geht dann Raum für Raum durch. Hat ein Haus zwei Stockwerke, kommt das obere danach dran.",
                new Goal("Alfa das Haus stürmen lassen", stage => stage.HasOrdered(Alfa, Deed.Storm)),
                new Goal("Den Gegner im Haus ausschalten", stage => stage.IsOut(Defenders)))
            {
                Begin = Garrison,
                Marks = _ => [new Mark(Middle(Held), 7, "Gegner")],
                Hint = "Ein Haus zu stürmen kostet oft Leute. Kommt Alfa nicht durch, schick Bravo hinterher.",
                HintAfter = 45,
            },

            new Step("dig", "Wo kein Haus steht, hilft der Spaten. Wähl Bravo aus, öffne die Befehlskarte am Ring und drück {key:dig_holes}. "
                + "Dann gräbt sich jeder Soldat ein Loch. Das dauert etwa eine Minute.",
                new Goal("Bravo im Ring eingraben lassen", stage => stage.Heard<FortifyCommand>().Any(command =>
                    command.Kind == WorkKind.Foxhole && command.SquadIds.Contains(stage[Bravo].Id))),
                new Goal("Warten, bis die Löcher fertig sind", stage => DugIn(stage, Bravo) >= 5
                    // The storm before may have cost so many men that there are never five holes.
                    || (stage.IsDoneBuilding(Bravo) && stage.Works(WorkKind.Foxhole, DigPlace, 15) > 0)))
            {
                Marks = _ => [new Mark(DigPlace, 6, "Eingraben")],
                Hint = "Nach der Taste zeigt dir das Spiel, wo die Löcher hinkommen. Klick dann mit links in den Ring.",
                HintAfter = 40,
            },

            new Step("works", "Mit {key:dig_trench} hebt der Trupp einen Graben aus. Darin sind deine Leute gedeckt, und Gräben nebeneinander wachsen zusammen. "
                + "Mit {key:stack_sandbags} stapelt er Sandsäcke. Das geht schneller und klappt auch auf der Straße. "
                + "Unter Beschuss gräbt niemand, also fang früh genug an. Der Gegner kennt deine Stellungen erst, wenn er sie gesehen hat."),

            new Step("draw", "Wo der Graben verläuft und wie lang er wird, bestimmst du selbst. Wähl Bravo aus, halt im Gelände die rechte Maustaste gedrückt und drück {key:dig_trench}. "
                + "Zieh dann mit gedrückter linker Maustaste eine Linie am Ring vorbei. Die Striche zeigen, wohin die Stellung schaut, {key:turn_building} dreht sie um. "
                + "Lässt du mit Umschalt los, setzt du eine Ecke und ziehst weiter.",
                new Goal("Bravo einen Graben entlang einer Linie ausheben lassen", stage => stage.Heard<FortifyCommand>().Any(command =>
                    command.Kind == WorkKind.Trench && command.SquadIds.Contains(stage[Bravo].Id) && WorkLayout.Length(command.Path) >= 4)),
                new Goal("Warten, bis der Graben fertig ist", stage => stage.Works(WorkKind.Trench, DigPlace, 60) >= 4 && stage.IsDoneBuilding(Bravo)))
            {
                Marks = _ => [new Mark(DigPlace + TrenchFrom, 4, "Graben")],
                Hint = "Klickst du nur, statt zu ziehen, baut der Trupp die übliche Länge. Ein Rechtsklick bricht das Ziehen ab.",
                HintAfter = 40,
            },

            new Step("help", "Was noch nicht gebaut ist, siehst du als Absperrband im Gelände und als gestrichelte Linie auf der Lagekarte. "
                + "Geht es dir zu langsam, wähl einen anderen Trupp aus und klick mit rechts auf die Baustelle: Er baut mit. "
                + "Der Plan bleibt auch stehen, wenn der Trupp weg muss, dann baut später jemand weiter. "
                + "Brauchst du ihn nicht mehr, halt die rechte Maustaste darauf gedrückt und wähl „Plan aufgeben“."),

            new Step("resume", "Baut niemand mehr an einer Stellung, wird das Absperrband rot-weiß und ein Schild sagt, was unfertig ist. "
                + "Ein Klick auf „Weiterbauen“ genügt: Die ausgewählten Trupps machen weiter, sonst der nächste freie. "
                + "Nach einem Beschuss brauchst du das nicht. Da nimmt der Trupp die Spaten von selbst wieder auf, solange du ihm nichts anderes befiehlst."),
        ])
    {
        WhenWon = "Jetzt kennst du Häuser, Handgranaten und Stellungen. Wer rechtzeitig gräbt oder ein Haus besetzt, hält auch gegen mehr Gegner durch.",
    };

    /// <summary>The practice ground with two houses that can be entered on the meadow between the wall and the farm.</summary>
    private static GameMap CreateMap()
    {
        var map = PracticeGround.Create();
        foreach (var corner in new[] { Own, Held })
        {
            // A house stands on level ground: the floor is as high as the land in its middle.
            var level = map.SurfaceAt(Middle(corner));
            int x = (int)corner.X, z = (int)corner.Y;
            for (var cz = z; cz <= z + Depth; cz++)
                for (var cx = x; cx <= x + Width; cx++)
                    map.SetVertexHeight(cx, cz, level);
            // Both doors look west, towards the start.
            // The own one has an upper floor, the enemy is easier to get at in one without.
            map.AddBuilding(Houses.Plan(x, z, Width, Depth, corner == Own ? 2 * Building.StoreyHeight : 5, -1, 0));
        }
        return map;
    }

    /// <summary>Puts the enemy into his house. He looks east, away from the player, so the squad gets up to the door.</summary>
    private static void Garrison(Stage stage)
    {
        AddDefender(stage, Defenders, SquadType.Engineer, Middle(Held), East);
        var number = 0;
        // Deployed in a line some would stand in front of the house. They begin in the room instead.
        foreach (var man in stage[Defenders].Members) stage.Place(man, Middle(Held) + new Vector2(number % 2 * 2 - 1, number++ / 2 * 2 - 1));
    }

    private static Vector2 Middle(Vector2 corner) => corner + new Vector2(Width / 2f, Depth / 2f);

    private static bool IsIn(Vector2 corner, Vector2 place) =>
        place.X >= corner.X && place.X < corner.X + Width && place.Y >= corner.Y && place.Y < corner.Y + Depth;

    /// <summary>How many men of the squad who can still fight are in this house.</summary>
    private static int Inside(Stage stage, string squad, Vector2 house) => stage[squad].Fit.Count(man => IsIn(house, man.Position));

    /// <summary>How many men of the squad who can still fight stand in a hole.</summary>
    private static int DugIn(Stage stage, string squad) =>
        stage[squad].Fit.Count(man => stage.Map.DugAt((int)MathF.Floor(man.Position.X), (int)MathF.Floor(man.Position.Y)) > 0);
}
