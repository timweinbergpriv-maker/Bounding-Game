using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>What squads are to build along the line that is being drawn.</summary>
/// <param name="IsPosition">A trench with a covered way behind it.</param>
/// <param name="Ground">For a practice ground that is being set up: nobody builds there, it simply stands.</param>
public sealed record WorkWish(int[] Squads, WorkKind Kind, bool IsPosition = false, WorkGround? Ground = null);

/// <summary>What drawing asks of the practice ground while it is set up, and where it hands in the line.</summary>
/// <param name="EnemyOf">Where the enemy is, seen from a place.</param>
/// <param name="Problem">Why nothing can be put there just now, or nothing.</param>
/// <param name="Put">Takes the line and the way the work looks.</param>
public sealed record WorkGround(Func<SimVector, SimVector> EnemyOf, Func<string> Problem, Action<SimVector[], float> Put);

/// <summary>
/// Lets the player draw what his squads are to build: a click puts down the usual length, pulling
/// draws a line or turns a nest, and with Shift the line goes on around a corner. The cells it will take,
/// the side it looks to, its price and the time it needs are shown before anybody picks up a spade.
/// It comes after the other input in the scene, so that it hears clicks first.
/// </summary>
public partial class WorkPlacement(IGameSession session, BattleViews views, Planning planning) : CanvasLayer
{
    private const float DragPixels = 8;

    /// <summary>Corners closer than this are a slip of the hand.</summary>
    private const float ShortestStretch = 1;

    /// <summary>As far as a squad looks out for an enemy to face.</summary>
    private const float ThreatMetres = 180;

    private readonly ClickHint _hint = new();
    private readonly List<SimVector> _corners = [];
    private Sheet _sheet = null!;
    private WorkWish? _wish;
    private WorkDraft? _draft;
    private Vector2? _pressedAt;
    private SimVector? _pressedGround;
    private bool _isTurnedAround;
    private Vector2 _mouse;

    /// <summary>Chosen with Shift, the work comes after what the squads have been told before. While drawing, Shift means a bend.</summary>
    private bool _isLater;

    public bool IsActive => _wish is not null;

    public WorkWish? Wish => _wish;

    /// <summary>True as soon as the player has begun something else that waits for a click.</summary>
    public Func<bool> IsInterrupted { get; set; } = () => false;

    /// <summary>Called before drawing begins, to drop whatever else waits for a click.</summary>
    public Action Began { get; set; } = () => { };

    /// <summary>What would be built if the button were let go now.</summary>
    /// <param name="Outpost">The outpost in front of which the squads find the place by themselves.</param>
    private sealed record WorkDraft(SimVector[] Path, float Facing, WorkKind Kind, List<int> Open, List<int> Blocked, List<int> Roofs, string Text, StructureState? Outpost);

    public override void _Ready()
    {
        // Above the 3D view and the map, below the overlay with its lists and cards.
        Layer = 0;
        _sheet = new Sheet(this) { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_sheet);
        _sheet.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_hint);
    }

    public void Start(WorkWish wish)
    {
        Cancel();
        Began();
        (_wish, _mouse, _isLater) = (wish, GetViewport().GetMousePosition(), wish.Ground is null && Planning.IsQueueing);
        _hint.Lift = wish.Ground is null ? 190 : 28;
    }

    public void Cancel()
    {
        (_wish, _draft, _pressedAt, _pressedGround, _isTurnedAround) = (null, null, null, null, false);
        _corners.Clear();
        _hint.Visible = false;
        _sheet.QueueRedraw();
    }

    /// <summary>Shows a work of the practice ground the way a line looks that is being drawn, or nothing. Not while drawing.</summary>
    /// <param name="own">The cells it takes up now: it may lie there again.</param>
    /// <returns>Whether any of it can stand there.</returns>
    public bool Preview(SandboxWork? work, IReadOnlyList<int> own)
    {
        if (IsActive || (work is null && _draft is null)) return true;
        _sheet.QueueRedraw();
        _draft = null;
        if (work is null) return true;
        var done = Done();
        var men = SandboxWork.MenAlong(work.Path);
        var (open, blocked) = WorkLayout.Cells(session.Map, work.Kind, work.Path, work.Facing, men, cell => own.Contains(cell) || IsOpen(cell, work.Kind, done));
        var roofs = work.HasCoveredWay ? WorkLayout.Cells(session.Map, WorkKind.Dugout, WorkLayout.CoveredWay(work.Path, work.Facing), work.Facing, men,
            cell => own.Contains(cell) || IsOpen(cell, WorkKind.Dugout, done)) : ([], []);
        _draft = new WorkDraft(work.Path, work.Facing, work.Kind, open, [.. blocked, .. roofs.Blocked], roofs.Open, "", null);
        return open.Count + roofs.Open.Count > 0;
    }

    public override void _Process(double delta)
    {
        if (_wish is not { } wish) return;
        if (IsInterrupted() || !session.CanCommand || (wish.Ground is null && Builders(wish).Length == 0))
        {
            Cancel();
            return;
        }
        _draft = Draft(wish, _mouse);
        _hint.Say(HintFor(wish), wish.Ground?.Problem() is { Length: > 0 } problem ? problem : _draft is { } draft ? ProblemOf(draft) : "");
        _sheet.QueueRedraw();
    }

    public override void _Input(InputEvent input)
    {
        if (input is InputEventMouse mouse) _mouse = mouse.Position;
        // Before the pause menu hears of Escape.
        if (_wish is null || Controls.AreTaken) return;
        if (input.IsActionPressed("ui_cancel")) Cancel();
        else if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter }) Finish();
        else if (input is InputEventKey { Pressed: true, Keycode: Key.Backspace } && _corners.Count > 0) _corners.RemoveAt(_corners.Count - 1);
        else if (Controls.TurnBuilding.IsPressed(input)) _isTurnedAround = !_isTurnedAround;
        else return;
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (_wish is not { } wish) return;
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button:
                (_pressedAt, _pressedGround) = (button.Position, views.GroundAt(button.Position)?.ToSim());
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                Release(wish, button);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }:
                Cancel();
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    private void Release(WorkWish wish, InputEventMouseButton button)
    {
        if (_pressedAt is null) return;
        if (button.ShiftPressed && CanBend(wish) && Line(button.Position) is { } line && line.Count <= FortifyCommand.MostBends + 1)
        {
            // The line goes on from here.
            _corners.Clear();
            _corners.AddRange(line);
            (_pressedAt, _pressedGround) = (null, null);
            return;
        }
        _draft = Draft(wish, button.Position);
        (_pressedAt, _pressedGround) = (null, null);
        Finish();
    }

    private void Finish()
    {
        if (_wish is not { } wish || _draft is not { } draft) return;
        if (wish.Ground is { } ground)
        {
            if (draft.Open.Count + draft.Roofs.Count == 0 || ground.Problem().Length > 0) return;
            ground.Put(draft.Path, draft.Facing);
            // Ready for the next one, until the player has had enough.
            _corners.Clear();
            (_draft, _isTurnedAround) = (null, false);
            return;
        }
        var squads = Builders(wish);
        var isLater = _isLater || Planning.IsQueueing;
        if (draft.Outpost is { } outpost)
        {
            // In front of an outpost the engineers find the best side themselves.
            planning.Send(new ActCommand(squads, Deed.Entrench, draft.Path[0]), isLater);
        }
        else
        {
            // Here nothing can be built, and the hint says so: the player may try another place.
            if (draft.Open.Count + draft.Roofs.Count == 0) return;
            planning.Send(new FortifyCommand(squads, wish.Kind, draft.Path[0], draft.Path[^1], draft.Facing,
                draft.Path.Length > 2 ? draft.Path[1..^1] : null, wish.IsPosition), isLater);
        }
        Cancel();
    }

    /// <summary>A nest is only turned. Everything else follows the line.</summary>
    private static bool CanBend(WorkWish wish) => wish.Kind != WorkKind.GunNest;

    /// <summary>Whether it matters which side looks to the enemy.</summary>
    private static bool HasFront(WorkKind kind) => kind is WorkKind.Trench or WorkKind.Sandbags or WorkKind.Dugout or WorkKind.Foxhole;

    private int[] Builders(WorkWish wish) => [.. session.Current.Squads
        .Where(squad => wish.Squads.Contains(squad.Id) && session.Current.Soldiers.Any(man => man.SquadId == squad.Id && man.IsFit)).Select(squad => squad.Id)];

    /// <summary>The corners so far and on to the mouse, or null while there is only a point.</summary>
    private List<SimVector>? Line(Vector2 mouse)
    {
        if (views.GroundAt(mouse)?.ToSim() is not { } here) return _corners.Count > 1 ? [.. _corners] : null;
        List<SimVector> line = [.. _corners];
        if (line.Count == 0)
        {
            if (_pressedAt is not { } pressed || _pressedGround is not { } start || pressed.DistanceTo(mouse) <= DragPixels) return null;
            line.Add(start);
        }
        if (SimVector.Distance(line[^1], here) >= ShortestStretch) line.Add(here);
        return line.Count > 1 ? line : null;
    }

    private WorkDraft? Draft(WorkWish wish, Vector2 mouse)
    {
        var line = Line(mouse);
        if (line is null && (_pressedGround ?? views.GroundAt(mouse)?.ToSim()) is null) return null;
        var place = _pressedGround ?? _corners.Cast<SimVector?>().FirstOrDefault() ?? views.GroundAt(mouse)?.ToSim() ?? line![0];
        var builders = wish.Ground is null ? session.Current.Soldiers.Where(man => wish.Squads.Contains(man.SquadId) && man.IsFit).ToList() : [];
        if (wish.Ground is null && builders.Count == 0) return null;
        var men = wish.Ground is null ? builders.Count : line is not null && CanBend(wish) ? SandboxWork.MenAlong(WorkLayout.Shorten(line)) : SandboxWork.UsualMen;
        var centre = builders.Count == 0 ? place : builders.Aggregate(SimVector.Zero, (sum, man) => sum + man.Position) / builders.Count;
        var threat = wish.Ground is { } ground ? ground.EnemyOf(place) : session.Current.Soldiers.Where(man => man.Player != session.Player && man.IsFit && SimVector.Distance(man.Position, place) < ThreatMetres)
            .Select(man => (SimVector?)man.Position).MinBy(position => SimVector.Distance(position!.Value, place));

        SimVector[] path;
        float facing;
        if (line is not null && CanBend(wish))
        {
            path = WorkLayout.Shorten(line);
            // As the simulation does it: towards the enemy if one is known, else away from where the squads are.
            facing = WorkLayout.FacingTowards(path, threat ?? 2 * WorkLayout.Middle(path) - centre);
        }
        else
        {
            var ahead = line is not null ? line[^1] - line[0] : (threat ?? 2 * place - centre) - place;
            facing = Formations.Facing(ahead.Length() < 0.1f ? SimVector.UnitX : ahead);
            path = Usual(wish, place, facing, men);
        }
        if (_isTurnedAround) facing += Mathf.Pi;

        var outpost = wish.IsPosition && line is null ? OutpostAt(place) : null;
        var done = Done();
        var (open, blocked) = WorkLayout.Cells(session.Map, wish.Kind, path, facing, men, cell => IsOpen(cell, wish.Kind, done));
        var roofs = wish.IsPosition
            ? WorkLayout.Cells(session.Map, WorkKind.Dugout, WorkLayout.CoveredWay(path, facing), facing, men, cell => IsOpen(cell, WorkKind.Dugout, done)) : ([], []);
        if (outpost is not null) return new WorkDraft([place], facing, wish.Kind, [], [], [], "", outpost);
        var text = Describe(wish, path, open.Count, roofs.Open.Count, men, done, open, roofs.Open);
        return new WorkDraft(path, facing, wish.Kind, open, [.. blocked, .. roofs.Blocked], roofs.Open, text, null);
    }

    /// <summary>What stands finished in which cell, as far as the player knows.</summary>
    private Dictionary<int, WorkKind> Done() =>
        session.Current.Works.Where(work => work.Progress >= 1).ToDictionary(work => session.Map.Index(work.X, work.Z), work => work.Kind);

    private static SimVector[] Usual(WorkWish wish, SimVector place, float facing, int men)
    {
        if (!wish.IsPosition) return WorkLayout.Usual(wish.Kind, place, facing, men);
        var half = Formations.Right(facing) * Balance.Default.Works.PositionFront / 2;
        return [place - half, place + half];
    }

    private StructureState? OutpostAt(SimVector place) => session.Current.Operation is not { } operation ? null
        : operation.Structures.Where(structure => structure.Kind == StructureKind.Outpost && structure.Player == session.Player
                && SimVector.Distance(OperationText.Middle(structure), place) <= Balance.Default.Works.PositionAtOutpost)
            .Select(structure => (StructureState?)structure).MinBy(structure => SimVector.Distance(OperationText.Middle(structure!.Value), place));

    /// <summary>By what the player knows. The simulation has the last word.</summary>
    private bool IsOpen(int cell, WorkKind kind, Dictionary<int, WorkKind> done)
    {
        int x = cell % session.Map.Width, z = cell / session.Map.Width;
        // Who joined a match over the network has the map without the buildings of the bases.
        if (session.Current.Operation is { } operation && Array.Exists(operation.Structures, structure =>
            x >= structure.X && x < structure.X + structure.Width && z >= structure.Z && z < structure.Z + structure.Depth)) return false;
        WorkKind? there = done.TryGetValue(cell, out var known) ? known : null;
        return WorkLayout.IsOpen(session.Map, x, z, kind, there, there is { } dug && dug.IsDug() ? WorkLayout.Depth(dug) : 0);
    }

    /// <summary>How long it gets, what it costs and how long it takes the men.</summary>
    private string Describe(WorkWish wish, SimVector[] path, int pieces, int roofs, int men, Dictionary<int, WorkKind> done, List<int> open, List<int> covered)
    {
        if (pieces + roofs == 0) return "";
        var facts = new List<string>();
        if (wish.Kind == WorkKind.Foxhole) facts.Add(pieces == 1 ? "1 Loch" : Words.Of($"{pieces} Löcher"));
        else if (wish.Kind != WorkKind.GunNest) facts.Add(Words.Of($"{WorkLayout.Length(path):0} m"));
        if (wish.Ground is not null) return string.Join(", ", facts);
        var cost = CostOf(wish.Kind, pieces) + CostOf(WorkKind.Dugout, roofs);
        if (session.Current.Operation is not null && cost > 0) facts.Add(Words.Of($"{cost:0} Nachschub"));

        var speed = session.Current.Squads.Where(squad => wish.Squads.Contains(squad.Id)).All(squad => squad.Type == SquadType.Engineer) ? Balance.Default.Works.EngineerSpeed : 1;
        float Work(WorkKind kind, List<int> cells) => cells.Count == 0 ? 0 : MathF.Max(1, (float)cells.Count / men) * WorkLayout.Seconds(kind)
            * (kind == WorkKind.Dugout ? cells.Average(cell => done.GetValueOrDefault(cell) == WorkKind.Trench ? 1 - WorkKinds.DugShare : 1) : 1) / speed;
        var seconds = Work(wish.Kind, open) + Work(WorkKind.Dugout, covered);
        var minutes = Mathf.RoundToInt(seconds / 60);
        facts.Add(seconds <= 50 ? Words.Of($"etwa {MathF.Ceiling(seconds / 10) * 10:0} Sekunden") : minutes <= 1 ? "etwa 1 Minute" : Words.Of($"etwa {minutes} Minuten"));
        return string.Join(", ", facts.Select(fact => Words.Of(fact)));
    }

    private static float CostOf(WorkKind kind, int pieces) => kind.NeedsEngineers() ? pieces * Balance.Default.Works.Engineering[kind].Cost : 0;

    private string ProblemOf(WorkDraft draft)
    {
        if (draft.Outpost is not null) return "";
        if (draft.Open.Count + draft.Roofs.Count == 0) return "Hier lässt sich nichts bauen.";
        var cost = CostOf(draft.Kind, draft.Open.Count) + CostOf(WorkKind.Dugout, draft.Roofs.Count);
        if (session.Current.Operation is { } operation && operation.Supply < cost)
            return "Dafür reicht dein Nachschub noch nicht. Gebaut wird, so weit er reicht.";
        return WorkLayout.Length(draft.Path) >= Balance.Default.Works.LongestLine - 0.1f ? Words.Of($"Länger als {Balance.Default.Works.LongestLine} m geht nicht auf einmal.") : "";
    }

    private string HintFor(WorkWish wish)
    {
        var name = Words.Of(wish.IsPosition ? Controls.Entrench.Label : OrderCard.NameOf(wish.Kind));
        if (_isLater) name = Words.Of($"Danach: {name}");
        if (_draft?.Outpost is not null) return Words.Of($"{name}: Ein Klick baut sie vor dem Vorposten, Ziehen legt die Linie selbst fest. Rechtsklick bricht ab.");
        if (!CanBend(wish)) return Words.Of($"{name}: Ein Klick baut sie hier, Ziehen legt fest, wohin sie schaut. Rechtsklick bricht ab.");
        if (_corners.Count > 0) return Words.Of($"{name}: Ein Klick beendet die Linie, mit Umschalt setzt er noch eine Ecke. Rechtsklick bricht ab.");
        var turn = !HasFront(wish.Kind) || Controls.TurnBuilding.Key == Key.None ? "" : Words.Of($" {Controls.TurnBuilding.KeyName} dreht sie um.");
        return Words.Of($"{name}: Linie ziehen oder für die übliche Länge klicken. Umschalt setzt Ecken.{turn} Rechtsklick bricht ab.");
    }

    private Vector2? Project(SimVector place, float height = 0.12f)
    {
        var point = session.Map.ToWorld(place) + Vector3.Up * height;
        return views.IsBehind(point) ? null : views.ToScreen(point);
    }

    /// <summary>Draws the cells flat on the ground, with strokes on the side the work looks to.</summary>
    private sealed partial class Sheet(WorkPlacement tool) : Control
    {
        private const int FontSize = 16;
        private const float TickEvery = 4;
        private const float TickMetres = 1.8f;
        private const float NestArrowMetres = 7;

        private bool IsMap => tool.IsOnMap;
        private Color Main => IsMap ? MenuStyle.Ink : MenuStyle.Light;
        private Color Ground => MenuStyle.Amber;
        private Color Edge => IsMap ? new Color(MenuStyle.Paper, 0.85f) : new Color(MenuStyle.Night, 0.75f);

        public override void _Draw()
        {
            if (tool._draft is not { } draft) return;
            if (draft.Outpost is { } outpost)
            {
                var (x, z) = (outpost.X, outpost.Z);
                Outline([new(x, z), new(x + outpost.Width, z), new(x + outpost.Width, z + outpost.Depth), new(x, z + outpost.Depth)], Main);
                return;
            }
            foreach (var cell in draft.Open) Fill(cell, new Color(Ground, 0.55f));
            foreach (var cell in draft.Roofs) Fill(cell, new Color(Ground, 0.9f));
            foreach (var cell in draft.Blocked) Fill(cell, new Color(MenuStyle.Alarm, 0.65f));
            if (draft.Kind == WorkKind.DroneNet)
            {
                var turn = Formations.Facing(WorkLayout.Along(draft.Path));
                foreach (var cell in draft.Open) Square(tool.Centre(cell), 3.5f, turn);
            }

            var ahead = Formations.Direction(draft.Facing);
            if (draft.Kind == WorkKind.GunNest) Arrow(WorkLayout.Middle(draft.Path), ahead);
            else
            {
                Way(draft.Path);
                // Every stretch of a bent line has its own front.
                for (var i = 1; i < draft.Path.Length && HasFront(draft.Kind); i++) Ticks(draft.Path[i - 1], draft.Path[i], ahead);
            }
            if (draft.Text.Length > 0) Write(draft.Text, tool._mouse + new Vector2(22, -14));
        }

        private void Fill(int cell, Color color)
        {
            var middle = tool.Centre(cell);
            if (Corners(middle, 0.46f, 0) is { } corners) DrawColoredPolygon(corners, color);
        }

        private void Square(SimVector middle, float half, float turn)
        {
            if (Corners(middle, half, turn) is { } corners) Stroke([.. corners, corners[0]], 1.6f, new Color(Main, 0.8f));
        }

        private void Outline(SimVector[] corners, Color color)
        {
            Vector2[] points = [.. corners.Append(corners[0]).Select(corner => tool.Project(corner)).OfType<Vector2>()];
            if (points.Length == corners.Length + 1) Stroke(points, 3, color);
        }

        private Vector2[]? Corners(SimVector middle, float half, float turn)
        {
            SimVector along = Formations.Direction(turn) * half, across = Formations.Right(turn) * half;
            Vector2[] corners = [.. new[] { middle - along - across, middle + along - across, middle + along + across, middle - along + across }
                .Select(corner => tool.Project(corner)).OfType<Vector2>()];
            // Seen from the side a square is a mere line, which cannot be filled.
            return corners.Length == 4 && Mathf.Abs((corners[2] - corners[0]).Cross(corners[3] - corners[1])) > 0.5f ? corners : null;
        }

        private void Way(SimVector[] path)
        {
            for (var i = 1; i < path.Length; i++) Line(path[i - 1], path[i], 2.4f);
        }

        private void Ticks(SimVector from, SimVector to, SimVector ahead)
        {
            var length = SimVector.Distance(from, to);
            if (length < 1) return;
            var along = (to - from) / length;
            var normal = new SimVector(-along.Y, along.X);
            if (SimVector.Dot(normal, ahead) < 0) normal = -normal;
            var count = Math.Max(1, (int)(length / TickEvery));
            for (var i = 0; i < count; i++)
            {
                var foot = from + along * length * (i + 0.5f) / count;
                Line(foot + normal * 0.5f, foot + normal * (0.5f + TickMetres), 2);
            }
        }

        private void Arrow(SimVector from, SimVector ahead)
        {
            var tip = from + ahead * NestArrowMetres;
            var side = new SimVector(-ahead.Y, ahead.X);
            Line(from + ahead, tip, 2.6f);
            Line(tip - ahead * 1.6f + side * 1.1f, tip, 2.6f);
            Line(tip - ahead * 1.6f - side * 1.1f, tip, 2.6f);
        }

        /// <summary>Follows the ground from one place to the other.</summary>
        private void Line(SimVector from, SimVector to, float width)
        {
            var parts = Math.Clamp((int)MathF.Ceiling(SimVector.Distance(from, to) / 2), 1, 60);
            Vector2[] points = [.. Enumerable.Range(0, parts + 1).Select(part => tool.Project(SimVector.Lerp(from, to, part / (float)parts))).OfType<Vector2>()];
            if (points.Length > 1) Stroke(points, width, Main);
        }

        private void Stroke(Vector2[] points, float width, Color color)
        {
            DrawPolyline(points, Edge, width + 2.5f, true);
            DrawPolyline(points, color, width, true);
        }

        private void Write(string text, Vector2 place)
        {
            var font = MenuStyle.Bold;
            text = Words.Of(text);
            var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize);
            place = place.Clamp(new Vector2(12, 30), GetViewportRect().Size - size - new Vector2(12, 12));
            // On a dark plate in both views, as it often lies over the line itself.
            DrawRect(new Rect2(place + new Vector2(-8, -font.GetAscent(FontSize) - 4), size + new Vector2(16, 8)), new Color(MenuStyle.Night, 0.85f));
            DrawString(font, place, text, HorizontalAlignment.Left, -1, FontSize, MenuStyle.Light);
        }
    }

    private bool IsOnMap => views.Share >= 0.5f;

    private SimVector Centre(int cell) => session.Map.Centre(cell);
}
