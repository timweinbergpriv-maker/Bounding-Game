using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Leads through a mission of the campaign: what is to do at the right edge, places on the ground, and what
/// is said over the radio as text below the upper edge, where the overlay leaves room. How to do it, nobody tells the player.
/// </summary>
public partial class MissionView(ScenarioRun run, IGameSession session, CameraRig camera, BattleViews views, Radio radio) : CanvasLayer
{
    private const int Margin = 24;
    private const int Top = 64;
    private const float TextWidth = 340;
    private const float SubtitleWidth = 800;
    private const int SubtitleTop = 118;

    private const double LeastSeconds = 3.5;
    private const double SecondsPerSign = 0.065;
    private const float SecondsWorthShowing = 14;
    private const double SecondsAfterVoice = 0.8;

    private readonly VBoxContainer _content = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _status = MenuStyle.BattleText("", 20, MenuStyle.Light, bold: true);
    private readonly Label _text = MenuStyle.BattleText("", 17, MenuStyle.FaintLight);
    private readonly VBoxContainer _goals = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly HBoxContainer _actions = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly VBoxContainer _subtitle = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _speaker = MenuStyle.BattleText("", 17, MenuStyle.FaintLight, bold: true);
    private readonly Label _line = MenuStyle.BattleText("", 21, MenuStyle.Light);
    private readonly Queue<SpokenLine> _waiting = [];
    private readonly SquadNames _names = new(session);
    private GuideMarks _marks = null!;
    private TextureRect _shade = null!;
    private int _heard;
    private double _untilNextLine;
    private (SpokenLine Line, double Length)? _announced;
    private bool _canLeave;

    private int Now => session.Current.Tick;

    public override void _Ready()
    {
        // Above the ground and the map, below the overlay.
        Layer = 0;
        _marks = new GuideMarks(session.Map, camera, views) { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_marks);
        _marks.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var overlay = new CanvasLayer { Layer = 1 };
        AddChild(overlay);
        _shade = MenuStyle.Fade(MenuStyle.Night, [0, 0.62f, 1], [0.8f, 0.6f, 0], new Vector2(1, 0), Vector2.Zero, radial: true);
        overlay.AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        overlay.AddChild(_content);
        _content.AddThemeConstantOverride("separation", 10);
        _content.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _content.GrowHorizontal = Control.GrowDirection.Begin;
        _content.OffsetLeft = -(Margin + TextWidth);
        _content.OffsetRight = -Margin;
        _content.OffsetTop = Top;
        _goals.AddThemeConstantOverride("separation", 8);
        _actions.AddThemeConstantOverride("separation", 28);
        _status.AutowrapMode = _text.AutowrapMode = _line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = _text.CustomMinimumSize = new Vector2(TextWidth, 0);
        foreach (var part in new Control[] { MenuStyle.BattleText(run.Scenario.Title, 14, MenuStyle.FaintLight), _status, _text, _goals, _actions }) _content.AddChild(part);

        overlay.AddChild(_subtitle);
        _subtitle.AddThemeConstantOverride("separation", 0);
        _subtitle.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        (_subtitle.OffsetLeft, _subtitle.OffsetRight, _subtitle.OffsetTop, _subtitle.OffsetBottom) = (-SubtitleWidth / 2, SubtitleWidth / 2, SubtitleTop, SubtitleTop);
        _speaker.HorizontalAlignment = _line.HorizontalAlignment = HorizontalAlignment.Center;
        // Said over ground of any colour, so the edge has to be stronger than usual.
        foreach (var label in new[] { _speaker, _line }) (label.LabelSettings.OutlineSize, label.LabelSettings.OutlineColor) = (9, new Color(MenuStyle.Night, 0.8f));
        _subtitle.AddChild(_speaker);
        _subtitle.AddChild(_line);

        // Whatever was said before the match was saved has been read.
        _heard = run.Lines.Count;
        views.RoomForText = TextWidth + Margin;
        run.Changed += Follow;
        Follow();
    }

    public override void _ExitTree() => run.Changed -= Follow;

    public override void _Process(double delta)
    {
        run.Update(new PlayerView(), (float)delta);
        _status.Text = run.Status;
        for (var i = 0; i < _goals.GetChildCount(); i++) _goals.GetChild<GoalLine>(i).State = run.Goals[i];
        if (_canLeave != run.CanLeave) ShowActions();
        _marks.Show([.. run.Marks]);
        _shade.OffsetLeft = -(TextWidth + 300);
        _shade.OffsetBottom = Mathf.Max(260, _content.Size.Y * 1.5f + 130);
        ShowLines(delta);
    }

    private void ShowLines(double delta)
    {
        for (; _heard < run.Lines.Count; _heard++) _waiting.Enqueue(run.Lines[_heard]);
        _untilNextLine -= delta;
        if (_announced is { } announced)
        {
            // The text comes with the voice, and that has to wait until the channel is free.
            if (radio.IsAnnouncing) return;
            _announced = null;
            Show(announced.Line, announced.Length);
        }
        if (_untilNextLine > 0) return;
        SpokenLine? line;
        // In a hot moment much is said at once. What has waited too long is only in the list of the radio.
        do _waiting.TryDequeue(out line);
        while (line is not null && (Now - line.Tick) * Simulation.TickSeconds > SecondsWorthShowing);
        _subtitle.Visible = false;
        if (line is null) return;
        if (MissionVoices.OverRadio(line.Speaker, line.Text) is not { } recording)
        {
            Show(line, 0);
            return;
        }
        radio.Announce(recording);
        _announced = (line, recording.GetLength() + SecondsAfterVoice);
    }

    private void Show(SpokenLine line, double leastSeconds)
    {
        _subtitle.Visible = true;
        (_speaker.Text, _line.Text) = (WhoIs(line), line.Text);
        _untilNextLine = Math.Max(Math.Max(LeastSeconds, leastSeconds), line.Text.Length * SecondsPerSign);
    }

    /// <summary>The name alone says nothing to someone who hears it for the first time, so the squad or the post stands beside it.</summary>
    private string WhoIs(SpokenLine line)
    {
        if (line.SquadId is { } squad && _names.TryGetValue(squad, out var callSign)) return Words.Of($"{line.Speaker}, Trupp {callSign}");
        return line.Role is { } role ? Words.Of($"{line.Speaker}, {role}") : line.Speaker;
    }

    private void Follow()
    {
        foreach (var goal in _goals.GetChildren())
        {
            _goals.RemoveChild(goal);
            goal.QueueFree();
        }
        if (run.Outcome == Outcome.Open)
        {
            _text.Text = run.Step.Text;
            foreach (var goal in run.Step.Goals) _goals.AddChild(new GoalLine(goal, TextWidth));
        }
        else
        {
            var ending = run.Ending!;
            _text.Text = ending.Success == Success.Failed ? Words.Of($"{ending.Title}. {ending.Text}") : ending.Text;
            if (ending.Platoon is { } platoon)
            {
                CampaignFile.Finish(run.Scenario, run.Platoon!, platoon);
                CampaignFile.Latest = (run.Scenario, run.Platoon!, ending);
            }
        }
        ShowActions();
    }

    private void ShowActions()
    {
        _canLeave = run.CanLeave;
        foreach (var action in _actions.GetChildren())
        {
            _actions.RemoveChild(action);
            action.QueueFree();
        }
        if (_canLeave) AddAction("Abrücken", "Beendet den Einsatz. Wer dann noch nicht am Sägewerk ist, bleibt zurück und gilt als vermisst.", run.GoOn);
        if (run.Outcome == Outcome.Open) return;
        if (run.Outcome == Outcome.Won && run.Ending!.Platoon is not null)
        {
            AddAction("Weiter", "Zeigt, wie der Tag endet.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene));
            return;
        }
        AddAction("Noch einmal", "Beginnt den Einsatz von vorn, mit demselben Zug.", () =>
        {
            MatchLaunch.Next = MatchLaunch.Next with { Scenario = run.Scenario, Platoon = run.Platoon, Loaded = null };
            GetTree().ChangeSceneToFile(Main.Scene);
        });
        AddAction("Hauptmenü", "Beendet den Einsatz.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene));
    }

    private void AddAction(string text, string help, Action pressed) => _actions.AddChild(
        new ChoiceEntry(text, 20, pressed, isLight: true, isAction: true)
        {
            // The keys belong to the match.
            FocusMode = Control.FocusModeEnum.None,
            Chosen = true,
        }.Explain(help));
}
