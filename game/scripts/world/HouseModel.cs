using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Floors of a house on which the player has something to see.</summary>
[Flags]
public enum HouseFloors
{
    None = 0,
    Ground = 1,
    Upper = 2,
}

/// <summary>
/// A plastered brick house with a tiled roof. The ridge runs along X, the
/// front with the door looks along +Z. The origin is the middle of the floor. The ground says how
/// high the land is at a place next to the house, measured from there. With a layout the doors,
/// windows and inner walls are where the simulation has them, and the house can be opened: then
/// everything above the height of a man's chest is hidden and the rooms lie open to the eye.
/// Where stairs lead up, that goes for each floor: with men on both of them the upper floor
/// turns to glass, so that those below are seen as well.
/// Damage goes from 0 for a house that people could still live in to almost 1 for one that is
/// about to fall in. The ruin itself is a <see cref="RuinModel"/>.
/// </summary>
public partial class HouseModel(
    float length, float span, float wallHeight, int seed, HouseStyle style, Func<Vector3, float> ground, HouseModel.Layout? layout = null,
    float damage = 0) : Node3D
{
    /// <summary>A door, a window or a hole blown into the wall, as the simulation has it: the middle of its cell on the floor, as seen from the house.</summary>
    public readonly record struct Hole(Vector3 Centre, bool IsDoor, bool IsUpstairs, bool IsInside, bool IsBreach = false);

    /// <summary>The middle of a window out of which something went off, as seen from the house: its panes, its bars and one shutter are gone, whatever the damage.</summary>
    public Vector3? BlownWindow { get; init; }

    /// <summary>This near to it a window is the one that is meant.</summary>
    private const float SameWindow = 0.9f;

    /// <summary>Where the openings are, and the cells of the walls between the rooms.</summary>
    /// <param name="IsTerrace">The stairs lead onto the flat roof: the walls end as a parapet above it and nothing is over it.</param>
    public sealed record Layout(IReadOnlyList<Hole> Holes, IReadOnlyList<Vector3> InnerWalls, Flight? Stairs = null, bool IsTerrace = false);

    /// <summary>The stairs, as seen from the house on the ground floor: the ends of the flight, the cells it takes up, and the rails around the hole above it.</summary>
    public sealed record Flight(Vector3 Bottom, Vector3 Top, IReadOnlyList<Vector3> Cells, IReadOnlyList<(Vector3 From, Vector3 To)> Rails);

    /// <summary>The walls of a house whose upper floor can be entered end here.</summary>
    public const float WallsOverUpperFloor = 5.5f;

    private const float UpperFloor = Building.StoreyHeight;

    /// <summary>An opened house is cut off here.</summary>
    private const float CutHeight = 1.25f;
    private const float UpperCut = UpperFloor + CutHeight;
    private const float InnerThickness = 0.2f;

    private const float Thickness = 0.36f;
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

    /// <summary>A slice of the house that is shown or hidden as a whole.</summary>
    private sealed class Slice
    {
        public Node3D Node { get; } = new();
        public MeshSketch Walls { get; } = new();
        public MeshSketch Wood { get; } = new();
        public MeshSketch Glass { get; } = new() { Paint = HouseModel.Glass };
        /// <summary>Slats and other small things that nobody makes out from afar.</summary>
        public MeshSketch Trifles { get; } = new();

        /// <summary>Bare brick, where a wall is broken.</summary>
        public MeshSketch Brick { get; } = new();

        public Transform3D Place { set => Walls.Place = Wood.Place = Trifles.Place = Glass.Place = Brick.Place = value; }
    }

    // From the ground up. Without an upper floor to enter there is nothing between the lowest and the top.
    private readonly Slice _low = new();
    private readonly Slice _middle = new();
    private readonly Slice _upper = new();
    private readonly Slice _top = new();
    // A closed house is drawn in one piece, or a whole town would take thousands of draw calls. The parts of the slices then rest.
    private readonly Slice _whole = new();
    private readonly List<MeshInstance3D> _parts = [];
    // The floor and the ceiling between the storeys.
    private readonly Node3D _between = new();
    private readonly MeshSketch _cut = new();
    private readonly MeshSketch _upperCut = new();
    private MeshInstance3D? _cutFace;
    private MeshInstance3D? _upperCutFace;
    private HouseFloors _open;
    private Tween? _fading;
    private Node3D? _inside;
    private Node3D? _insideUpper;
    private readonly FastNoiseLite _hits = new() { Seed = seed, Frequency = 0.17f, FractalOctaves = 3 };

    /// <summary>An opening in a wall, measured from its lower left corner.</summary>
    private readonly record struct Opening(float Left, float Bottom, float Width, float Height, bool IsDoor = false, bool IsBreach = false)
    {
        public float Right => Left + Width;
        public float Top => Bottom + Height;
    }

    /// <summary>Added to the noise that says where the roof is open. Far below zero no tile is missing.</summary>
    private readonly float _ruin = damage <= 0 ? -10 : Mathf.Lerp(-0.4f, 0.32f, damage);

    private float RidgeHeight => style.RidgeOver(span);
    private float Pitch => style.Pitch;
    private bool HasUpperFloor => layout?.Stairs is not null;
    private bool IsTerrace => layout is { IsTerrace: true, Stairs: not null };
    private float StoreyAbove => HasUpperFloor ? UpperFloor : Storey;

    private Slice SliceAt(float height) => height < CutHeight ? _low : !HasUpperFloor ? _top : height < UpperFloor ? _middle : height < UpperCut ? _upper : _top;

    /// <summary>The floors that can be looked into just now. Only for a house with a layout.</summary>
    public HouseFloors Open
    {
        get => _open;
        set
        {
            var before = _open;
            _open = layout is null ? HouseFloors.None : value;
            Uncover(isGradual: IsInsideTree() && before != _open);
        }
    }

    public override void _Process(double delta)
    {
        // Through the windows of a closed house the rooms are only seen from nearby.
        var isNear = GetViewport().GetCamera3D() is { } camera && camera.GlobalPosition.DistanceTo(GlobalPosition) < 35;
        if (_inside is not null) _inside.Visible = _open != HouseFloors.None || isNear;
        if (_insideUpper is not null) _insideUpper.Visible = _open.HasFlag(HouseFloors.Upper) || isNear;
    }

    /// <summary>Lets the roof, the upper walls and the floor between vanish or come back, within a moment or at once.</summary>
    private void Uncover(bool isGradual)
    {
        const float seconds = 0.35f, asGlass = 0.8f;
        var (isGroundOpen, isUpperOpen) = (_open.HasFlag(HouseFloors.Ground), _open.HasFlag(HouseFloors.Upper));
        // Hidden, unless somebody is upstairs as well.
        var over = !isGroundOpen ? 0 : isUpperOpen ? asGlass : 1;
        if (_cutFace is not null) _cutFace.Visible = isGroundOpen;
        if (_upperCutFace is not null) _upperCutFace.Visible = isUpperOpen;
        _fading?.Kill();
        _fading = isGradual ? CreateTween().SetParallel() : null;
        foreach (var (node, clear) in new[]
        {
            (_middle.Node, over), (_between, over), (_upper.Node, isGroundOpen && !isUpperOpen ? 1 : 0), (_top.Node, _open == HouseFloors.None ? 0 : 1),
        })
        {
            node.Visible = isGradual || clear < 1;
            foreach (var part in node.FindChildren("*", nameof(GeometryInstance3D), owned: false))
            {
                if (_fading is not null) _fading.TweenProperty(part, "transparency", clear, seconds);
                else ((GeometryInstance3D)part).Transparency = clear;
            }
            if (clear >= 1) _fading?.TweenCallback(Callable.From(() => node.Visible = false)).SetDelay(seconds);
        }
        ShowWhole(_open == HouseFloors.None && !isGradual);
        if (_open == HouseFloors.None) _fading?.TweenCallback(Callable.From(() => ShowWhole(true))).SetDelay(seconds);
    }

    private void ShowWhole(bool isWhole)
    {
        _whole.Node.Visible = isWhole;
        foreach (var part in _parts) part.Visible = !isWhole;
    }

    private bool _isBuilt;

    public override void _Ready() => Build();

    /// <summary>Does all the work ahead. As long as it is not in the picture yet, that may happen beside the game.</summary>
    public void Build()
    {
        if (_isBuilt) return;
        _isBuilt = true;
        AddWalls();
        if (style.IsFlat)
        {
            // A roof that men walk on is the floor between the storeys, and the walls are its parapet.
            if (!IsTerrace) AddFlatRoof();
        }
        else
        {
            AddRoofTimber();
            AddTiles();
            AddTower();
        }
        if (style.HasChimney) AddChimney();
        var plasterMaterial = WorldMaterials.Plaster(style.IsBrick ? 1.6f : -0.3f + 0.07f * (seed % 3) + 0.95f * damage, seed * 1.7f);
        var woodMaterial = WorldMaterials.Surface(0.45f, 0.7f);
        var glassMaterial = WorldMaterials.Surface(0.1f, 2, 0.12f);
        var brickMaterial = WorldMaterials.Plaster(1.6f, seed);
        foreach (var slice in new[] { _low, _middle, _upper, _top })
        {
            AddChild(slice.Node);
            Part(slice, slice.Walls, _whole.Walls, plasterMaterial);
            // Each of them would be drawn again for every shadow map. Under a sound roof the walls and the tiles cast all that is seen.
            Part(slice, slice.Wood, _whole.Wood, woodMaterial, damage > 0);
            if (Add(slice.Node, slice.Trifles, woodMaterial) is { } trifles) (trifles.VisibilityRangeEnd, trifles.CastShadow) = (60, GeometryInstance3D.ShadowCastingSetting.Off);
            Part(slice, slice.Glass, _whole.Glass, glassMaterial, castsShadow: false);
            Part(slice, slice.Brick, _whole.Brick, brickMaterial);
        }
        AddChild(_whole.Node);
        Join(_whole.Walls, plasterMaterial);
        Join(_whole.Wood, woodMaterial, damage > 0);
        Join(_whole.Glass, glassMaterial, castsShadow: false);
        Join(_whole.Brick, brickMaterial);
        AddChild(_between);
        if (layout is not null)
        {
            // Bare brick where the wall is cut.
            var cutMaterial = WorldMaterials.Surface(0.5f, 0.5f);
            _cutFace = Add(this, _cut, cutMaterial);
            _inside = HouseInterior.Furnish(this, length, span, layout, CutHeight, style.Plaster, seed);
            if (HasUpperFloor)
            {
                _upperCutFace = Add(this, _upperCut, cutMaterial);
                AddFloorBetween(layout.Stairs!, IsTerrace ? plasterMaterial : woodMaterial);
                if (!IsTerrace) _insideUpper = HouseInterior.Furnish(_upper.Node, length, span, Upstairs(layout), CutHeight, style.Plaster, seed + 101, _between, UpperFloor);
            }
        }
        Uncover(isGradual: false);

        void Part(Slice slice, MeshSketch sketch, MeshSketch whole, Material material, bool castsShadow = true)
        {
            if (Add(slice.Node, sketch, material) is not { } part) return;
            if (!castsShadow) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _parts.Add(part);
            whole.Append(sketch);
        }

        void Join(MeshSketch sketch, Material material, bool castsShadow = true)
        {
            if (Add(_whole.Node, sketch, material) is { } part && !castsShadow) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }

        static MeshInstance3D? Add(Node3D parent, MeshSketch sketch, Material material)
        {
            if (!sketch.HasShapes) return null;
            var part = new MeshInstance3D { Mesh = sketch.Build(material) };
            parent.AddChild(part);
            return part;
        }
    }

    /// <summary>The rooms of the upper floor as if they were on the ground: other windows, the same walls between them, and no way out.</summary>
    private static Layout Upstairs(Layout house)
    {
        var holes = new List<Hole>();
        foreach (var hole in house.Holes)
            if (hole.IsInside || hole.IsUpstairs) holes.Add(hole with { IsUpstairs = false });
        return house with { Holes = holes };
    }

    /// <summary>Beams and boards between the storeys, with the hole for the stairs.</summary>
    private void AddFloorBetween(Flight stairs, Material material)
    {
        var sketch = new MeshSketch { Paint = IsTerrace ? style.Plaster.Darkened(0.1f) : Boards.Darkened(0.2f) };
        int columns = Mathf.RoundToInt(length), rows = Mathf.RoundToInt(span);
        for (var row = 0; row < rows; row++)
        {
            float back = Mathf.Max(row - rows / 2f, -span / 2 + 0.15f), front = Mathf.Min(row + 1 - rows / 2f, span / 2 - 0.15f);
            var from = -length / 2 + 0.15f;
            for (var column = 0; column < columns; column++)
            {
                var cell = new Vector3(column + 0.5f - columns / 2f, 0, row + 0.5f - rows / 2f);
                var isHole = false;
                foreach (var taken in stairs.Cells) isHole |= taken.DistanceTo(cell) < 0.5f;
                if (!isHole) continue;
                Lay(from, cell.X - 0.5f);
                from = cell.X + 0.5f;
            }
            Lay(from, length / 2 - 0.15f);

            void Lay(float left, float right)
            {
                if (right - left > 0.01f) sketch.Box(new Vector3((left + right) / 2, UpperFloor - 0.03f, (back + front) / 2), new Vector3(right - left, 0.2f, front - back));
            }
        }
        _between.AddChild(new MeshInstance3D { Mesh = sketch.Build(material) });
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
        _low.Wood.Paint = layout is null ? Dark : Boards;
        _low.Wood.Box(new Vector3(0, 0.02f, 0), new Vector3(length - 0.3f, 0.1f, span - 0.3f));
        if (!style.IsFlat)
        {
            AddGable(length / 2, 1);
            AddGable(-length / 2, -1);
        }
        for (var x = -length / 2 + 0.3f; x < length / 2 - 0.3f && !IsTerrace; x += 0.23f)
        {
            if (_random.NextSingle() < 0.4f * damage) continue;
            _top.Wood.Paint = OldTimber.Darkened(0.25f + _random.NextSingle() * 0.25f);
            _top.Wood.Box(new Vector3(x, wallHeight - 0.12f, 0), new Vector3(0.21f, 0.04f, span - Thickness));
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
            else if (0.95f + 1.25f + StoreyAbove <= wallHeight - 0.1f) openings.Add(new Opening(middle - 0.45f, 0.95f + StoreyAbove, 0.9f, 1.25f));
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
        var paint = style.Plaster.Darkened(0.06f);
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
            Build(0, HasUpperFloor ? UpperFloor : wallHeight);
            if (HasUpperFloor && !IsTerrace) Build(UpperFloor, wallHeight);

            void Build(float floor, float ceiling)
            {
                if (!isDoor) Stand(floor, floor + CutHeight);
                Stand(floor + from, ceiling);
            }

            void Stand(float low, float high)
            {
                var walls = SliceAt(low).Walls;
                walls.Paint = paint;
                walls.Box(new Vector3(cell.X, (low + high) / 2, cell.Z), new Vector3(InnerThickness, high - low, 1));
            }
        }
    }

    /// <summary>A wall that runs to the right of its lower left corner, as seen from outside.</summary>
    private void AddWall(float width, Vector3 corner, float yaw, Opening[] openings)
    {
        var place = new Transform3D(new Basis(Vector3.Up, yaw), corner);
        PutAt(place);
        foreach (var slice in new[] { _low, _middle, _upper, _top }) slice.Walls.Paint = style.Plaster;
        _cut.Paint = _upperCut.Paint = HouseInterior.Brick;

        var columns = new SortedSet<float> { 0, width };
        var rows = new SortedSet<float> { -Foundation, wallHeight };
        if (layout is not null) rows.Add(CutHeight);
        if (HasUpperFloor) rows.UnionWith(IsTerrace ? [UpperFloor] : [UpperFloor, UpperCut]);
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
                var part = SliceAt(low).Walls;
                part.Quad(new(left, high, 0), new(right, high, 0), new(right, low, 0), new(left, low, 0));
                part.Quad(new(right, high, -Thickness), new(left, high, -Thickness), new(left, low, -Thickness), new(right, low, -Thickness));
                // What shows from above when the house is opened.
                if (layout is not null && high is CutHeight or UpperCut)
                    (high == CutHeight ? _cut : _upperCut).Quad(new(left, high, -Thickness), new(right, high, -Thickness), new(right, high, 0), new(left, high, 0));
                // The top of a parapet lies open to the sky.
                if (IsTerrace && high == wallHeight) part.Quad(new(left, high, -Thickness), new(right, high, -Thickness), new(right, high, 0), new(left, high, 0));
            }
        }
        foreach (var opening in openings) AddOpening(opening);
        DressWall(width, openings);
        PutAt(Transform3D.Identity);
    }

    private void PutAt(Transform3D place) => _low.Place = _middle.Place = _upper.Place = _top.Place = _cut.Place = _upperCut.Place = place;

    private void AddOpening(Opening o)
    {
        var back = -Thickness;
        // The sides of the opening, slice by slice.
        for (var low = o.Bottom; low < o.Top;)
        {
            var high = o.Top;
            if (layout is not null)
                foreach (var cut in new[] { CutHeight, UpperFloor, UpperCut })
                    if (cut > low && cut < high) high = cut;
            var part = SliceAt(low).Walls;
            part.Quad(new(o.Left, high, back), new(o.Left, low, back), new(o.Left, low, 0), new(o.Left, high, 0));
            part.Quad(new(o.Right, high, 0), new(o.Right, low, 0), new(o.Right, low, back), new(o.Right, high, back));
            low = high;
        }
        var above = SliceAt(o.Top);
        above.Walls.Quad(new(o.Left, o.Top, 0), new(o.Right, o.Top, 0), new(o.Right, o.Top, back), new(o.Left, o.Top, back));
        SliceAt(o.Bottom).Walls.Quad(new(o.Left, o.Bottom, back), new(o.Right, o.Bottom, back), new(o.Right, o.Bottom, 0), new(o.Left, o.Bottom, 0));

        if (o.IsBreach)
        {
            AddBrokenEdge(o);
            return;
        }

        var middle = o.Left + o.Width / 2;
        // Frames, shutters and the door go with what is above the cut. Only the step in front of the door stays.
        var wood = above.Wood;
        wood.Paint = style.Frames;
        wood.Box(new Vector3(middle, o.Top + 0.07f, 0.01f), new Vector3(o.Width + 0.36f, 0.15f, 0.08f));
        const float frame = 0.07f;
        const float depth = -0.12f;
        wood.Paint = style.Frames.Darkened(0.12f);
        wood.Box(new Vector3(o.Left + frame / 2, o.Bottom + o.Height / 2, depth), new Vector3(frame, o.Height, 0.1f));
        wood.Box(new Vector3(o.Right - frame / 2, o.Bottom + o.Height / 2, depth), new Vector3(frame, o.Height, 0.1f));
        wood.Box(new Vector3(middle, o.Top - frame / 2, depth), new Vector3(o.Width, frame, 0.1f));
        if (o.IsDoor)
        {
            _low.Wood.Paint = new Color("a59d8e");
            _low.Wood.Box(new Vector3(middle, 0, 0.35f), new Vector3(o.Width + 0.5f, 0.2f, 0.7f));
            // The door hangs open into the dark.
            wood.Paint = OldTimber;
            wood.Beam(new Vector3(o.Left + 0.1f, o.Bottom + 1, -0.2f), new Vector3(o.Left + 0.32f, o.Bottom + 1, -1.05f), 0.05f, 1.95f);
            return;
        }

        wood.Box(new Vector3(middle, o.Bottom + 0.03f, 0.04f), new Vector3(o.Width + 0.16f, 0.06f, 0.24f));
        var isBlown = BlownWindow is { } blown && (wood.Place * new Vector3(middle, o.Bottom + o.Height / 2, 0)).DistanceTo(blown) < SameWindow;
        // Glass breaks long before a wall does.
        if (_random.NextSingle() >= damage * 4 && !isBlown)
            above.Glass.Quad(new(o.Left, o.Top, depth), new(o.Right, o.Top, depth), new(o.Right, o.Bottom, depth), new(o.Left, o.Bottom, depth));
        // Every window keeps its own fate, so that a shutter hangs until it is torn off for good.
        var wall = wood.Place.Origin;
        var number = seed * 7919 + (int)(o.Left * 10) * 389 + (int)(o.Bottom * 10) * 97 + (int)(wall.X * 10) * 31 + (int)(wall.Z * 10);
        var fate = new Random(number);
        // The thin bars go soon after the glass.
        if (new Random(number + 1).NextSingle() >= damage * 2 && !isBlown)
        {
            wood.Box(new Vector3(middle, o.Bottom + o.Height / 2, depth), new Vector3(0.05f, o.Height, 0.06f));
            wood.Box(new Vector3(middle, o.Bottom + o.Height * 0.62f, depth), new Vector3(o.Width, 0.045f, 0.06f));
        }
        if (style.Shutters is { } shutters && fate.Next(4) < 3)
        {
            if (fate.NextSingle() >= damage * 0.9f && !isBlown) AddShutter(o.Left - 0.27f);
            if (fate.NextSingle() >= damage * 0.9f) AddShutter(o.Right + 0.27f);
        }

        void AddShutter(float x)
        {
            wood.Paint = shutters;
            wood.Box(new Vector3(x, o.Bottom + o.Height / 2, 0.045f), new Vector3(0.48f, o.Height, 0.04f));
            above.Trifles.Paint = shutters.Darkened(0.14f);
            for (var y = o.Bottom + 0.12f; y < o.Top - 0.08f; y += 0.11f) above.Trifles.Box(new Vector3(x, y, 0.07f), new Vector3(0.36f, 0.05f, 0.03f));
        }
    }

    /// <summary>Broken bricks along the sides and the top of a hole, and a heap of them below it.</summary>
    private void AddBrokenEdge(Opening o)
    {
        const float brick = 0.077f;
        foreach (var slice in new[] { _low, _middle, _upper, _top }) slice.Brick.Paint = style.Plaster;
        for (var y = 0f; y < o.Top; y += brick * 2)
        {
            var part = SliceAt(y).Brick;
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
            SliceAt(o.Top).Brick.Box(new Vector3(x + 0.12f, o.Top - drop / 2, -Thickness / 2), new Vector3(0.25f, drop, Thickness - 0.03f - _random.NextSingle() * 0.08f));
        }
        for (var i = (int)(o.Width * 38); i > 0; i--)
        {
            var out_ = (_random.NextSingle() + _random.NextSingle() - 1) * 1.1f;
            var size = 0.09f + _random.NextSingle() * 0.17f;
            var turn = Basis.FromEuler(new Vector3(_random.NextSingle(), _random.NextSingle() * 6, _random.NextSingle()));
            var before = _low.Brick.Place;
            var height = 0.02f + Mathf.Max(0, 0.22f - Mathf.Abs(out_) * 0.2f) * _random.NextSingle();
            _low.Brick.Place = before * new Transform3D(turn, new Vector3(o.Left + _random.NextSingle() * o.Width, height, -Thickness / 2 + out_));
            _low.Brick.Box(Vector3.Zero, new Vector3(size * 1.5f, size * 0.6f, size));
            _low.Brick.Place = before;
        }
    }

    private void AddGable(float x, float side)
    {
        _top.Walls.Paint = style.Plaster;
        var top = new Vector3(x, wallHeight + RidgeHeight, 0);
        var front = new Vector3(x, wallHeight, span / 2);
        var back = new Vector3(x, wallHeight, -span / 2);
        var inwards = Vector3.Left * side * Thickness;
        if (side > 0)
        {
            _top.Walls.Triangle(top, back, front);
            _top.Walls.Triangle(top + inwards, front + inwards, back + inwards);
        }
        else
        {
            _top.Walls.Triangle(top, front, back);
            _top.Walls.Triangle(top + inwards, back + inwards, front + inwards);
        }
        DressGable(x, side);
        // An attic hatch.
        var height = wallHeight + RidgeHeight * 0.38f;
        _top.Wood.Paint = Dark.Darkened(0.4f);
        _top.Wood.Box(new Vector3(x, height, 0), new Vector3(0.03f, 0.75f, 0.6f));
        _top.Wood.Paint = Timber;
        foreach (var z in new[] { -0.34f, 0.34f }) _top.Wood.Box(new Vector3(x + side * 0.02f, height, z), new Vector3(0.07f, 0.9f, 0.08f));
        foreach (var y in new[] { -0.42f, 0.42f }) _top.Wood.Box(new Vector3(x + side * 0.03f, height + y, 0), new Vector3(0.08f, 0.08f, 0.8f));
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
        var reach = length / 2 + style.GableOverhang * 0.6f;
        _top.Wood.Paint = OldTimber;
        _top.Wood.Beam(new Vector3(-reach, wallHeight + RidgeHeight - 0.05f, 0), new Vector3(reach, wallHeight + RidgeHeight - 0.05f, 0), 0.14f, 0.16f);
        foreach (var side in new[] { -1f, 1f })
        {
            for (var x = -length / 2 + 0.1f; x <= length / 2; x += 0.78f)
            {
                _top.Wood.Paint = OldTimber.Lightened(_random.NextSingle() * 0.12f);
                _top.Wood.Beam(OnRoof(x, 0, side, -0.04f), OnRoof(x, SlopeLength - 0.05f, side, -0.04f), 0.09f, 0.14f);
            }
            // The battens only show where tiles are missing.
            for (var down = 0.12f; down < SlopeLength && damage > 0; down += TileStep)
            {
                _top.Wood.Paint = Timber.Lightened(_random.NextSingle() * 0.1f);
                // Where a shell came through, the battens are broken as well.
                var from = -reach;
                for (var x = -reach; x <= reach + 0.01f; x += 0.39f)
                {
                    var isBroken = Hit(x, down, side) > 0.47f;
                    if (!isBroken && x + 0.39f <= reach) continue;
                    if (x - from > 0.3f) _top.Wood.Beam(OnRoof(from, down, side, 0.05f), OnRoof(x, down, side, 0.05f), 0.05f, 0.035f);
                    from = x + 0.39f;
                }
            }
            // Board and gutter along the eaves.
            _top.Wood.Paint = Metal;
            var eaves = OnRoof(0, SlopeLength + 0.05f, side);
            _top.Wood.Rod(eaves + Vector3.Left * reach, eaves + Vector3.Right * reach, 0.06f, 7);
            var pipe = new Vector3(length / 2 - 0.12f, 0, side * (span / 2 + 0.07f));
            _top.Wood.Rod(pipe + Vector3.Up * 0.1f, pipe + Vector3.Up * (eaves.Y - 0.25f), 0.045f, 7);
            _top.Wood.Rod(pipe + Vector3.Up * (eaves.Y - 0.25f), new Vector3(pipe.X, eaves.Y, eaves.Z), 0.045f, 7);
        }
    }

    private float Hit(float x, float down, float side) => _hits.GetNoise2D(x * 1.25f + 40 * side, down * 1.5f) * 1.6f + _ruin;

    private void AddTiles()
    {
        var places = new List<Transform3D>();
        var colors = new List<Color>();
        var (warm, pale) = (style.Tiles, style.PaleTiles);
        var reach = length / 2 + style.GableOverhang;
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
        if (damage > 0)
        {
            Scatter.InTiles(_top.Node, places, colors, 100, new Detail(Tile(5), 45), new Detail(Tile(2), float.PositiveInfinity));
        }
        else
        {
            const float untilSheet = 115;
            Scatter.InTiles(_top.Node, places, colors, 100, new Detail(Tile(5), 45), new Detail(Tile(2), untilSheet));
            AddSheet(untilSheet);
        }
        // What fell off stays on the ground when the roof is taken off.
        var shards = new List<Transform3D>();
        var shardColors = new List<Color>();
        AddShards(shards, shardColors, warm);
        Scatter.InTiles(this, shards, shardColors, 100, new Detail(Tile(5), 75), new Detail(Tile(2), float.PositiveInfinity));
    }

    /// <summary>From far away the tiles of a sound roof are one sheet, darker from row to row.</summary>
    private void AddSheet(float from)
    {
        var sheet = new MeshSketch();
        var reach = length / 2 + style.GableOverhang;
        const int rows = 8;
        foreach (var side in new[] { -1f, 1f })
        {
            for (var row = 0; row < rows; row++)
            {
                sheet.Paint = style.Tiles.Lerp(style.PaleTiles, 0.5f).Darkened(0.08f + row % 2 * 0.07f);
                float high = SlopeLength * row / rows, low = SlopeLength * (row + 1) / rows;
                sheet.Quad(OnRoof(-side * reach, high, side, 0.12f), OnRoof(side * reach, high, side, 0.12f), OnRoof(side * reach, low, side, 0.12f), OnRoof(-side * reach, low, side, 0.12f));
            }
        }
        _top.Node.AddChild(new MeshInstance3D { Mesh = sheet.Build(WorldMaterials.Surface(0.35f, 0.6f, 0.85f, openToSky: 1)), VisibilityRangeBegin = from });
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
        var material = WorldMaterials.Tiles(0.35f, 0.6f, 0.85f, openToSky: 1);
        return sketch.Build(material);
    }

    private void AddChimney()
    {
        var foot = new Vector3(length * 0.2f, wallHeight + RidgeHeight * 0.55f, -span * 0.09f);
        // Bare brick: the plaster shader shows bricks where it finds no plaster at all.
        var sketch = new MeshSketch { Paint = style.Plaster };
        sketch.Box(foot + Vector3.Up * 0.95f, new Vector3(0.62f, 1.9f, 0.62f));
        _top.Node.AddChild(new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Plaster(1.6f, seed)) });
        _top.Wood.Paint = new Color("8f8779");
        _top.Wood.Box(foot + Vector3.Up * 1.93f, new Vector3(0.76f, 0.1f, 0.76f));
        _top.Wood.Paint = Dark.Darkened(0.5f);
        _top.Wood.Box(foot + Vector3.Up * 1.99f, new Vector3(0.36f, 0.03f, 0.36f));
    }
}
