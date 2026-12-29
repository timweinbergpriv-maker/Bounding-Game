using System;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The clock in the middle of the upper edge, with how both sides stand beside it and what else belongs there below.</summary>
public partial class StandingBar : HudPlate
{
    private readonly IGameSession _session;
    private readonly Label _time = Figure(MenuStyle.Light, 26);
    private readonly Label _own = Figure(TacticalSign.Own, 24);
    private readonly Label _enemy = Figure(TacticalSign.Enemy, 24);
    private readonly BalanceBar _ownBar = new(isOwn: true);
    private readonly BalanceBar _enemyBar = new(isOwn: false);
    private readonly Label _strength = MenuStyle.Text("", 15, MenuStyle.FaintLight);
    private readonly Label _left = MenuStyle.Text("", 15, MenuStyle.Light);
    private readonly Label _framesPerSecond = MenuStyle.Text("", 14, MenuStyle.FaintLight);
    private readonly SiteDots _sites;
    private float _most = 1;

    /// <param name="beside">What else the match has to show there, such as its speed or the connection.</param>
    public StandingBar(IGameSession session, Control? beside) : base(14, 6)
    {
        _session = session;
        _sites = new SiteDots(session.Player);
        var lines = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("separation", 4);
        AddChild(lines);

        var first = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        first.AddThemeConstantOverride("separation", 10);
        foreach (var part in new Control[] { _own, _ownBar, _time, _enemyBar, _enemy }) first.AddChild(part);
        _own.HorizontalAlignment = HorizontalAlignment.Right;
        _own.CustomMinimumSize = _enemy.CustomMinimumSize = new Vector2(38, 0);
        _time.HorizontalAlignment = HorizontalAlignment.Center;
        _time.CustomMinimumSize = new Vector2(84, 0);
        lines.AddChild(first);

        var second = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        second.AddThemeConstantOverride("separation", 20);
        lines.AddChild(second);
        second.AddChild(_sites);
        second.AddChild(_left);
        second.AddChild(_strength);
        if (ConditionText.Of(session.Map) is { } conditions) second.AddChild(MenuStyle.Text(conditions, 15, MenuStyle.FaintLight));
        if (beside is not null) second.AddChild(beside);
        second.AddChild(_framesPerSecond);
        TooltipText = session.Current.Operation is not { } operation ? ""
            : operation.Defence is not null ? Hints.Compose("So viele Angriffe musst du abwehren. Eine Welle ist abgewehrt, wenn die meisten Angreifer ausgefallen sind. Wer übrig bleibt, kommt mit der nächsten wieder.")
            : operation.Victory.Goal == VictoryGoal.BaseOrSupport ? Hints.Compose("Links dein Rückhalt, rechts der des Gegners. Wer weniger Orte hält, verliert Rückhalt, wer mehr hält, gewinnt ihn zurück. Fällt er auf null, bricht die Führung die Operation ab.")
            : Hints.Compose("Links steht, wie viele Orte du hältst, rechts, wie viele der Gegner hält.");
    }

    public void Refresh()
    {
        var now = _session.Current;
        var seconds = (int)((now.Operation?.Result?.Tick ?? now.Tick) * Simulation.TickSeconds);
        _time.Text = $"{seconds / 60}:{seconds % 60:00}";
        _framesPerSecond.Visible = GameSettings.ShowFrameRate.Pick(true, false);
        _framesPerSecond.Text = Words.Of($"{Engine.GetFramesPerSecond():0} Bilder/s");
        var own = now.Soldiers.Where(man => man.Player == _session.Player).ToList();
        _strength.Visible = now.Operation is null;
        _strength.Text = now.Sandbox is { } sandbox
            ? Words.Of($"Deine Seite {sandbox.Fit[0]} von {sandbox.Men[0]}, Gegner {sandbox.Fit[1]} von {sandbox.Men[1]}")
            : Words.Of($"Einsatzfähig {own.Count(man => man.IsFit)} von {own.Count}");
        var isVersus = now.Operation is { Defence: null } || now.Sandbox is not null;
        _own.Visible = _ownBar.Visible = _enemy.Visible = _enemyBar.Visible = isVersus;
        _sites.Visible = now.Operation is { Sites.Length: > 0, Defence: null };
        _left.Text = "";
        if (now.Sandbox is { } practice)
        {
            Compare(practice.Fit[0], practice.Fit[1], Math.Max(1, Math.Max(practice.Men[0], practice.Men[1])));
        }
        else if (now.Operation is { } operation)
        {
            _sites.Show(operation.Sites);
            if (operation.Defence is { } defence)
            {
                _left.Text = defence.Waves == 0 ? Words.Of($"Welle {defence.Wave}") : Words.Of($"Welle {defence.Wave} von {defence.Waves}");
            }
            else if (operation.Victory.Goal == VictoryGoal.BaseOrSupport)
            {
                _most = Mathf.Max(_most, Mathf.Max(operation.Support, operation.EnemySupport));
                Compare(Mathf.CeilToInt(operation.Support), Mathf.CeilToInt(operation.EnemySupport), _most);
            }
            else
            {
                Compare(operation.Sites.Count(site => site.Owner == _session.Player), operation.Sites.Count(site => site.Owner == 1 - _session.Player), Math.Max(1, operation.Sites.Length));
            }
            if (operation is { Defence: null, Winner: < 0, Victory.LimitMinutes: > 0 and var limit })
            {
                var left = Math.Max(0, limit * 60 - (int)(now.Tick * Simulation.TickSeconds));
                _left.Text = left > 0 ? Words.Of($"Noch {left / 60}:{left % 60:00}") : "Verlängerung";
            }
        }
        _left.Visible = _left.Text.Length > 0;
        ResetSize();
    }

    private void Compare(int own, int enemy, float most)
    {
        (_own.Text, _enemy.Text) = ($"{own}", $"{enemy}");
        (_ownBar.Share, _enemyBar.Share) = (own / most, enemy / most);
    }

    private static Label Figure(Color color, int size)
    {
        var label = MenuStyle.Text("", size, color);
        label.LabelSettings.Font = MenuStyle.Bold;
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }
}
