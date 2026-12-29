using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The text of the script at the right edge: what is said, what is to do and how to go on.</summary>
public partial class GuidePanel(ScenarioRun run, BattleViews views, Hud hud) : Control
{
    private const float TextWidth = 380;
    private const int Margin = 24;
    private const int Top = 64;

    /// <summary>What the text takes from the right edge.</summary>
    public const float Width = TextWidth + Margin;

    private readonly VBoxContainer _content = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _place = MenuStyle.BattleText("", 14, MenuStyle.FaintLight);
    private readonly RichTextLabel _text = Paragraph(18, MenuStyle.Light);
    private readonly RichTextLabel _hint = Paragraph(16, MenuStyle.FaintLight);
    private readonly VBoxContainer _goals = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly HFlowContainer _actions = new() { MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>The second one is for the map, whose paper is far brighter than the ground.</summary>
    private readonly TextureRect[] _shades = [Shade(), Shade()];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        foreach (var shade in _shades)
        {
            AddChild(shade);
            shade.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        }

        AddChild(_content);
        _content.AddThemeConstantOverride("separation", 14);
        _content.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        _content.GrowHorizontal = GrowDirection.Begin;
        _content.OffsetLeft = -(Margin + TextWidth);
        _content.OffsetRight = -Margin;
        _content.OffsetTop = Top;
        _goals.AddThemeConstantOverride("separation", 8);
        _actions.AddThemeConstantOverride("h_separation", 28);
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
        _content.OffsetTop = Mathf.Max(Top, hud.CornerHeight + 20);
        // Just large enough to carry the text, however long it is.
        _shades[0].OffsetLeft = -(TextWidth + 340);
        _shades[1].OffsetLeft = -(TextWidth + 140);
        foreach (var shade in _shades) shade.OffsetBottom = Mathf.Max(360, _content.OffsetTop - Top + _content.Size.Y * 1.5f + 160);
        _shades[1].Modulate = new Color(Colors.White, views.Share);
    }

    private void Play(Scenario scenario)
    {
        MatchLaunch.Next = MatchLaunch.Next with { Scenario = scenario, Loaded = null };
        GetTree().ChangeSceneToFile(Main.Scene);
    }

    private void AddAction(string text, string help, Action pressed, bool isFaint = false) => _actions.AddChild(
        new ChoiceEntry(text, isFaint ? 16 : 20, pressed, isLight: true, isAction: !isFaint)
        {
            // The keys belong to the match.
            FocusMode = FocusModeEnum.None,
            SizeFlagsVertical = SizeFlags.ShrinkEnd,
            Chosen = !isFaint,
        }.Explain(help));

    private static TextureRect Shade() =>
        MenuStyle.Fade(MenuStyle.Night, [0, 0.62f, 1], [0.88f, 0.7f, 0], new Vector2(1, 0), Vector2.Zero, radial: true);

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
        label.AddThemeConstantOverride("outline_size", 5);
        label.AddThemeColorOverride("font_outline_color", new Color(MenuStyle.Night, 0.45f));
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
