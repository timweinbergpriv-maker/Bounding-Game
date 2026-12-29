using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A plastered brick house with a tiled roof. The ridge runs along X, the
/// front with the door looks along +Z. The origin is the middle of the floor. The ground says how
/// high the land is at a place next to the house, measured from there. With a layout the doors,
/// windows and inner walls are where the simulation has them, and the house can be opened: then
/// everything above the height of a man's chest is hidden and the rooms lie open to the eye.
/// Damage goes from 0 for a house that people could still live in to almost 1 for one that is
/// about to fall in. The ruin itself is a <see cref="RuinModel"/>.
/// </summary>
public partial class HouseModel(
    float length, float span, float wallHeight, int seed, Color plaster, Func<Vector3, float> ground, HouseModel.Layout? layout = null,
    float damage = 0) : Node3D
{
    /// <summary>A door, a window or a hole blown into the wall, as the simulation has it: the middle of its cell on the floor, as seen from the house.</summary>
    public readonly record struct Hole(Vector3 Centre, bool IsDoor, bool IsUpstairs, bool IsInside, bool IsBreach = false);

    /// <summary>Where the openings are, and the cells of the walls between the rooms.</summary>
    public sealed record Layout(IReadOnlyList<Hole> Holes, IReadOnlyList<Vector3> InnerWalls);

    /// <summary>An opened house is cut off here.</summary>
    private const float CutHeight = 1.25f;
    private const float InnerThickness = 0.2f;

    private const float Thickness = 0.36f;
    private const float Pitch = 0.84f;
    private const float Overhang = 0.35f;
    private const float Foundation = 2.5f;
    private const float Storey = 2.4f;
    private const float TileWidth = 0.24f;
    private const float TileStep = 0.31f;
    private const float BreachHeight = 2.4f;

    private static readonly Color Timber = new("6d5a45");
    private static readonly Color OldTimber = new("51443a");
    private static readonly Color Dark = new("2a2622");
    private static readonly Color Boards = new("8d7c66");
    private static readonly Color Metal = new("6f7272");
    private static readonly Color Glass = new("35424a");

    private readonly Random _random = new(seed);
    // Walls and wood are drawn into the lower part or into the top, whichever is set at the time.
    private readonly MeshSketch _lowWalls = new();
    private readonly MeshSketch _lowWood = new();
    private readonly MeshSketch _topWalls = new();
    private readonly MeshSketch _topWood = new();
    private readonly MeshSketch _cut = new();
    private readonly MeshSketch _glass = new() { Paint = Glass };
    // Bare brick, where a wall is broken.
    private readonly MeshSketch _lowBrick = new();
    private readonly MeshSketch _topBrick = new();
    private readonly Node3D _top = new();
    private MeshSketch _walls = null!;
    private MeshSketch _wood = null!;
    private MeshInstance3D? _cutFace;
    private bool _isOpen;
    private Tween? _fading;
    private Node3D? _inside;
    private readonly FastNoiseLite _hits = new() { Seed = seed, Frequency = 0.17f, FractalOctaves = 3 };

    /// <summary>An opening in a wall, measured from its lower left corner.</summary>
    private readonly record struct Opening(float Left, float Bottom, float Width, float Height, bool IsDoor = false, bool IsBreach = false)
    {
        public float Right => Left + Width;
        public float Top => Bottom + Height;
    }

    /// <summary>Added to the noise that says where the roof is open. Far below zero no tile is missing.</summary>
    private readonly float _ruin = damage <= 0 ? -10 : Mathf.Lerp(-0.4f, 0.32f, damage);

    private float RidgeHeight => RidgeOver(span);

    public static float RidgeOver(float span) => span / 2 * Pitch;

    /// <summary>True while the top is taken off, so that the rooms can be seen. Only for a house with a layout.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            var wasOpen = _isOpen;
            _isOpen = value && layout is not null;
            if (_cutFace is not null) _cutFace.Visible = _isOpen;
            if (IsInsideTree() && wasOpen != _isOpen) FadeTop();
            else _top.Visible = !_isOpen;
        }
    }

    public override void _Process(double delta)
    {
        // Through the windows of a closed house the rooms are only seen from nearby.
        if (_inside is not null) _inside.Visible = _isOpen || _top.Visible && GetViewport().GetCamera3D() is { } camera && camera.GlobalPosition.DistanceTo(GlobalPosition) < 35;
    }

    /// <summary>Lets the roof and the upper walls vanish or come back within a moment.</summary>
    private void FadeTop()
    {
        const float seconds = 0.35f;
        _fading?.Kill();
        _fading = CreateTween().SetParallel();
        _top.Visible = true;
        foreach (var node in _top.FindChildren("*", nameof(GeometryInstance3D), owned: false))
            _fading.TweenProperty(node, "transparency", _isOpen ? 1 : 0, seconds);
        _fading.Chain().TweenCallback(Callable.From(() => _top.Visible = !_isOpen));
    }

    public override void _Ready()
    {
        AddChild(_top);
        (_walls, _wood) = (_lowWalls, _lowWood);
        AddWalls();
        (_walls, _wood) = (_topWalls, _topWood);
        AddRoofTimber();
        AddTiles();
        AddChimney();
        var plasterMaterial = WorldMaterials.Plaster(-0.3f + 0.07f * (seed % 3) + 0.95f * damage, seed * 1.7f);
        var woodMaterial = WorldMaterials.Surface(0.45f, 0.7f);
        AddChild(new MeshInstance3D { Mesh = _lowWalls.Build(plasterMaterial) });
        AddChild(new MeshInstance3D { Mesh = _lowWood.Build(woodMaterial) });
        _top.AddChild(new MeshInstance3D { Mesh = _topWalls.Build(plasterMaterial) });
        _top.AddChild(new MeshInstance3D { Mesh = _topWood.Build(woodMaterial) });
        if (_glass.HasShapes) _top.AddChild(new MeshInstance3D { Mesh = _glass.Build(WorldMaterials.Surface(0.1f, 2, 0.12f)) });
        if (_lowBrick.HasShapes)
        {
            var brick = WorldMaterials.Plaster(1.6f, seed);
            AddChild(new MeshInstance3D { Mesh = _lowBrick.Build(brick) });
            _top.AddChild(new MeshInstance3D { Mesh = _topBrick.Build(brick) });
        }
        if (layout is not null)
        {
            // Bare brick where the wall is cut.
            _cutFace = new MeshInstance3D { Mesh = _cut.Build(WorldMaterials.Surface(0.5f, 0.5f)), Visible = false };
            AddChild(_cutFace);
            _inside = HouseInterior.Furnish(this, length, span, layout, CutHeight, plaster, seed);
        }
        IsOpen = _isOpen;
    }

    private void AddWalls()
    {
        if (layout is null)
        {
            var door = length * 0.5f - 0.55f;
            AddWall(length, new Vector3(-length / 2, 0, span / 2), 0,
                [new(door, 0.1f, 1.1f, 2.1f, true), .. Windows(1.3f), .. Windows(length - 2.3f)]);
            AddWall(length, new Vector3(length / 2, 0, -span / 2), Mathf.Pi, [.. Windows(1.6f), .. Windows(length - 2.6f)]);
            AddWall(span, new Vector3(length / 2, 0, span / 2), Mathf.Pi / 2, Windows(span / 2 - 0.5f));
            AddWall(span, new Vector3(-length / 2, 0, -span / 2), -Mathf.Pi / 2, Windows(span / 2 + 0.6f));
        }
        else
        {
            // Every wall takes the openings of the ring of cells behind it, measured from its left corner.
            AddWall(length, new Vector3(-length / 2, 0, span / 2), 0, Planned(length, hole => hole.Z > span / 2 - 1, hole => hole.X + length / 2));
            AddWall(length, new Vector3(length / 2, 0, -span / 2), Mathf.Pi, Planned(length, hole => hole.Z < -span / 2 + 1, hole => length / 2 - hole.X));
            AddWall(span, new Vector3(length / 2, 0, span / 2), Mathf.Pi / 2, Planned(span, hole => hole.X > length / 2 - 1, hole => span / 2 - hole.Z));
            AddWall(span, new Vector3(-length / 2, 0, -span / 2), -Mathf.Pi / 2, Planned(span, hole => hole.X < -length / 2 + 1, hole => hole.Z + span / 2));
            AddInnerWalls(layout);
        }

        // The floor stays when the house is opened, the ceiling and the gables go with the roof.
        // Boards where the rooms can be looked into, so that a man stands out against them.
        _lowWood.Paint = layout is null ? Dark : Boards;
        _lowWood.Box(new Vector3(0, 0.02f, 0), new Vector3(length - 0.3f, 0.1f, span - 0.3f));
        (_walls, _wood) = (_topWalls, _topWood);
        AddGable(length / 2, 1);
        AddGable(-length / 2, -1);
        for (var x = -length / 2 + 0.3f; x < length / 2 - 0.3f; x += 0.23f)
        {
            if (_random.NextSingle() < 0.4f * damage) continue;
            _wood.Paint = OldTimber.Darkened(0.25f + _random.NextSingle() * 0.25f);
            _wood.Box(new Vector3(x, wallHeight - 0.12f, 0), new Vector3(0.21f, 0.04f, span - Thickness));
        }
    }

    /// <summary>A window on every floor, one above the other.</summary>
    private Opening[] Windows(float left)
    {
        var lower = new Opening(left, 0.95f, 1, 1.25f);
        return lower.Top + Storey > wallHeight - 0.1f ? [lower] : [lower, lower with { Bottom = lower.Bottom + Storey }];
    }

    /// <summary>The openings of the simulation that lie in one wall.</summary>
    private Opening[] Planned(float width, Func<Vector3, bool> isInWall, Func<Vector3, float> along)
    {
        var openings = new List<Opening>();
        var breaches = new List<float>();
        foreach (var hole in layout!.Holes)
        {
            if (hole.IsInside || !isInWall(hole.Centre)) continue;
            if (hole.IsBreach)
            {
                breaches.Add(along(hole.Centre));
                continue;
            }
            var middle = Mathf.Clamp(along(hole.Centre), 1, width - 1);
            if (hole.IsDoor) openings.Add(new Opening(middle - 0.55f, 0.1f, 1.1f, 2.1f, true));
            else if (!hole.IsUpstairs) openings.Add(new Opening(middle - 0.45f, 0.95f, 0.9f, 1.25f));
            else if (0.95f + 1.25f + Storey <= wallHeight - 0.1f) openings.Add(new Opening(middle - 0.45f, 0.95f + Storey, 0.9f, 1.25f));
        }
        // Holes next to each other are one wide hole. A corner belongs to both of its walls.
        breaches.Sort();
        for (var i = 0; i < breaches.Count; i++)
        {
            var first = i;
            while (i + 1 < breaches.Count && breaches[i + 1] - breaches[i] < 1.2f) i++;
            float left = Mathf.Max(0, breaches[first] - 0.5f), right = Mathf.Min(width, breaches[i] + 0.5f);
            openings.Add(new Opening(left, 0, right - left, BreachHeight, IsBreach: true));
        }
        return [.. openings];
    }

    /// <summary>Walls between the rooms run across the house. Where a door of theirs is, only the part above it is built.</summary>
    private void AddInnerWalls(Layout rooms)
    {
        _lowWalls.Paint = _topWalls.Paint = plaster.Darkened(0.06f);
        foreach (var cell in rooms.InnerWalls)
        {
            bool isDoor = false, isBreach = false;
            foreach (var hole in rooms.Holes)
            {
                if (!hole.IsInside || hole.Centre.DistanceTo(cell) > 0.5f) continue;
                isDoor = true;
                isBreach |= hole.IsBreach;
            }
            var from = isBreach ? BreachHeight : isDoor ? 2.1f : CutHeight;
            if (!isDoor) _lowWalls.Box(new Vector3(cell.X, CutHeight / 2, cell.Z), new Vector3(InnerThickness, CutHeight, 1));
            _topWalls.Box(new Vector3(cell.X, (from + wallHeight) / 2, cell.Z), new Vector3(InnerThickness, wallHeight - from, 1));
        }
    }

    /// <summary>A wall that runs to the right of its lower left corner, as seen from outside.</summary>
    private void AddWall(float width, Vector3 corner, float yaw, Opening[] openings)
    {
        var place = new Transform3D(new Basis(Vector3.Up, yaw), corner);
        _lowWalls.Place = _lowWood.Place = _topWalls.Place = _topWood.Place = _cut.Place = _glass.Place = _lowBrick.Place = _topBrick.Place = place;
        _lowWalls.Paint = _topWalls.Paint = plaster;
        _cut.Paint = HouseInterior.Brick;

        var columns = new SortedSet<float> { 0, width };
        var rows = new SortedSet<float> { -Foundation, wallHeight };
        if (layout is not null) rows.Add(CutHeight);
        foreach (var opening in openings)
        {
            columns.UnionWith([opening.Left, opening.Right]);
            rows.UnionWith([opening.Bottom, opening.Top]);
        }
        float[] xs = [.. columns], ys = [.. rows];
        for (var i = 0; i + 1 < xs.Length; i++)
        {
            for (var j = 0; j + 1 < ys.Length; j++)
            {
                float left = xs[i], right = xs[i + 1], low = ys[j], high = ys[j + 1];
                var isOpen = Array.Exists(openings, opening =>
                    left >= opening.Left && right <= opening.Right && low >= opening.Bottom && high <= opening.Top);
                if (isOpen) continue;
                var part = layout is not null && low >= CutHeight ? _topWalls : _lowWalls;
                part.Quad(new(left, high, 0), new(right, high, 0), new(right, low, 0), new(left, low, 0));
                part.Quad(new(right, high, -Thickness), new(left, high, -Thickness), new(left, low, -Thickness), new(right, low, -Thickness));
                // What shows from above when the house is opened.
                if (layout is not null && high == CutHeight)
                    _cut.Quad(new(left, high, -Thickness), new(right, high, -Thickness), new(right, high, 0), new(left, high, 0));
            }
        }
        foreach (var opening in openings) AddOpening(opening);
        _lowWalls.Place = _lowWood.Place = _topWalls.Place = _topWood.Place = _cut.Place = _glass.Place = _lowBrick.Place = _topBrick.Place = Transform3D.Identity;
    }

    private void AddOpening(Opening o)
    {
        var back = -Thickness;
        // The sides of the opening, below and above the cut.
        var cut = layout is null ? o.Top : Mathf.Clamp(CutHeight, o.Bottom, o.Top);
        foreach (var (part, low, high) in new[] { (_lowWalls, o.Bottom, cut), (_topWalls, cut, o.Top) })
        {
            if (high <= low) continue;
            part.Quad(new(o.Left, high, back), new(o.Left, low, back), new(o.Left, low, 0), new(o.Left, high, 0));
            part.Quad(new(o.Right, high, 0), new(o.Right, low, 0), new(o.Right, low, back), new(o.Right, high, back));
        }
        _topWalls.Quad(new(o.Left, o.Top, 0), new(o.Right, o.Top, 0), new(o.Right, o.Top, back), new(o.Left, o.Top, back));
        // The sill of a window upstairs goes with the top.
        (o.Bottom < CutHeight ? _lowWalls : _topWalls).Quad(new(o.Left, o.Bottom, back), new(o.Right, o.Bottom, back), new(o.Right, o.Bottom, 0), new(o.Left, o.Bottom, 0));

        if (o.IsBreach)
        {
            AddBrokenEdge(o);
            return;
        }

        var middle = o.Left + o.Width / 2;
        // Frames, shutters and the door go with the top. Only the step in front of the door stays.
        _wood = _topWood;
        _wood.Paint = Timber;
        _wood.Box(new Vector3(middle, o.Top + 0.07f, 0.01f), new Vector3(o.Width + 0.36f, 0.15f, 0.08f));
        const float frame = 0.07f;
        const float depth = -0.12f;
        _wood.Paint = Timber.Darkened(0.12f);
        _wood.Box(new Vector3(o.Left + frame / 2, o.Bottom + o.Height / 2, depth), new Vector3(frame, o.Height, 0.1f));
        _wood.Box(new Vector3(o.Right - frame / 2, o.Bottom + o.Height / 2, depth), new Vector3(frame, o.Height, 0.1f));
        _wood.Box(new Vector3(middle, o.Top - frame / 2, depth), new Vector3(o.Width, frame, 0.1f));
        if (o.IsDoor)
        {
            _lowWood.Paint = new Color("a59d8e");
            _lowWood.Box(new Vector3(middle, 0, 0.35f), new Vector3(o.Width + 0.5f, 0.2f, 0.7f));
            // The door hangs open into the dark.
            _wood.Paint = OldTimber;
            _wood.Beam(new Vector3(o.Left + 0.1f, o.Bottom + 1, -0.2f), new Vector3(o.Left + 0.32f, o.Bottom + 1, -1.05f), 0.05f, 1.95f);
            return;
        }

        _wood.Box(new Vector3(middle, o.Bottom + 0.03f, 0.04f), new Vector3(o.Width + 0.16f, 0.06f, 0.24f));
        _wood.Box(new Vector3(middle, o.Bottom + o.Height / 2, depth), new Vector3(0.05f, o.Height, 0.06f));
        _wood.Box(new Vector3(middle, o.Bottom + o.Height * 0.62f, depth), new Vector3(o.Width, 0.045f, 0.06f));
        // Glass breaks long before a wall does.
        if (_random.NextSingle() >= damage * 4)
            _glass.Quad(new(o.Left, o.Top, depth), new(o.Right, o.Top, depth), new(o.Right, o.Bottom, depth), new(o.Left, o.Bottom, depth));
        // Every window keeps its own fate, so that a shutter hangs until it is torn off for good.
        var wall = _wood.Place.Origin;
        var fate = new Random(seed * 7919 + (int)(o.Left * 10) * 389 + (int)(o.Bottom * 10) * 97 + (int)(wall.X * 10) * 31 + (int)(wall.Z * 10));
        if (fate.Next(4) < 3)
        {
            if (fate.NextSingle() >= damage * 0.9f) AddShutter(o.Left - 0.27f);
            if (fate.NextSingle() >= damage * 0.9f) AddShutter(o.Right + 0.27f);
        }

        void AddShutter(float x)
        {
            _wood.Paint = new Color("5f6a52");
            _wood.Box(new Vector3(x, o.Bottom + o.Height / 2, 0.045f), new Vector3(0.48f, o.Height, 0.04f));
            _wood.Paint = new Color("515b46");
            for (var y = o.Bottom + 0.12f; y < o.Top - 0.08f; y += 0.11f) _wood.Box(new Vector3(x, y, 0.07f), new Vector3(0.36f, 0.05f, 0.03f));
        }
    }

    /// <summary>Broken bricks along the sides and the top of a hole, and a heap of them below it.</summary>
    private void AddBrokenEdge(Opening o)
    {
        const float brick = 0.077f;
        _lowBrick.Paint = _topBrick.Paint = plaster;
        for (var y = 0f; y < o.Top; y += brick * 2)
        {
            var part = y < CutHeight ? _lowBrick : _topBrick;
            // Wider at the foot, where the rest of the wall leans on it.
            var longest = Mathf.Lerp(0.42f, 0.2f, y / o.Top);
            Tooth(part, o.Left, 1);
            Tooth(part, o.Right, -1);

            void Tooth(MeshSketch sketch, float x, int inwards)
            {
                var reach = 0.05f + _random.NextSingle() * longest;
                sketch.Box(new Vector3(x + inwards * reach / 2, y + brick, -Thickness / 2), new Vector3(reach, brick * 2, Thickness - 0.03f - _random.NextSingle() * 0.08f));
            }
        }
        for (var x = o.Left; x < o.Right - 0.05f; x += 0.25f)
        {
            var drop = 0.04f + _random.NextSingle() * 0.3f;
            _topBrick.Box(new Vector3(x + 0.12f, o.Top - drop / 2, -Thickness / 2), new Vector3(0.25f, drop, Thickness - 0.03f - _random.NextSingle() * 0.08f));
        }
        for (var i = (int)(o.Width * 38); i > 0; i--)
        {
            var out_ = (_random.NextSingle() + _random.NextSingle() - 1) * 1.1f;
            var size = 0.09f + _random.NextSingle() * 0.17f;
            var turn = Basis.FromEuler(new Vector3(_random.NextSingle(), _random.NextSingle() * 6, _random.NextSingle()));
            var before = _lowBrick.Place;
            var height = 0.02f + Mathf.Max(0, 0.22f - Mathf.Abs(out_) * 0.2f) * _random.NextSingle();
            _lowBrick.Place = before * new Transform3D(turn, new Vector3(o.Left + _random.NextSingle() * o.Width, height, -Thickness / 2 + out_));
            _lowBrick.Box(Vector3.Zero, new Vector3(size * 1.5f, size * 0.6f, size));
            _lowBrick.Place = before;
        }
    }

    private void AddGable(float x, float side)
    {
        _walls.Paint = plaster;
        var top = new Vector3(x, wallHeight + RidgeHeight, 0);
        var front = new Vector3(x, wallHeight, span / 2);
        var back = new Vector3(x, wallHeight, -span / 2);
        var inwards = Vector3.Left * side * Thickness;
        if (side > 0)
        {
            _walls.Triangle(top, back, front);
            _walls.Triangle(top + inwards, front + inwards, back + inwards);
        }
        else
        {
            _walls.Triangle(top, front, back);
            _walls.Triangle(top + inwards, back + inwards, front + inwards);
        }
        // An attic hatch.
        var height = wallHeight + RidgeHeight * 0.38f;
        _wood.Paint = Dark.Darkened(0.4f);
        _wood.Box(new Vector3(x, height, 0), new Vector3(0.03f, 0.75f, 0.6f));
        _wood.Paint = Timber;
        foreach (var z in new[] { -0.34f, 0.34f }) _wood.Box(new Vector3(x + side * 0.02f, height, z), new Vector3(0.07f, 0.9f, 0.08f));
        foreach (var y in new[] { -0.42f, 0.42f }) _wood.Box(new Vector3(x + side * 0.03f, height + y, 0), new Vector3(0.08f, 0.08f, 0.8f));
    }

    /// <summary>A point on the roof: along the ridge, and down from it along the slope.</summary>
    private Vector3 OnRoof(float x, float down, float side, float above = 0)
    {
        var slope = 1 / Mathf.Sqrt(1 + Pitch * Pitch);
        return new Vector3(x, wallHeight + RidgeHeight - down * slope * Pitch + above * slope, side * (down * slope + above * slope * Pitch));
    }

    private float SlopeLength => (span / 2 + Overhang) * Mathf.Sqrt(1 + Pitch * Pitch);

    private void AddRoofTimber()
    {
        var reach = length / 2 + Overhang * 0.6f;
        _wood.Paint = OldTimber;
        _wood.Beam(new Vector3(-reach, wallHeight + RidgeHeight - 0.05f, 0), new Vector3(reach, wallHeight + RidgeHeight - 0.05f, 0), 0.14f, 0.16f);
        foreach (var side in new[] { -1f, 1f })
        {
            for (var x = -length / 2 + 0.1f; x <= length / 2; x += 0.78f)
            {
                _wood.Paint = OldTimber.Lightened(_random.NextSingle() * 0.12f);
                _wood.Beam(OnRoof(x, 0, side, -0.04f), OnRoof(x, SlopeLength - 0.05f, side, -0.04f), 0.09f, 0.14f);
            }
            for (var down = 0.12f; down < SlopeLength; down += TileStep)
            {
                _wood.Paint = Timber.Lightened(_random.NextSingle() * 0.1f);
                // Where a shell came through, the battens are broken as well.
                var from = -reach;
                for (var x = -reach; x <= reach + 0.01f; x += 0.39f)
                {
                    var isBroken = Hit(x, down, side) > 0.47f;
                    if (!isBroken && x + 0.39f <= reach) continue;
                    if (x - from > 0.3f) _wood.Beam(OnRoof(from, down, side, 0.05f), OnRoof(x, down, side, 0.05f), 0.05f, 0.035f);
                    from = x + 0.39f;
                }
            }
            // Board and gutter along the eaves.
            _wood.Paint = Metal;
            var eaves = OnRoof(0, SlopeLength + 0.05f, side);
            _wood.Rod(eaves + Vector3.Left * reach, eaves + Vector3.Right * reach, 0.06f, 7);
            var pipe = new Vector3(length / 2 - 0.12f, 0, side * (span / 2 + 0.07f));
            _wood.Rod(pipe + Vector3.Up * 0.1f, pipe + Vector3.Up * (eaves.Y - 0.25f), 0.045f, 7);
            _wood.Rod(pipe + Vector3.Up * (eaves.Y - 0.25f), new Vector3(pipe.X, eaves.Y, eaves.Z), 0.045f, 7);
        }
    }

    private float Hit(float x, float down, float side) => _hits.GetNoise2D(x * 1.25f + 40 * side, down * 1.5f) * 1.6f + _ruin;

    private void AddTiles()
    {
        var places = new List<Transform3D>();
        var colors = new List<Color>();
        var warm = new Color("a75f43");
        var pale = new Color("b7775a");
        var reach = length / 2 + Overhang;
        foreach (var side in new[] { -1f, 1f })
        {
            var down = (OnRoof(0, 1, side) - OnRoof(0, 0, side)).Normalized();
            var across = Vector3.Right * side;
            var up = down.Cross(across);
            var row = 0;
            for (var at = 0.02f; at < SlopeLength; at += TileStep, row++)
            {
                for (var x = -reach + TileWidth / 2; x < reach; x += TileWidth)
                {
                    var hit = Hit(x, at, side) + (_random.NextSingle() - 0.5f) * 0.12f;
                    if (hit > 0.36f || _random.NextSingle() < 0.01f * damage) continue;
                    // Next to a hole the tiles have slipped.
                    var loose = Mathf.Max(0, hit - 0.24f) * 8;
                    var turn = (_random.NextSingle() - 0.5f) * (0.03f + loose * 0.5f);
                    var slip = loose * _random.NextSingle() * 0.12f;
                    var basis = new Basis(across, up, down) * new Basis(Vector3.Up, turn) * new Basis(Vector3.Right, 0.055f);
                    places.Add(new Transform3D(basis, OnRoof(x, at + slip, side, 0.1f + (_random.NextSingle() - 0.5f) * 0.012f)));
                    colors.Add(warm.Lerp(pale, _random.NextSingle()).Darkened(_random.NextSingle() * 0.16f));
                }
            }
        }
        // Ridge tiles.
        for (var x = -reach + 0.2f; x < reach; x += 0.36f)
        {
            if (Hit(x, 0, 1) > 0.3f) continue;
            places.Add(new Transform3D(new Basis(Vector3.Forward * 1.5f, Vector3.Up * 2.2f, Vector3.Right), new Vector3(x - 0.18f, wallHeight + RidgeHeight + 0.1f, 0)));
            colors.Add(warm.Darkened(_random.NextSingle() * 0.15f));
        }
        Scatter.InTiles(_top, places, colors, 100, new Detail(Tile(5), 75), new Detail(Tile(2), float.PositiveInfinity));
        // What fell off stays on the ground when the roof is taken off.
        var shards = new List<Transform3D>();
        var shardColors = new List<Color>();
        AddShards(shards, shardColors, warm);
        Scatter.InTiles(this, shards, shardColors, 100, new Detail(Tile(5), 75), new Detail(Tile(2), float.PositiveInfinity));
    }

    /// <summary>What fell off the roof lies along the walls.</summary>
    private void AddShards(List<Transform3D> places, List<Color> colors, Color color)
    {
        for (var i = (int)(160 * damage); i > 0; i--)
        {
            var side = _random.Next(3) == 0 ? -1 : 1;
            var heap = length * (seed % 2 == 0 ? -0.24f : 0.2f);
            var x = heap + (_random.NextSingle() + _random.NextSingle() - 1) * 2.3f;
            var z = side * (span / 2 + 0.15f + _random.NextSingle() * _random.NextSingle() * 2);
            var turn = Basis.FromEuler(new Vector3(_random.NextSingle() - 0.5f, _random.NextSingle() * Mathf.Tau, _random.NextSingle() - 0.5f));
            places.Add(new Transform3D(turn.Scaled(Vector3.One * (0.35f + _random.NextSingle() * 0.6f)), OnGround(x, z)));
            colors.Add(color.Darkened(_random.NextSingle() * 0.25f));
        }

        Vector3 OnGround(float x, float z) => new(x, ground(new Vector3(x, 0, z)) + 0.05f + _random.NextSingle() * 0.08f, z);
    }

    /// <summary>A curved pantile. It lies with its length along Z and starts at the origin.</summary>
    internal static ArrayMesh Tile(int cuts)
    {
        const float height = 0.035f;
        const float tileLength = TileStep + 0.07f;
        var sketch = new MeshSketch();
        var first = 0;
        for (var i = 0; i <= cuts; i++)
        {
            var share = (float)i / cuts;
            var x = (share - 0.5f) * TileWidth * 1.06f;
            var y = -height * Mathf.Cos(share * Mathf.Tau);
            var normal = new Vector3(-height * Mathf.Tau * Mathf.Sin(share * Mathf.Tau) / TileWidth, 1, 0);
            var far = sketch.Vertex(new Vector3(x, y, 0), normal);
            sketch.Vertex(new Vector3(x, y, tileLength), normal);
            if (i == 0) first = far;
        }
        for (var i = 0; i < cuts; i++)
        {
            var a = first + i * 2;
            sketch.Triangle(a, a + 2, a + 1);
            sketch.Triangle(a + 2, a + 3, a + 1);
        }
        for (var i = 0; i < cuts; i++)
        {
            Vector3 Edge(int step, float lower) => new(
                ((float)step / cuts - 0.5f) * TileWidth * 1.06f, -height * Mathf.Cos(Mathf.Tau * step / cuts) - lower, tileLength);
            sketch.Quad(Edge(i, 0), Edge(i + 1, 0), Edge(i + 1, 0.025f), Edge(i, 0.025f));
        }
        var material = WorldMaterials.Surface(0.35f, 0.6f, 0.85f, openToSky: 1);
        return sketch.Build(material);
    }

    private void AddChimney()
    {
        var foot = new Vector3(length * 0.2f, wallHeight + RidgeHeight * 0.55f, -span * 0.09f);
        // Bare brick: the plaster shader shows bricks where it finds no plaster at all.
        var sketch = new MeshSketch { Paint = plaster };
        sketch.Box(foot + Vector3.Up * 0.95f, new Vector3(0.62f, 1.9f, 0.62f));
        _top.AddChild(new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Plaster(1.6f, seed)) });
        _wood.Paint = new Color("8f8779");
        _wood.Box(foot + Vector3.Up * 1.93f, new Vector3(0.76f, 0.1f, 0.76f));
        _wood.Paint = Dark.Darkened(0.5f);
        _wood.Box(foot + Vector3.Up * 1.99f, new Vector3(0.36f, 0.03f, 0.36f));
    }
}
