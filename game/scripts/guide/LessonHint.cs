using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Names the lesson about a kind of troops when the player has it before him for the first time, on a small
/// plate below the clock. Each kind is named once and never again, each lesson at most once in a match, and none that is done.
/// </summary>
public partial class LessonHint(IGameSession session) : HudPlate(16, 12)
{
    private const float TextWidth = 380;
    private const double SecondsBeforeFirst = 6;
    private const double SecondsBetween = 45;
    private const double SecondsShown = 30;

    private readonly Label _title = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private readonly Label _text = MenuStyle.BattleText("", 14, MenuStyle.Light);
    private readonly HashSet<Scenario> _named = [];
    private double _untilNext = SecondsBeforeFirst;
    private double _left;

    /// <summary>
    /// Only in a match of the player's own. Lessons and missions explain things themselves, on the practice
    /// ground he has chosen the troops, and a replay or a picture is only looked at.
    /// </summary>
    public static bool IsWantedIn(IGameSession session) =>
        session.CanCommand && session is not LocalSession { Script: not null } && session.Current is { Sandbox: null } && !Inspection.IsWanted;

    /// <summary>True during a pause, when its title stands in the same place.</summary>
    public bool IsHeld { get; set; }

    public override void _Ready()
    {
        Visible = false;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 6);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.CustomMinimumSize = new Vector2(TextWidth, 0);
        rows.AddChild(_title);
        rows.AddChild(_text);
        rows.AddChild(new ChoiceEntry("Verstanden", 14, Close)
        {
            // The keys belong to the match.
            FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
        }.Explain("Schließt den Hinweis. Abschalten kannst du solche Hinweise unter „Einstellungen“, „Spiel“."));
        AddChild(rows);
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        Visible = _left > 0 && !IsHeld;
        if (IsHeld) return;
        if (_left > 0)
        {
            _left -= delta;
            return;
        }
        _untilNext -= delta;
        if (_untilNext > 0) return;
        _untilNext = 1;
        if (GameSettings.LessonHints.Pick(true, false)) Look();
    }

    private void Look()
    {
        foreach (var met in Encounters.In(session.Current, session.Player).Distinct())
        {
            if (LessonProgress.HasMet(met.Type) || Encounters.LessonFor(met.Type) is not { } lesson || LessonProgress.IsDone(lesson) || !_named.Add(lesson)) continue;
            LessonProgress.NoteMet(met.Type);
            var name = Words.Of(OperationText.NameOf(met.Type));
            _title.Text = met.IsEnemy ? Words.Of($"Zum ersten Mal beim Gegner: {name}") : Words.Of($"Zum ersten Mal dabei: {name}");
            _text.Text = Words.Of($"Mehr dazu zeigt dir die Übung „{lesson.Title}“. Du findest sie im Hauptmenü unter „Lernen“.");
            (_left, _untilNext) = (SecondsShown, SecondsBetween);
            return;
        }
    }

    private void Close() => _left = 0;
}
