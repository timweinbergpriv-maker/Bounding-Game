using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Appears when the operation is decided: who has won, why, and a few numbers about it.</summary>
/// <param name="canRestart">A match against the computer can begin anew from here.</param>
public partial class EndScreen(IGameSession session, bool canRestart) : CanvasLayer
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

        var lines = new VBoxContainer { Position = new Vector2(83, 310) };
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

        var seconds = (int)(session.Current.Tick * Simulation.TickSeconds);
        var own = session.Current.Soldiers.Where(man => man.Player == session.Player).ToList();
        var sites = operation.Sites;
        lines.AddChild(MenuStyle.Text(operation.Defence is { } defence
            ? Words.Of($"Dauer {seconds / 60}:{seconds % 60:00}. "
            + $"Abgewehrte Wellen: {(hasWon ? defence.Wave : defence.Wave - 1)}. Ausgefallene Angreifer: {defence.Fallen}. "
            + $"Von deinen {own.Count} Soldaten sind {own.Count(man => man.Wound >= Wound.Critical)} ausgefallen.")
            : Words.Of($"Dauer {seconds / 60}:{seconds % 60:00}. "
            + $"Du hältst {sites.Count(site => site.Owner == session.Player)} von {sites.Length} Orten, "
            + $"der Gegner {sites.Count(site => site.Owner >= 0 && site.Owner != session.Player)}. "
            + $"Von deinen {own.Count} Soldaten sind {own.Count(man => man.Wound >= Wound.Critical)} ausgefallen."),
            18, MenuStyle.FaintLight));

        var menu = new VBoxContainer { Position = new Vector2(83, 430) };
        menu.AddThemeConstantOverride("separation", 8);
        AddChild(menu);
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
        menu.AddChild(Entry("Schlachtfeld ansehen", "Schließt diese Übersicht. Über das Menü kommst du jederzeit zurück zum Hauptmenü.", () => Visible = false));
        Visible = true;
        first.GrabFocus();
    }

    private static MenuEntry Entry(string text, string help, System.Action pressed) =>
        new MenuEntry(text, MenuStyle.Light, MenuStyle.FaintLight, pressed).Explain(help);
}
