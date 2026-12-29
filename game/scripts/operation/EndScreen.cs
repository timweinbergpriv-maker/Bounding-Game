using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Appears when the operation is decided: who has won, why, and a few numbers about it.</summary>
/// <param name="hud">It makes room as long as this screen is open.</param>
/// <param name="canRestart">A match against the computer can begin anew from here.</param>
public partial class EndScreen(IGameSession session, Hud hud, bool canRestart) : CanvasLayer
{
    private bool _wasShown;

    public override void _Ready()
    {
        Layer = 9;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (_wasShown || session.Current.Operation is not { Winner: >= 0 } operation) return;
        _wasShown = true;
        Show(operation);
    }

    private void Show(OperationState operation)
    {
        var hasWon = operation.Winner == session.Player;
        var shade = new ColorRect { Color = new Color(MenuStyle.Night, 0.72f), MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(new Heading(hasWon ? "Gewonnen" : "Verloren", 150, MenuStyle.Light) { Position = new Vector2(80, 120) });

        var lines = new VBoxContainer { Position = new Vector2(83, 300) };
        lines.AddThemeConstantOverride("separation", 6);
        AddChild(lines);
        lines.AddChild(MenuStyle.Text((hasWon, operation.Ending) switch
        {
            (true, Ending.Held) => "Du hast alle Wellen abgewehrt. Die Stellung ist gehalten.",
            (false, Ending.BaseTaken) when operation.Defence is { Waves: 0 } => "Der Gegner hat deine Stellung überrannt.",
            (false, Ending.BaseTaken) when operation.Defence is { } lost => Words.Of($"Der Gegner hat deine Stellung in Welle {lost.Wave} von {lost.Waves} überrannt."),
            (true, Ending.BaseTaken) => "Du hast den Stützpunkt des Gegners genommen.",
            (true, _) => "Der Gegner hat zu lange zu wenige Orte gehalten und gibt die Operation auf.",
            (false, Ending.BaseTaken) => "Der Gegner hat deinen Stützpunkt genommen.",
            _ => "Du hast zu lange zu wenige Orte gehalten. Deine Führung bricht die Operation ab.",
        }, 22, MenuStyle.Light));

        var seconds = (int)((operation.Result?.Tick ?? session.Current.Tick) * Simulation.TickSeconds);
        lines.AddChild(MenuStyle.Text(Words.Of($"Dauer {seconds / 60}:{seconds % 60:00}"), 18, MenuStyle.FaintLight));
        // A match that was saved after its end by an older version has no figures.
        if (operation.Result is { Sides: [_, _] sides })
        {
            lines.AddChild(operation.Defence is { } defence
                ? DefenceTable(sides[session.Player], hasWon ? defence.Wave : defence.Wave - 1, defence.Fallen)
                : Table(sides[session.Player], sides[1 - session.Player]));
        }

        lines.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26) });
        var menu = new VBoxContainer();
        menu.AddThemeConstantOverride("separation", 8);
        lines.AddChild(menu);
        MenuEntry first;
        if (canRestart)
        {
            first = Entry(operation.Defence is null ? "Neue Operation" : "Noch einmal verteidigen", "Beginnt auf derselben Karte noch einmal von vorn.", () => GetTree().ReloadCurrentScene());
            menu.AddChild(first);
            menu.AddChild(Entry("Zum Hauptmenü", "Geht zurück zum Hauptmenü.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene)));
        }
        else
        {
            first = Entry("Zum Hauptmenü", "Geht zurück zum Hauptmenü.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene));
            menu.AddChild(first);
        }
        menu.AddChild(Entry("Schlachtfeld ansehen", "Schließt diese Übersicht. Über das Menü kommst du jederzeit zurück zum Hauptmenü.", () => ShowOver(false)));
        ShowOver(true);
        first.GrabFocus();
    }

    private void ShowOver(bool isOpen)
    {
        Visible = isOpen;
        hud.Visible = !isOpen;
    }

    /// <summary>What it cost both sides, the own figures first.</summary>
    private static GridContainer Table(SideResult own, SideResult enemy)
    {
        var table = Grid(3);
        Row(table, "", ["Du", "Gegner"], MenuStyle.FaintLight);
        Count("Eingesetzte Soldaten", own.Men, enemy.Men);
        Count("Davon ausgefallen", own.Out, enemy.Out);
        Count("Davon gefallen", own.Dead, enemy.Dead);
        Count("Eingesetzte Trupps", own.Squads, enemy.Squads);
        Count("Verlorene Fahrzeuge", own.VehiclesLost, enemy.VehiclesLost);
        Count("Verlorene Lastwagen", own.LorriesLost, enemy.LorriesLost);
        Count("Gehaltene Orte am Ende", own.Sites, enemy.Sites);
        return table;

        void Count(string what, int mine, int theirs) => Row(table, what, [mine.ToString(), theirs.ToString()], MenuStyle.Light);
    }

    /// <summary>In a defence only the waves and the own losses count.</summary>
    private static GridContainer DefenceTable(SideResult own, int waves, int fallenAttackers)
    {
        var table = Grid(2);
        Count("Abgewehrte Wellen", waves);
        Count("Ausgefallene Angreifer", fallenAttackers);
        Count("Eigene Soldaten", own.Men);
        Count("Davon ausgefallen", own.Out);
        Count("Davon gefallen", own.Dead);
        Count("Verlorene Fahrzeuge", own.VehiclesLost);
        Count("Verlorene Lastwagen", own.LorriesLost);
        return table;

        void Count(string what, int figure) => Row(table, what, [figure.ToString()], MenuStyle.Light);
    }

    private static GridContainer Grid(int columns)
    {
        var table = new GridContainer { Columns = columns };
        table.AddThemeConstantOverride("h_separation", 44);
        table.AddThemeConstantOverride("v_separation", 2);
        return table;
    }

    private static void Row(GridContainer table, string what, string[] figures, Color color)
    {
        table.AddChild(MenuStyle.Text(what, 18, MenuStyle.FaintLight));
        foreach (var figure in figures)
        {
            var label = MenuStyle.Text(figure, 18, color);
            label.HorizontalAlignment = HorizontalAlignment.Right;
            label.CustomMinimumSize = new Vector2(64, 0);
            table.AddChild(label);
        }
    }

    private static MenuEntry Entry(string text, string help, System.Action pressed) =>
        new MenuEntry(text, MenuStyle.Light, MenuStyle.FaintLight, pressed).Explain(help);
}
