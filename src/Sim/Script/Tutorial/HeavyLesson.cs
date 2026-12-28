using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Heavy weapons: a rocket into a house, mortar bombs behind it, and what marksmen are good for.</summary>
internal static class HeavyLesson
{
    private const string InHouse = "Im Haus";
    private const string BehindHouse = "Dahinter";

    /// <summary>In the house across the meadow, right behind the wall that faces the start.</summary>
    internal static readonly Vector2 Room = new(94, 60);

    /// <summary>Behind the same house, where no rocket gets to.</summary>
    private static readonly Vector2 Hidden = new(112, 60);

    public static Scenario Create() => new("tutorial_heavy", "Schwere Waffen",
        "Mit Raketen, Mörser und Scharfschützen treffen, was Gewehre nicht erreichen.", CreateMap,
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.AntiTank, PracticeGround.Start + new Vector2(28, -6), East);
            stage.Add(Bravo, Player, SquadType.Mortar, PracticeGround.Start + new Vector2(-8, 12), East);
            stage.Add(Charlie, Player, SquadType.Marksman, PracticeGround.Start + new Vector2(20, -24), East);
            // What they would do by themselves the player is to order here.
            foreach (var squad in new[] { Alfa, Bravo, Charlie })
                stage.Order(squad, new Order(stage[squad].Centre, East, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
            Add(stage, InHouse, SquadType.MachineGun, Room);
            Add(stage, BehindHouse, SquadType.Engineer, Hidden);
        },
        [
            new Step("rocket", "Im Haus gegenüber sitzt ein Maschinengewehr. Alfa hat eine Panzerfaust, und deren Raketen gehen durch die Wand. "
                + "Wähl Alfa aus, halt die rechte Maustaste am Ring gedrückt und drück auf der Befehlskarte {key:bombard}.",
                new Goal("Alfa das Haus beschießen lassen", stage => stage.HasOrdered(Alfa, Deed.Bombard)),
                new Goal("Warten, bis die Rakete fliegt", stage => Used(stage, Alfa) >= 1))
            {
                Marks = _ => [new Mark(Room, 5, "Maschinengewehr")],
                Hint = "„Beschießen“ steht nur auf der Befehlskarte, wenn ein Trupp mit schwerer Waffe ausgewählt ist. Der Schütze muss die Stelle sehen können.",
                HintAfter = 40,
            },

            new Step("rockets_left", "Der Trupp hat nur vier Raketen. Ohne Befehl hebt er sie für Gegner in Häusern, Maschinengewehre und Lastwagen auf. "
                + "In die Nähe eigener Leute schießt er nie."),

            new Step("mortar", "Hinter dem Haus sitzen noch mehr Gegner. Dorthin kommt keine Rakete, aber Bravos Mörser schießt über alles hinweg. "
                + "Wähl Bravo aus und lass den Trupp die Stelle am Ring beschießen, wieder mit {key:bombard}.",
                new Goal("Bravo hinter das Haus schießen lassen", stage => stage.HasOrdered(Bravo, Deed.Bombard)),
                new Goal("Warten, bis alle Granaten unterwegs sind", stage => Used(stage, Bravo) >= Balance.Default.Mortar.BombsOrdered))
            {
                Marks = _ => [new Mark(Hidden, 8, "Gegner")],
                Hint = "Bravo baut den Mörser erst auf, das dauert ein paar Sekunden.",
                HintAfter = 40,
            },

            new Step("watch", "Die ersten Granaten streuen. Sieht einer deiner Trupps das Ziel, liegt jede weitere näher. Ohne Befehl schießt der Mörser auf Gegner, "
                + "die andere über Funk melden. Lass ihn weit hinten stehen: Auf kurze Entfernung kann er nicht schießen."),

            new Step("marksmen", "Charlie sind Scharfschützen, ein Schütze und ein Beobachter. Wenn sie sich nicht bewegen, sehen sie viel weiter als andere und melden dir, was sie finden. "
                + "Such ihnen einen Platz mit weiter Sicht und halt den Gegner von ihnen fern."),

            new Step("refill", "In einer Operation kommen Panzerabwehr und Mörser aus der Waffenkammer, Scharfschützen aus der Baracke. "
                + "Neue Raketen und Granaten gibt es gegen Nachschub am Stützpunkt und in deinen Orten."),
        ])
        {
            WhenWon = "Raketen gegen Häuser und Maschinengewehre, der Mörser gegen alles, was sich dahinter versteckt. Damit kommst du auch an Gegner, die sich eingegraben haben.",
        };

    /// <summary>The practice ground with a house across the meadow.</summary>
    internal static GameMap CreateMap()
    {
        var map = PracticeGround.Create();
        // A house stands on level ground.
        const int x = 92, z = 56, width = 10, depth = 8;
        var level = map.SurfaceAt(new Vector2(x + width / 2f, z + depth / 2f));
        for (var cz = z; cz <= z + depth; cz++)
            for (var cx = x; cx <= x + width; cx++)
                map.SetVertexHeight(cx, cz, level);
        // The door is at the back, where the other enemies sit.
        map.AddBuilding(Houses.Plan(x, z, width, depth, 6, 1, 0));
        return map;
    }

    private static void Add(Stage stage, string name, SquadType type, Vector2 place)
    {
        stage.Add(name, Enemy, type, place, West);
        stage.Order(name, new Order(place, West, Formation.Line, Freedom: Freedom.Tight, FireRule: FireRule.Hold));
    }

    /// <summary>How many rockets or bombs the squad has fired.</summary>
    private static int Used(Stage stage, string squad) =>
        stage[squad].Members.Select(man => man.Gear).OfType<Gear>().Sum(gear => gear.Values.Supply - gear.Left);
}
