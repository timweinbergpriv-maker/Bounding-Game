using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Keeps the plans of the own squads up to date and shows them over the battlefield. While the map
/// is open it draws them itself, out of <see cref="Current"/>.
/// </summary>
public partial class PlanOverlay(IGameSession session, CameraRig camera, BattleViews views, SquadPlans plans, Func<bool> showsAll) : CanvasLayer
{
    /// <summary>Plans follow the simulation, which takes 20 steps a second.</summary>
    private const double SecondsBetweenSketches = 0.05;

    /// <summary>Working out what is in view takes longer, and the squads do not walk that fast.</summary>
    private const double SecondsBetweenReaches = 0.1;

    private readonly Sheet _sheet = new(session.Map, camera) { MouseFilter = Control.MouseFilterEnum.Ignore };
    private double _untilSketch;
    private double _untilReach;

    /// <summary>The plans as they were last worked out.</summary>
    public IReadOnlyList<PlanSketch> Current => _sheet.Plans;

    public required ReachPlans Reach { get; init; }
    public required Func<bool> ShowsReach { get; init; }
    public IReadOnlyList<ReachSketch> CurrentReach => _sheet.Reach;

    /// <summary>Places on the screen that notes keep clear of.</summary>
    public Func<IReadOnlyList<Rect2>> Taken { get; set; } = () => [];

    public override void _Ready()
    {
        // Below the overlay with the squad list and the map.
        Layer = 0;
        AddChild(_sheet);
        _sheet.SetAnchorsPreset(Control.LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        _untilSketch -= delta;
        if (_untilSketch <= 0)
        {
            _untilSketch = SecondsBetweenSketches;
            _sheet.Plans = plans.Sketch(showsAll());
        }
        _untilReach -= delta;
        if (!ShowsReach()) (_sheet.Reach, _untilReach) = ([], 0);
        else if (_untilReach <= 0) (_sheet.Reach, _untilReach) = (Reach.Sketch(), SecondsBetweenReaches);
        _sheet.Taken = Taken();
        Visible = views.Share < 0.5f;
        if (Visible) _sheet.QueueRedraw();
    }

    private sealed partial class Sheet : Control
    {
        private readonly PlanPen _pen;

        public Sheet(GameMap map, CameraRig camera) =>
            _pen = new PlanPen(this, map, point => camera.IsBehind(point) ? null : camera.ToScreen(point), PlanLook.Battlefield);

        public List<PlanSketch> Plans { get; set; } = [];
        public IReadOnlyList<Rect2> Taken { get; set; } = [];

        public IReadOnlyList<ReachSketch> Reach { get; set; } = [];

        public override void _Draw() => _pen.Draw(Plans, Taken, Reach);
    }
}
