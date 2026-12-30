using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Where a key works. The same key may do two things only in two different places.</summary>
public enum KeyPlace
{
    Battle,

    /// <summary>The card at the target. While it is open its keys come first.</summary>
    Card,
}

/// <summary>Something the player does with one key. Shift, Ctrl and Alt vary what it does and are never a key of their own.</summary>
/// <param name="id">The name in the settings file. It must stay the same for good.</param>
/// <param name="help">A sentence for the player: what happens when the key is pressed.</param>
public sealed class Shortcut(string id, string label, string help, Key standard, KeyPlace place = KeyPlace.Battle)
{
    public string Id => id;
    public string Label => label;
    public string Help => help;
    public Key Standard { get; } = standard;
    public KeyPlace Place => place;

    /// <summary>The place of the key on the keyboard. <see cref="Controls"/> sees to it that there always is one.</summary>
    public Key Key { get; set; } = standard;

    /// <summary>What is printed on the key, on the keyboard of this player.</summary>
    public string KeyName => Controls.NameOf(Key);

    /// <summary>True for the moment the key goes down. Never while the keys are meant for something else (see <see cref="Controls.AreTaken"/>).</summary>
    public bool IsPressed(InputEvent input) => Key != Key.None && !Controls.AreTaken
        && input is InputEventKey { Pressed: true, Echo: false, AltPressed: false } key && key.PhysicalKeycode == Key;

    /// <summary>True as long as the key is down, for what lasts while it is held.</summary>
    public bool IsHeld => Key != Key.None && !Controls.AreTaken && Input.IsPhysicalKeyPressed(Key);
}

/// <summary>
/// Every key of the game. A new one needs an entry here and a place in one of the groups: then the
/// settings show it, the player can change it and buttons can name it (see <see cref="Hints"/>).
/// </summary>
public static class Controls
{
    private const string Section = "keys";

    /// <summary>True while the player writes a line to the others in the middle of a match: then keys are letters.</summary>
    public static bool IsTyping { get; set; }

    /// <summary>True while a menu lies over a match that goes on behind it, as it does with others in it.</summary>
    public static bool IsInMenu { get; set; }

    /// <summary>
    /// True while the keys are meant for something else than the match. No key of the game works then,
    /// and what reads keys by itself has to ask here first.
    /// </summary>
    public static bool AreTaken => IsTyping || IsInMenu;

    public static readonly Shortcut Pause = new("pause", "Pause", "Hält das Gefecht an oder setzt es fort. In der Pause kannst du in Ruhe Befehle geben.", Key.Space);
    public static readonly Shortcut Stop = new("stop", "Trupps anhalten", "Die ausgewählten Trupps brechen ihren Befehl ab und bleiben stehen.", Key.X);
    public static readonly Shortcut NextFormation = new("next_formation", "Formation wechseln", "Wechselt für die ausgewählten Trupps zwischen Keil, Linie und Reihe. Gilt ab dem nächsten Befehl.", Key.F);
    public static readonly Shortcut OpenCard = new("order_card", "Verhalten einstellen",
        "Klappt auf der Trupptafel auf, wie die ausgewählten Trupps vorgehen, wann sie schießen und wie sie sich aufstellen. Sie behalten es für alle weiteren Befehle.", Key.Tab);
    public static readonly Shortcut ShowPlans = new("show_plans", "Pläne zeigen", "Zeigt, solange du drückst, wohin deine Trupps gehen und was sie vorhaben.", Key.V);

    public static readonly Shortcut ShowReach = new("show_reach", "Schussfeld zeigen",
        "Zeigt, solange du drückst, wie weit die ausgewählten Trupps schießen können und was sie von dort aus treffen. Mit Umschalt siehst du dasselbe für die Stelle unter der Maus.", Key.J);

    public static readonly Shortcut ToggleMap = new("toggle_map", "Lagekarte", "Wechselt zwischen der 3D-Ansicht und der Lagekarte. Auf der Karte kannst du genauso auswählen und befehlen.", Key.M);

    public static readonly Shortcut MissionLine = new("mission_line", "Auftrag: Linie halten",
        "Zeichne eine Linie auf das Gelände. Die freien Trupps in der Nähe verteilen sich von selbst an ihr entlang und halten sie.", Key.L);
    public static readonly Shortcut MissionArea = new("mission_area", "Auftrag: Bereich sichern",
        "Klicke auf die Mitte eines Bereichs. Die freien Trupps in der Nähe gehen hinein und sichern ihn nach allen Seiten.", Key.B);
    public static readonly Shortcut MissionAttack = new("mission_attack", "Auftrag: Ziel angreifen",
        "Klicke auf ein Ziel. Die freien Trupps in der Nähe greifen es an: ein Teil gibt Feuerschutz, die anderen gehen vor.", Key.G);

    public static readonly Shortcut QuickSave = new("quick_save", "Schnell speichern",
        "Speichert das Spiel sofort, ohne Menü. Der vorige Schnellspeicher wird dabei ersetzt. Nur im Einzelspiel.", Key.F5);
    public static readonly Shortcut QuickLoad = new("quick_load", "Schnell laden", "Geht zurück zum letzten Schnellspeicher. Nur im Einzelspiel.", Key.F9);

    public static readonly Shortcut Recruit = new("recruit", "Trupps anfordern",
        "Klappt die Liste der Trupps auf oder zu, die du anfordern kannst. Nach der Auswahl geht sie wieder zu. Mit Umschalt bleibt sie offen.", Key.T);
    public static readonly Shortcut Build = new("build", "Gebäude bauen",
        "Klappt die Liste der Gebäude auf oder zu. Danach suchst du den Platz auf dem Gelände aus.", Key.C);
    public static readonly Shortcut TurnBuilding = new("turn_building", "Gebäude drehen", "Dreht das Gebäude, für das du gerade einen Platz suchst, um eine Vierteldrehung. Ziehst du gerade eine Stellung, schaut sie danach zur anderen Seite. Im eigenen Gefecht dreht die Taste den angeklickten Trupp oder die angeklickte Stellung.", Key.R);

    public static readonly Shortcut Artillery = new("artillery", "Artillerie anfordern",
        "Klappt die Liste der Artillerie auf oder zu. Danach klickst du auf das Ziel.", Key.H);
    public static readonly Shortcut CallWave = new("call_wave", "Welle rufen",
        "Lässt in der Verteidigung die nächste Welle sofort kommen, wenn du fertig bist und nicht warten willst.", Key.U);

    public static readonly Shortcut HandOver = new("hand_over", "Trupps übergeben",
        "Gibt die ausgewählten Trupps an deinen Mitspieler ab, wenn ihr zusammen gegen den Computer spielt. Von da an führt er sie.", Key.O);

    public static readonly Shortcut Chat = new("chat", "Nachricht schreiben",
        "Öffnet im Mehrspieler die Zeile, in der du deinen Mitspielern schreibst. Eingabe schickt die Nachricht ab, Esc bricht ab.", Key.Enter);
    public static readonly Shortcut PointOut = new("point_out", "Stelle zeigen",
        "Zeigt deinem Mitspieler auf deiner Seite die Stelle unter der Maus. Bei ihm leuchtet sie im Gelände und auf der Karte kurz auf.", Key.P);

    public static readonly Shortcut WatchBoth = new("watch_both", "Beide Seiten zeigen",
        "Wechselt im eigenen Gefecht und in einer Wiederholung zwischen allen Soldaten beider Seiten und dem, was deine Trupps sehen.", Key.K);
    public static readonly Shortcut Slower = new("slower", "Langsamer", "Lässt das Gefecht im eigenen Gefecht und in einer Wiederholung langsamer laufen.", Key.Comma);
    public static readonly Shortcut Faster = new("faster", "Schneller", "Lässt das Gefecht im eigenen Gefecht und in einer Wiederholung schneller laufen, bis zu viermal so schnell.", Key.Period);
    public static readonly Shortcut RemoveSquad = new("remove_squad", "Trupp oder Stellung wegnehmen", "Nimmt den angeklickten Trupp, die Stellung oder das Hindernis vom Feld, solange du noch aufstellst.", Key.Delete);
    public static readonly Shortcut UndoSetup = new("undo_setup", "Aufstellen zurücknehmen", "Nimmt die letzte Änderung an der Aufstellung zurück.", Key.Backspace);

    public static readonly Shortcut AttackInBounds = Deed("attack_bounds", "Vorarbeiten", "Die Trupps greifen den Gegner an dieser Stelle an und folgen ihm. Wie, entscheiden die Truppführer: sprungweise mit Feuerschutz, um die Seite herum oder noch gar nicht. So greifen sie auch nach einem Rechtsklick auf den Gegner an.", Key.Key4);
    public static readonly Shortcut AttackByStorm = Deed("attack_storm", "Überrennen", "Die Schützen rennen ohne Halt auf den Gegner an dieser Stelle zu, die Maschinengewehre decken sie. Anders als bei „Stürmen“ arbeitet sich dabei niemand in Sprüngen vor. Über freies Feld ist das am schnellsten vorbei, gegen Mauern und Häuser kostet es viele Leute.", Key.Key5);
    public static readonly Shortcut AttackByFire = Deed("attack_fire", "Feuerkampf", "Die Trupps gehen dorthin, wo sie den Gegner an dieser Stelle sehen und Deckung haben, und beschießen ihn von dort. Näher heran geht niemand. Das kostet kaum Leute, aber viel Munition, und hinter Mauern hält der Gegner lange aus.", Key.F);

    public static readonly Shortcut Suppress = Deed("suppress", "Niederhalten", "Der Trupp schießt auf diese Stelle, damit der Gegner dort den Kopf unten behält.", Key.Key1);
    public static readonly Shortcut Smoke = Deed("smoke", "Rauch", "Der Trupp wirft Rauchgranaten auf diese Stelle und nimmt dem Gegner die Sicht.", Key.Key2);
    public static readonly Shortcut Storm = Deed("storm", "Stürmen", "Der Trupp greift diese Stelle an, nimmt sie ein und bleibt dort.", Key.Key3);
    public static readonly Shortcut Recover = new("recover", "Bergen", "Der Trupp hilft seinen Verwundeten: Er bringt sie in Deckung und stillt die Blutung. Wer mehr braucht, kommt ins Sanitätszelt, wenn du eins hast.", Key.N);
    public static readonly Shortcut BreakAway = new("break_away", "Zurückziehen", "Der Trupp zieht sich vom Gegner zurück. Eine Hälfte läuft, die andere gibt ihr Feuerschutz.", Key.Y);

    public static readonly Shortcut Grenade = Deed("grenade", "Handgranate", "Ein Soldat des Trupps wirft eine Handgranate auf diese Stelle. Das geht nur aus der Nähe, etwa 25 Meter weit.", Key.Key6);
    public static readonly Shortcut Bombard = Deed("bombard", "Beschießen", "Der Trupp schießt mit seiner schweren Waffe auf diese Stelle, mit einer Rakete oder mit dem Mörser. Für eine Rakete muss der Schütze die Stelle sehen, der Mörser schießt über alles hinweg.", Key.Key0);
    public static readonly Shortcut Dismount = new("dismount", "Absitzen", "Der Trupp im Transportpanzer steigt hinten aus. Der Panzer hält dafür an und fährt danach weiter.", Key.I);
    public static readonly Shortcut DigHoles = Deed("dig_holes", "Eingraben", "Jeder Soldat gräbt sich hier ein Deckungsloch. Das dauert etwa eine Minute und schützt gut gegen Beschuss.", Key.Key7);
    public static readonly Shortcut DigTrench = Deed("dig_trench", "Graben", "Der Trupp hebt einen Graben aus, entlang der Linie, die du mit der Maus ziehst. Darin kann man stehen und gedeckt gehen. Gräben nebeneinander wachsen zusammen.", Key.Key8);
    public static readonly Shortcut StackSandbags = Deed("stack_sandbags", "Sandsäcke", "Der Trupp stapelt Sandsäcke, entlang der Linie, die du mit der Maus ziehst. Das geht schneller als graben und klappt auch auf der Straße.", Key.Key9);

    public static readonly Shortcut BuildNest = Deed("build_nest", "MG-Stellung", Words.Later($"Pioniere bauen hier eine Grube mit Sandsäcken und einem Dach aus Baumstämmen, gerade groß genug für einen MG-Trupp. Sie hält viele Kugeln und Splitter ab, und das Maschinengewehr schießt daraus genauer. Wohin sie schaut, bestimmst du durch Ziehen mit der Maus. {CostOf(WorkKind.GunNest)}"), Key.G);
    public static readonly Shortcut BuildDugout = Deed("build_dugout", "Unterstand", Words.Later($"Pioniere bauen entlang deiner Linie ein Stück Graben mit einem Dach aus Baumstämmen und Erde, auch über einem Graben, den es schon gibt. Wer darunter sitzt, ist vor Granaten und Drohnen sicher, sieht aber nichts. Trupps in der Nähe laufen bei Beschuss von selbst hinein. Nur ein schwerer Treffer genau auf das Dach bricht es auf. {CostOf(WorkKind.Dugout)}"), Key.U);
    public static readonly Shortcut Entrench = Deed("entrench", "Grabenstellung", Words.Later($"Pioniere heben hier eine ganze Stellung aus: einen Graben zum Kämpfen und dahinter ein überdachtes Stück, in das die Leute bei Beschuss laufen. Klickst du dafür auf einen Vorposten oder daneben, entsteht sie vor ihm, auf der Seite, auf die du klickst, wenn dort Platz ist. Sonst ziehst du mit der Maus die Linie, an der gekämpft wird. {CostOf(WorkKind.Dugout)}"), Key.I);
    public static readonly Shortcut StretchNets = Deed("stretch_nets", "Drohnennetz", Words.Later($"Pioniere spannen entlang deiner Linie Netze auf Pfosten. Darin bleiben die meisten Angriffsdrohnen hängen, und Aufklärungsdrohnen sehen schlechter, wer darunter ist. {CostOf(WorkKind.DroneNet)}"), Key.B);

    public static readonly Shortcut PullWire = Deed("pull_wire", "Stacheldraht", Words.Later($"Pioniere ziehen Stacheldraht, entlang der Linie, die du mit der Maus ziehst. Er hält Soldaten lange auf, aber man kann hindurchschießen. Panzer walzen ihn nieder. {CostOf(WorkKind.Wire)}"), Key.Z);
    public static readonly Shortcut SetTankTraps = Deed("set_tank_traps", "Panzersperren", Words.Later($"Pioniere stellen entlang deiner Linie Stahligel auf. Kein Fahrzeug kommt daran vorbei, auch deine eigenen nicht. Auf einer Straße halten sie auch Lastwagen auf. {CostOf(WorkKind.TankTrap)}"), Key.P);
    public static readonly Shortcut LayMines = Deed("lay_mines", "Minen", Words.Later($"Pioniere legen hier Minen gegen Soldaten. Der Gegner sieht sie nicht, bis eine hochgeht oder Pioniere sie finden. Deine Leute kennen sie und gehen darum herum. {CostOf(WorkKind.Mine)}"), Key.M);
    public static readonly Shortcut LayTankMines = Deed("lay_tank_mines", "Panzerminen", Words.Later($"Pioniere legen hier Minen, die nur unter Fahrzeugen hochgehen. Das klappt auch auf der Straße. {CostOf(WorkKind.TankMine)}"), Key.N);
    public static readonly Shortcut ClearObstacles = Deed("clear_obstacles", "Räumen", "Pioniere räumen Draht, Panzersperren und Minen im Umkreis dieser Stelle weg, soweit du sie kennst.", Key.X);

    public static readonly Shortcut Scout = Deed("scout", "Aufklären", "Der Drohnentrupp schickt eine Aufklärungsdrohne über diese Stelle und meldet, wen er dort sieht. Unter Bäumen und Dächern sieht sie niemanden.", Key.R);
    public static readonly Shortcut DroneStrike = Deed("drone_strike", "Angriffsdrohne", "Der Drohnentrupp steuert eine Drohne mit Sprengladung in dieses Ziel. Störsender, Bäume und Dächer halten sie ab.", Key.T);

    public static readonly Shortcut PanForward = Camera("pan_forward", "Nach vorn", Key.W);
    public static readonly Shortcut PanBack = Camera("pan_back", "Zurück", Key.S);
    public static readonly Shortcut PanLeft = Camera("pan_left", "Nach links", Key.A);
    public static readonly Shortcut PanRight = Camera("pan_right", "Nach rechts", Key.D);
    public static readonly Shortcut TurnLeft = Turn("turn_left", "Nach links drehen", Key.Q);
    public static readonly Shortcut TurnRight = Turn("turn_right", "Nach rechts drehen", Key.E);

    /// <summary>Selects squads. With Ctrl the key saves the selection instead.</summary>
    public static readonly IReadOnlyList<Shortcut> Squads =
    [
        .. Enumerable.Range(1, 9).Select(number => new Shortcut($"squad_{number}", Words.Later($"Trupp oder Gruppe {number}"),
            "Wählt den Trupp oder die Gruppe aus. Mit Strg speicherst du die aktuelle Auswahl auf dieser Taste.", Key.Key0 + number)),
    ];

    /// <summary>In the order in which the settings show them.</summary>
    public static readonly IReadOnlyList<(string Name, IReadOnlyList<Shortcut> Shortcuts)> Groups =
    [
        ("Kamera mit der Tastatur", [PanForward, PanBack, PanLeft, PanRight, TurnLeft, TurnRight]),
        ("Gefecht", [Pause, Stop, OpenCard, NextFormation, Recover, BreakAway, Dismount, ShowPlans, ShowReach, ToggleMap]),
        ("Aufträge", [MissionLine, MissionArea, MissionAttack]),
        ("Operation", [Recruit, Build, TurnBuilding, CallWave, Artillery]),
        ("Mehrspieler", [HandOver, Chat, PointOut]),
        ("Eigenes Gefecht", [WatchBoth, Slower, Faster, RemoveSquad, UndoSetup]),
        ("Befehlskarte", [AttackInBounds, AttackByStorm, AttackByFire, Suppress, Smoke, Storm, Grenade, Bombard, DigHoles, DigTrench, StackSandbags, BuildNest, BuildDugout, Entrench, StretchNets, PullWire, SetTankTraps, LayMines, LayTankMines, ClearObstacles, Scout, DroneStrike]),
        ("Speichern", [QuickSave, QuickLoad]),
        ("Trupps", Squads),
    ];

    /// <summary>What a shortcut gets when its own key is taken, letters first.</summary>
    private static readonly IReadOnlyList<Key> Spares =
        [.. Row(Key.A, Key.Z), .. Row(Key.Key0, Key.Key9), .. Row(Key.F1, Key.F12), .. Row(Key.Kp0, Key.Kp9)];

    public static IEnumerable<Shortcut> All => Groups.SelectMany(group => group.Shortcuts);

    /// <summary>The shortcut with that name in the settings file, for texts that mention its key.</summary>
    public static Shortcut? Find(string id) => All.FirstOrDefault(shortcut => shortcut.Id == id);

    /// <summary>Whether a key is free to be chosen. The others have a fixed meaning in menus, for the camera or together with other keys.</summary>
    public static bool IsAllowed(Key key) => key is not (Key.None or Key.Unknown or Key.Escape or Key.Enter or Key.KpEnter
        or Key.Up or Key.Down or Key.Left or Key.Right or Key.Shift or Key.Ctrl or Key.Alt or Key.Meta or Key.Print);

    /// <summary>Gives a key to a shortcut. Whoever had it gets the former key of that shortcut in return, and is returned.</summary>
    public static Shortcut? Assign(Shortcut shortcut, Key key)
    {
        var former = shortcut.Key;
        var other = Take(shortcut, key);
        if (other is null) return null;
        if (IsAllowed(former)) other.Key = former;
        else FillGaps();
        return other;
    }

    public static void Reset()
    {
        foreach (var shortcut in All) shortcut.Key = shortcut.Standard;
    }

    public static void Load(ConfigFile file) => Restore(All.Where(shortcut => file.HasSectionKey(Section, shortcut.Id))
        .ToDictionary(shortcut => shortcut.Id, shortcut => (Key)file.GetValue(Section, shortcut.Id).AsInt64()));

    /// <param name="chosen">The keys that the player has changed, by the id of the shortcut.</param>
    public static void Restore(IReadOnlyDictionary<string, Key> chosen)
    {
        Reset();
        var changed = All.Where(shortcut => chosen.ContainsKey(shortcut.Id)).ToList();
        // What the player chose goes before the standard keys, also those of shortcuts that came later.
        foreach (var shortcut in changed) shortcut.Key = Key.None;
        foreach (var shortcut in changed)
            if (IsAllowed(chosen[shortcut.Id])) Take(shortcut, chosen[shortcut.Id]);
        FillGaps();
    }

    private static Shortcut? Take(Shortcut shortcut, Key key)
    {
        var other = All.FirstOrDefault(other => other != shortcut && other.Place == shortcut.Place && other.Key == key);
        if (other is not null) other.Key = Key.None;
        shortcut.Key = key;
        return other;
    }

    /// <summary>
    /// Whoever has no key gets the standard one, or a spare one if that is taken. Settings from an earlier
    /// version leave such gaps, when the player had chosen a key that a new shortcut came to use.
    /// </summary>
    private static void FillGaps()
    {
        var gaps = All.Where(shortcut => shortcut.Key == Key.None).ToList();
        foreach (var shortcut in gaps.Where(shortcut => IsFree(shortcut.Standard, shortcut.Place))) shortcut.Key = shortcut.Standard;
        foreach (var shortcut in gaps.Where(shortcut => shortcut.Key == Key.None))
            shortcut.Key = Spares.Where(key => IsFree(key, shortcut.Place)).OrderBy(key => All.Any(other => other.Key == key)).First();
    }

    private static bool IsFree(Key key, KeyPlace place) => !All.Any(shortcut => shortcut.Place == place && shortcut.Key == key);

    private static IEnumerable<Key> Row(Key first, Key last) => Enumerable.Range((int)first, (int)(last - first) + 1).Select(key => (Key)key);

    /// <summary>Only what differs from the standard is stored.</summary>
    public static void Save(ConfigFile file)
    {
        foreach (var shortcut in All.Where(shortcut => shortcut.Key != shortcut.Standard))
            file.SetValue(Section, shortcut.Id, (long)shortcut.Key);
    }

    public static string NameOf(Key key) => key switch
    {
        Key.None => "Nicht belegt",
        Key.Space => "Leertaste",
        Key.Enter => "Eingabe",
        Key.Tab => "Tab",
        Key.Backspace => "Rücktaste",
        Key.Capslock => "Feststelltaste",
        Key.Insert => "Einfg",
        Key.Delete => "Entf",
        Key.Home => "Pos1",
        Key.End => "Ende",
        Key.Pageup => "Bild auf",
        Key.Pagedown => "Bild ab",
        Key.Comma => "Komma",
        Key.Period => "Punkt",
        >= Key.Kp0 and <= Key.Kp9 => Words.Of($"Num {(int)(key - Key.Kp0)}"),
        _ => Printed(key),
    };

    /// <summary>Letters are named after the layout, so that a German keyboard shows Z where an English one has Y.</summary>
    private static string Printed(Key key)
    {
        var label = DisplayServer.KeyboardGetLabelFromPhysical(key);
        return OS.GetKeycodeString(label == Key.None ? key : label);
    }

    /// <summary>What engineers use up for a piece of work ordered at a point.</summary>
    private static string CostOf(WorkKind kind)
    {
        var values = Balance.Default.Works.Engineering[kind];
        return Words.Later($"Kostet {ManualFacts.PiecesOf(values) * values.Cost:0} Nachschub.");
    }

    private static Shortcut Deed(string id, string label, string help, Key key) => new(id, label, help, key, KeyPlace.Card);
    private static Shortcut Camera(string id, string label, Key key) => new(id, label, "Verschiebt die Kamera. Die Pfeiltasten gehen immer auch.", key);
    private static Shortcut Turn(string id, string label, Key key) => new(id, label, "Dreht die Kamera um 90 Grad. Mit Umschalt drehst du sie frei, solange du die Taste hältst.", key);
}
