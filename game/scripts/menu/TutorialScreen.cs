using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The lessons of the tutorial: the short way in, which ends in a first operation, and everything in full. Each can be played on its own.</summary>
public partial class TutorialScreen(Action close) : Control
{
    private const int RowHeight = 62;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var haze = new ColorRect { Color = new Color(MenuStyle.Paper, 0.94f) };
        AddChild(haze);
        haze.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new Heading("Tutorial", 108, MenuStyle.Ink) { Position = new Vector2(80, 64) });

        var list = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        AddChild(list);
        list.SetAnchorsPreset(LayoutPreset.FullRect);
        list.OffsetLeft = 83;
        list.OffsetRight = -80;
        list.OffsetTop = 230;
        list.OffsetBottom = -130;
        var rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 0);
        list.AddChild(rows);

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

        var back = new ChoiceEntry("Zurück", 20, close).Explain("Zurück zum Hauptmenü.");
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        back.OffsetLeft += 23;
        back.OffsetRight += 23;
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        close();
    }

    private static void AddHeading(Container rows, string text)
    {
        var heading = MenuStyle.Text(text, 18, MenuStyle.Ink);
        heading.VerticalAlignment = VerticalAlignment.Bottom;
        heading.CustomMinimumSize = new Vector2(0, rows.GetChildCount() == 0 ? 0 : 70);
        rows.AddChild(heading);
        rows.AddChild(new ColorRect { Color = MenuStyle.Ink, CustomMinimumSize = new Vector2(0, 2) });
    }

    private static ChoiceEntry AddRow(Container rows, string title, string summary, string help, string state, Action play)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, RowHeight) };
        var entry = new ChoiceEntry(title, 22, play, isAction: true) { SizeFlagsVertical = SizeFlags.ShrinkCenter }
            .Explain(help);
        // As wide as the longest title, so that the second column lines up.
        var first = new HBoxContainer { CustomMinimumSize = new Vector2(400, 0) };
        first.AddChild(entry);
        row.AddChild(first);
        var about = MenuStyle.Text(summary, 18, MenuStyle.FaintInk);
        about.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(about);
        row.AddChild(MenuStyle.Text(state, 18, MenuStyle.Ink));
        rows.AddChild(row);
        rows.AddChild(new ColorRect { Color = new Color(MenuStyle.Ink, 0.2f), CustomMinimumSize = new Vector2(0, 1) });
        return entry;
    }

    public static void Play(Node screen, Scenario lesson)
    {
        MatchLaunch.Next = MatchLaunch.Next with { Kind = MatchKind.Local, Scenario = lesson, Loaded = null };
        screen.GetTree().ChangeSceneToFile(Main.Scene);
    }
}
