using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Godot;

namespace Bounding.Game;

/// <summary>Whose work is in the game and under which terms. Most licences ask for their full text to come with the game.</summary>
public partial class LicenceScreen(Action close) : MenuPage("Lizenzen", close)
{
    private const float ListShare = 0.24f;

    /// <summary>Some texts are as long as a book. In pieces of this size the page fills up without holding up the game.</summary>
    private const int LettersPerPiece = 3000;

    private VBoxContainer _list = null!;
    private VBoxContainer _page = null!;
    private readonly Queue<Label> _waiting = [];

    protected override void Fill()
    {
        _list = AddColumn(0, ListShare, separation: 3, bottom: 36);
        _page = AddColumn(ListShare, 1, separation: 14, bottom: 36);
        AddTab("Klänge", "Wer die Aufnahmen gemacht hat.", ShowRecordings);
        AddTab("Mit KI erzeugt", "Was im Spiel nicht von Menschen stammt.", ShowGenerated);
        AddTab("Schrift", "Die Schrift im ganzen Spiel.", () =>
        {
            Say("Die Texte im Spiel stehen in Barlow Semi Condensed, der Name und die großen Titel in Sofia Sans Extra Condensed.");
            Quote(ReadResource("license.Barlow"));
            Quote(ReadResource("license.SofiaSans"));
        });
        AddTab("Spiel-Engine", "Godot und alles, was darin steckt.", ShowEngine);
        AddTab("Weitere Programme", "Was das Spiel sonst noch zum Laufen braucht.", ShowLibraries);

        var first = _list.GetChild<ChoiceEntry>(0);
        first.EmitSignal(BaseButton.SignalName.Pressed);
        first.GrabFocus();
    }

    public override void _Process(double delta)
    {
        if (_waiting.TryDequeue(out var label)) _page.AddChild(label);
    }

    public override void _ExitTree() => Forget();

    private void Forget()
    {
        while (_waiting.TryDequeue(out var label)) label.Free();
    }

    private void AddTab(string name, string help, Action show)
    {
        ChoiceEntry tab = null!;
        tab = new ChoiceEntry(name, 19, () =>
        {
            foreach (var other in _list.GetChildren()) ((ChoiceEntry)other).Chosen = other == tab;
            Forget();
            foreach (var part in _page.GetChildren()) part.QueueFree();
            ToTop(_page);
            show();
        }, ButtonLook.Line).Explain(help);
        _list.AddChild(tab);
    }

    private void ShowRecordings()
    {
        Say("Schüsse, Explosionen, Motoren und Schritte sind aus echten Aufnahmen gemischt. Wer sie gemacht hat, hat sie für alle freigegeben (CC0 1.0). Vielen Dank dafür!");
        var lines = new StringBuilder();
        foreach (var author in Recording.Read(ReadResource("recordings.md")).GroupBy(recording => recording.Author).OrderBy(author => author.Key, StringComparer.OrdinalIgnoreCase))
        {
            lines.Append(author.Key).Append('\n');
            foreach (var recording in author) lines.Append("    ").Append(recording.Title.Length > 0 ? $"{recording.Title}, " : "").Append(recording.Source).Append('\n');
        }
        Quote(lines.ToString());
        Quote("creativecommons.org/publicdomain/zero/1.0");
    }

    private void ShowGenerated()
    {
        Say("Die Stimmen der Soldaten, der Funk und der Sprecher im Tutorial sind mit KI erzeugt. Kein Mensch hat sie eingesprochen.");
        Quote("Eleven v4 (ElevenLabs), Higgsfield");
        Say("Auch das Modell der Soldaten ist mit KI erzeugt.");
        Quote("Seedream, Meshy, Higgsfield");
    }

    private void ShowEngine()
    {
        Say("Bounding läuft mit der Godot Engine. Darunter steht ihre Lizenz, danach kommen die Programme, die in ihr stecken.");
        Quote(Engine.GetLicenseText());
        var parts = new StringBuilder();
        foreach (var component in Engine.GetCopyrightInfo())
        {
            parts.Append('\n').Append(component["name"]).Append('\n');
            foreach (var part in component["parts"].AsGodotArray<Godot.Collections.Dictionary>())
            {
                foreach (var holder in part["copyright"].AsStringArray()) parts.Append("    © ").Append(holder).Append('\n');
                parts.Append("    ").Append(part["license"]).Append('\n');
            }
        }
        Quote(parts.ToString());
        foreach (var (name, text) in Engine.GetLicenseInfo())
        {
            Caption(name.AsString());
            Quote(text.AsString());
        }
    }

    private void ShowLibraries()
    {
        Say("Damit laufen die Regeln des Spiels und die Verbindung im Mehrspieler.");
        foreach (var name in new[] { "LiteNetLib", "Mono.Nat" })
        {
            Caption(name);
            Quote(ReadResource("license." + name));
        }
        Caption(".NET");
        Quote(ReadResource("license.dotnet"));
        Quote(ReadResource("license.dotnet-notices"));
    }

    private void Say(string text) => _waiting.Enqueue(Paragraph(text, 18, MenuStyle.Light));

    private void Caption(string text) => AddOriginal(Paragraph(text, 18, MenuStyle.Light, isBold: true));

    private void Quote(string text)
    {
        var piece = new StringBuilder();
        foreach (var paragraph in text.ReplaceLineEndings("\n").Trim().Split("\n\n"))
        {
            if (piece.Length > 0) piece.Append("\n\n");
            piece.Append(paragraph);
            if (piece.Length >= LettersPerPiece) Finish();
        }
        if (piece.Length > 0) Finish();

        void Finish()
        {
            AddOriginal(Paragraph(piece.ToString(), 14, MenuStyle.FaintLight));
            piece.Clear();
        }
    }

    /// <summary>Names and licences stay as they were written.</summary>
    private void AddOriginal(Label label)
    {
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _waiting.Enqueue(label);
    }

    private static string ReadResource(string name)
    {
        using var stream = typeof(LicenceScreen).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
