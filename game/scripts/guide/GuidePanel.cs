using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The text of the script at the right edge: what is said, what is to do and how to go on.</summary>
public partial class GuidePanel(ScenarioRun run, Hud hud) : Control
{
    private const float TextWidth = 350;
    private const int Margin = 15;
    private const int Inset = 18;

    /// <summary>What the text takes from the right edge.</summary>
    public const float Width = TextWidth + 2 * Inset + Margin;

    private readonly VBoxContainer _content = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _place = MenuStyle.Caption("", 14);
    private readonly RichTextLabel _text = Paragraph(18, MenuStyle.Light);
    private readonly RichTextLabel _hint = Paragraph(16, MenuStyle.FaintLight);
    private readonly VBoxContainer _goals = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly HFlowContainer _actions = new() { MouseFilter = MouseFilterEnum.Ignore };

    private readonly HudPlate _plate = new(Inset, 16);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_plate);
        _plate.AddChild(_content);
        _content.AddThemeConstantOverride("separation", 14);
        _plate.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        _plate.GrowHorizontal = GrowDirection.Begin;
        _plate.OffsetLeft = -Width;
        _plate.OffsetRight = -Margin;
        _plate.OffsetTop = Margin;
        _goals.AddThemeConstantOverride("separation", 8);
        _actions.AddThemeConstantOverride("h_separation", 10);
        foreach (var part in new Control[] { _place, _text, _goals, _hint, _actions }) _content.AddChild(part);
    }

    /// <summary>Takes up another step or the end of the match.</summary>
    public void ShowStep()
    {
        Clear(_goals);
        Clear(_actions);
        _hint.Visible = false;
        _place.Text = Words.Of($"{run.Scenario.Title}, {run.Index + 1} von {run.Scenario.Steps.Count}");
        switch (run.Outcome)
        {
            case Outcome.Open:
                Say(_text, run.Step.Text);
                foreach (var goal in run.Step.Goals) _goals.AddChild(new GoalLine(goal, TextWidth));
                if (run.WaitsForPlayer) AddAction("Weiter", "Zum nächsten Schritt.", run.GoOn);
                else AddAction("Überspringen", "Lässt diesen Schritt aus.", run.GoOn, isFaint: true);
                break;
            case Outcome.Won:
                _place.Text = Words.Of($"{run.Scenario.Title}, geschafft");
                Say(_text, run.Scenario.WhenWon);
                if (Tutorial.After(run.Scenario) is { } next) AddAction(Words.Of($"Weiter: {next.Title}"), next.Summary, () => Play(next));
                else if (run.Scenario == Tutorial.Path[^1]) AddAction(Words.Of($"Weiter: {FirstOperation.Title}"), FirstOperation.Summary, () => FirstOperation.Start(GetTree()));
                AddAction("Hauptmenü", "Beendet diesen Abschnitt.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene), isFaint: true);
                break;
            default:
                Say(_text, run.Scenario.WhenLost);
                AddAction("Noch einmal", "Beginnt diesen Abschnitt von vorn.", () => Play(run.Scenario));
                AddAction("Hauptmenü", "Beendet diesen Abschnitt.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene), isFaint: true);
                break;
        }
    }

    public void Refresh()
    {
        for (var i = 0; i < _goals.GetChildCount(); i++) _goals.GetChild<GoalLine>(i).State = run.Goals[i];
        if (run.ShowsHint && !_hint.Visible) Say(_hint, run.Step.Hint!);
        _hint.Visible = run.ShowsHint;
        // Below the lists of an operation, however far they are folded out.
        _plate.OffsetTop = Mathf.Max(Margin, hud.CornerHeight + 8);
        _plate.ResetSize();
    }

    private void Play(Scenario scenario)
    {
        MatchLaunch.Next = MatchLaunch.Next with { Scenario = scenario, Loaded = null };
        GetTree().ChangeSceneToFile(Main.Scene);
    }

    private void AddAction(string text, string help, Action pressed, bool isFaint = false) => _actions.AddChild(
        new ChoiceEntry(text, isFaint ? 15 : 18, pressed, isFaint ? ButtonLook.Plate : ButtonLook.Main)
        {
            // The keys belong to the match.
            FocusMode = FocusModeEnum.None,
            SizeFlagsVertical = SizeFlags.ShrinkEnd,
        }.Explain(help));

    private static void Say(RichTextLabel label, string text) => label.Text = GuideText.Fill(text, "[b]{0}[/b]");

    private static RichTextLabel Paragraph(int size, Color color)
    {
        var label = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(TextWidth, 0),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontOverride("normal_font", MenuStyle.Regular);
        label.AddThemeFontOverride("bold_font", MenuStyle.Bold);
        label.AddThemeFontSizeOverride("normal_font_size", size);
        label.AddThemeFontSizeOverride("bold_font_size", size);
        label.AddThemeColorOverride("default_color", color);
        label.AddThemeConstantOverride("line_separation", 3);
        return label;
    }

    private static void Clear(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
