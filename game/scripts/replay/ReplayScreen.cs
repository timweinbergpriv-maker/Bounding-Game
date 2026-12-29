using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The list of recorded matches, to watch one of them again.</summary>
public partial class ReplayScreen(Action close) : MenuPage("Wiederholungen", close)
{
    private const int RowHeight = 56;

    private readonly Label _message = MenuStyle.Text("", 18, MenuStyle.Ink);
    private List<RecordedGame> _games = [];
    private VBoxContainer _rows = null!;

    protected override void Fill()
    {
        var back = AddAction("Zurück", "Schließt diese Seite.", Close);
        var intro = Paragraph(Words.Of($"Das Spiel zeichnet jede Partie von selbst auf und behält die letzten {ReplayFiles.Most}. Nach einem Update lassen sich ältere oft nur noch zum Teil oder gar nicht mehr ansehen."), 18, MenuStyle.FaintInk);
        AddChild(intro);
        intro.SetAnchorsPreset(LayoutPreset.TopWide);
        (intro.OffsetLeft, intro.OffsetRight, intro.OffsetTop) = (Left, -Right, Top);
        _rows = AddColumn(0, 1, Top + 64);
        AddChild(_message);
        _message.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        _message.OffsetLeft = _message.OffsetRight = 240;
        _message.GrowVertical = GrowDirection.Begin;
        _message.OffsetBottom -= 6;
        _games = ReplayFiles.List();
        (ShowGames() ?? back).GrabFocus();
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
        if (_games.Count == 0) _rows.AddChild(MenuStyle.Text("Noch keine Aufzeichnung. Spiel eine Partie, dann findest du sie hier.", 20, MenuStyle.FaintInk));
        return first;
    }

    private ChoiceEntry AddRow(RecordedGame game)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, RowHeight) };
        row.AddThemeConstantOverride("separation", 36);
        var entry = new ChoiceEntry(NameOf(game.Info), 22, () => Watch(game), isAction: game.Info is not null) { SizeFlagsVertical = SizeFlags.ShrinkCenter }
            .Explain(game.Info is not null ? "Zeigt diese Partie noch einmal von Anfang an." : "Diese Aufzeichnung lässt sich nicht lesen.");
        if (game.Info is null) (entry.Disabled, entry.FocusMode, entry.MouseDefaultCursorShape) = (true, FocusModeEnum.None, CursorShape.Arrow);
        row.AddChild(entry);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        row.AddChild(Cell(Describe(game.Info), 360));
        row.AddChild(Cell(SavesScreen.When(game.Info?.RecordedAt ?? game.ChangedAt), 170));

        ChoiceEntry delete = null!;
        var ask = new SecondClick(() => delete, () => "Wirklich löschen?");
        delete = new ChoiceEntry("Löschen", 18, () => ask.Press(() => Delete(game))) { SizeFlagsVertical = SizeFlags.ShrinkCenter }.Explain("Löscht diese Aufzeichnung für immer.");
        ask.Watch();
        var last = new HBoxContainer { CustomMinimumSize = new Vector2(150, 0) };
        last.AddChild(delete);
        row.AddChild(last);
        _rows.AddChild(row);
        _rows.AddChild(Rule());
        return entry;
    }

    private static Label Cell(string text, int width)
    {
        var cell = MenuStyle.Text(text, 18, MenuStyle.FaintInk);
        cell.CustomMinimumSize = new Vector2(width, 0);
        return cell;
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
            _message.Text = ReplayFiles.Explain(problem);
        }
    }
}
