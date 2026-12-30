using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Missions on the map: the player draws a line to hold, an area to secure or an objective to
/// attack, and the free squads around take it on by themselves. Here they are drawn, set up,
/// changed and removed, in the 3D view and on the map alike, also while the match is held.
/// </summary>
public partial class MissionTool(IGameSession session, BattleViews views, ArmyView army, Hud hud, Planning planning) : CanvasLayer
{
    private const float HandlePixels = 18;
    private const float DragPixels = 8;
    private const float ShortestLine = 3;

    private static readonly (Shortcut Shortcut, MissionKind Kind)[] Kinds =
    [
        (Controls.MissionLine, MissionKind.HoldLine),
        (Controls.MissionArea, MissionKind.SecureArea),
        (Controls.MissionAttack, MissionKind.Attack),
    ];

    private readonly MissionPlans _plans = new(session);
    private readonly List<SimVector> _points = [];
    private List<MissionSketch> _missions = [];
    private Sheet _sheet = null!;

    /// <summary>The kind of mission that is being drawn, if any.</summary>
    private MissionKind? _drawing;

    /// <summary>The number of the mission that is drawn anew instead of a new one.</summary>
    private int? _redrawn;

    /// <summary>The mission that waits for a click on its new place.</summary>
    private MissionSketch? _moved;

    private Vector2? _pressedAt;
    private bool _isDoubleClick;
    private int _lastKey;

    public bool IsBusy => _drawing is not null || _moved is not null;
    private BattleViews Views => views;
    private Hud Overlay => hud;
    private ArmyView Army => army;
    private IReadOnlyList<MissionState> Running => session.Current.Missions;

    /// <summary>Where words about the missions stand on the screen, so that others keep clear of them.</summary>
    public IReadOnlyList<Rect2> Labels => _sheet.Labels;

    /// <summary>For the map: the missions that lie below the signs of the squads there.</summary>
    public void DrawBelowSigns(CanvasItem map) => _sheet.DrawBelowSigns(map);

    public override void _Ready()
    {
        // Above the 3D view and the map, below the overlay with its lists and cards.
        Layer = 0;
        _sheet = new Sheet(this) { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_sheet);
        _sheet.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        hud.MissionPicked += Begin;
    }

    public override void _ExitTree() => hud.MissionPicked -= Begin;

    public override void _Process(double delta)
    {
        _missions = _plans.Current();
        if (hud.MissionCard.IsOpen)
        {
            if (_missions.Find(mission => mission.Key == hud.MissionCard.Key) is { } shown) hud.MissionCard.Show(shown);
            else hud.MissionCard.Close();
        }
        hud.ShowMission(_drawing);
        _sheet.QueueRedraw();
    }

    /// <summary>Starts drawing a mission of that kind, or stops when it is being drawn already.</summary>
    public void Begin(MissionKind kind)
    {
        var wasDrawing = _drawing == kind && _redrawn is null;
        Stop();
        if (wasDrawing) return;
        hud.OrderCard.Close();
        hud.MissionCard.Close();
        _drawing = kind;
    }

    public override void _Input(InputEvent input)
    {
        // Before the pause menu hears of Escape.
        if (!IsBusy || Controls.AreTaken) return;
        if (input.IsActionPressed("ui_cancel")) Stop();
        else if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter }) FinishLine();
        else if (input is InputEventKey { Pressed: true, Keycode: Key.Backspace } && _points.Count > 0) _points.RemoveAt(_points.Count - 1);
        else return;
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!session.CanCommand) return;
        switch (input)
        {
            case InputEventKey when Array.FindIndex(Kinds, entry => entry.Shortcut.IsPressed(input)) is >= 0 and var index:
                Begin(Kinds[index].Kind);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button when IsBusy:
                if (button.Pressed) (_pressedAt, _isDoubleClick) = (button.Position, button.DoubleClick);
                else Release(button.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when IsBusy:
                // The right button ends a line that is long enough and drops everything else.
                if (!FinishLine()) Stop();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button:
                if (MissionAt(button.Position) is not { } clicked)
                {
                    hud.MissionCard.Close();
                    return;
                }
                hud.OrderCard.Close();
                hud.MissionCard.Open(button.Position, clicked, deed => Do(deed, clicked.Key));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } button
                when army.Selected.Count > 0 && MissionAt(button.Position) is { } joined:
                // A right click on a mission sends the selected squads to it instead of to the place.
                planning.Send(new JoinMissionCommand([.. army.Selected], joined.Key));
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    private void Release(Vector2 position)
    {
        if (_pressedAt is not { } pressed) return;
        _pressedAt = null;
        if (views.GroundAt(pressed)?.ToSim() is not { } start) return;
        var end = views.GroundAt(position)?.ToSim();
        var isDrag = pressed.DistanceTo(position) > DragPixels && end is not null;

        if (_moved is { } moved)
        {
            var shift = (end ?? start) - moved.Handle;
            Send(moved.Kind, moved.Key, [.. moved.Points.Select(point => point + shift)], moved.Radius, moved.Facing);
            Stop();
            return;
        }
        switch (_drawing)
        {
            case MissionKind.HoldLine when isDrag && _points.Count == 0:
                // Pressed, pulled and let go: a straight line in one move.
                _points.AddRange([start, end!.Value]);
                FinishLine();
                break;
            case MissionKind.HoldLine:
                var point = end ?? start;
                if (_points.Count == 0 || SimVector.Distance(_points[^1], point) > 1) _points.Add(point);
                if (_isDoubleClick) FinishLine();
                break;
            case { } kind:
                // A click sets the usual size, pulling sets the radius.
                Send(kind, NewKey(), [start], isDrag ? SimVector.Distance(start, end!.Value) : 0, null);
                Stop();
                break;
        }
    }

    /// <summary>Sets up the line that was drawn. False when it is not a line yet.</summary>
    private bool FinishLine()
    {
        if (_drawing != MissionKind.HoldLine || _points.Count < 2) return false;
        var length = 0f;
        for (var i = 1; i < _points.Count; i++) length += SimVector.Distance(_points[i - 1], _points[i]);
        if (length < ShortestLine) return false;
        Send(MissionKind.HoldLine, NewKey(), [.. _points.Take(SetMissionCommand.MostPoints)], 0, null);
        Stop();
        return true;
    }

    private int NewKey() => _redrawn ?? (_lastKey = Math.Max(_plans.FreeKey(), _lastKey + 1));

    /// <summary>No squads are named: a mission is for all free squads around it.</summary>
    private void Send(MissionKind kind, int key, SimVector[] points, float radius, float? facing) =>
        planning.Send(new SetMissionCommand([], key, kind, points, radius, facing));

    /// <summary>Drops what is being drawn or moved.</summary>
    public void Stop()
    {
        (_drawing, _redrawn, _moved, _pressedAt) = (null, null, null, null);
        _points.Clear();
    }

    private void Do(MissionDeed deed, int key)
    {
        if (_missions.Find(mission => mission.Key == key) is not { } mission) return;
        switch (deed)
        {
            case MissionDeed.Move:
                Stop();
                _moved = mission;
                break;
            case MissionDeed.Redraw:
                Begin(mission.Kind);
                _redrawn = key;
                break;
            case MissionDeed.Turn:
                var along = mission.Points[^1] - mission.Points[0];
                var front = mission.Facing ?? Formations.Facing(new SimVector(-along.Y, along.X));
                Send(mission.Kind, key, mission.Points, mission.Radius, front + Mathf.Pi);
                break;
            case MissionDeed.Remove:
                planning.Send(new RemoveMissionCommand(key));
                break;
        }
    }

    /// <summary>The mission whose handle is under that point of the screen.</summary>
    public MissionSketch? MissionAt(Vector2 screen) => _missions
        .Select(mission => (Mission: mission, Place: Project(mission.Handle)))
        .Where(entry => entry.Place is { } place && place.DistanceTo(screen) <= HandlePixels)
        .OrderBy(entry => entry.Place!.Value.DistanceTo(screen))
        .Select(entry => entry.Mission).FirstOrDefault();

    private Vector2? Project(SimVector place)
    {
        var point = session.Map.ToWorld(place) + Vector3.Up * 0.15f;
        return views.IsBehind(point) ? null : views.ToScreen(point);
    }

    /// <summary>Draws the missions flat on the ground, with lines that keep their width on the screen.</summary>
    private sealed partial class Sheet(MissionTool tool) : Control
    {
        private const int FontSize = 15;
        private const float StepMetres = 3;
        private const float TickEvery = 7;
        private const float TickMetres = 2.6f;

        private static readonly Color Amber = MenuStyle.Amber.Lightened(0.25f);

        public List<Rect2> Labels { get; } = [];

        /// <summary>What is drawn on: this sheet above everything, or the map below the signs.</summary>
        private CanvasItem _on = null!;
        private HashSet<int> _marked = [];

        public override void _Ready() => _on = this;

        private bool IsMap => tool.Views.Share >= 0.5f;
        private Color Main => IsMap ? MenuStyle.Ink : MenuStyle.Light;
        private Color Edge => IsMap ? new Color(MenuStyle.Paper, 0.85f) : new Color(MenuStyle.Night, 0.75f);

        /// <summary>Own measures are all drawn in ink on the map: red belongs to the enemy there.</summary>
        private Color ColorOf(MissionKind kind) => kind == MissionKind.Attack && !IsMap ? Amber : Main;

        public override void _Draw()
        {
            Labels.Clear();
            var mouse = GetViewport().GetMousePosition();
            var hovered = tool.IsBusy ? null : tool.MissionAt(mouse);
            _marked = [.. tool._missions.Where(mission => hovered?.Key == mission.Key || (tool.Overlay.MissionCard.IsOpen && tool.Overlay.MissionCard.Key == mission.Key)).Select(mission => mission.Key)];
            // On the map the others lie below the signs of the squads, so that no name is crossed out.
            DrawMissions(tool._missions.Where(mission => !IsMap || _marked.Contains(mission.Key)));
            DrawDraft(mouse);
        }

        /// <summary>The missions the map draws itself, before the signs of the squads.</summary>
        public void DrawBelowSigns(CanvasItem map)
        {
            if (!IsMap) return;
            _on = map;
            DrawMissions(tool._missions.Where(mission => !_marked.Contains(mission.Key)));
            _on = this;
        }

        private void DrawMissions(IEnumerable<MissionSketch> missions)
        {
            foreach (var mission in missions)
            {
                // The one that is being moved or drawn anew steps back behind its new shape.
                var isChanging = tool._moved?.Key == mission.Key || tool._redrawn == mission.Key;
                DrawMission(mission, isChanging ? 0.35f : mission.IsWaiting ? 0.75f : 1, _marked.Contains(mission.Key));
            }
        }

        private void DrawMission(MissionSketch mission, float strength, bool isMarked)
        {
            var color = new Color(ColorOf(mission.Kind), strength);
            var width = isMarked ? 4 : 2.6f;
            if (IsMap && mission.Kind == MissionKind.Attack) DrawAttack(mission, color, width);
            DrawShape(mission.Kind, mission.Points, mission.Radius, mission.Facing, color, width);
            if (Project(mission.Handle) is not { } handle) return;

            var size = isMarked ? 8 : 6;
            Vector2[] diamond = [handle + Vector2.Up * size, handle + Vector2.Right * size, handle + Vector2.Down * size, handle + Vector2.Left * size];
            _on.DrawColoredPolygon(diamond, new Color(Edge, Edge.A * strength));
            _on.DrawColoredPolygon([.. diamond.Select(corner => handle + (corner - handle) * 0.68f)], color);
            // On the map the sign itself says what kind of mission it is. The text shows
            // under the mouse, unless the card already tells it.
            if (IsMap && (!isMarked || tool.Overlay.MissionCard.IsOpen)) return;
            Write(mission.Name, handle + new Vector2(0, 14), MenuStyle.Bold, strength);
            Write(mission.Summary, handle + new Vector2(0, 14 + FontSize + 3), MenuStyle.Regular, strength * 0.9f);
        }

        /// <summary>The arrow of the attack, from the squad in the middle of those that are to storm.</summary>
        private void DrawAttack(MissionSketch mission, Color color, float width)
        {
            var tasks = tool.Running.FirstOrDefault(state => state.Id == mission.Key).Tasks ?? [];
            SimVector[] places = [.. tasks.Where(task => task.Role == MissionRole.Assault).Select(task => tool.Army.PlaceOf(task.SquadId))];
            if (places.Length == 0) return;
            var middle = places.Aggregate((sum, place) => sum + place) / places.Length;
            var from = places.MinBy(place => SimVector.DistanceSquared(place, middle));
            if (Project(from) is not { } squad || Project(mission.Points[0]) is not { } centre) return;
            MissionSigns.DrawAttack(_on, squad, centre, PixelsAt(mission.Points[0], mission.Radius), color, Edge, width);
        }

        /// <summary>The same mission as a control measure of the map.</summary>
        private void DrawSign(MissionKind kind, IReadOnlyList<SimVector> points, float radius, float? facing, Color color, float width)
        {
            if (Project(points[0]) is not { } first) return;
            switch (kind)
            {
                case MissionKind.HoldLine:
                    Vector2? ahead = facing is { } front ? Project(points[0] + Formations.Direction(front)) - first : null;
                    MissionSigns.DrawFront(_on, [.. points.Select(Project).OfType<Vector2>()], ahead, color, Edge, width);
                    break;
                case MissionKind.SecureArea:
                    MissionSigns.DrawSecure(_on, first, PixelsAt(points[0], radius), color, Edge, width);
                    break;
                default:
                    MissionSigns.DrawObjective(_on, first, PixelsAt(points[0], radius), color, Edge, width);
                    break;
            }
        }

        /// <summary>How long that many metres are on the map.</summary>
        private float PixelsAt(SimVector place, float metres) =>
            Project(place) is { } a && Project(place + SimVector.UnitX * metres) is { } b ? a.DistanceTo(b) : 0;

        private void DrawShape(MissionKind kind, IReadOnlyList<SimVector> points, float radius, float? facing, Color color, float width)
        {
            if (IsMap)
            {
                DrawSign(kind, points, radius, facing, color, width);
                return;
            }
            if (kind != MissionKind.HoldLine)
            {
                DrawRing(points[0], radius, color, width);
                if (kind != MissionKind.Attack) return;
                // A cross in the middle marks what is to be taken.
                var arm = MathF.Min(3, radius * 0.35f);
                foreach (var turn in (ReadOnlySpan<float>)[Mathf.Pi / 4, -Mathf.Pi / 4])
                    DrawWay([points[0] - Formations.Direction(turn) * arm, points[0] + Formations.Direction(turn) * arm], color, width);
                return;
            }
            DrawWay(points, color, width);
            if (facing is not { } front) return;
            // Short strokes on the side the squads look to.
            var ahead = Formations.Direction(front) * TickMetres;
            var before = TickEvery / 2;
            for (var i = 1; i < points.Count; i++)
            {
                var stretch = SimVector.Distance(points[i - 1], points[i]);
                for (; before <= stretch; before += TickEvery)
                {
                    var foot = SimVector.Lerp(points[i - 1], points[i], before / MathF.Max(stretch, 0.001f));
                    DrawWay([foot, foot + ahead], color, width * 0.8f);
                }
                before -= stretch;
            }
        }

        /// <summary>What is being drawn or moved, following the mouse.</summary>
        private void DrawDraft(Vector2 mouse)
        {
            if (!tool.IsBusy) return;
            var here = tool.Views.GroundAt(mouse)?.ToSim();
            var pressed = tool._pressedAt is { } from ? tool.Views.GroundAt(from)?.ToSim() : null;
            var hint = "";
            if (tool._moved is { } moved)
            {
                hint = Words.Of($"{moved.Name} verschieben: auf die neue Stelle klicken. Esc bricht ab.");
                if (here is { } target)
                    DrawShape(moved.Kind, [.. moved.Points.Select(point => point + target - moved.Handle)], moved.Radius, moved.Facing, new Color(Main, 0.9f), 2.6f);
            }
            else if (tool._drawing == MissionKind.HoldLine)
            {
                hint = tool._points.Count == 0
                    ? "Linie halten: Linie mit gedrückter Maustaste ziehen, oder Punkt für Punkt anklicken. Esc bricht ab."
                    : "Linie halten: weitere Punkte anklicken. Doppelklick, Rechtsklick oder Eingabetaste beendet die Linie.";
                List<SimVector> line = [.. tool._points];
                if (line.Count == 0 && pressed is { } first) line.Add(first);
                if (here is { } next) line.Add(next);
                if (line.Count > 1) DrawWay(line, new Color(Main, 0.9f), 2.6f);
                foreach (var point in tool._points) DrawDot(point);
            }
            else if (tool._drawing is { } kind)
            {
                hint = kind == MissionKind.SecureArea
                    ? "Bereich sichern: auf die Mitte klicken. Mit gedrückter Maustaste ziehst du den Kreis größer oder kleiner. Esc bricht ab."
                    : "Ziel angreifen: auf das Ziel klicken. Mit gedrückter Maustaste ziehst du den Kreis größer oder kleiner. Esc bricht ab.";
                var centre = pressed ?? here;
                if (centre is { } middle)
                {
                    var isPulled = pressed is not null && here is not null && tool._pressedAt!.Value.DistanceTo(mouse) > DragPixels;
                    var radius = MissionPlans.RadiusOf(kind, isPulled ? SimVector.Distance(middle, here!.Value) : 0);
                    DrawShape(kind, [middle], radius, null, new Color(ColorOf(kind), 0.9f), 2.6f);
                }
            }
            hint = Words.Of(hint);
            var window = GetViewportRect().Size;
            // White on a dark edge in both views: next to the map the window is dark.
            var size = MenuStyle.Bold.GetStringSize(hint, HorizontalAlignment.Left, -1, 17);
            var baseline = new Vector2((window.X - size.X) / 2, window.Y - 150);
            DrawStringOutline(MenuStyle.Bold, baseline, hint, HorizontalAlignment.Left, -1, 17, 8, new Color(MenuStyle.Night, 0.9f));
            DrawString(MenuStyle.Bold, baseline, hint, HorizontalAlignment.Left, -1, 17, MenuStyle.Light);
        }

        private void DrawDot(SimVector point)
        {
            if (Project(point) is not { } place) return;
            DrawCircle(place, 5.5f, Edge, true, -1, true);
            DrawCircle(place, 3.6f, Main, true, -1, true);
        }

        private void DrawRing(SimVector centre, float radius, Color color, float width)
        {
            var ring = new SimVector[49];
            for (var i = 0; i < ring.Length; i++) ring[i] = centre + Formations.Direction(i * Mathf.Tau / (ring.Length - 1)) * radius;
            DrawWay(ring, color, width, StepMetres * 4);
        }

        /// <summary>A line that follows the ground. What lies behind the camera is left out.</summary>
        private void DrawWay(IReadOnlyList<SimVector> points, Color color, float width, float step = StepMetres)
        {
            var strokes = new List<Vector2>();
            for (var i = 1; i < points.Count; i++)
            {
                var parts = Math.Clamp((int)MathF.Ceiling(SimVector.Distance(points[i - 1], points[i]) / step), 1, 200);
                var last = Project(points[i - 1]);
                for (var part = 1; part <= parts; part++)
                {
                    var next = Project(SimVector.Lerp(points[i - 1], points[i], part / (float)parts));
                    if (last is { } a && next is { } b) strokes.AddRange([a, b]);
                    last = next;
                }
            }
            if (strokes.Count == 0) return;
            DrawMultiline([.. strokes], new Color(Edge, Edge.A * color.A), width + 2.5f, true);
            DrawMultiline([.. strokes], color, width, true);
        }

        /// <summary>Text centred below a point, readable on any ground.</summary>
        private void Write(string text, Vector2 top, Font font, float strength)
        {
            if (text.Length == 0) return;
            text = Words.Of(text);
            var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize);
            Labels.Add(new Rect2(top.X - size.X / 2, top.Y, size));
            var baseline = new Vector2(top.X - size.X / 2, top.Y + font.GetAscent(FontSize));
            DrawStringOutline(font, baseline, text, HorizontalAlignment.Left, -1, FontSize, 6, new Color(Edge, strength * (IsMap ? 1 : 0.85f)));
            DrawString(font, baseline, text, HorizontalAlignment.Left, -1, FontSize, new Color(Main, strength));
        }

        private Vector2? Project(SimVector place) => tool.Project(place);
    }
}
