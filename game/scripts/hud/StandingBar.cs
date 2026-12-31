using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The clock in the middle of the upper edge, with what each side holds beside it. The lines below say how to win
/// and how far one sees, and fold away.
/// </summary>
public partial class StandingBar : HudPlate
{
    private const float SideWidth = 118;

    private readonly IGameSession _session;
    private readonly Control? _beside;
    private readonly Label _time = Figure(MenuStyle.Light, 23);
    private readonly Label _own = Figure(SideColors.Own, 17);
    private readonly Label _enemy = Figure(SideColors.Enemy, 17);
    private readonly HBoxContainer _ownSide;
    private readonly HBoxContainer _enemySide;
    private readonly HBoxContainer _second = Row(16);
    private readonly Label _goal = MenuStyle.Text("", 13, MenuStyle.FaintLight);
    private readonly Label _left = MenuStyle.Text("", 13, MenuStyle.Light);
    private readonly HBoxContainer _third = Row(16);
    private readonly Label _conditions = MenuStyle.Text("", 13, MenuStyle.Light);
    private readonly Label _forecast = MenuStyle.Text("", 13, MenuStyle.Amber);
    private readonly Label _framesPerSecond = MenuStyle.Text("", 12, MenuStyle.FaintLight);
    private readonly FoldButton _fold;

    /// <param name="beside">What else the match has to show there, such as its speed or the connection.</param>
    public StandingBar(IGameSession session, Control? beside) : base(12, 4)
    {
        (_session, _beside) = (session, beside);
        var lines = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("separation", 2);
        AddChild(lines);

        _ownSide = Side("Du", _own, BoxContainer.AlignmentMode.End);
        _enemySide = Side("Gegner", _enemy, BoxContainer.AlignmentMode.Begin);
        _time.HorizontalAlignment = HorizontalAlignment.Center;
        _time.CustomMinimumSize = new Vector2(76, 0);
        _fold = new FoldButton(Fold.Standing, isLow: false, Refresh);
        var first = Row(6);
        // As wide as the arrow at the other end, so that the clock stays in the middle.
        first.AddChild(new Control { CustomMinimumSize = new Vector2(24, 0), MouseFilter = MouseFilterEnum.Ignore });
        foreach (var part in new Control[] { _ownSide, _time, _enemySide, _fold }) first.AddChild(part);
        lines.AddChild(first);

        lines.AddChild(_second);
        _second.AddChild(_goal);
        _second.AddChild(_left);
        if (beside is not null) _second.AddChild(beside);
        _second.AddChild(_framesPerSecond);
        lines.AddChild(_third);
        _third.AddChild(_conditions);
        _third.AddChild(_forecast);
        TooltipText = session.Current.Operation is not { } operation ? ""
            : operation.Defence is not null ? Hints.Compose("So viele Angriffe musst du abwehren. Eine Welle ist abgewehrt, wenn die meisten Angreifer ausgefallen sind. Wer übrig bleibt, kommt mit der nächsten wieder.")
            : operation.Victory.Goal == VictoryGoal.BaseOrSupport ? Hints.Compose("Links dein Rückhalt, rechts der des Gegners. Wer weniger Orte hält, verliert Rückhalt, wer mehr hält, gewinnt ihn zurück. Fällt er auf null, bricht die Führung die Operation ab.")
            : Hints.Compose("Links steht, wie viele Orte du hältst, rechts, wie viele der Gegner hält. Fragezeichen und Plus heißen: Er kann mehr haben, denn nicht jeder Ort ist in Sicht deiner Leute.");
    }

    public void Refresh()
    {
        var now = _session.Current;
        _own.LabelSettings.FontColor = SideColors.Own;
        _enemy.LabelSettings.FontColor = SideColors.Enemy;
        var seconds = (int)((now.Operation?.Result?.Tick ?? now.Tick) * Simulation.TickSeconds);
        _time.Text = $"{seconds / 60}:{seconds % 60:00}";
        _framesPerSecond.Visible = GameSettings.ShowFrameRate.Pick(true, false);
        _framesPerSecond.Text = Words.Of($"{Engine.GetFramesPerSecond():0} Bilder/s");
        _ownSide.Visible = _enemySide.Visible = now.Operation is { Defence: null } || now.Sandbox is not null;
        _goal.Text = _left.Text = "";
        if (now.Sandbox is { } practice)
        {
            (_own.Text, _enemy.Text) = (Words.Of($"{practice.Fit[0]} von {practice.Men[0]}"), Words.Of($"{practice.Fit[1]} von {practice.Men[1]}"));
        }
        else if (now.Operation is { } operation)
        {
            ShowOperation(operation, now.Tick);
        }
        else
        {
            var own = Allies.OwnMen(_session);
            _goal.Text = Words.Of($"Einsatzfähig {own.Count(man => man.IsFit)} von {own.Count}");
        }
        var isShut = Fold.Standing.IsShut;
        _goal.Visible = _goal.Text.Length > 0 && !isShut;
        // The time that is left matters as much as the clock.
        _left.Visible = _left.Text.Length > 0;
        _fold.Visible = _goal.Text.Length > 0;
        // Night and weather fold away as well, but not that they are about to change.
        (_conditions.Text, _forecast.Text) = (ConditionText.Of(_session.Map) ?? "", ConditionText.Forecast(_session.Map) ?? "");
        _conditions.Visible = _conditions.Text.Length > 0 && !isShut;
        _forecast.Visible = _forecast.Text.Length > 0;
        _third.Visible = _conditions.Visible || _forecast.Visible;
        _fold.Visible |= _conditions.Text.Length > 0;
        _second.Visible = _goal.Visible || _left.Visible || _beside is { Visible: true } || _framesPerSecond.Visible;
    }

    private void ShowOperation(OperationState operation, int tick)
    {
        if (operation.Defence is { } defence)
        {
            _left.Text = defence.Waves == 0 ? Words.Of($"Welle {defence.Wave}") : Words.Of($"Welle {defence.Wave} von {defence.Waves}");
            return;
        }
        if (operation.Victory.Goal == VictoryGoal.BaseOrSupport)
            (_own.Text, _enemy.Text) = (Words.Of($"Rückhalt {Mathf.CeilToInt(operation.Support)}"), Words.Of($"Rückhalt {Mathf.CeilToInt(operation.EnemySupport)}"));
        else
            (_own.Text, _enemy.Text) = (OperationText.SitesOf(operation, isEnemy: false, _session.Player), OperationText.SitesOf(operation, isEnemy: true, _session.Player));
        _goal.Text = VictoryText.Goal(operation.Victory);
        if (operation is not { Winner: < 0, Victory.LimitMinutes: > 0 and var limit }) return;
        var left = Math.Max(0, limit * 60 - (int)(tick * Simulation.TickSeconds));
        _left.Text = left > 0 ? Words.Of($"Noch {left / 60}:{left % 60:00}") : "Verlängerung";
    }

    private static HBoxContainer Side(string whose, Label figure, BoxContainer.AlignmentMode place)
    {
        var side = Row(6);
        side.Alignment = place;
        side.CustomMinimumSize = new Vector2(SideWidth, 0);
        var name = MenuStyle.Text(whose, 13, MenuStyle.FaintLight);
        side.AddChild(name);
        side.AddChild(figure);
        return side;
    }

    private static HBoxContainer Row(int gap)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", gap);
        return row;
    }

    private static Label Figure(Color color, int size)
    {
        var label = MenuStyle.Text("", size, color);
        label.LabelSettings.Font = MenuStyle.Bold;
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }
}
