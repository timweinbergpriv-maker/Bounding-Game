using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The list of saved matches, either to go on with one or to save the running match. In the main menu the recorded matches stand below them.</summary>
public partial class SavesScreen : MenuPage
{
    private const int LongestName = 40;

    private readonly Action<string, SavedGame?>? _save;
    private readonly Func<bool> _losesMatch;
    private VBoxContainer _rows = null!;
    private List<SavedGame> _games = [];
    private RowEntry? _firstUsable;

    private SavesScreen(Action close, Action<string, SavedGame?>? save, Func<bool> losesMatch) : base(save is null ? "Laden" : "Speichern", close) =>
        (_save, _losesMatch) = (save, losesMatch);

    /// <param name="losesMatch">Whether a match is running that would be lost by loading another one.</param>
    public static SavesScreen ToLoad(Action close, Func<bool>? losesMatch = null) => new(close, null, losesMatch ?? (() => false));

    public static SavesScreen ForTitle(Action close) => new(close, null, () => false) { IsTab = true };

    /// <param name="save">Saves under a name, in place of an older match if given.</param>
    public static SavesScreen ToSave(Action<string, SavedGame?> save, Action close) => new(close, save, () => false);

    protected override void Fill()
    {
        // What the game saves by itself is not to be written over by hand.
        _games = [.. SaveFiles.List().Where(game => _save is null || game.Kind == SaveKind.Named)];
        var column = AddColumn(0, 1, _save is null ? Top : Top + 76, separation: 0, bottom: 90);
        if (IsTab) AddHeading("Gespeicherte Spiele", 26);
        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", 4);
        column.AddChild(_rows);
        ShowGames();
        if (IsTab)
        {
            AddHeading("Wiederholungen", 60);
            var recorded = new ReplayList(problem => Message.Text = problem);
            column.AddChild(recorded);
            if (_firstUsable is null) recorded.First?.GrabFocus();
        }
        if (_save is null) _firstUsable?.GrabFocus();
        else AddNewRow();

        void AddHeading(string text, float height)
        {
            var heading = MenuStyle.Caption(text);
            heading.VerticalAlignment = VerticalAlignment.Bottom;
            heading.CustomMinimumSize = new Vector2(0, height);
            column.AddChild(heading);
            column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore });
        }
    }

    private void ShowGames()
    {
        foreach (var row in _rows.GetChildren()) row.QueueFree();
        foreach (var game in _games) AddRow(game);
        if (_games.Count == 0 && _save is null)
            _rows.AddChild(MenuStyle.Text("Noch kein Spielstand. Im Spiel mit Esc das Menü öffnen und „Speichern“ wählen.", 18, MenuStyle.FaintLight));
    }

    private void AddNewRow()
    {
        var name = new LineEdit
        {
            Text = FreeName(),
            PlaceholderText = "Name",
            MaxLength = LongestName,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SelectAllOnFocus = true,
        };
        MenuStyle.Dress(name, 20);
        name.TextSubmitted += _ => SaveAs(name.Text, null);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(name);
        row.AddChild(new MenuEntry("Neu speichern", () => SaveAs(name.Text, null), isMain: true, height: 48).Fitted().Explain("Speichert das Spiel unter dem Namen links."));
        AddChild(row);
        row.SetAnchorsPreset(LayoutPreset.TopWide);
        (row.OffsetLeft, row.OffsetRight, row.OffsetTop) = (Left, -Right - 14, Top);
        name.GrabFocus();
    }

    private void AddRow(SavedGame game)
    {
        // Saving over a match that can no longer be used is fine, loading it is not.
        var isUsable = _save is not null || game.Info is { IsLoadable: true };
        ChoiceEntry delete = null!;
        var askDelete = new SecondClick(() => delete, () => "Wirklich löschen?");
        // As wide as the question, so that asking it moves nothing.
        delete = new ChoiceEntry("Löschen", 16, () => askDelete.Press(() => Delete(game))) { CustomMinimumSize = new Vector2(160, 0) }.Explain("Löscht diesen Spielstand für immer.");
        askDelete.Watch();

        RowEntry entry = null!;
        var ask = new SecondClick(() => entry, () => _save is not null ? Words.Of($"„{game.Name}“ überschreiben?")
            : _losesMatch() ? Words.Of("Laden? Was nicht gespeichert ist, geht verloren.") : null);
        entry = new RowEntry(game.Name, isUsable ? () => ask.Press(() => Pick(game)) : null, titleWidth: 480) { AutoTranslateMode = AutoTranslateModeEnum.Disabled }
            .With(Describe(game.Info)).With(When(game.Info?.SavedAt ?? game.ChangedAt), 170).With(delete)
            .Explain(_save is not null ? "Überschreibt diesen Spielstand mit dem jetzigen Stand." : isUsable ? "Lädt diesen Spielstand. Das Spiel beginnt in der Pause." : "Dieser Spielstand lässt sich nicht mehr laden.");
        ask.Watch();
        if (isUsable) _firstUsable ??= entry;
        _rows.AddChild(entry);
    }

    internal static string Describe(SaveInfo? info)
    {
        if (info is null) return "Beschädigt, lässt sich nicht laden";
        if (!info.IsLoadable) return "Aus einer älteren Version, lässt sich nicht mehr laden";
        var seconds = (int)(info.Tick * Simulation.TickSeconds);
        return info.IsFromOtherVersion
            ? Words.Of($"Aus einer anderen Version, Spielzeit {seconds / 60}:{seconds % 60:00}")
            : Words.Of($"Spielzeit {seconds / 60}:{seconds % 60:00}, {info.Fit} von {info.Men} einsatzfähig");
    }

    internal static string When(DateTime time) =>
        time.Date == DateTime.Today ? Words.Of($"heute, {time:HH:mm}")
        : time.Date == DateTime.Today.AddDays(-1) ? Words.Of($"gestern, {time:HH:mm}")
        : Words.IsGerman ? $"{time:dd.MM.yyyy, HH:mm}"
        : time.ToString("d MMM yyyy, HH:mm", Words.Culture);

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
        Close();
    }

    private void Load(SavedGame game)
    {
        Try("Laden", () => SaveFiles.GoOn(GetTree(), game));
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
            Message.Text = Words.Of($"{what} fehlgeschlagen.") + " " + Words.Of(SaveFiles.Explain(problem));
            return false;
        }
    }
}
