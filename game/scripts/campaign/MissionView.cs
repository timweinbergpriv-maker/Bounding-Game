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
    private const int Margin = 15;
    private const int Inset = 18;
    private const float TextWidth = 340;
    private const float SubtitleWidth = 640;
    private const int SubtitleTop = 118;
    private const int SubtitleInset = 20;

    private const double LeastSeconds = 3.5;
    private const double SecondsPerSign = 0.065;
    private const float SecondsWorthShowing = 14;
    private const double SecondsAfterVoice = 0.8;

    private readonly VBoxContainer _content = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _status = MenuStyle.BattleText("", 20, MenuStyle.Light, bold: true);
    private readonly Label _text = MenuStyle.BattleText("", 17, MenuStyle.FaintLight);
    private readonly VBoxContainer _goals = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _doubt = MenuStyle.BattleText("", 17, MenuStyle.Amber);
    private readonly HFlowContainer _actions = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly VBoxContainer _subtitle = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _speaker = MenuStyle.Caption("", 14, MenuStyle.Amber);
    private readonly Label _line = MenuStyle.Text("", 20, MenuStyle.Light);
    private readonly Queue<SpokenLine> _waiting = [];
    private readonly SquadNames _names = new(session);
    private GuideMarks _marks = null!;
    private readonly HudPlate _plate = new(Inset, 14);
    private int _heard;
    private double _untilNextLine;
    private (SpokenLine Line, double Length)? _announced;
    private bool _canLeave;
    private int _offered;

    /// <summary>What the player wants to do and has been asked about once more.</summary>
    private MissionAction? _doubted;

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
        overlay.AddChild(_plate);
        _plate.AddChild(_content);
        _content.AddThemeConstantOverride("separation", 10);
        _plate.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _plate.GrowHorizontal = Control.GrowDirection.Begin;
        _plate.OffsetLeft = -(Margin + TextWidth + 2 * Inset);
        _plate.OffsetRight = -Margin;
        _plate.OffsetTop = Margin;
        _goals.AddThemeConstantOverride("separation", 8);
        // One below the other when there are too many for one row.
        _actions.AddThemeConstantOverride("h_separation", 8);
        _actions.AddThemeConstantOverride("v_separation", 8);
        _status.AutowrapMode = _text.AutowrapMode = _doubt.AutowrapMode = _line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = _text.CustomMinimumSize = _doubt.CustomMinimumSize = new Vector2(TextWidth, 0);
        foreach (var part in new Control[] { MenuStyle.Caption(run.Scenario.Title, 14), _status, _text, _goals, _doubt, _actions }) _content.AddChild(part);

        var plate = HudPlate.Under(_subtitle, SubtitleInset, 10);
        // The plate goes when nobody speaks.
        _subtitle.VisibilityChanged += () => plate.Visible = _subtitle.Visible;
        plate.MouseFilter = Control.MouseFilterEnum.Ignore;
        overlay.AddChild(plate);
        _subtitle.AddThemeConstantOverride("separation", 0);
        plate.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        plate.GrowHorizontal = Control.GrowDirection.Both;
        plate.OffsetTop = plate.OffsetBottom = SubtitleTop;
        _speaker.HorizontalAlignment = _line.HorizontalAlignment = HorizontalAlignment.Center;
        _subtitle.AddChild(_speaker);
        _subtitle.AddChild(_line);

        // Whatever was said before the match was saved has been read.
        _heard = run.Lines.Count;
        views.RoomForText = TextWidth + 2 * Inset + Margin;
        run.Changed += Follow;
        Follow();
    }

    public override void _ExitTree() => run.Changed -= Follow;

    public override void _Process(double delta)
    {
        run.Update(new PlayerView(), (float)delta);
        // Beside the text of the mission, also in a small window or with large letters.
        var free = _plate.GetViewportRect().Size.X - 2 * (Margin + TextWidth + 2 * Inset + Margin) - 2 * SubtitleInset;
        _line.CustomMinimumSize = new Vector2(Mathf.Min(SubtitleWidth, free), 0);
        _status.Text = run.Status;
        for (var i = 0; i < _goals.GetChildCount(); i++) _goals.GetChild<GoalLine>(i).State = run.Goals[i];
        if (_canLeave != run.CanLeave || _offered != run.Actions.Count) ShowActions();
        _marks.Show([.. run.Marks]);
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
        _offered = run.Actions.Count;
        if (_doubted is not null && !run.Actions.Contains(_doubted)) _doubted = null;
        _doubt.Text = _doubted is { } doubted ? run.DoubtAbout(doubted) ?? "" : "";
        _doubt.Visible = _doubt.Text.Length > 0;
        foreach (var action in _actions.GetChildren())
        {
            _actions.RemoveChild(action);
            action.QueueFree();
        }
        foreach (var action in run.Actions)
        {
            if (action == _doubted)
            {
                AddAction(Words.Of($"Trotzdem: {action.Text}"), action.Help, () => Do(action));
                AddAction("Noch warten", "Es bleibt alles, wie es ist.", () => Ask(null));
            }
            else AddAction(action.Text, action.Help, () =>
            {
                if (run.DoubtAbout(action) is null) Do(action);
                else Ask(action);
            }, isMain: run.Actions.Count == 1 && !_canLeave);
        }
        if (_canLeave) AddAction("Abrücken", "Beendet den Einsatz. Wer dann noch nicht am Ziel ist, bleibt zurück und gilt als vermisst.", run.GoOn, isMain: true);
        if (run.Outcome == Outcome.Open) return;
        if (run.Outcome == Outcome.Won && run.Ending!.Platoon is not null)
        {
            AddAction("Weiter", "Zeigt, wie der Tag endet.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene), isMain: true);
            return;
        }
        AddAction("Noch einmal", "Beginnt den Einsatz von vorn, mit demselben Zug.", () =>
        {
            MatchLaunch.Next = MatchLaunch.Next with { Scenario = run.Scenario, Platoon = run.Platoon, Loaded = null };
            GetTree().ChangeSceneToFile(Main.Scene);
        }, isMain: true);
        AddAction("Hauptmenü", "Beendet den Einsatz.", () => GetTree().ChangeSceneToFile(TitleScreen.Scene));
    }

    private void Do(MissionAction action)
    {
        _doubted = null;
        run.Do(action);
        ShowActions();
    }

    private void Ask(MissionAction? action)
    {
        _doubted = action;
        ShowActions();
    }

    /// <param name="isMain">The one thing to do now. Where there is a choice, none of the ways stands out.</param>
    private void AddAction(string text, string help, Action pressed, bool isMain = false) => _actions.AddChild(
        new ChoiceEntry(text, 20, pressed)
        {
            // The keys belong to the match.
            FocusMode = Control.FocusModeEnum.None,
            Chosen = isMain,
        }.Explain(help));
}
