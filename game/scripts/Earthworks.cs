using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Holes, trenches and sandbags, as far as the player knows of them. Dug ground is built square by
/// square, and only the squares where a spade was at work are built anew.
/// </summary>
public partial class Earthworks(IGameSession session) : Node3D
{
    private const int Square = 12;
    /// <summary>What is dug in one place changes the ground this many cells around it.</summary>
    private const int Around = 2;
    /// <summary>The picture follows a spade in steps of this share of the work.</summary>
    private const float Step = 0.1f;

    private readonly DugGround _ground = new(session.Map);
    private readonly Dictionary<Vector2I, MeshInstance3D> _squares = [];
    private readonly HashSet<Vector2I> _outdated = [];
    private readonly HashSet<(int X, int Z)> _dug = [];
    private readonly byte[] _pits = new byte[session.Map.Width * session.Map.Depth];
    private WorkState[] _shown = [];
    private ImageTexture _pitsPicture = null!;
    private Material _earth = null!;
    private Mesh _lump = null!;
    private MultiMesh _sacks = null!;

    public override void _Ready()
    {
        _earth = WorldMaterials.Surface(0.5f, 0.6f);
        _lump = DugGround.Lump();
        _pitsPicture = ImageTexture.CreateFromImage(PitsImage());
        WorldMaterials.LeaveOut(_pitsPicture);
        _sacks = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = Sandbags.Sack(),
            VisibleInstanceCount = 0,
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _sacks,
            CustomAabb = new Aabb(new Vector3(-10, -50, -10), new Vector3(session.Map.Width + 20, 200, session.Map.Depth + 20)),
        });
        session.Ticked += Show;
        Show(session.Current);
        while (_outdated.Count > 0) BuildOne();
    }

    public override void _ExitTree() => session.Ticked -= Show;

    public override void _Process(double delta) => BuildOne();

    /// <summary>How far the ground lies above or below the untouched land, as it is drawn.</summary>
    public float OffsetAt(Vector3 place) => _ground.OffsetAt(place.X, place.Z);

    private void Show(Snapshot snapshot)
    {
        if (snapshot.Works == _shown || snapshot.Works.AsSpan().SequenceEqual(_shown)) return;
        var hadSacks = _shown.Where(work => work.Kind == WorkKind.Sandbags);
        var sacks = snapshot.Works.Where(work => work.Kind == WorkKind.Sandbags).ToArray();
        if (!hadSacks.SequenceEqual(sacks)) Stack(sacks);
        _shown = snapshot.Works;

        var gone = new HashSet<(int X, int Z)>(_dug);
        var hasNewPits = false;
        foreach (var work in _shown)
        {
            if (!work.Kind.IsDug()) continue;
            gone.Remove((work.X, work.Z));
            var full = work.Kind is WorkKind.Trench or WorkKind.Dugout ? Balance.Default.Works.TrenchDepth : Balance.Default.Works.FoxholeDepth;
            // A dugout is dug first and roofed after that.
            var progress = work.Kind == WorkKind.Dugout ? Mathf.Min(1, work.Progress / WorkKinds.DugShare) : work.Progress;
            var done = progress >= 1 ? 1 : Mathf.Max(Step, Mathf.Floor(progress / Step) * Step);
            if (_ground.Dig(work.X, work.Z, full * done)) Outdate(work.X, work.Z);
            hasNewPits |= _dug.Add((work.X, work.Z));
        }
        foreach (var (x, z) in gone)
        {
            _dug.Remove((x, z));
            _ground.Remove(x, z);
            Outdate(x, z);
        }
        if (!hasNewPits && gone.Count == 0) return;
        Array.Clear(_pits);
        foreach (var (x, z) in _dug) _pits[z * session.Map.Width + x] = 255;
        _pitsPicture.Update(PitsImage());
        // The land is left out from now on, so what lies in its place has to be there at once.
        while (_outdated.Count > 0) BuildOne();
    }

    private Image PitsImage() => Image.CreateFromData(session.Map.Width, session.Map.Depth, false, Image.Format.R8, _pits);

    private void Outdate(int x, int z)
    {
        for (var side = 0; side < 4; side++)
            _outdated.Add(new Vector2I(Mathf.FloorToInt((float)(x + (side % 2 * 2 - 1) * Around) / Square), Mathf.FloorToInt((float)(z + (side / 2 * 2 - 1) * Around) / Square)));
    }

    private void BuildOne()
    {
        if (_outdated.Count == 0) return;
        var square = _outdated.First();
        _outdated.Remove(square);
        if (!_squares.TryGetValue(square, out var shown))
        {
            // The sides of a trench throw their shadow into it, so they count from behind as well.
            _squares[square] = shown = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided };
            AddChild(shown);
        }
        shown.Mesh = _ground.Build(square.X * Square, square.Y * Square, Square, _earth);
        foreach (var lumps in shown.GetChildren()) lumps.QueueFree();
        Scatter.InTiles(shown, _ground.Lumps(square.X * Square, square.Y * Square, Square), null, Square, new Detail(_lump, 70, false));
    }

    private void Stack(WorkState[] works)
    {
        var cells = works.Select(work => (work.X, work.Z)).ToHashSet();
        var places = new List<Transform3D>();
        var colors = new List<Color>();
        foreach (var work in works)
        {
            var random = new Random(work.X * 1009 + work.Z);
            bool Has(int stepX, int stepZ) => cells.Contains((work.X + stepX, work.Z + stepZ));
            // A wall runs along its neighbours.
            var isAcross = !Has(-1, 0) && !Has(1, 0) && (Has(0, -1) || Has(0, 1));
            var turn = new Basis(Vector3.Up, isAcross ? -Mathf.Pi / 2 : 0);
            Transform3D[] sacks = [.. isAcross ? Sandbags.Lay(Has(0, -1), Has(0, 1), random) : Sandbags.Lay(Has(-1, 0), Has(1, 0), random)];
            var count = Mathf.CeilToInt(sacks.Length * Mathf.Clamp(work.Progress, 0.1f, 1));
            for (var i = 0; i < count; i++)
            {
                var place = new Transform3D(turn, new Vector3(work.X + 0.5f, 0, work.Z + 0.5f)) * sacks[i];
                place.Origin.Y += session.Map.ToWorld(place.Origin.ToSim()).Y;
                places.Add(place);
                colors.Add(Sandbags.ColorOf(random));
            }
        }
        if (places.Count > _sacks.InstanceCount) _sacks.InstanceCount = Mathf.Max(256, places.Count * 2);
        for (var i = 0; i < places.Count; i++)
        {
            _sacks.SetInstanceTransform(i, places[i]);
            _sacks.SetInstanceColor(i, colors[i]);
        }
        _sacks.VisibleInstanceCount = places.Count;
    }
}
