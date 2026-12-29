using System;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Saves the match without the menu: by itself every few minutes and before it is left, and at the press of a key.
/// The match only waits until its state is copied. Packing and writing happen beside it.
/// </summary>
/// <param name="noteSave">To be called before the player saves.</param>
public partial class AutoSave(LocalSession session, Func<ViewState> view, Action noteSave) : CanvasLayer
{
    private const double LeastSeconds = 2.5;
    private const double SecondsPerSign = 0.09;
    private const double SecondsFading = 0.6;

    private readonly Label _notice = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private Task<Exception?>? _writing;
    private bool _isQuick;
    private double _left;
    private int _savedAt;

    /// <summary>True after a step of the match has failed.</summary>
    public bool IsMatchBroken { get; set; }

    /// <summary>Lessons are too short for it, and a match that is decided has nothing left to save.</summary>
    private bool IsWanted => GameSettings.AutoSave.Choice > 0 && !IsMatchBroken
        && session.Script is null or { Scenario.Mission: not null, Outcome: Outcome.Open }
        && session.Current.Operation is not { Winner: >= 0 };

    public override void _Ready()
    {
        // Below the menus. It goes on in the pause, to say how the writing went.
        Layer = 8;
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_notice);
        _notice.HorizontalAlignment = HorizontalAlignment.Center;
        _notice.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _notice.GrowHorizontal = Control.GrowDirection.Both;
        _notice.GrowVertical = Control.GrowDirection.Begin;
        _notice.OffsetBottom = -96;
        _savedAt = session.Current.Tick;
        // The first time takes much longer than all others. Now nobody notices.
        SaveFiles.Capture(session, "", view());
    }

    public override void _ExitTree() => _writing?.Wait();

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Keep();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (GetTree().Paused) return;
        if (Controls.QuickSave.IsPressed(input))
        {
            GetViewport().SetInputAsHandled();
            noteSave();
            Start(isQuick: true);
        }
        else if (Controls.QuickLoad.IsPressed(input))
        {
            GetViewport().SetInputAsHandled();
            LoadQuick();
        }
    }

    public override void _Process(double delta)
    {
        if (_writing is { IsCompleted: true }) Finish();
        _left -= delta;
        _notice.Modulate = new Color(1, 1, 1, (float)Mathf.Clamp(_left / SecondsFading, 0, 1));

        var interval = GameSettings.AutoSave.Pick(0, 2, 5, 10) * 60 * Simulation.TicksPerSecond;
        if (_writing is null && IsWanted && session.Current.Tick - _savedAt >= interval) Start(isQuick: false);
    }

    /// <summary>Saves at once if the player wants that done by itself. True when the match can be left without a loss.</summary>
    public bool Keep()
    {
        if (!IsWanted) return false;
        Finish();
        // Nothing has happened since the last time, or since the match was loaded.
        if (session.Current.Tick == _savedAt && session.Waiting.Count == 0) return true;
        if (Write(() => SaveFiles.Capture(session, "", view()), isQuick: false) is not { } problem)
        {
            _savedAt = session.Current.Tick;
            return true;
        }
        GD.PushWarning($"Automatisch sichern: {problem}");
        return false;
    }

    private void Start(bool isQuick)
    {
        Finish();
        _isQuick = isQuick;
        if (!isQuick) _savedAt = session.Current.Tick;
        try
        {
            var match = SaveFiles.Capture(session, "", view());
            _writing = Task.Run(() => Write(() => match, isQuick));
        }
        catch (Exception problem)
        {
            // A step of the match has failed beside the picture.
            _writing = Task.FromResult<Exception?>(problem);
        }
    }

    private static Exception? Write(Func<CapturedMatch> match, bool isQuick)
    {
        try
        {
            if (isQuick) SaveFiles.WriteQuick(match());
            else SaveFiles.WriteAutomatic(match());
            return null;
        }
        catch (Exception problem)
        {
            return problem;
        }
    }

    /// <summary>Waits for the file that is being written, if any, and says what has become of it.</summary>
    private void Finish()
    {
        if (_writing is null) return;
        var problem = _writing.Result;
        _writing = null;
        if (problem is null)
        {
            Say(_isQuick ? "Gespeichert" : "Automatisch gesichert");
            return;
        }
        GD.PushWarning($"Speichern: {problem}");
        Say(Words.Of($"Speichern fehlgeschlagen. {SaveFiles.Explain(problem)}"));
    }

    private void LoadQuick()
    {
        Finish();
        if (SaveFiles.Quick is not { } game)
        {
            Say("Noch kein Schnellspeicher vorhanden");
            return;
        }
        // The key is easily hit by mistake.
        Keep();
        try
        {
            SaveFiles.GoOn(GetTree(), game);
        }
        catch (Exception problem)
        {
            GD.PushWarning($"Schnell laden: {problem}");
            Say(Words.Of($"Laden fehlgeschlagen. {SaveFiles.Explain(problem)}"));
        }
    }

    /// <summary>Shows a line for a moment.</summary>
    public void Say(string text)
    {
        _notice.Text = text;
        _left = Mathf.Max(LeastSeconds, text.Length * SecondsPerSign);
    }
}
