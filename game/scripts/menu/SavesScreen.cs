using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The list of saved matches, either to go on with one or to save the running match.</summary>
public partial class SavesScreen : Control
{
    private const int LongestName = 40;
    private const int RowHeight = 56;

    private readonly Action _close;
    private readonly Action<string, SavedGame?>? _save;
    private readonly Func<bool> _losesMatch;
    private readonly VBoxContainer _rows = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly Label _message = MenuStyle.Text("", 18, MenuStyle.Ink);
    private List<SavedGame> _games = [];
    private ChoiceEntry? _firstUsable;

    private SavesScreen(Action close, Action<string, SavedGame?>? save, Func<bool> losesMatch) =>
        (_close, _save, _losesMatch) = (close, save, losesMatch);

    /// <param name="losesMatch">Whether a match is running that would be lost by loading another one.</param>
    public static SavesScreen ToLoad(Action close, Func<bool>? losesMatch = null) => new(close, null, losesMatch ?? (() => false));

    /// <param name="save">Saves under a name, in place of an older match if given.</param>
    public static SavesScreen ToSave(Action<string, SavedGame?> save, Action close) => new(close, save, () => false);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var haze = new ColorRect { Color = new Color(MenuStyle.Paper, 0.94f) };
        AddChild(haze);
        haze.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new Heading(_save is null ? "Spiel laden" : "Speichern", 108, MenuStyle.Ink) { Position = new Vector2(80, 64) });

        var back = new ChoiceEntry("Zurück", 20, _close).Explain("Schließt diese Seite.");
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        back.OffsetLeft += 23;
        back.OffsetRight += 23;

        AddChild(_message);
        _message.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        _message.OffsetLeft = _message.OffsetRight = 240;
        _message.GrowVertical = GrowDirection.Begin;
        _message.OffsetBottom -= 6;

        _games = SaveFiles.List();
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 0);
        AddChild(content);
        content.SetAnchorsPreset(LayoutPreset.FullRect);
        content.OffsetLeft = 83;
        content.OffsetRight = -80;
        content.OffsetTop = 240;
        content.OffsetBottom = -130;

        if (_save is not null) AddNewRow(content);
        var list = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        content.AddChild(list);
        _rows.AddThemeConstantOverride("separation", 0);
        list.AddChild(_rows);
        ShowGames();
        if (_save is null) (_firstUsable ?? back).GrabFocus();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        _close();
    }

    private void ShowGames()
    {
        foreach (var row in _rows.GetChildren()) row.QueueFree();
        foreach (var game in _games) AddRow(game);
        if (_games.Count == 0 && _save is null)
            _rows.AddChild(MenuStyle.Text("Noch kein Spielstand. Im Spiel mit Esc das Menü öffnen und „Speichern“ wählen.", 20, MenuStyle.FaintInk));
    }

    private void AddNewRow(Container content)
    {
        var name = new LineEdit
        {
            Text = FreeName(),
            PlaceholderText = "Name",
            MaxLength = LongestName,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SelectAllOnFocus = true,
        };
        foreach (var state in new[] { "normal", "focus", "read_only" }) name.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        foreach (var part in new[] { "font_color", "caret_color", "font_selected_color" }) name.AddThemeColorOverride(part, MenuStyle.Ink);
        name.AddThemeColorOverride("selection_color", new Color(MenuStyle.Ink, 0.16f));
        name.AddThemeColorOverride("font_placeholder_color", new Color(MenuStyle.Ink, 0.5f));
        name.AddThemeFontOverride("font", MenuStyle.Bold);
        name.AddThemeFontSizeOverride("font_size", 25);
        name.TextSubmitted += _ => SaveAs(name.Text, null);

        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, RowHeight + 8) };
        row.AddChild(name);
        row.AddChild(new ChoiceEntry("Neu speichern", 20, () => SaveAs(name.Text, null), isAction: true) { SizeFlagsVertical = SizeFlags.ShrinkCenter }.Explain("Speichert das Spiel unter dem Namen links."));
        content.AddChild(row);
        content.AddChild(new ColorRect { Color = MenuStyle.Ink, CustomMinimumSize = new Vector2(0, 2) });
        name.GrabFocus();
    }

    private void AddRow(SavedGame game)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, RowHeight) };
        row.AddThemeConstantOverride("separation", 36);

        // Saving over a match that can no longer be used is fine, loading it is not.
        var isUsable = _save is not null || game.Info is { IsLoadable: true };
        ChoiceEntry entry = null!;
        var ask = new SecondClick(() => entry, () => _save is not null ? Words.Of($"„{game.Name}“ überschreiben?")
            : _losesMatch() ? Words.Of("Laden? Was nicht gespeichert ist, geht verloren.") : null);
        entry = new ChoiceEntry(game.Name, 22, () => ask.Press(() => Pick(game)), isAction: isUsable) { SizeFlagsVertical = SizeFlags.ShrinkCenter, AutoTranslateMode = AutoTranslateModeEnum.Disabled }
            .Explain(_save is not null ? "Überschreibt diesen Spielstand mit dem jetzigen Stand." : isUsable ? "Lädt diesen Spielstand. Das Spiel beginnt in der Pause." : "Dieser Spielstand lässt sich nicht mehr laden.");
        ask.Watch();
        if (isUsable)
        {
            _firstUsable ??= entry;
        }
        else
        {
            entry.Disabled = true;
            entry.FocusMode = FocusModeEnum.None;
            entry.MouseDefaultCursorShape = CursorShape.Arrow;
        }
        var space = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(entry);
        row.AddChild(space);
        row.AddChild(Cell(Describe(game.Info), 420));
        row.AddChild(Cell(When(game.Info?.SavedAt ?? game.ChangedAt), 170));

        ChoiceEntry delete = null!;
        var askDelete = new SecondClick(() => delete, () => "Wirklich löschen?");
        delete = new ChoiceEntry("Löschen", 18, () => askDelete.Press(() => Delete(game)))
        {
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        }.Explain("Löscht diesen Spielstand für immer.");
        askDelete.Watch();
        // As wide as the question, so that asking it moves nothing.
        var last = new HBoxContainer { CustomMinimumSize = new Vector2(150, 0) };
        last.AddChild(delete);
        row.AddChild(last);
        _rows.AddChild(row);
        _rows.AddChild(new ColorRect { Color = new Color(MenuStyle.Ink, 0.2f), CustomMinimumSize = new Vector2(0, 1) });
    }

    private static Label Cell(string text, int width)
    {
        var cell = MenuStyle.Text(text, 18, MenuStyle.FaintInk);
        cell.CustomMinimumSize = new Vector2(width, 0);
        return cell;
    }

    private static string Describe(SaveInfo? info)
    {
        if (info is null) return "Beschädigt, lässt sich nicht laden";
        if (!info.IsLoadable) return "Aus einer älteren Version, lässt sich nicht mehr laden";
        var seconds = (int)(info.Tick * Simulation.TickSeconds);
        return info.IsFromOtherVersion
            ? Words.Of($"Aus einer anderen Version, Spielzeit {seconds / 60}:{seconds % 60:00}")
            : Words.Of($"Spielzeit {seconds / 60}:{seconds % 60:00}, {info.Fit} von {info.Men} einsatzfähig");
    }

    private static string When(DateTime time) =>
        time.Date == DateTime.Today ? Words.Of($"heute, {time:HH:mm}")
        : time.Date == DateTime.Today.AddDays(-1) ? Words.Of($"gestern, {time:HH:mm}")
        : $"{time:dd.MM.yyyy, HH:mm}";

    private string FreeName()
    {
        var number = 1;
        while (_games.Any(game => game.Name == Words.Of($"Spielstand {number}"))) number++;
        return Words.Of($"Spielstand {number}");
    }

    private void Pick(SavedGame game)
    {
        if (_save is not null) SaveAs(game.Name, game);
        else Load(game);
    }

    private void SaveAs(string name, SavedGame? replaced)
    {
        name = name.Trim();
        if (name.Length == 0) name = FreeName();
        if (!Try("Speichern", () => _save!(name, replaced))) return;
        _close();
    }

    private void Load(SavedGame game)
    {
        if (!Try("Laden", () => MatchLaunch.Next = MatchLaunch.Next with { Kind = MatchKind.Local, Loaded = SaveFiles.Load(game) })) return;
        GetTree().Paused = false;
        GetTree().ChangeSceneToFile(Main.Scene);
    }

    private void Delete(SavedGame game)
    {
        if (!Try("Löschen", () => SaveFiles.Delete(game))) return;
        _games.Remove(game);
        ShowGames();
    }

    /// <summary>Says on the screen what went wrong instead of losing the match over it.</summary>
    private bool Try(string what, Action act)
    {
        try
        {
            act();
            return true;
        }
        catch (Exception problem)
        {
            GD.PushWarning($"{what}: {problem}");
            _message.Text = Words.Of($"{what} fehlgeschlagen.") + " " + Words.Of(problem switch
            {
                SaveException { Problem: SaveProblem.OtherVersion } => "Der Spielstand stammt aus einer anderen Spielversion und lässt sich in dieser nicht fortsetzen.",
                SaveException => "Die Datei ist beschädigt.",
                IOException or UnauthorizedAccessException => "Auf die Datei kann nicht zugegriffen werden. Ist genug Platz auf der Festplatte?",
                _ => "Es ist ein unerwarteter Fehler aufgetreten.",
            });
            return false;
        }
    }
}
