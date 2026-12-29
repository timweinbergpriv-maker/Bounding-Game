using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Leads the player through a scripted match. It tells the script what the player sees and does, and shows
/// what the script wants: the text on the right, rings on the ground and a frame around parts of the overlay.
/// </summary>
public partial class Guide(
    ScenarioRun run, GameMap map, CameraRig camera, BattleViews views, ArmyView army, Hud hud, Planning planning, CommandInput input) : CanvasLayer
{
    /// <summary>Spoken texts lie here as scenario/step.ogg, the last words as won.ogg and lost.ogg. A text without a recording is only shown.</summary>
    private const string Recordings = "res://audio/guide/de";

    private readonly AudioStreamPlayer _voice = new() { Bus = "Guide" };
    private GuidePanel _panel = null!;
    private GuideMarks _marks = null!;
    private GuideFrame _frame = null!;
    private int _saves;

    public override void _Ready()
    {
        // Above the ground and the map, below the overlay.
        Layer = 0;
        _marks = new GuideMarks(map, camera, views) { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_marks);
        _marks.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var overlay = new CanvasLayer { Layer = 1 };
        AddChild(overlay);
        _panel = new GuidePanel(run, hud);
        views.RoomForText = GuidePanel.Width;
        overlay.AddChild(_panel);
        _frame = new GuideFrame(hud) { MouseFilter = Control.MouseFilterEnum.Ignore };
        overlay.AddChild(_frame);
        _frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_voice);

        run.Changed += Follow;
        Follow();
    }

    public override void _ExitTree() => run.Changed -= Follow;

    public override void _Process(double delta)
    {
        run.Update(Observe(), (float)delta);
        _panel.Refresh();
        _marks.Show([.. run.Marks]);
        _frame.Part = run.Outcome == Outcome.Open ? run.Step.PointsAt : null;
    }

    /// <summary>To be called before the match is written, so that the saved lesson knows that it has been saved.</summary>
    public void NoteSave()
    {
        _saves++;
        run.Update(Observe(), 0);
    }

    private PlayerView Observe()
    {
        var looks = camera.Looks;
        return new PlayerView
        {
            Focus = new(looks.X, looks.Z),
            Distance = looks.Distance,
            Yaw = looks.Yaw,
            IsDragging = Input.IsMouseButtonPressed(MouseButton.Middle),
            Selected = [.. army.Selected],
            Groups = input.Groups.ToDictionary(),
            IsCardOpen = hud.OrderCard.IsOpen,
            IsConductOpen = hud.IsConductOpen,
            IsMap = views.IsMap,
            ShowsPlans = hud.ShowsAllPlans,
            ShowsReach = hud.ShowsReach && army.Selected.Count > 0,
            IsHeld = planning.IsHolding,
            Saves = _saves,
        };
    }

    private void Follow()
    {
        _panel.ShowStep();
        if (run.Outcome == Outcome.Won) LessonProgress.NoteDone(run.Scenario);
        _voice.Stop();
        var spoken = run.Outcome switch { Outcome.Won => "won", Outcome.Lost => "lost", _ => run.Step.Id };
        var recording = $"{Recordings}/{run.Scenario.Id}/{spoken}.ogg";
        if (!ResourceLoader.Exists(recording)) return;
        _voice.Stream = GD.Load<AudioStream>(recording);
        _voice.Play();
    }
}
