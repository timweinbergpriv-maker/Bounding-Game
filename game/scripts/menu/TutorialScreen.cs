using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The lessons of the tutorial: the short way in, which ends in a first operation, and everything in full. Each can be played on its own.</summary>
public partial class TutorialScreen(Action close) : MenuPage("Tutorial", close)
{
    protected override void Fill()
    {
        var rows = AddColumn(0, 1, separation: 4, bottom: 36);

        // The way in is suggested first, then whatever has not been looked at yet.
        var next = LessonProgress.NextOnPath
            ?? (LessonProgress.HasPlayedOperation ? Tutorial.Details.FirstOrDefault(lesson => !LessonProgress.IsDone(lesson)) ?? Tutorial.Path[0] : null);
        AddHeading(rows, "Einstieg, der Reihe nach");
        foreach (var lesson in Tutorial.Path) AddLesson(lesson);
        var first = AddRow(rows, FirstOperation.Title, FirstOperation.Summary, "Startet deine erste Operation. Deine eigenen Einstellungen bleiben, wie sie sind.",
            LessonProgress.HasPlayedOperation ? "Gespielt" : "", () => FirstOperation.Start(GetTree()));
        if (next is null) first.GrabFocus();
        AddHeading(rows, "Zum Nachholen, wenn du mehr wissen willst");
        foreach (var lesson in Tutorial.Details) AddLesson(lesson);

        void AddLesson(Scenario lesson)
        {
            var entry = AddRow(rows, lesson.Title, lesson.Summary, "Startet diesen Abschnitt.", LessonProgress.IsDone(lesson) ? "Geschafft" : "", () => Play(this, lesson));
            if (lesson == next) entry.GrabFocus();
        }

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
        var row = new RowEntry(title, play, titleWidth: 340).With(summary).With(state, color: MenuStyle.Amber, width: 70).Explain(help);
        rows.AddChild(row);
        return row;
    }

    public static void Play(Node screen, Scenario lesson)
    {
        MatchLaunch.Next = MatchLaunch.Next with { Kind = MatchKind.Local, Scenario = lesson, Loaded = null };
        screen.GetTree().ChangeSceneToFile(Main.Scene);
    }
}
