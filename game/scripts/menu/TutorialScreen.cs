using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The lessons of the tutorial. Each can be played on its own; the first one not yet finished is suggested.</summary>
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

        var next = Tutorial.Lessons.FirstOrDefault(lesson => !LessonProgress.IsDone(lesson)) ?? Tutorial.Lessons[0];
        foreach (var lesson in Tutorial.Lessons)
        {
            var entry = AddRow(rows, lesson);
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

    private ChoiceEntry AddRow(Container rows, Scenario lesson)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, RowHeight) };
        var entry = new ChoiceEntry(lesson.Title, 22, () => Play(lesson), isAction: true) { SizeFlagsVertical = SizeFlags.ShrinkCenter }
            .Explain("Startet diesen Abschnitt.");
        // As wide as the longest title, so that the second column lines up.
        var first = new HBoxContainer { CustomMinimumSize = new Vector2(400, 0) };
        first.AddChild(entry);
        row.AddChild(first);
        var summary = MenuStyle.Text(lesson.Summary, 18, MenuStyle.FaintInk);
        summary.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(summary);
        row.AddChild(MenuStyle.Text(LessonProgress.IsDone(lesson) ? "Geschafft" : "", 18, MenuStyle.Ink));
        rows.AddChild(row);
        rows.AddChild(new ColorRect { Color = new Color(MenuStyle.Ink, 0.2f), CustomMinimumSize = new Vector2(0, 1) });
        return entry;
    }

    private void Play(Scenario lesson)
    {
        MatchLaunch.Next = MatchLaunch.Next with { Kind = MatchKind.Local, Scenario = lesson, Loaded = null };
        GetTree().ChangeSceneToFile(Main.Scene);
    }
}
