using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Everything there is to learn: the short way in, which ends in a first operation, the lessons in full, and the book to look things up in.</summary>
public partial class LearnScreen(Action close) : MenuPage("Lernen", close)
{
    protected override void Fill()
    {
        var rows = AddColumn(0, 1, separation: 4, bottom: 36);

        // The way in is suggested first, then whatever has not been looked at yet.
        var next = LessonProgress.NextOnPath
            ?? (LessonProgress.HasPlayedOperation ? Tutorial.Details.FirstOrDefault(LessonProgress.IsDue) ?? Tutorial.Details.FirstOrDefault(lesson => !LessonProgress.IsDone(lesson)) ?? Tutorial.Path[0] : null);
        AddHeading(rows, "Einstieg");
        foreach (var lesson in Tutorial.Path) AddLesson(lesson);
        var first = AddRow(rows, FirstOperation.Title, FirstOperation.Summary, "Startet deine erste Operation. Deine eigenen Einstellungen bleiben, wie sie sind.",
            LessonProgress.HasPlayedOperation ? "Gespielt" : "", () => FirstOperation.Start(GetTree()));
        if (next is null) first.GrabFocus();
        AddHeading(rows, "Zum Nachlesen");
        AddRow(rows, "Nachschlagewerk", "Alles über Trupps, Waffen, Fahrzeuge, Gebäude, Befehle und Regeln, mit Zahlen.", "Öffnet das Nachschlagewerk. Im Gefecht findest du es im Menü.", "",
            () => Open(back => new ManualScreen(back)));
        AddHeading(rows, "Übungen zu allen Themen");
        foreach (var lesson in Tutorial.Details) AddLesson(lesson);

        void AddLesson(Scenario lesson)
        {
            var entry = AddRow(rows, lesson.Title, lesson.Summary, "Startet diesen Abschnitt.", LessonProgress.IsDone(lesson) ? "Geschafft" : LessonProgress.IsDue(lesson) ? "Empfohlen" : "", () => Play(this, lesson));
            if (lesson != next) return;
            entry.GrabFocus();
            BringIntoView(entry);
        }
    }

    /// <summary>The list follows the focus by itself, but not before it knows how long it is.</summary>
    private async void BringIntoView(Control entry)
    {
        for (var frame = 0; frame < 2; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (IsInstanceValid(entry) && entry.IsInsideTree() && entry.HasFocus()) entry.GetParent().GetParent().GetParent<ScrollContainer>().EnsureControlVisible(entry);
    }

    private static void AddHeading(Container rows, string text)
    {
        var heading = MenuStyle.Caption(text);
        heading.VerticalAlignment = VerticalAlignment.Bottom;
        heading.CustomMinimumSize = new Vector2(0, rows.GetChildCount() == 0 ? 26 : 52);
        rows.AddChild(heading);
    }

    private static RowEntry AddRow(Container rows, string title, string summary, string help, string state, Action play)
    {
        var row = new RowEntry(title, play, titleWidth: 340).With(summary).With(state, color: MenuStyle.Amber, width: 84).Explain(help);
        rows.AddChild(row);
        return row;
    }

    public static void Play(Node screen, Scenario lesson)
    {
        MatchLaunch.Next = MatchLaunch.Next with { Kind = MatchKind.Local, Scenario = lesson, Loaded = null };
        screen.GetTree().ChangeSceneToFile(Main.Scene);
    }
}
