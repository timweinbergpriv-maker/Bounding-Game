using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// What is seen in the rooms of a house when its top is taken off: floors, the brick inside the
/// cut walls, door frames and furniture. In the simulation a wall fills its whole cell of one
/// metre, though it is drawn thinner. Furniture only stands in what is left of these cells, so
/// nothing in a room looks like cover or like an obstacle that is not there.
/// </summary>
public static class HouseInterior
{
    /// <summary>The floor boards lie on the slab of the house.</summary>
    private const float Floor = 0.075f;
    private const float OuterWall = 0.36f;
    private const float InnerWall = 0.2f;
    /// <summary>How far furniture may reach from an outer wall into the room.</summary>
    private const float Depth = 0.5f;

    /// <summary>What a wall is made of, where it is cut.</summary>
    public static readonly Color Brick = new("94604a");

    private static readonly Color Planks = new("94795a");
    private static readonly Color Slabs = new("a39a88");
    private static readonly Color Wood = new("91704f");
    private static readonly Color Painted = new("8c9382");
    private static readonly Color Iron = new("4b4a47");
    private static readonly Color Linen = new("b9ae98");

    /// <summary>One stretch of an outer wall: the point on its inner face, and the way into the room.</summary>
    private readonly record struct Side(Vector3 From, Vector3 Along, Vector3 Inwards, int Cells);

    /// <summary>Adds the rooms to the house. They are a node of their own, because nobody sees them from afar while the roof is on.</summary>
    /// <param name="boards">Gets the floor instead, where that is shown apart from the rest: upstairs, with a hole for the stairs.</param>
    public static Node3D Furnish(Node3D house, float length, float span, HouseModel.Layout layout, float cutHeight, Color plaster, int seed,
        Node3D? boards = null, float height = 0)
    {
        var inside = new Node3D { Position = Vector3.Up * height };
        house.AddChild(inside);
        var random = new Random(seed * 31 + 7);
        var things = new MeshSketch();
        var floor = boards is null ? things : new MeshSketch { Place = new Transform3D(Basis.Identity, Vector3.Up * height) };
        var walls = new MeshSketch { Paint = plaster.Darkened(0.06f) };
        var brick = new MeshSketch { Paint = Brick };

        var rooms = Rooms(length, layout);
        for (var i = 0; i + 1 < rooms.Count; i++)
        {
            // The room at one end is the kitchen, if there is more than one.
            if (boards is null && rooms.Count > 2 && i == seed % 2 * (rooms.Count - 2)) LaySlabs(things, random, rooms[i], rooms[i + 1], span);
            else LayPlanks(floor, random, rooms[i], rooms[i + 1], span, boards is null ? null : layout.Stairs);
        }
        AddInnerWalls(things, walls, brick, layout, span, cutHeight);

        foreach (var side in new Side[]
        {
            new(new(-length / 2, 0, span / 2 - OuterWall), Vector3.Right, Vector3.Forward, Mathf.RoundToInt(length)),
            new(new(length / 2, 0, -span / 2 + OuterWall), Vector3.Left, Vector3.Back, Mathf.RoundToInt(length)),
            new(new(length / 2 - OuterWall, 0, span / 2), Vector3.Forward, Vector3.Left, Mathf.RoundToInt(span)),
            new(new(-length / 2 + OuterWall, 0, -span / 2), Vector3.Back, Vector3.Right, Mathf.RoundToInt(span)),
        }) FurnishSide(things, seed, layout, side);
        things.Place = Transform3D.Identity;
        if (layout.Stairs is { } stairs)
        {
            if (boards is null) AddStairs(things, stairs);
            else AddRails(things, stairs);
        }
        boards?.AddChild(new MeshInstance3D { Mesh = floor.Build(WorldMaterials.Surface(0.35f, 0.6f)) });

        Add(things, WorldMaterials.Surface(0.35f, 0.6f));
        Add(walls, WorldMaterials.Plaster(0.1f, seed));
        Add(brick, WorldMaterials.Surface(0.5f, 0.5f));

        return inside;

        void Add(MeshSketch sketch, Material material)
        {
            // A house with a single room has no walls inside.
            if (sketch.HasShapes) inside.AddChild(new MeshInstance3D { Mesh = sketch.Build(material) });
        }
    }

    /// <summary>The ends of the rooms along the house, with the walls between them.</summary>
    private static List<float> Rooms(float length, HouseModel.Layout layout)
    {
        var ends = new SortedSet<float> { -length / 2 + OuterWall, length / 2 - OuterWall };
        foreach (var cell in layout.InnerWalls) ends.Add(cell.X);
        return [.. ends];
    }

    /// <summary>A flight of open steps between two boards.</summary>
    private static void AddStairs(MeshSketch sketch, HouseModel.Flight stairs)
    {
        const int steps = 15;
        const float width = 0.84f;
        var way = stairs.Top - stairs.Bottom;
        var rise = Vector3.Up * Building.StoreyHeight;
        var side = way.Normalized().Cross(Vector3.Up) * width / 2;
        sketch.Paint = Wood.Darkened(0.12f);
        foreach (var hand in new[] { side, -side })
            sketch.Beam(stairs.Bottom + hand + Vector3.Up * 0.05f, stairs.Top + hand + rise - Vector3.Up * 0.1f, 0.05f, 0.24f);
        for (var i = 1; i < steps; i++)
        {
            sketch.Paint = Wood.Lightened(i % 2 * 0.05f);
            var middle = stairs.Bottom + (way + rise) * ((i - 0.4f) / steps);
            middle.Y = Building.StoreyHeight * i / steps + 0.03f;
            sketch.Beam(middle - side, middle + side, way.Length() / steps + 0.05f, 0.045f);
        }
    }

    /// <summary>Rails around the hole of the stairs, waist-high.</summary>
    private static void AddRails(MeshSketch sketch, HouseModel.Flight stairs)
    {
        const float height = 0.92f;
        sketch.Paint = Wood.Darkened(0.05f);
        foreach (var (from, to) in stairs.Rails)
        {
            sketch.Beam(from + Vector3.Up * height, to + Vector3.Up * height, 0.07f, 0.05f);
            sketch.Beam(from + Vector3.Up * height * 0.5f, to + Vector3.Up * height * 0.5f, 0.03f, 0.07f);
            foreach (var foot in new[] { from, to }) sketch.Box(foot + Vector3.Up * height / 2, new Vector3(0.07f, height, 0.07f));
        }
    }

    /// <summary>What is left of a stretch of boards beside the hole of the stairs.</summary>
    private static IEnumerable<(float Left, float Right)> Beside(HouseModel.Flight? stairs, float left, float right, float middle)
    {
        if (stairs is null) return [(left, right)];
        float low = float.MaxValue, high = float.MinValue;
        foreach (var cell in stairs.Cells)
        {
            if (Mathf.Abs(cell.Z - middle) > 0.5f) continue;
            (low, high) = (Mathf.Min(low, cell.X - 0.5f), Mathf.Max(high, cell.X + 0.5f));
        }
        return low > high ? [(left, right)] : [(left, Mathf.Min(right, low)), (Mathf.Max(left, high), right)];
    }

    private static void LayPlanks(MeshSketch sketch, Random random, float left, float right, float span, HouseModel.Flight? hole)
    {
        const float width = 0.17f;
        var reach = span / 2 - OuterWall;
        for (var z = -reach; z < reach; z += width)
        {
            var far = Mathf.Min(z + width - 0.008f, reach);
            var x = left - random.NextSingle() * 2;
            while (x < right)
            {
                var end = x + 1.8f + random.NextSingle() * 1.4f;
                sketch.Paint = Planks.Darkened(random.NextSingle() * 0.22f);
                foreach (var (from, to) in Beside(hole, Mathf.Max(x, left), Mathf.Min(end - 0.008f, right), (z + far) / 2)) Flat(sketch, from, to, z, far, Floor);
                x = end;
            }
        }
    }

    private static void LaySlabs(MeshSketch sketch, Random random, float left, float right, float span)
    {
        const float size = 0.42f;
        var reach = span / 2 - OuterWall;
        for (var x = left; x < right; x += size)
        {
            for (var z = -reach; z < reach; z += size)
            {
                sketch.Paint = Slabs.Darkened(random.NextSingle() * 0.14f);
                Flat(sketch, x, Mathf.Min(x + size - 0.012f, right), z, Mathf.Min(z + size - 0.012f, reach), Floor);
            }
        }
    }

    private static void Flat(MeshSketch sketch, float left, float right, float back, float front, float height)
    {
        if (right <= left || front <= back) return;
        sketch.Quad(new(left, height, back), new(right, height, back), new(right, height, front), new(left, height, front));
    }

    private static void AddInnerWalls(MeshSketch things, MeshSketch walls, MeshSketch brick, HouseModel.Layout layout, float span, float cutHeight)
    {
        const float half = InnerWall / 2;
        foreach (var cell in layout.InnerWalls)
        {
            bool isDoor = false, isBreach = false;
            foreach (var hole in layout.Holes)
            {
                if (!hole.IsInside || hole.Centre.DistanceTo(cell) > 0.5f) continue;
                isDoor = true;
                isBreach |= hole.IsBreach;
            }
            if (isBreach) continue;
            float back = cell.Z - 0.5f, front = cell.Z + 0.5f;
            if (isDoor)
            {
                things.Paint = Painted;
                foreach (var z in new[] { back + 0.04f, front - 0.04f })
                    things.Box(new Vector3(cell.X, Floor + (cutHeight - Floor) / 2, z), new Vector3(InnerWall + 0.06f, cutHeight - Floor, 0.08f));
                things.Paint = Wood;
                things.Box(new Vector3(cell.X, Floor + 0.01f, cell.Z), new Vector3(InnerWall + 0.04f, 0.02f, 0.84f));
                continue;
            }
            // The outer walls are drawn thinner than their cells: the wall goes on until it meets them.
            var reach = span / 2 - OuterWall;
            if (back - 1 < -span / 2 + 0.1f && back > -reach) Fill(ref back, -reach);
            if (front + 1 > span / 2 - 0.1f && front < reach) Fill(ref front, reach);
            Flat(brick, cell.X - half, cell.X + half, back, front, cutHeight + 0.004f);
            things.Paint = Painted;
            foreach (var side in new[] { -1, 1 })
                things.Box(new Vector3(cell.X + side * (half + 0.012f), Floor + 0.06f, (back + front) / 2), new Vector3(0.024f, 0.12f, front - back));

            void Fill(ref float end, float to)
            {
                walls.Box(new Vector3(cell.X, cutHeight / 2, (end + to) / 2), new Vector3(InnerWall, cutHeight, Mathf.Abs(to - end)));
                end = to;
            }
        }
    }

    private static void FurnishSide(MeshSketch sketch, int seed, HouseModel.Layout layout, Side side)
    {
        // Seen from the wall: X runs along it, Z into the room.
        var frame = new Basis(side.Along, Vector3.Up, side.Inwards);
        // The corners belong to both walls and stay empty.
        for (var i = 1; i < side.Cells - 1; i++)
        {
            var hole = HoleAt(layout, MiddleOf(i));
            if (hole is { IsDoor: false, IsBreach: false })
            {
                sketch.Place = new Transform3D(frame, MiddleOf(i));
                sketch.Paint = Slabs.Lightened(0.1f);
                sketch.Box(new Vector3(0, 0.955f, -0.13f), new Vector3(0.9f, 0.05f, OuterWall + 0.1f));
            }
            if (!CanHold(i)) continue;
            // Every place has its own fate, so that a hole in the wall leaves the other furniture where it is.
            var random = new Random(HashCode(seed, side, i));
            var isWide = random.Next(3) > 0 && i + 2 < side.Cells && CanHold(i + 1);
            var isBroken = hole is { IsBreach: true } || isWide && HoleAt(layout, MiddleOf(i + 1)) is { IsBreach: true };
            sketch.Place = new Transform3D(frame, side.From + side.Along * (i + (isWide ? 1 : 0.5f)) + Vector3.Up * Floor);
            if (!isBroken) AddPiece(sketch, random, isWide);
            if (isWide) i++;
        }

        Vector3 MiddleOf(int cell) => side.From + side.Along * (cell + 0.5f);
        bool CanHold(int cell) => !IsByStairs(layout, MiddleOf(cell), side) && HoleAt(layout, MiddleOf(cell)) is null or { IsBreach: true } && !IsAtInnerWall(layout, MiddleOf(cell), side.Along);
    }

    private static int HashCode(int seed, Side side, int cell) =>
        seed * 7919 + cell * 389 + Mathf.RoundToInt(side.Along.X * 3 + side.Along.Z * 7) * 97;
    private static HouseModel.Hole? HoleAt(HouseModel.Layout layout, Vector3 place)
    {
        foreach (var hole in layout.Holes)
        {
            if (!hole.IsInside && !hole.IsUpstairs && Mathf.Abs(hole.Centre.X - place.X) < 0.6f && Mathf.Abs(hole.Centre.Z - place.Z) < 0.6f) return hole;
        }
        return null;
    }

    /// <summary>True for a stretch of wall with the stairs or their hole right in front of it.</summary>
    private static bool IsByStairs(HouseModel.Layout layout, Vector3 place, Side side)
    {
        foreach (var cell in layout.Stairs?.Cells ?? [])
        {
            var way = cell - place;
            if (Mathf.Abs(way.Dot(side.Along)) < 0.6f && way.Dot(side.Inwards) < 1.6f) return true;
        }
        return false;
    }

    private static bool IsAtInnerWall(HouseModel.Layout layout, Vector3 place, Vector3 along)
    {
        if (Mathf.Abs(along.X) < 0.5f) return false;
        foreach (var cell in layout.InnerWalls)
        {
            if (Mathf.Abs(cell.X - place.X) < 0.6f) return true;
        }
        return false;
    }

    /// <summary>Puts something in front of the wall, one or two metres wide. Some places stay empty.</summary>
    private static void AddPiece(MeshSketch sketch, Random random, bool isWide)
    {
        switch (isWide, random.Next(isWide ? 5 : 6))
        {
            case (true, 0): AddDrawers(sketch, 1.5f, 0.86f); break;
            case (true, 1): AddShelf(sketch, random, 1.4f); break;
            case (true, 2): AddBench(sketch); break;
            case (true, 3): AddTable(sketch, random); break;
            case (false, 0): AddStove(sketch); break;
            case (false, 1): AddChair(sketch, random); break;
            case (false, 2): AddDrawers(sketch, 0.84f, 0.95f); break;
            case (false, 3): AddCrates(sketch, random); break;
        }
    }
    private static void AddDrawers(MeshSketch sketch, float width, float height)
    {
        const float depth = Depth - 0.06f;
        sketch.Paint = Wood;
        sketch.Box(new Vector3(0, height / 2 + 0.03f, depth / 2), new Vector3(width, height - 0.06f, depth));
        sketch.Paint = Wood.Lightened(0.12f);
        sketch.Box(new Vector3(0, height, depth / 2 + 0.01f), new Vector3(width + 0.05f, 0.035f, depth + 0.03f));
        var columns = width > 1 ? 3 : 1;
        for (var column = 0; column < columns; column++)
        {
            for (var row = 0; row < 3; row++)
            {
                var place = new Vector3(((column + 0.5f) / columns - 0.5f) * width, 0.2f + row * (height - 0.16f) / 3, depth);
                sketch.Paint = Wood.Lightened(0.06f);
                sketch.Box(place, new Vector3(width / columns - 0.05f, (height - 0.16f) / 3 - 0.04f, 0.03f));
                sketch.Paint = Iron;
                sketch.Box(place + new Vector3(0, 0, 0.025f), new Vector3(0.09f, 0.018f, 0.025f));
            }
        }
    }

    private static void AddShelf(MeshSketch sketch, Random random, float width)
    {
        const float height = 1.15f, depth = 0.3f;
        sketch.Paint = Wood.Lightened(0.12f);
        foreach (var x in new[] { -width / 2, width / 2 }) sketch.Box(new Vector3(x, height / 2, depth / 2), new Vector3(0.035f, height, depth));
        for (var row = 0; row < 4; row++) sketch.Box(new Vector3(0, 0.08f + row * 0.34f, depth / 2), new Vector3(width, 0.028f, depth));
        for (var row = 0; row < 3; row++)
        {
            for (var x = -width / 2 + 0.05f; x < width / 2 - 0.1f;)
            {
                var thick = 0.03f + random.NextSingle() * 0.035f;
                var tall = 0.18f + random.NextSingle() * 0.09f;
                if (random.NextSingle() < 0.62f)
                {
                    sketch.Paint = random.Next(4) switch { 0 => new Color("5b3f36"), 1 => new Color("4c5548"), 2 => Linen.Darkened(0.15f), _ => new Color("59523f") };
                    sketch.Box(new Vector3(x + thick / 2, 0.095f + row * 0.34f + tall / 2, 0.14f), new Vector3(thick - 0.004f, tall, 0.17f));
                }
                x += thick;
            }
        }
    }

    private static void AddTable(MeshSketch sketch, Random random)
    {
        sketch.Paint = Wood.Lightened(0.1f);
        sketch.Box(new Vector3(0, 0.75f, 0.25f), new Vector3(1.4f, 0.04f, Depth));
        sketch.Paint = Wood;
        sketch.Box(new Vector3(0, 0.68f, 0.25f), new Vector3(1.26f, 0.1f, Depth - 0.1f));
        foreach (var x in new[] { -0.63f, 0.63f })
        {
            foreach (var z in new[] { 0.05f, 0.45f }) sketch.Box(new Vector3(x, 0.36f, z), new Vector3(0.06f, 0.72f, 0.06f));
        }
        sketch.Paint = Linen;
        for (var i = 0; i < 3; i++)
        {
            var x = -0.5f + i * 0.45f + random.NextSingle() * 0.15f;
            sketch.Tube([new(x, 0.77f, 0.22f), new(x, 0.775f, 0.22f), new(x, 0.8f, 0.22f)], [0.05f, 0.07f, 0.11f], 10);
        }
    }

    private static void AddBench(MeshSketch sketch)
    {
        sketch.Paint = Wood;
        sketch.Box(new Vector3(0, 0.44f, 0.25f), new Vector3(1.6f, 0.05f, 0.42f));
        sketch.Box(new Vector3(0, 0.74f, 0.05f), new Vector3(1.6f, 0.34f, 0.035f));
        foreach (var x in new[] { -0.74f, 0.74f })
        {
            sketch.Box(new Vector3(x, 0.45f, 0.05f), new Vector3(0.06f, 0.92f, 0.06f));
            sketch.Box(new Vector3(x, 0.21f, 0.43f), new Vector3(0.06f, 0.42f, 0.06f));
        }
        sketch.Paint = Linen.Darkened(0.2f);
        sketch.Box(new Vector3(-0.35f, 0.49f, 0.26f), new Vector3(0.74f, 0.06f, 0.38f));
    }

    private static void AddChair(MeshSketch sketch, Random random)
    {
        sketch.Place = sketch.Place.TranslatedLocal(new Vector3(0, 0, 0.25f)).RotatedLocal(Vector3.Up, (random.NextSingle() - 0.5f) * 0.3f);
        sketch.Paint = Wood.Lightened(0.05f);
        sketch.Box(new Vector3(0, 0.45f, 0), new Vector3(0.42f, 0.035f, 0.4f));
        foreach (var x in new[] { -0.18f, 0.18f })
        {
            sketch.Box(new Vector3(x, 0.22f, 0.17f), new Vector3(0.04f, 0.44f, 0.04f));
            sketch.Box(new Vector3(x, 0.46f, -0.18f), new Vector3(0.04f, 0.92f, 0.04f));
        }
        foreach (var y in new[] { 0.65f, 0.86f }) sketch.Box(new Vector3(0, y, -0.18f), new Vector3(0.36f, 0.08f, 0.025f));
    }

    private static void AddStove(MeshSketch sketch)
    {
        sketch.Paint = Slabs.Darkened(0.2f);
        sketch.Box(new Vector3(0, 0.015f, 0.26f), new Vector3(0.8f, 0.03f, Depth));
        sketch.Paint = Iron;
        sketch.Box(new Vector3(0, 0.45f, 0.26f), new Vector3(0.6f, 0.66f, 0.42f));
        sketch.Box(new Vector3(0, 0.8f, 0.26f), new Vector3(0.68f, 0.04f, 0.48f));
        foreach (var x in new[] { -0.25f, 0.25f }) sketch.Box(new Vector3(x, 0.08f, 0.26f), new Vector3(0.05f, 0.12f, 0.36f));
        sketch.Paint = Iron.Lightened(0.1f);
        sketch.Box(new Vector3(0, 0.52f, 0.48f), new Vector3(0.34f, 0.26f, 0.025f));
        sketch.Rod(new Vector3(0.16f, 0.8f, 0.14f), new Vector3(0.16f, 1.22f, 0.14f), 0.06f, 9);
    }

    private static void AddCrates(MeshSketch sketch, Random random)
    {
        for (var i = 0; i < 2; i++)
        {
            var middle = new Vector3(-0.04f + i * 0.07f, 0.16f + i * 0.31f, 0.24f);
            sketch.Paint = Planks.Darkened(0.1f + random.NextSingle() * 0.15f);
            sketch.Box(middle, new Vector3(0.52f - i * 0.08f, 0.28f, 0.36f));
            sketch.Paint = Planks.Darkened(0.3f);
            foreach (var y in new[] { -0.09f, 0.09f }) sketch.Box(middle + Vector3.Up * y, new Vector3(0.54f - i * 0.08f, 0.07f, 0.38f));
        }
    }
}
