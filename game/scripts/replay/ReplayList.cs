using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The recorded matches, to watch one of them again.</summary>
/// <param name="say">Shows the player what has gone wrong.</param>
public partial class ReplayList(Action<string> say) : VBoxContainer
{
    private List<RecordedGame> _games = [];

    /// <summary>The first one that can be watched.</summary>
    public Control? First { get; private set; }

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 4);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _games = ReplayFiles.List();
        ShowGames();
    }

    private void ShowGames()
    {
        foreach (var row in GetChildren()) row.QueueFree();
        First = null;
        foreach (var game in _games)
        {
            var entry = AddRow(game);
            if (game.Info is not null) First ??= entry;
        }
        var note = MenuStyle.Text(_games.Count == 0 ? "Noch keine Aufzeichnung. Spiel eine Partie, dann findest du sie hier."
            : Words.Of($"Das Spiel zeichnet jede Partie von selbst auf und behält die letzten {ReplayFiles.Most}. Nach einem Update lassen sich ältere oft nur noch zum Teil oder gar nicht mehr ansehen."),
            _games.Count == 0 ? 18 : 15, MenuStyle.FaintLight);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(note);
    }

    private RowEntry AddRow(RecordedGame game)
    {
        ChoiceEntry delete = null!;
        var ask = new SecondClick(() => delete, () => "Wirklich löschen?");
        // As wide as the question, so that asking it moves nothing.
        delete = new ChoiceEntry("Löschen", 16, () => ask.Press(() => Delete(game))) { CustomMinimumSize = new Vector2(160, 0) }.Explain("Löscht diese Aufzeichnung für immer.");
        ask.Watch();
        var entry = new RowEntry(NameOf(game.Info), game.Info is null ? null : () => Watch(game), titleWidth: 320)
            .With(Describe(game.Info)).With(SavesScreen.When(game.Info?.RecordedAt ?? game.ChangedAt), 170).With(delete)
            .Explain(game.Info is not null ? "Zeigt diese Partie noch einmal von Anfang an." : "Diese Aufzeichnung lässt sich nicht lesen.");
        AddChild(entry);
        return entry;
    }

    private static string NameOf(RecordingInfo? info) => info?.Mode switch
    {
        null => "Beschädigt",
        GameMode.Defence => "Verteidigung",
        GameMode.Sandbox => "Eigenes Gefecht",
        GameMode.Operation => "Operation",
        _ => "Gefecht",
    };

    private static string Describe(RecordingInfo? info)
    {
        if (info is null) return "Lässt sich nicht ansehen";
        var seconds = (int)(info.Ticks * Simulation.TickSeconds);
        var length = $"{seconds / 60}:{seconds % 60:00}";
        return info.Winner < 0 ? Words.Of($"Dauer {length}")
            : info.Winner == info.Player ? Words.Of($"Gewonnen, Dauer {length}")
            : Words.Of($"Verloren, Dauer {length}");
    }

    private void Watch(RecordedGame game) => Try(() => ReplayFiles.Watch(GetTree(), game));

    private void Delete(RecordedGame game) => Try(() =>
    {
        ReplayFiles.Delete(game);
        _games.Remove(game);
        ShowGames();
    });

    private void Try(Action act)
    {
        try
        {
            act();
        }
        catch (Exception problem)
        {
            GD.PushWarning($"Wiederholung: {problem}");
            say(ReplayFiles.Explain(problem));
        }
    }
}
