using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Obstacles: engineers pull wire, stop a carrier with mines on the road and clear what the enemy has laid.</summary>
internal static class ObstaclesLesson
{
    private const string Column = "Transportpanzer";

    /// <summary>On the meadow, beyond the gate in the wall.</summary>
    private static readonly Vector2 WirePlace = new(58, 60);

    /// <summary>Behind the wire, from where the gun covers it.</summary>
    private static readonly Vector2 NestPlace = new(40, 60);

    private static readonly Vector2 RoadPlace = new(72, 73.5f);

    /// <summary>The middle of the enemy's wire, with his mines right behind it.</summary>
    private static readonly Vector2 EnemyWire = new(66.5f, 46.5f);

    public static Scenario Create() => Lesson("obstacles", "Hindernisse",
        "Stacheldraht ziehen, eine MG-Stellung bauen, eine Straße verminen und feindliche Hindernisse räumen.",
        "Hindernisse halten den Gegner auf, aber nur für eine Weile. Stell deshalb immer einen Trupp so hin, dass er darauf schießen kann.",
        stage =>
        {
            stage.Add(Alfa, Player, SquadType.Engineer, PracticeGround.Start + new Vector2(10, -4), East);
            stage.Add(Bravo, Player, SquadType.MachineGun, PracticeGround.Start + new Vector2(14, 6), East);
        },
        new Step("wire", "Alfa sind Pioniere. Nur sie bauen Hindernisse. Wähl Alfa aus, halt die rechte Maustaste auf dem Ring gedrückt "
            + "und drück auf der Befehlskarte {key:pull_wire}.",
            new Goal("Alfa im Ring Stacheldraht ziehen lassen", stage => stage.HasBegun(Alfa, WorkKind.Wire)),
            new Goal("Warten, bis der Draht steht", stage => stage.Works(WorkKind.Wire, WirePlace, 20) >= 5 && stage.IsDoneBuilding(Alfa)))
        {
            Marks = _ => [new Mark(WirePlace, 6, "Stacheldraht")],
            Hint = "Nach der Taste klickst du noch mit links in den Ring. Die Zeile „Hindernisse“ steht nur auf der Karte, wenn Pioniere ausgewählt sind.",
            HintAfter = 40,
        },

        new Step("cover", "Wer durch den Draht will, kommt nur ganz langsam voran und steht dabei im Freien. Kugeln fliegen hindurch, dein "
            + "Maschinengewehr kann also darauf schießen. Panzer fahren einfach darüber. Gegen sie helfen Panzersperren mit {key:set_tank_traps}. "
            + "Daran kommt kein Fahrzeug vorbei, auch deine eigenen nicht."),

        new Step("draw", "Wo der Draht verläuft und wie lang er wird, bestimmst du selbst: Zieh nach {key:pull_wire} mit gedrückter linker Maustaste eine Linie. "
            + "Neben der Maus stehen Länge und Dauer, in einer Operation auch die Kosten. Lässt du mit Umschalt los, setzt du eine Ecke und ziehst weiter. "
            + "So geht das mit allem, was deine Trupps bauen, auch mit Netzen und Gräben. Bei der MG-Stellung legst du durch das Ziehen fest, wohin sie schaut."),

        new Step("nest", "Bravo liegt noch im Freien. Lass Alfa am Ring eine MG-Stellung bauen, mit {key:build_nest} auf der Befehlskarte. "
            + "Sie hat Sandsäcke und ein Dach gegen Splitter.",
            new Goal("Alfa im Ring eine MG-Stellung bauen lassen", stage => stage.HasBegun(Alfa, WorkKind.GunNest)),
            new Goal("Warten, bis sie fertig ist", stage => stage.Works(WorkKind.GunNest, NestPlace, 14) >= 2 && stage.IsDoneBuilding(Alfa)))
        {
            Marks = _ => [new Mark(NestPlace, 5, "MG-Stellung")],
            Hint = "Die Stellung steht auf der Karte in der Zeile „Stellung bauen“. Klick danach mit links in den Ring. Auch sie bauen nur Pioniere.",
            HintAfter = 40,
        },

        new Step("man_nest", "Jetzt gehört sie Bravo. Wähl Bravo aus und klick mit rechts auf die Stellung. Aus ihr schießt das Maschinengewehr genauer, "
            + "und viele Kugeln bleiben in den Sandsäcken stecken. Nur schwere Granaten bringen das Dach zum Einsturz.",
            new Goal("Bravo in die Stellung schicken", stage => stage.HasSentTo(Bravo, NestPlace)),
            new Goal("Warten, bis Bravo darin ist", stage => stage.InNest(Bravo) >= 2))
        {
            Marks = _ => [new Mark(NestPlace, 5, "MG-Stellung")],
            HintAfter = 30,
            Hint = "Neben der Maus steht „Stellung beziehen“, wenn du auf die Stellung zeigst.",
        },

        new Step("nets", "Gegen Drohnen spannen Pioniere mit {key:stretch_nets} Netze über eine Stellung oder einen Weg. Darin bleiben die meisten Angriffsdrohnen hängen. "
            + "Manche reißen dabei ein Loch hinein, dann braucht es ein neues Netz."),

        new Step("dugout", "Gegen Artillerie hilft nur ein Dach über dem Kopf. Mit {key:build_dugout} bauen Pioniere einen Unterstand, am besten als Stück eines Grabens. "
            + "Schlagen Granaten in der Nähe ein, laufen deine Trupps von selbst hinein und kommen danach zurück an ihre Plätze. "
            + "Darunter sehen sie nichts, deshalb bleibt ein Mann im Graben und hält Ausschau."),

        new Step("position", "Am schnellsten geht es mit {key:entrench}: Dann heben Pioniere einen Graben aus und bauen den Unterstand gleich dahinter. "
            + "Klickst du dafür auf einen Vorposten, entsteht die Stellung vor ihm."),

        new Step("tank_mines", "Auf der Straße kommt gleich ein feindlicher Transportpanzer. Öffne die Befehlskarte am Ring und drück {key:lay_tank_mines}. "
            + "Dann legt Alfa Panzerminen quer über die Straße.",
            new Goal("Alfa im Ring Panzerminen legen lassen", stage => stage.HasBegun(Alfa, WorkKind.TankMine)),
            new Goal("Warten, bis die Minen liegen", stage => stage.Works(WorkKind.TankMine, RoadPlace, 20) >= 4 && stage.IsDoneBuilding(Alfa)))
        {
            Marks = _ => [new Mark(RoadPlace, 6, "Panzerminen")],
            Hint = "Panzerminen gehen nur unter Fahrzeugen hoch. Soldaten können darüberlaufen.",
            HintAfter = 40,
        },

        new Step("column", "Da kommt er. Er weiß nichts von den Minen. Bleib von der Straße weg und schau zu.",
            new Goal("Warten, bis der Transportpanzer auf eine Mine fährt", stage => stage.Works(WorkKind.TankMine, RoadPlace, 20) < stage.Note("mines")))
        {
            Begin = stage =>
            {
                stage.Note("mines", stage.Works(WorkKind.TankMine, RoadPlace, 20));
                stage.Order(Alfa, new Order(PracticeGround.Start + new Vector2(20, -10), East));
                stage.Add(Column, Enemy, SquadType.Carrier, new Vector2(150, 73.5f), West);
                stage.Order(Column, new Order(new Vector2(20, 73.5f), West, FireRule: FireRule.Hold));
            },
            Marks = _ => [new Mark(RoadPlace, 6, "Panzerminen")],
        },

        new Step("mines", "Das saß. Eine Panzermine zerstört einen Transportpanzer oder beschädigt ihn so schwer, dass er umkehrt. Gegen Soldaten gibt es eigene Minen mit {key:lay_mines}. Deine Leute wissen, wo sie liegen, und gehen darum herum. "
            + "Der Gegner merkt es erst, wenn eine hochgeht oder seine Pioniere sie finden. In einer Operation kostet jedes Hindernis Nachschub.")
        {
            // Whoever is left of them leaves the engineers alone.
            Begin = stage => stage.Order(Column, new Order(new Vector2(172, 73.5f), West, Approach: Approach.Fast, Freedom: Freedom.Tight, FireRule: FireRule.Hold)),
        },

        new Step("clear_way", "Auch der Gegner sperrt Wege. Dort liegt sein Draht, und dahinter hat er Minen versteckt. "
            + "Pioniere finden sie, wenn sie nah genug sind. Wähl Alfa aus und klick mit rechts auf den Draht.",
            new Goal("Alfa den Draht räumen lassen", stage => stage.HasOrdered(Alfa, Deed.Clear)),
            new Goal("Warten, bis der Weg frei ist", stage => stage.Works(WorkKind.Wire, EnemyWire, 8) == 0))
        {
            Begin = stage =>
            {
                for (var z = -4; z <= 4; z++) stage.Raise(Enemy, WorkKind.Wire, EnemyWire + new Vector2(0, z));
                for (var z = -3; z <= 3; z += 2) stage.Raise(Enemy, WorkKind.Mine, EnemyWire + new Vector2(3, z));
            },
            Marks = _ => [new Mark(EnemyWire, 6, "Feindlicher Draht")],
            Hint = "Neben der Maus steht „Räumen“, wenn du auf den Draht zeigst und Alfa ausgewählt ist. Gefundene Minen bekommen ein rotes Fähnchen.",
            HintAfter = 30,
        });
}
