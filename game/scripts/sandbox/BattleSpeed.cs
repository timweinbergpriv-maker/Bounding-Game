using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Lets the match go slower or faster, with all that moves in it. It stands beside the clock. The
/// camera and the menus keep their pace, for which they ask <see cref="Real"/>.
/// </summary>
public partial class BattleSpeed : HBoxContainer
{
    private static readonly (double Speed, string Name)[] Steps = [(0.5, "½×"), (1, "1×"), (2, "2×"), (4, "4×")];

    private readonly List<PanelChoice> _choices = [];
    private int _chosen;

    /// <summary>Which step is chosen, to go on with it in another scene.</summary>
    public int Chosen => _chosen;

    /// <param name="chosen">The step to begin with. Without it everything goes as fast as in reality.</param>
    public BattleSpeed(int chosen = 1)
    {
        _chosen = chosen;
        // The menu over a held match goes at its own pace.
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 12);
        foreach (var (step, index) in Steps.Select((step, index) => (step, index)))
        {
            var choice = new PanelChoice(step.Name, () => _chosen = index, size: 17).Explain(step.Speed switch
            {
                < 1 => "Alles läuft halb so schnell.",
                1 => "Alles läuft so schnell wie in Wirklichkeit.",
                2 => "Alles läuft doppelt so schnell.",
                _ => "Alles läuft viermal so schnell. Ist dein Rechner dafür zu langsam, dauert es etwas länger.",
            }, step.Speed < 1 ? Controls.Slower : step.Speed > 1 ? Controls.Faster : null);
            _choices.Add(choice);
            AddChild(choice);
        }
    }

    /// <summary>The time that has passed for the player, however fast the match goes.</summary>
    public static float Real(double delta) => (float)(delta / Engine.TimeScale);

    public override void _Process(double delta)
    {
        Engine.TimeScale = GetTree().Paused ? 1 : Steps[_chosen].Speed;
        for (var i = 0; i < _choices.Count; i++) _choices[i].IsMarked = i == _chosen;
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (GetTree().Paused) return;
        var step = Controls.Faster.IsPressed(input) ? 1 : Controls.Slower.IsPressed(input) ? -1 : 0;
        if (step == 0) return;
        GetViewport().SetInputAsHandled();
        _chosen = Math.Clamp(_chosen + step, 0, Steps.Length - 1);
    }

    public override void _ExitTree() => Engine.TimeScale = 1;
}
