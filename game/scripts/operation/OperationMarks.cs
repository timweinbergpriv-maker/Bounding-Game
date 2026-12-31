using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// What an operation adds to the picture of the battle, over the 3D view and on the map: sites and
/// whose they are, the buildings of the bases, the roads the supply takes, where they are closed,
/// and the lorries on them.
/// </summary>
public sealed class OperationMarks(IGameSession session, Func<BuildSketch?> building, Func<FireSketch?> aiming)
{
    /// <summary>Closed points of a road this close to each other are told as one place.</summary>
    private const float SameBlock = 45;

    private static readonly OperationValues Rules = Balance.Default.Operation;

    private readonly SupplyRoads _roads = SupplyRoads.Of(session.Map);
    private Vector3[]? _roadPoints;

    /// <summary>Where the overlay lies on the screen. Nothing is written into it.</summary>
    public Func<IReadOnlyList<Rect2>> Overlay { get; set; } = () => [];

    private Vector3[] RoadPoints => _roadPoints ??= [.. _roads.Points.Select(point => session.Map.ToWorld(point) + Vector3.Up * 0.3f)];

    /// <param name="signs">What the signs of the squads cover. The words here make room for them.</param>
    public void DrawOnBattlefield(CanvasItem canvas, IGroundView view, IReadOnlyList<Rect2> signs)
    {
        Begin(signs);
        if (session.Current.Operation is not { } operation) return;
        var picture = canvas.GetViewportRect().Grow(60);
        DrawWays(operation, (from, to, isClosed) =>
        {
            if (view.IsBehind(RoadPoints[from]) || view.IsBehind(RoadPoints[to])) return;
            Vector2 a = view.ToScreen(RoadPoints[from]), b = view.ToScreen(RoadPoints[to]);
            if (!picture.HasPoint(a) && !picture.HasPoint(b)) return;
            canvas.DrawLine(a, b, isClosed ? new Color(MenuStyle.Alarm, 0.9f) : new Color(MenuStyle.Light, 0.5f), isClosed ? 3 : 2, true);
        });
        foreach (var block in Blocks(operation))
        {
            var place = session.Map.ToWorld(block) + Vector3.Up * 2.2f;
            if (!view.IsBehind(place)) Write(canvas, block, view.ToScreen(place), "Weg gesperrt", 14, MenuStyle.Alarm, MenuStyle.Night, true);
        }

        foreach (var truck in operation.Trucks.Where(truck => !truck.IsWreck))
        {
            if (!truck.IsHeld) continue;
            var top = session.Map.ToWorld(truck.Position) + Vector3.Up * (TruckModel.Height + 0.8f);
            if (view.IsBehind(top)) continue;
            var isOwn = truck.Player == session.Player;
            Write(canvas, truck.Position, view.ToScreen(top), isOwn ? "Lastwagen wird aufgehalten" : "Lastwagen gestoppt", 13,
                isOwn ? MenuStyle.Alarm : Tint(truck.Player, isOnPaper: false), MenuStyle.Night, isOwn);
        }

        foreach (var site in operation.Sites)
        {
            var top = session.Map.ToWorld(site.Position) + Vector3.Up * (FlagModel.Height + 1);
            if (view.IsBehind(top)) continue;
            var place = view.ToScreen(top);
            if (!picture.HasPoint(place)) continue;
            var isCut = site.Owner == session.Player && !site.IsLinked;
            Write(canvas, site.Position, place, isCut ? Words.Of($"{SiteLabel(site, operation)}, abgeschnitten") : SiteLabel(site, operation), 15, isCut ? MenuStyle.Alarm : Tint(site.Owner, isOnPaper: false), MenuStyle.Night, isCut);
            if (site.Taker < 0 || site.Progress is <= 0.01f or >= 1) continue;
            var bar = new Rect2(place + new Vector2(-36, 6), new Vector2(72, 4));
            canvas.DrawRect(bar.Grow(1), new Color(MenuStyle.Night, 0.6f));
            canvas.DrawRect(bar with { Size = new Vector2(bar.Size.X * site.Progress, bar.Size.Y) }, Tint(site.Taker, isOnPaper: false));
        }

        foreach (var structure in operation.Structures)
        {
            var top = StructureView.GroundOf(session.Map, structure.X, structure.Z, structure.Width, structure.Depth)
                + Vector3.Up * (Rules.Structures[structure.Kind].Height + (structure.Kind == StructureKind.Base ? 5 : 1.2f));
            if (view.IsBehind(top)) continue;
            var place = view.ToScreen(top);
            if (!picture.HasPoint(place)) continue;
            var isOwn = structure.Player == session.Player;
            var isAttacked = isOwn && structure.Kind == StructureKind.Base && operation.BaseFall > 0;
            var color = isAttacked ? MenuStyle.Alarm : Tint(structure.Player, isOnPaper: false);
            var note = StructureNote(structure, operation);
            Write(canvas, OperationText.Middle(structure), place, note.Length > 0 ? Words.Of($"{OperationText.NameOf(structure.Kind)}, {note}") : OperationText.NameOf(structure.Kind), 13,
                note.Length > 0 || !isOwn || isAttacked ? color : new Color(color, 0.7f), MenuStyle.Night);
        }

        foreach (var (tail, tip) in Threats(operation))
        {
            const float width = 3;
            var along = SimVector.Normalize(tip - tail);
            var across = new SimVector(-along.Y, along.X) * width;
            var neck = tip - along * 10;
            SimVector[] outline = [tail - across, neck - across, neck - 2.4f * across, tip, neck + 2.4f * across, neck + across, tail + across];
            var corners = outline.Select(point => session.Map.ToWorld(point) + Vector3.Up * 0.4f).ToArray();
            if (corners.Any(view.IsBehind)) continue;
            canvas.DrawPolyline([.. corners.Append(corners[0]).Select(view.ToScreen)], new Color(SideColors.Enemy, 0.8f), 2.2f, true);
            Write(canvas, tail, view.ToScreen(session.Map.ToWorld((tail + tip) / 2) + Vector3.Up * 4), "Angriff erwartet", 14, SideColors.Enemy, MenuStyle.Night, true);
        }

        foreach (var ring in FireRings(operation))
            DrawRing(canvas, view, ring.Middle, ring.Radius, ring.IsAlarm ? MenuStyle.Alarm : MenuStyle.Light, ring.IsAlarm ? 2 : 1.6f);
        if (operation.Artillery.Mission is { } call)
        {
            var place = session.Map.ToWorld(call.Target) + Vector3.Up * 2.5f;
            if (!view.IsBehind(place)) Write(canvas, call.Target, view.ToScreen(place), Words.Of($"Artillerie: {OperationText.Of(call)}"), 14, call.IsHeld ? MenuStyle.Alarm : MenuStyle.Light, MenuStyle.Night, call.IsHeld);
        }

        if (building() is not { } sketch) return;
        foreach (var (middle, radius) in Reach(operation, sketch.Kind))
            DrawRing(canvas, view, middle, radius, new Color(MenuStyle.Light, sketch.IsAllowed ? 0.55f : 0.8f), 1.6f);
    }

    /// <summary>The ring follows the ground, so that it shows on a slope where it ends.</summary>
    private void DrawRing(CanvasItem canvas, IGroundView view, SimVector middle, float radius, Color color, float width)
    {
        const int steps = 72;
        Vector2? last = null;
        for (var i = 0; i <= steps; i++)
        {
            var point = session.Map.ToWorld(middle + radius * new SimVector(MathF.Cos(MathF.Tau * i / steps), MathF.Sin(MathF.Tau * i / steps))) + Vector3.Up * 0.3f;
            Vector2? now = view.IsBehind(point) ? null : view.ToScreen(point);
            if (last is { } from && now is { } to) canvas.DrawLine(from, to, color, width, true);
            last = now;
        }
    }

    /// <summary>
    /// Where the shells of the running call come down, and of the one that is being aimed. For the latter
    /// the distance that own men have to keep is shown as well.
    /// </summary>
    private IEnumerable<(SimVector Middle, float Radius, bool IsAlarm)> FireRings(OperationState operation)
    {
        var rules = Balance.Default.Artillery;
        if (operation.Artillery.Mission is { } call) yield return (call.Target, RadiusOf(call.Kind), call.IsHeld);
        if (aiming() is not { } aim) yield break;
        yield return (aim.Target, RadiusOf(aim.Kind), !aim.IsAllowed);
        if (aim.Kind == FireKind.Explosive) yield return (aim.Target, rules.OwnMenClearance, true);
    }

    /// <summary>What a call reaches: where its shells fall, or how far its flares light the ground.</summary>
    private static float RadiusOf(FireKind kind) =>
        kind == FireKind.Flare ? Balance.Default.Artillery.Flare.Radius : Balance.Default.Artillery.Calls[kind].Scatter;

    /// <summary>
    /// The circles in which a building of the kind may stand: around the base, and for an aid
    /// station around every finished outpost as well. An outpost stands outside them, at a road.
    /// </summary>
    private IEnumerable<(SimVector Middle, float Radius)> Reach(OperationState operation, StructureKind kind)
    {
        if (kind == StructureKind.Outpost) yield break;
        foreach (var structure in operation.Structures)
        {
            if (structure.Player != session.Player) continue;
            if (structure.Kind == StructureKind.Base) yield return (OperationText.Middle(structure), Rules.BuildRadius);
            if (structure is { Kind: StructureKind.Outpost, Built: >= 1 } && kind == StructureKind.AidStation) yield return (OperationText.Middle(structure), Rules.Outpost.Range);
        }
    }

    /// <param name="signs">As on the battlefield.</param>
    public void DrawOnMap(CanvasItem canvas, Transform2D view, IReadOnlyList<Rect2> signs)
    {
        Begin(signs);
        if (session.Current.Operation is not { } operation) return;
        var scale = view.Scale.X;
        DrawWays(operation, (from, to, isClosed) =>
            canvas.DrawLine(OnMap(view, _roads.Points[from]), OnMap(view, _roads.Points[to]),
                isClosed ? MenuStyle.AlarmInk : new Color(MenuStyle.Ink, 0.85f), isClosed ? 4 : 3.2f, true));
        foreach (var block in Blocks(operation))
        {
            var middle = OnMap(view, block);
            foreach (var turn in new[] { -1, 1 })
                canvas.DrawLine(middle + new Vector2(-7, -7 * turn), middle + new Vector2(7, 7 * turn), MenuStyle.AlarmInk, 3, true);
            Write(canvas, block, middle + new Vector2(0, -12), "Weg gesperrt", 13, MenuStyle.AlarmInk, MenuStyle.Paper, true);
        }

        foreach (var site in operation.Sites)
        {
            var (foot, color) = (OnMap(view, site.Position), Tint(site.Owner, isOnPaper: true));
            canvas.DrawArc(foot, site.Radius * scale, 0, Mathf.Tau, 48, new Color(color, 0.35f), 1.2f, true);
            var top = foot + Vector2.Up * 20;
            canvas.DrawColoredPolygon([top, top + new Vector2(14, 5), top + new Vector2(0, 10)], color);
            canvas.DrawLine(foot, top, MenuStyle.Ink, 1.6f, true);
            canvas.DrawArc(foot, 3, 0, Mathf.Tau, 14, MenuStyle.Ink, 1.4f, true);
            var isCut = site.Owner == session.Player && !site.IsLinked;
            Write(canvas, site.Position, foot + new Vector2(0, 18), isCut ? Words.Of($"{SiteLabel(site, operation)}, abgeschnitten") : SiteLabel(site, operation), 13, isCut ? MenuStyle.AlarmInk : color, MenuStyle.Paper, isCut);
            if (site.Taker >= 0 && site.Progress is > 0.01f and < 1)
                canvas.DrawArc(foot, 9, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * site.Progress, 32, Tint(site.Taker, isOnPaper: true), 3, true);
        }

        foreach (var truck in operation.Trucks.Where(truck => !truck.IsWreck))
        {
            var isOwn = truck.Player == session.Player;
            var color = truck.IsHeld && isOwn ? MenuStyle.AlarmInk : Tint(truck.Player, isOnPaper: true);
            DrawLorry(canvas, OnMap(view, truck.Position), truck.Facing, Mathf.Clamp(scale * TruckModel.Length, 14, 30), MenuStyle.Paper.Lerp(color, 0.2f), color);
            if (truck.IsHeld && isOwn) Write(canvas, truck.Position, OnMap(view, truck.Position) + new Vector2(0, -9), "Lastwagen wird aufgehalten", 12, color, MenuStyle.Paper, true);
        }

        foreach (var structure in operation.Structures)
        {
            var color = Tint(structure.Player, isOnPaper: true);
            Vector2[] corners =
            [
                view * new Vector2(structure.X, structure.Z), view * new Vector2(structure.X + structure.Width, structure.Z),
                view * new Vector2(structure.X + structure.Width, structure.Z + structure.Depth), view * new Vector2(structure.X, structure.Z + structure.Depth),
            ];
            if (structure.Built >= 1) canvas.DrawColoredPolygon(corners, new Color(color, 0.8f));
            canvas.DrawPolyline([.. corners, corners[0]], color, 1.6f, true);
            if (scale < 2.2f && structure.Kind != StructureKind.Base) continue;
            var note = StructureNote(structure, operation);
            Write(canvas, OperationText.Middle(structure), (corners[0] + corners[1]) / 2 + new Vector2(0, -6), note.Length > 0 ? Words.Of($"{OperationText.NameOf(structure.Kind)}, {note}") : OperationText.NameOf(structure.Kind), 12, color, MenuStyle.Paper);
        }

        foreach (var ring in FireRings(operation))
            canvas.DrawArc(OnMap(view, ring.Middle), ring.Radius * scale, 0, Mathf.Tau, 64, ring.IsAlarm ? MenuStyle.AlarmInk : MenuStyle.Ink, 1.8f, true);
        if (operation.Artillery.Mission is { } call)
            Write(canvas, call.Target, OnMap(view, call.Target) + new Vector2(0, 5), Words.Of($"Artillerie: {OperationText.Of(call)}"), 13, call.IsHeld ? MenuStyle.AlarmInk : MenuStyle.Ink, MenuStyle.Paper, call.IsHeld);
        foreach (var (tail, tip) in Threats(operation))
        {
            Vector2 from = OnMap(view, tail), to = OnMap(view, tip), way = (to - from).Normalized(), along = way * 14, across = along.Orthogonal() * 0.6f;
            canvas.DrawLine(from, to - along, SideColors.EnemyInk, 4, true);
            canvas.DrawColoredPolygon([to, to - along + across, to - along - across], SideColors.EnemyInk);
            Write(canvas, tail, to + way * (12 + 48 * Mathf.Abs(way.X)) + new Vector2(0, 5), "Angriff erwartet", 13, SideColors.EnemyInk, MenuStyle.Paper, true);
        }

        if (building() is not { } sketch) return;
        foreach (var (middle, radius) in Reach(operation, sketch.Kind))
            canvas.DrawArc(OnMap(view, middle), radius * scale, 0, Mathf.Tau, 64, new Color(MenuStyle.Ink, 0.6f), 1.4f, true);
        var place = new Rect2(view * new Vector2(sketch.X, sketch.Z), new Vector2(sketch.Width, sketch.Depth) * scale);
        var ink = sketch.IsAllowed ? MenuStyle.Ink : MenuStyle.AlarmInk;
        canvas.DrawRect(place, new Color(ink, 0.3f));
        canvas.DrawRect(place, ink, false, 1.8f);
    }

    /// <summary>Arrows from the edge of the map towards the position, where the next wave is expected. Once it is there, the men show it themselves.</summary>
    private static IEnumerable<(SimVector Tail, SimVector Tip)> Threats(OperationState operation)
    {
        const float shortest = 30, longest = 60;
        if (operation is not { Winner: < 0, Defence: { Phase: WavePhase.Lull } defence }) yield break;
        var home = OperationText.Middle(operation.Structures.FirstOrDefault(structure => structure.Kind == StructureKind.Base));
        foreach (var axis in defence.Axes)
        {
            var way = home - axis;
            yield return (axis, axis + way / way.Length() * Math.Clamp(way.Length() * 0.4f, shortest, longest));
        }
    }

    /// <summary>Own in the colour of the text, the enemy in the colour chosen for it, nobody's faint.</summary>
    public Color Tint(int owner, bool isOnPaper) =>
        owner < 0 ? isOnPaper ? new Color(MenuStyle.Ink, 0.5f) : MenuStyle.FaintLight
        : owner == session.Player ? isOnPaper ? MenuStyle.Ink : MenuStyle.Light
        : isOnPaper ? SideColors.EnemyInk : SideColors.Enemy;

    private static string SiteLabel(in SiteState site, OperationState operation) => Words.Of($"{OperationText.NameOf(site.Kind)} +{operation.InflowOf(site.Kind):0}");

    /// <summary>What is going on in a building of one's own. Of the enemy's nothing is known.</summary>
    private string StructureNote(in StructureState structure, OperationState operation)
    {
        if (structure.Player != session.Player) return "";
        if (structure.IsWaiting) return "wartet auf Pioniere";
        if (structure.Built < 1) return structure.IsDamaged ? Words.Of($"beschädigt, {structure.Built * 100:0} %") : $"{structure.Built * 100:0} %";
        if (structure.Kind == StructureKind.Outpost)
            return !structure.IsLinked ? Words.Of($"Vorrat {structure.Stock:0} von {Rules.Outpost.Stock:0}, abgeschnitten")
                : structure.Wanted == 0 ? Words.Of($"Vorrat {structure.Stock:0} von {Rules.Outpost.Stock:0}")
                : operation.Men >= operation.MenLimit ? Words.Of($"Vorrat {structure.Stock:0} von {Rules.Outpost.Stock:0}, kein Ersatz, Höchstzahl erreicht")
                : Words.Of($"Vorrat {structure.Stock:0} von {Rules.Outpost.Stock:0}, Ersatz für {structure.Wanted} Mann kommt");
        // Squads that have lost men wait at the base for new ones. Why none come is worth more than the queue.
        if (structure.Kind == StructureKind.Base && structure.Wanted > 0)
            return !operation.IsBaseLinked ? "Ersatz wartet auf freien Weg"
                : operation.Men >= operation.MenLimit ? "Kein Ersatz, Höchstzahl erreicht"
                : operation.Supply < Rules.Squads[SquadType.Rifle].Replacement ? "Kein Ersatz, zu wenig Nachschub"
                : Words.Of($"Ersatz für {structure.Wanted} Mann kommt mit dem nächsten Lastwagen");
        if (structure.Queue.First is not { } type) return "";
        var seconds = Mathf.CeilToInt((1 - structure.Trained) * Rules.Squads[type].Seconds);
        return !operation.IsBaseLinked ? Words.Of($"{ArmyView.TypeName(type)} warten auf freien Weg")
            : structure.Trained >= 1 ? Words.Of($"{ArmyView.TypeName(type)}: Höchstzahl erreicht")
            : Words.Of($"{ArmyView.TypeName(type)} in {seconds} s");
    }

    /// <summary>Calls for every stretch of road that the supply takes or would have to take.</summary>
    private void DrawWays(OperationState operation, Action<int, int, bool> draw)
    {
        if (operation.Roads.Length != _roads.Points.Count) return;
        foreach (var (from, to) in _roads.Stretches)
        {
            byte a = operation.Roads[from], b = operation.Roads[to];
            if (a != 0 && b != 0) draw(from, to, a == 2 || b == 2);
        }
    }

    /// <summary>The middles of the closed parts of the supply roads.</summary>
    private List<SimVector> Blocks(OperationState operation)
    {
        var blocks = new List<(SimVector Sum, int Count)>();
        if (operation.Roads.Length != _roads.Points.Count) return [];
        for (var point = 0; point < operation.Roads.Length; point++)
        {
            if (operation.Roads[point] != 2) continue;
            var near = blocks.FindIndex(block => SimVector.Distance(block.Sum / block.Count, _roads.Points[point]) < SameBlock);
            if (near < 0) blocks.Add((_roads.Points[point], 1));
            else blocks[near] = (blocks[near].Sum + _roads.Points[point], blocks[near].Count + 1);
        }
        return [.. blocks.Select(block => block.Sum / block.Count)];
    }

    /// <summary>The nearest closed part of a road, or the place itself when there is none.</summary>
    public SimVector ClosedRoadNear(SimVector place) =>
        session.Current.Operation is { } operation ? Blocks(operation).OrderBy(block => SimVector.Distance(block, place)).FirstOrDefault(place) : place;

    /// <summary>A lorry seen from above: a long box with the cab set off at the front.</summary>
    public static void DrawLorry(CanvasItem canvas, Vector2 middle, float facing, float length, Color color, Color edge)
    {
        Vector2 along = Vector2.FromAngle(facing) * length / 2, across = along.Orthogonal() * 0.4f;
        Vector2[] corners = [middle - along - across, middle + along - across, middle + along + across, middle - along + across];
        var line = length > 12 ? 1.6f : 1;
        canvas.DrawColoredPolygon(corners, color);
        canvas.DrawPolyline([.. corners, corners[0]], edge, line, true);
        canvas.DrawLine(middle + along * 0.45f - across, middle + along * 0.45f + across, edge, line, true);
    }

    private static Vector2 OnMap(Transform2D view, SimVector place) => view * new Vector2(place.X, place.Y);

    private readonly List<Rect2> _taken = [];

    /// <summary>What the signs and the texts of the operation cover together, after it was drawn.</summary>
    public IReadOnlyList<Rect2> Areas => _taken;

    private readonly Dictionary<SimVector, int> _rows = [];

    private void Begin(IReadOnlyList<Rect2> signs)
    {
        _taken.Clear();
        _taken.AddRange(signs);
        if (_rows.Count > 300) _rows.Clear();
    }

    /// <summary>
    /// Text centred above a place, with an edge that keeps it readable on any ground. Where a sign or another text is in
    /// the way it moves up or down by some rows. Without a free row only an alarm is written all the same.
    /// </summary>
    /// <param name="about">The place in the world it belongs to, so that it keeps to its row while that is free.</param>
    private void Write(CanvasItem canvas, SimVector about, Vector2 place, string text, int size, Color color, Color edge, bool isUrgent = false)
    {
        const float width = 420;
        text = Words.Of(text);
        var room = MenuStyle.Bold.GetStringSize(text, fontSize: size);
        var covered = new Rect2(place.X - room.X / 2, place.Y - size, room.X, size + 3);
        if (Overlay().Any(part => part.Intersects(covered))) return;
        int[] rows = [_rows.GetValueOrDefault(about), 0, -1, 1, -2, 2, -3, 3];
        var free = Array.FindIndex(rows, row => !_taken.Exists(part => part.Intersects(Moved(row))));
        if (free < 0 && !isUrgent) return;
        var chosen = free < 0 ? 0 : rows[free];
        _rows[about] = chosen;
        _taken.Add(Moved(chosen));
        var corner = place + Vector2.Down * chosen * (size + 4) - new Vector2(width / 2, 0);
        canvas.DrawStringOutline(MenuStyle.Bold, corner, text, HorizontalAlignment.Center, width, size, 6, new Color(edge, 0.75f));
        canvas.DrawString(MenuStyle.Bold, corner, text, HorizontalAlignment.Center, width, size, color);

        Rect2 Moved(int row) => covered with { Position = covered.Position + Vector2.Down * row * (size + 4) };
    }
}
