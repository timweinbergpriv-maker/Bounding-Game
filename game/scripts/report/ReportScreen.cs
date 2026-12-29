using System;
using System.IO;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Where the player describes an error and gets a file about it. What will be in it stands beside.</summary>
/// <param name="session">The running match, if there is one.</param>
/// <param name="capture">Takes hold of the running match for the file. Without it the latest saved one goes in.</param>
public partial class ReportScreen(Action close, IGameSession? session = null, Func<CapturedMatch>? capture = null) : MenuPage("Fehler melden", close)
{
    private readonly TextEdit _words = new() { CustomMinimumSize = new Vector2(0, 170), WrapMode = TextEdit.LineWrappingMode.Boundary, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly Label _preview = Paragraph("", 14, MenuStyle.FaintLight);
    private readonly Label _message = Paragraph("", 18, MenuStyle.Light, isBold: true);
    private readonly Setting _withMatch = new("", "", ["Ja", "Nein"], 0, "Mit dem Spielstand lässt sich der Fehler meistens nachstellen. Er enthält nur die Partie.");
    private ChoiceEntry? _show;
    private string _path = "";

    protected override void Fill()
    {
        var left = AddColumn(0, 0.5f, separation: 14);
        if (RunLog.WasCutOff) left.AddChild(Paragraph("Das Spiel wurde beim letzten Mal unerwartet beendet.", 18, MenuStyle.Light, isBold: true));
        left.AddChild(Paragraph("Was ist passiert, und was hast du kurz davor gemacht?", 18, MenuStyle.Light));
        foreach (var state in new[] { "normal", "focus" })
            _words.AddThemeStyleboxOverride(state, new StyleBoxFlat
            {
                BgColor = MenuStyle.Row, BorderColor = state == "focus" ? MenuStyle.Amber : MenuStyle.Line, BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
                ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10,
            });
        foreach (var part in new[] { "font_color", "caret_color", "font_selected_color" }) _words.AddThemeColorOverride(part, MenuStyle.Light);
        _words.AddThemeColorOverride("selection_color", new Color(MenuStyle.Light, 0.16f));
        _words.AddThemeFontOverride("font", MenuStyle.Regular);
        _words.AddThemeFontSizeOverride("font_size", 18);
        _words.TextChanged += Refresh;
        left.AddChild(_words);

        var saved = SaveFiles.List().FirstOrDefault(game => game.Info is not null);
        if (capture is not null || saved is not null)
        {
            var row = new HBoxContainer();
            var name = MenuStyle.Text(capture is not null ? "Diese Partie beilegen" : "Letzten Spielstand beilegen", 18, MenuStyle.Light);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(name);
            row.AddChild(new ChoiceRow(_withMatch, 16, choice => _withMatch.Choice = choice));
            left.AddChild(row);
        }
        left.AddChild(Paragraph("Das Spiel verschickt nichts. Du bekommst eine Datei und entscheidest selbst, wem du sie gibst. Dein Benutzername und "
            + "Adressen aus dem Netzwerk werden vorher entfernt.", 16, MenuStyle.FaintLight));
        left.AddChild(_message);
        _show = new ChoiceEntry("Datei im Ordner zeigen", 17, () => OS.ShellShowInFileManager(_path)) { Visible = false, SizeFlagsHorizontal = SizeFlags.ShrinkBegin }
            .Explain("Öffnet den Ordner, in dem der Bericht liegt.");
        left.AddChild(_show);

        var right = AddColumn(0.5f, 1, separation: 10);
        right.AddChild(Paragraph("Das steht im Bericht, dazu kommen die Protokolle der letzten beiden Starts:", 16, MenuStyle.Light));
        // The report itself stays German, for those who read it.
        _preview.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        right.AddChild(_preview);
        Refresh();

        AddMain("Bericht erstellen", "Schreibt alles in eine Datei auf deinem Rechner.", () => Create(saved));
        _words.GrabFocus();
    }

    private void Refresh() => _preview.Text = ErrorReport.Compose(_words.Text, session);

    /// <summary>After an error the match itself may be beyond saving. Then the latest file has to do.</summary>
    private CapturedMatch? TryCapture()
    {
        try
        {
            return capture?.Invoke();
        }
        catch (Exception problem)
        {
            GD.PushWarning($"Partie nicht für den Bericht gesichert: {problem.Message}");
            return null;
        }
    }

    private void Create(SavedGame? saved)
    {
        try
        {
            var running = _withMatch.Choice == 0 ? TryCapture() : null;
            Action<Stream>? match = _withMatch.Choice != 0 ? null
                : running is not null ? running.Write
                : saved is not null ? file =>
                {
                    using var source = File.OpenRead(saved.Path);
                    source.CopyTo(file);
                }
                : null;
            _path = ErrorReport.Write(ErrorReport.Compose(_words.Text, session), match);
            RunLog.Settle();
            _message.Text = Words.Of($"Fertig: {Path.GetFileName(_path)}");
            _show!.Visible = true;
            _show.GrabFocus();
        }
        catch (Exception problem)
        {
            GD.PushWarning($"Fehlerbericht: {problem}");
            _message.Text = "Der Bericht ließ sich nicht schreiben. Ist genug Platz auf der Festplatte?";
        }
    }
}
