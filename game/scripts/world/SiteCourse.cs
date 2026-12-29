using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The course of what is planned and not built yet, as strips and squares on the ground. The view of the
/// ground and the map draw the same.
/// </summary>
/// <param name="Rows">The planned pieces of trenches, walls and lines.</param>
/// <param name="Squares">Nets and what stands alone, with half the length of a side.</param>
public sealed record SiteCourse(IReadOnlyList<(WorkRow Row, WorkKind Kind)> Rows, IReadOnlyList<(Vector2 Middle, float Half, float Turn, WorkKind Kind)> Squares)
{
    private const float NetHalf = 3.5f;
    private const float NestHalf = 0.5f;
    private const float SingleHalf = 0.45f;

    public static readonly SiteCourse Empty = new([], []);

    /// <param name="works">What stands already, so that the rest of a row lies in line with it.</param>
    public static SiteCourse Of(PlannedWork[] planned, WorkState[] works)
    {
        if (planned.Length == 0) return Empty;
        var rows = new List<(WorkRow, WorkKind)>();
        var squares = new List<(Vector2, float, float, WorkKind)>();
        foreach (var site in planned.GroupBy(work => (work.Plan, Family: FamilyOf(work.Kind))))
        {
            var cells = site.Select(work => (work.X, work.Z)).ToHashSet();
            cells.UnionWith(works.Where(work => FamilyOf(work.Kind) == site.Key.Family).Select(work => (work.X, work.Z)));
            foreach (var work in site)
            {
                var middle = new Vector2(work.X + 0.5f, work.Z + 0.5f);
                if (work.Kind == WorkKind.DroneNet) squares.Add((middle, NetHalf, WorkRow.TurnOfNet((work.X, work.Z), cells), work.Kind));
                else if (work.Kind == WorkKind.GunNest) squares.Add((middle, NestHalf, 0, work.Kind));
                else if (WorkRow.Of(cells, work.X, work.Z) is { } row) rows.Add((row, work.Kind));
                else squares.Add((middle, SingleHalf, 0, work.Kind));
            }
        }
        return new SiteCourse(rows, squares);
    }

    /// <summary>A roof goes on where the trench ends.</summary>
    private static WorkKind FamilyOf(WorkKind kind) => kind == WorkKind.Dugout ? WorkKind.Trench : kind;

    public static Vector2[] Corners(Vector2 middle, float half, float turn) =>
        [.. new[] { new Vector2(-half, -half), new(half, -half), new(half, half), new(-half, half) }.Select(corner => middle + corner.Rotated(turn))];

    /// <summary>
    /// What the player has planned, together with the orders that wait while the match is held: their
    /// course shows at once, and what he gives up is gone at once.
    /// </summary>
    public static PlannedWork[] Known(IGameSession session, Planning? planning)
    {
        var snapshot = session.Current;
        if (planning is not { IsHolding: true } || session.Waiting.Count == 0) return snapshot.Planned;
        var known = snapshot.Planned.ToList();
        var number = 0;
        foreach (var command in session.Waiting.Select(QueueCommand.Plain))
        {
            if (command is DropWorkCommand drop && known.Count > 0)
            {
                var plan = known.MinBy(work => System.Numerics.Vector2.DistanceSquared(new(work.X + 0.5f, work.Z + 0.5f), drop.Place)).Plan;
                known.RemoveAll(work => work.Plan == plan);
            }
            if (command is not FortifyCommand { Joins: false } build) continue;
            var men = snapshot.Soldiers.Count(man => build.SquadIds.Contains(man.SquadId) && man.IsFit);
            var path = WorkLayout.Shorten(build.Path);
            if (men == 0 || WorkLayout.Length(path) < WorkLayout.ShortestLine) continue;
            var facing = build.Facing ?? 0;
            number--;
            Add(build.Kind, path);
            if (build.HasCoveredWay) Add(WorkKind.Dugout, WorkLayout.CoveredWay(path, facing));

            void Add(WorkKind kind, System.Numerics.Vector2[] line)
            {
                var done = snapshot.Works.Where(work => work.Progress >= 1).ToDictionary(work => session.Map.Index(work.X, work.Z), work => work.Kind);
                var cells = WorkLayout.Cells(session.Map, kind, line, facing, men, cell => WorkLayout.IsOpen(session.Map, cell % session.Map.Width, cell / session.Map.Width, kind,
                    done.TryGetValue(cell, out var there) ? there : null, done.TryGetValue(cell, out var dug) && dug.IsDug() ? WorkLayout.Depth(dug) : 0)).Open;
                known.RemoveAll(work => cells.Contains(session.Map.Index(work.X, work.Z)));
                known.AddRange(cells.Select(cell => new PlannedWork(cell % session.Map.Width, cell / session.Map.Width, kind, number)));
            }
        }
        return [.. known];
    }
}
