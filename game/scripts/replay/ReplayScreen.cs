using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The list of recorded matches, to watch one of them again.</summary>
public partial class ReplayScreen(Action close) : MenuPage("Wiederholungen", close)
{
    private List<RecordedGame> _games = [];
    private VBoxContainer _rows = null!;

    protected override void Fill()
    {
        AddIntro(Words.Of($"Das Spiel zeichnet jede Partie von selbst auf und behält die letzten {ReplayFiles.Most}. Nach einem Update lassen sich ältere oft nur noch zum Teil oder gar nicht mehr ansehen."));
        _rows = AddColumn(0, 1, Top + 44, separation: 4, bottom: 90);
        _games = ReplayFiles.List();
        ShowGames()?.GrabFocus();
    }

    private Control? ShowGames()
    {
        foreach (var row in _rows.GetChildren()) row.QueueFree();
        Control? first = null;
        foreach (var game in _games)
        {
            var entry = AddRow(game);
            if (game.Info is not null) first ??= entry;
        }
        if (_games.Count == 0) _rows.AddChild(MenuStyle.Text("Noch keine Aufzeichnung. Spiel eine Partie, dann findest du sie hier.", 20, MenuStyle.FaintLight));
        return first;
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
        _rows.AddChild(entry);
        return entry;
    }

    private static string NameOf(RecordingInfo? info) => info?.Mode switch
    {
        null => "Beschädigt",
        GameMode.Defence => "Verteidigung",
        GameMode.Sandbox => "Übungsplatz",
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
            Message.Text = ReplayFiles.Explain(problem);
        }
    }
}
