using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>What engineers put up: wire, tank traps, mines, the roofs of nests and nets, as far as the player knows of them. Mines he knows of have a little flag beside them.</summary>
public partial class Obstacles(IGameSession session) : Node3D
{
    /// <summary>What has only just been begun shows at least this much of its height.</summary>
    private const float LeastShown = 0.25f;

    /// <summary>Larger than life, so that they can be seen from the usual height of the camera.</summary>
    private const float FlagSize = 1.7f;

    private static readonly Color OwnFlag = new("d8cfa8");
    private static readonly Color EnemyFlag = new("b8402e");

    private readonly Dictionary<WorkKind, MultiMesh> _pieces = [];
    private MultiMesh _flags = null!;
    private MultiMesh _sacks = null!;
    private WorkState[] _shown = [];

    public override void _Ready()
    {
        _pieces[WorkKind.Wire] = Add(ObstacleModel.Wire());
        _pieces[WorkKind.TankTrap] = Add(ObstacleModel.TankTrap());
        _pieces[WorkKind.Mine] = Add(ObstacleModel.Mine());
        _pieces[WorkKind.TankMine] = Add(ObstacleModel.TankMine());
        _pieces[WorkKind.GunNest] = Add(ObstacleModel.NestRoof());
        _pieces[WorkKind.DroneNet] = Add(ObstacleModel.Net());
        _pieces[WorkKind.Dugout] = Add(ObstacleModel.DugoutRoof());
        _sacks = Add(Sandbags.Sack());
        _flags = Add(ObstacleModel.Flag());
        session.Ticked += Show;
        Show(session.Current);
    }

    public override void _ExitTree() => session.Ticked -= Show;

    private MultiMesh Add(Mesh mesh)
    {
        var pieces = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            VisibleInstanceCount = 0,
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = pieces,
            CustomAabb = new Aabb(new Vector3(-10, -50, -10), new Vector3(session.Map.Width + 20, 200, session.Map.Depth + 20)),
        });
        return pieces;
    }

    private void Show(Snapshot snapshot)
    {
        if (snapshot.Works == _shown || snapshot.Works.AsSpan().SequenceEqual(_shown)) return;
        // A roof lies along the trench it covers, so trenches count here as well.
        var before = _shown.Where(work => work.Kind.NeedsEngineers() || work.Kind == WorkKind.Trench);
        _shown = snapshot.Works;
        var works = _shown.Where(work => work.Kind.NeedsEngineers() || work.Kind == WorkKind.Trench).ToArray();
        if (before.SequenceEqual(works)) return;
        var trenches = works.Where(work => work.Kind is WorkKind.Trench or WorkKind.Dugout).ToArray();
        Fill(_pieces[WorkKind.Dugout], [.. trenches.Where(work => work is { Kind: WorkKind.Dugout, Progress: >= 1 }).Select(work => (Cover(work, trenches), Colors.White))]);

        Fill(_pieces[WorkKind.Wire], [.. Coils([.. works.Where(work => work.Kind == WorkKind.Wire)])]);
        // Before a mine lies there, the hole for it is scooped out.
        foreach (var kind in new[] { WorkKind.TankTrap, WorkKind.Mine, WorkKind.TankMine })
            Fill(_pieces[kind], [.. works.Where(work => work.Kind == kind && (kind == WorkKind.TankTrap || work.Progress >= BodyPose.MineLies)).Select(work => (Standing(work, kind == WorkKind.TankTrap ? 0 : 0.03f), Colors.White))]);
        Fill(_pieces[WorkKind.DroneNet], [.. works.Where(work => work.Kind == WorkKind.DroneNet).Select(work => (Upright(work), Colors.White))]);
        var nests = works.Where(work => work.Kind == WorkKind.GunNest).ToArray();
        // The roof comes last, when the pit is deep enough.
        Fill(_pieces[WorkKind.GunNest], [.. nests.Where(work => work.Progress >= 1).Select(work => (Roof(work, nests), Colors.White))]);
        Fill(_sacks, [.. nests.Where(work => work.Progress > 0.4f).SelectMany(work => Parapet(work, nests))]);
        Fill(_flags, [.. works.Where(work => work.Kind.IsMine() && work.Progress >= 1)
            .Select(work => (Standing(work, 0).TranslatedLocal(new Vector3(0.32f, 0, 0)).ScaledLocal(Vector3.One * FlagSize), work.Player == session.Player ? OwnFlag : EnemyFlag))]);
    }

    /// <summary>In the middle of its cell, turned any way, which follows from the place alone.</summary>
    private Transform3D Standing(WorkState work, float sunk)
    {
        var random = new Random(work.X * 1009 + work.Z);
        var place = session.Map.ToWorld(Middle(work)) + Vector3.Down * sunk;
        var isMine = work.Kind.IsMine();
        var basis = Basis.FromEuler(new Vector3(0, random.NextSingle() * Mathf.Tau, 0)) * Basis.FromScale(Vector3.One * (isMine ? 1 : Shown(work)));
        return new Transform3D(basis, place);
    }

    private Transform3D Upright(WorkState work) => new(Basis.FromScale(new Vector3(1, Shown(work), 1)), session.Map.ToWorld(Middle(work)));

    private static bool Has(WorkState[] works, WorkState work, int x, int z) => works.Any(other => other.X == work.X + x && other.Z == work.Z + z);

    /// <summary>The logs lie across the row that the cells of the nest or of the trench form.</summary>
    private Transform3D Roof(WorkState work, WorkState[] nests)
    {
        var goesAlongZ = Has(nests, work, 0, 1) || Has(nests, work, 0, -1);
        return new Transform3D(new Basis(Vector3.Up, goesAlongZ ? Mathf.Pi / 2 : 0), session.Map.ToWorld(Middle(work)));
    }

    /// <summary>The roof of a dugout lies along the row of roofs, or along the trench where it is the only one. Every other one is turned round, so that no two look alike side by side.</summary>
    private Transform3D Cover(WorkState work, WorkState[] trenches)
    {
        var roofs = trenches.Where(other => other.Kind == WorkKind.Dugout).ToArray();
        bool Along(WorkState[] row, int x, int z) => Has(row, work, x, z) || Has(row, work, -x, -z);
        var goesAlongZ = Along(roofs, 0, 1) || (!Along(roofs, 1, 0) && Along(trenches, 0, 1));
        return new Transform3D(new Basis(Vector3.Up, (goesAlongZ ? Mathf.Pi / 2 : 0) + ((work.X + work.Z) % 2 == 0 ? 0 : Mathf.Pi)), session.Map.ToWorld(Middle(work)));
    }

    /// <summary>Two layers of sacks along every side on which the nest ends.</summary>
    private IEnumerable<(Transform3D, Color)> Parapet(WorkState work, WorkState[] nests)
    {
        var random = new Random(work.X * 1009 + work.Z);
        foreach (var (x, z) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
        {
            if (Has(nests, work, x, z)) continue;
            for (var layer = 0; layer < 2; layer++)
            {
                for (var i = 0; i < 2; i++)
                {
                    var along = (i - 0.5f) * 0.53f + layer * 0.12f;
                    var place = Middle(work) + new System.Numerics.Vector2(x * 0.68f + z * along, z * 0.68f + x * along);
                    var turn = (x != 0 ? Mathf.Pi / 2 : 0) + (random.NextSingle() - 0.5f) * 0.2f;
                    yield return (new Transform3D(new Basis(Vector3.Up, turn), session.Map.ToWorld(place) + Vector3.Up * (0.1f + layer * 0.2f)), Sandbags.ColorOf(random));
                }
            }
        }
    }

    /// <summary>A coil from the middle of every cell to that of the next, so that a row runs through at any angle.</summary>
    private IEnumerable<(Transform3D, Color)> Coils(WorkState[] wire)
    {
        var cells = wire.ToDictionary(work => (work.X, work.Z));
        foreach (var work in wire)
        {
            var isAlone = true;
            foreach (var (x, z) in ((int, int)[])[(1, 0), (0, 1), (1, 1), (-1, 1), (-1, 0), (0, -1), (-1, -1), (1, -1)])
            {
                if (!cells.TryGetValue((work.X + x, work.Z + z), out var next)) continue;
                if (x != 0 && z != 0 && (cells.ContainsKey((work.X + x, work.Z)) || cells.ContainsKey((work.X, work.Z + z)))) continue;
                isAlone = false;
                // Each pair once, from the one that comes first.
                if (z < 0 || (z == 0 && x < 0)) continue;
                yield return (Coil(session.Map.ToWorld(Middle(work)), session.Map.ToWorld(Middle(next)), Mathf.Min(Shown(work), Shown(next))), Colors.White);
            }
            if (!isAlone) continue;
            var middle = session.Map.ToWorld(Middle(work));
            yield return (Coil(middle + Vector3.Left * 0.5f, middle + Vector3.Right * 0.5f, Shown(work)), Colors.White);
        }
    }

    private static Transform3D Coil(Vector3 from, Vector3 to, float share)
    {
        var along = to - from;
        var side = along.Cross(Vector3.Up).Normalized();
        return new Transform3D(new Basis(along, side.Cross(along).Normalized() * share, side), from);
    }

    private static void Fill(MultiMesh pieces, (Transform3D Place, Color Color)[] shown)
    {
        if (shown.Length > pieces.InstanceCount) pieces.InstanceCount = Mathf.Max(64, shown.Length * 2);
        for (var i = 0; i < shown.Length; i++)
        {
            pieces.SetInstanceTransform(i, shown[i].Place);
            pieces.SetInstanceColor(i, shown[i].Color);
        }
        pieces.VisibleInstanceCount = shown.Length;
    }

    private static float Shown(WorkState work) => Mathf.Lerp(LeastShown, 1, work.Progress);
    private static System.Numerics.Vector2 Middle(WorkState work) => new(work.X + 0.5f, work.Z + 0.5f);
}
