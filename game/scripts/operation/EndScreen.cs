using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Appears when the operation is decided: who has won, why, and a few numbers about it. Between two
/// players it also arranges a rematch, which begins as soon as both have asked for it.
/// </summary>
/// <param name="hud">It makes room as long as this screen is open.</param>
/// <param name="watch">Leaves the match and shows it again from the beginning, if it was recorded.</param>
/// <param name="canRestart">A match against the computer can begin anew from here.</param>
public partial class EndScreen(IGameSession session, Hud hud, bool canRestart, System.Action? watch) : CanvasLayer
{
    private readonly Control _sheet = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _said = MenuStyle.Text("", 18, MenuStyle.Light);
    private readonly Label _call = MenuStyle.BattleText("", 18, MenuStyle.Light);
    private readonly VBoxContainer _corner = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly IRematch? _rematch = session as IRematch;
    private MenuEntry? _again;
    private bool _wasShown;

    public override void _Ready()
    {
        Layer = 9;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (_wasShown)
        {
            ShowRematch();
            return;
        }
        if (session.Current.Operation is not { Winner: >= 0 } operation) return;
        _wasShown = true;
        Show(operation);
        ShowRematch();
    }

    private void Show(OperationState operation)
    {
        var hasWon = operation.Winner == session.Player;
        if (session is LocalSession && operation.Defence is null) LessonProgress.NotePlayedOperation();
        var shade = MenuStyle.Fade(MenuStyle.Night, [0, 0.5f, 1], [0.92f, 0.82f, 0.5f], Vector2.Zero, Vector2.Right);
        shade.MouseFilter = Control.MouseFilterEnum.Stop;
        AddChild(_sheet);
        _sheet.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _sheet.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _sheet.AddChild(new Heading(hasWon ? "Gewonnen" : "Verloren", 130, MenuStyle.Light) { Position = new Vector2(60, 60) });

        var lines = new VBoxContainer { Position = new Vector2(60, 226) };
        lines.AddThemeConstantOverride("separation", 6);
        _sheet.AddChild(lines);
        lines.AddChild(MenuStyle.Text((hasWon, operation.Ending) switch
        {
            (true, Ending.Held) => "Du hast alle Wellen abgewehrt. Die Stellung ist gehalten.",
            (false, Ending.BaseTaken) when operation.Defence is { Waves: 0 } => "Der Gegner hat deine Stellung überrannt.",
            (false, Ending.BaseTaken) when operation.Defence is { } lost => Words.Of($"Der Gegner hat deine Stellung in Welle {lost.Wave} von {lost.Waves} überrannt."),
            (true, Ending.WipedOut) => "Der Stützpunkt des Gegners ist gefallen, und er hat kaum noch jemanden, der kämpfen kann.",
            (false, Ending.WipedOut) => "Dein Stützpunkt ist gefallen, und du hast kaum noch jemanden, der kämpfen kann.",
            (true, Ending.TimeUp) => "Die Zeit ist um, und du hältst mehr Orte als der Gegner.",
            (false, Ending.TimeUp) => "Die Zeit ist um, und der Gegner hält mehr Orte als du.",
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

        lines.AddChild(new Control { CustomMinimumSize = new Vector2(0, _rematch is null ? 26 : 10) });
        if (_rematch is not null) lines.AddChild(_said);
        var menu = new MenuList { CustomMinimumSize = new Vector2(420, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        lines.AddChild(menu);
        if (session is LocalSession && operation.Defence is null)
            menu.AddChild(Entry("Weiterspielen", "Setzt diese Partie ohne Ende fort. Danach entscheidet nichts mehr, sie läuft, bis du sie verlässt.", PlayOn));
        if (canRestart)
            menu.AddChild(Entry(operation.Defence is null ? "Neue Operation" : "Noch einmal verteidigen", "Beginnt auf derselben Karte noch einmal von vorn.", () => GetTree().ReloadCurrentScene(), isMain: true));
        if (_rematch is not null)
        {
            _again = Entry("Revanche", "Fragt deinen Mitspieler nach einer neuen Partie. Sie beginnt, sobald ihr beide wollt.", ToggleRematch, isMain: true);
            menu.AddChild(_again);
        }
        if (watch is not null)
        {
            menu.AddChild(Entry("Wiederholung ansehen", _rematch is null
                ? "Zeigt die Partie noch einmal von Anfang an, auf Wunsch mit beiden Seiten."
                : "Zeigt die Partie noch einmal von Anfang an. Das beendet die Verbindung zu deinem Mitspieler.", watch));
        }
        menu.AddChild(Entry("Zum Hauptmenü", "Geht zurück zum Hauptmenü.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene)));
        menu.AddChild(Entry("Schlachtfeld ansehen", "Schließt diese Übersicht, damit du dich umsehen kannst.", () => ShowOver(false)));

        // The way back stands below the clock and the news.
        _corner.AddThemeConstantOverride("separation", 2);
        _call.HorizontalAlignment = HorizontalAlignment.Center;
        _corner.AddChild(_call);
        var back = Entry("Zur Übersicht", "Zeigt das Ergebnis der Operation wieder an.", () => ShowOver(true));
        back.Fitted();
        back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        back.FocusMode = Control.FocusModeEnum.None;
        _corner.AddChild(back);
        AddChild(_corner);
        _corner.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _corner.GrowHorizontal = Control.GrowDirection.Both;
        _corner.OffsetTop = _corner.OffsetBottom = 118;

        Visible = true;
        ShowOver(true);
        menu.GetChild<MenuEntry>(0).GrabFocus();
    }

    private void ShowOver(bool isOpen)
    {
        _sheet.Visible = isOpen;
        _corner.Visible = !isOpen;
        hud.Visible = !isOpen;
    }

    private void PlayOn()
    {
        session.Send(new PlayOnCommand());
        _sheet.Visible = _corner.Visible = false;
        hud.Visible = true;
        // Nothing is decided any more, so there is nothing left to show.
        QueueFree();
    }

    private void ToggleRematch()
    {
        if (_rematch!.WantsRematch) _rematch.TakeBackRematch();
        else _rematch.AskForRematch();
        ShowRematch();
    }

    private void ShowRematch()
    {
        if (_rematch is null || _again is null) return;
        _again.Disabled = !_rematch.CanRematch;
        _again.Text = _rematch.WantsRematch ? "Revanche zurücknehmen" : "Revanche";
        _said.Text = !_rematch.CanRematch ? "Dein Mitspieler ist nicht mehr da."
            : _rematch.OtherWantsRematch ? "Dein Mitspieler möchte eine Revanche."
            : _rematch.WantsRematch ? "Warte auf die Antwort deines Mitspielers …"
            : "";
        _call.Text = _rematch is { CanRematch: true, OtherWantsRematch: true } ? _said.Text : "";
        _call.Visible = _call.Text.Length > 0;
    }

    /// <summary>What it cost both sides, the own figures first.</summary>
    private static GridContainer Table(SideResult own, SideResult enemy)
    {
        var table = Grid(3);
        Row(table, "", ["Du", "Gegner"], MenuStyle.FaintLight);
        Count("Eingesetzte Soldaten", own.Men, enemy.Men);
        Count("Davon ausgefallen", own.Out, enemy.Out);
        Count("Davon gefallen", own.Dead, enemy.Dead);
        Count("Davon in Gefangenschaft", own.Captured, enemy.Captured);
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
        Count("Davon in Gefangenschaft", own.Captured);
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

    private static MenuEntry Entry(string text, string help, System.Action pressed, bool isMain = false) =>
        new MenuEntry(text, pressed, isMain: isMain).Explain(help);
}
