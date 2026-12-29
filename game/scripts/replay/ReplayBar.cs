using System;
using System.Threading;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Below the clock while a recorded match is shown: where it is, holding it, jumping, and whose view it is.</summary>
/// <param name="show">Goes over to the match at another moment.</param>
public partial class ReplayBar(ReplaySession session, Action<ReplaySession> show) : VBoxContainer
{
    private const int Leap = 30 * Simulation.TicksPerSecond;

    private readonly Label _note = MenuStyle.BattleText("", 14, MenuStyle.Light, bold: true);
    private readonly CancellationTokenSource _left = new();
    private TimeLine _line = null!;
    private PanelChoice _hold = null!;
    private PanelChoice _both = null!;
    private PanelChoice _own = null!;
    private Task<ReplaySession>? _jump;
    private int _target;
    private bool _hasFailed;

    /// <summary>Holds the match and lets it go on.</summary>
    public Planning Planning { get; set; } = null!;

    /// <summary>True while another moment is being worked out. The match then stands still.</summary>
    public bool IsJumping => _jump is not null;

    private ReplayReel Reel => session.Reel;
    private int Length => Math.Max(1, Reel.Recording.Info.Ticks);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 6);
        _line = new TimeLine(place => JumpTo(Reel.FirstTick + (int)(place * Length))) { NameOf = place => Clock(Reel.FirstTick + (int)(place * Length)), SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        AddChild(_line);

        _hold = new PanelChoice("Anhalten", () => Planning.Toggle()).Explain("Hält das Gefecht an oder lässt es weiterlaufen.", Controls.Pause);
        _both = new PanelChoice("Beide Seiten", () => Watch(true)).Explain("Zeigt alle Soldaten beider Seiten.", Controls.WatchBoth);
        _own = new PanelChoice("Nur deine Sicht", () => Watch(false)).Explain("Zeigt vom Gegner nur, was deine Trupps damals gesehen oder gehört haben.", Controls.WatchBoth);
        var row = PanelChoice.Line("",
            new PanelChoice("Von vorn", () => JumpTo(Reel.FirstTick)).Explain("Beginnt noch einmal am Anfang der Aufzeichnung."),
            new PanelChoice("30 Sekunden zurück", () => JumpTo(session.Current.Tick - Leap)).Explain("Springt im Gefecht 30 Sekunden zurück."),
            _hold,
            new PanelChoice("30 Sekunden vor", () => JumpTo(session.Current.Tick + Leap)).Explain("Springt im Gefecht 30 Sekunden vor."),
            new Control { CustomMinimumSize = new Vector2(14, 0), MouseFilter = MouseFilterEnum.Ignore },
            _both, _own);
        row.Alignment = AlignmentMode.Center;
        AddChild(row);
        _note.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(_note);
    }

    public override void _ExitTree() => _left.Cancel();

    public override void _Process(double delta)
    {
        _line.Show((float)(session.Current.Tick - Reel.FirstTick) / Length, (float)(Reel.Reached - Reel.FirstTick) / Length);
        _hold.Text = Planning.IsHolding ? "Weiter" : "Anhalten";
        (_both.IsMarked, _own.IsMarked) = (session.SeesAll, !session.SeesAll);
        _note.Text = _jump is not null ? Words.Of($"Springe zu {Clock(_target)} …")
            : _hasFailed ? "Der Sprung hat nicht geklappt."
            : Reel.HasParted && session.IsOver ? Words.Of($"Ab {Clock(Reel.LastTick)} lässt sich das Gefecht nicht mehr zeigen, weil es mit einer anderen Spielversion aufgezeichnet wurde.")
            : session.IsOver ? "Ende der Aufzeichnung"
            : "";
        _note.Visible = _note.Text.Length > 0;
        if (_jump is not { IsCompleted: true } jump) return;
        _jump = null;
        if (jump.IsCompletedSuccessfully)
        {
            show(jump.Result);
            return;
        }
        _hasFailed = true;
        GD.PushWarning($"Sprung in der Wiederholung: {jump.Exception}");
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!Controls.WatchBoth.IsPressed(input)) return;
        GetViewport().SetInputAsHandled();
        Watch(!session.SeesAll);
    }

    private void Watch(bool seesAll) => session.SeesAll = seesAll;

    private void JumpTo(int tick)
    {
        // One after the other. The line already shows where the first one goes.
        if (_jump is not null) return;
        _target = Math.Clamp(tick, Reel.FirstTick, Reel.LastTick);
        _hasFailed = false;
        var (stop, seesAll) = (_left.Token, session.SeesAll);
        _jump = Task.Run(() => Reel.Open(_target, seesAll, stop));
    }

    private static string Clock(int tick)
    {
        var seconds = (int)(tick * Simulation.TickSeconds);
        return $"{seconds / 60}:{seconds % 60:00}";
    }
}
