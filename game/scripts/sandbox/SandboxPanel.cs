using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The upper right corner while a match on the practice ground goes on: what is shown, how it ended and how to do it again.</summary>
/// <param name="again">Begins anew, true from setting up and false from the same start. Null if the map is not known.</param>
public partial class SandboxPanel(IGameSession session, Action<Command> send, Action<bool>? again) : VBoxContainer
{
    private readonly Label _result = MenuStyle.BattleText("", 20, MenuStyle.Light, bold: true);
    private PanelChoice _both = null!;
    private PanelChoice _own = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 4);
        _both = new PanelChoice("Beide Seiten", () => send(new WatchCommand(true))).Explain("Zeigt alle Soldaten beider Seiten. Deine Trupps wissen trotzdem nur, was sie selbst sehen.", Controls.WatchBoth);
        _own = new PanelChoice("Nur was deine Trupps sehen", () => send(new WatchCommand(false))).Explain("Zeigt vom Gegner nur, was deine Trupps sehen oder hören, wie im richtigen Gefecht.", Controls.WatchBoth);
        AddChild(PanelChoice.Line("Anzeigen", _both, _own));
        if (again is not null)
        {
            AddChild(PanelChoice.Line("",
                new PanelChoice("Noch einmal", () => again(false)).Explain("Beginnt mit derselben Aufstellung sofort von vorn."),
                new PanelChoice("Aufstellung ändern", () => again(true)).Explain("Beendet diese Übung und geht zurück zum Aufstellen. Alle Trupps stehen wieder da, wo sie angefangen haben.")));
        }
        _result.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_result);
    }

    public override void _Process(double delta)
    {
        if (session.Current.Sandbox is not { } sandbox) return;
        (_both.IsMarked, _own.IsMarked) = (sandbox.SeesAll, !sandbox.SeesAll);
        _result.Visible = sandbox.Decided >= 0;
        var seconds = (int)(sandbox.Decided * Simulation.TickSeconds);
        _result.Text = sandbox.Decided < 0 ? "" : sandbox.Winner switch
        {
            0 => Words.Of($"Nach {seconds / 60}:{seconds % 60:00} ist der Gegner geschlagen."),
            1 => Words.Of($"Nach {seconds / 60}:{seconds % 60:00} ist deine Seite geschlagen."),
            _ => Words.Of($"Nach {seconds / 60}:{seconds % 60:00} sind beide Seiten geschlagen."),
        };
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!Controls.WatchBoth.IsPressed(input) || session.Current.Sandbox is not { } sandbox) return;
        GetViewport().SetInputAsHandled();
        send(new WatchCommand(!sandbox.SeesAll));
    }
}
