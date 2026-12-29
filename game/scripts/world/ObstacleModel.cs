using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>The shapes of what engineers put up. All stand on the ground around the origin.</summary>
public static class ObstacleModel
{
    private const float CoilRadius = 0.42f;
    private const int Loops = 3;
    private const int CornersPerLoop = 14;

    private static readonly Color Steel = new("6f6a63");
    private static readonly Color Rust = new("6b4f3c");
    private static readonly Color Bark = new("6e5a43");
    private static readonly Color Soil = new("877759");
    private static readonly Color Cord = new("4d4f3a");
    private static readonly Color Cloth = new("6f6b45");
    private static readonly Color Olive = new("5a5d41");

    /// <summary>One metre of a coil along X, from 0 to 1, held by a post.</summary>
    public static ArrayMesh Wire()
    {
        var sketch = new MeshSketch { Paint = Steel };
        // A second strand half a turn behind makes the coil as dense as it is stretched out.
        for (var strand = 0; strand < 2; strand++)
        {
            var points = Enumerable.Range(0, Loops * CornersPerLoop + 1).Select(i =>
            {
                var turn = Mathf.Tau * i / CornersPerLoop + strand * Mathf.Pi;
                return new Vector3((float)i / (Loops * CornersPerLoop), CoilRadius * (1 + Mathf.Sin(turn)), CoilRadius * Mathf.Cos(turn));
            }).ToArray();
            sketch.Tube(points, [.. points.Select(_ => 0.011f)], 3);
        }
        sketch.Rod(new Vector3(0, CoilRadius * 2, 0), new Vector3(1, CoilRadius * 2, 0), 0.008f, 3);
        sketch.Rod(new Vector3(0, CoilRadius, 0), new Vector3(1, CoilRadius, 0), 0.008f, 3);
        sketch.Paint = Rust;
        sketch.Rod(new Vector3(0, -0.2f, 0), new Vector3(0, CoilRadius * 2 + 0.14f, 0), 0.022f, 5);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f, 0.5f));
    }

    /// <summary>Three steel girders that cross in one point.</summary>
    public static ArrayMesh TankTrap()
    {
        const float half = 0.95f;
        var sketch = new MeshSketch { Paint = Rust };
        // Three directions at right angles to each other, tilted so that it stands on three feet.
        var tilt = new Basis(new Quaternion(Vector3.One.Normalized(), Vector3.Up));
        foreach (var axis in new[] { Vector3.Right, Vector3.Up, Vector3.Back })
        {
            var way = tilt * axis;
            var centre = Vector3.Up * (half * Mathf.Abs(way.Y) - 0.04f);
            Vector3 from = centre - way * half, to = centre + way * half;
            var side = way.Cross(Vector3.Up).Normalized();
            // The two flanges and the web between them.
            foreach (var shift in new[] { -0.075f, 0.075f }) Girder(sketch, from + side * shift, to + side * shift, side * 0.009f, side.Cross(way) * 0.075f);
            Girder(sketch, from, to, side * 0.075f, side.Cross(way) * 0.008f);
        }
        return sketch.Build(WorldMaterials.Surface(0.35f, 0.3f, 0.7f));
    }

    public static ArrayMesh Mine() => Disc(0.11f, 0.07f);

    public static ArrayMesh TankMine() => Disc(0.19f, 0.11f);

    /// <summary>The same in the hands of the man who lays them.</summary>
    public static Mesh HeldMine { get; } = Mine();
    public static Mesh HeldTankMine { get; } = TankMine();

    /// <summary>A pennant on a wire, whose cloth takes the colour of the instance.</summary>
    public static ArrayMesh Flag()
    {
        var sketch = new MeshSketch { Paint = Colors.White };
        sketch.Rod(new Vector3(0, -0.1f, 0), new Vector3(0, 0.55f, 0), 0.012f, 4);
        Vector3 top = new(0, 0.55f, 0), low = new(0, 0.33f, 0), tip = new(0.28f, 0.44f, 0);
        sketch.Triangle(top, tip, low);
        sketch.Triangle(top, low, tip);
        return sketch.Build(WorldMaterials.Surface(0.1f, 0.4f));
    }

    /// <summary>One metre of the roof over a nest, along X: logs side by side on two beams, with posts below.</summary>
    public static ArrayMesh NestRoof()
    {
        const float height = 0.98f;
        var random = new System.Random(5);
        var sketch = new MeshSketch { Paint = Bark };
        foreach (var z in new[] { -0.72f, 0.72f })
        {
            sketch.Rod(new Vector3(-0.55f, height - 0.13f, z), new Vector3(0.55f, height - 0.13f, z), 0.07f, 8);
            sketch.Rod(new Vector3(0, -0.2f, z), new Vector3(0, height - 0.13f, z), 0.065f, 8);
        }
        for (var i = 0; i < 5; i++)
        {
            sketch.Paint = Bark.Lightened(random.NextSingle() * 0.12f);
            var x = -0.4f + i * 0.2f;
            sketch.Rod(new Vector3(x, height, -0.95f - random.NextSingle() * 0.15f), new Vector3(x + 0.02f, height, 0.95f + random.NextSingle() * 0.15f), 0.075f + random.NextSingle() * 0.012f, 8);
        }
        return sketch.Build(WorldMaterials.Surface(0.05f, 0.7f));
    }

    /// <summary>One metre of the roof over a dugout, along X: logs across the trench at the height of the ground, with a heap of earth on them.</summary>
    public static ArrayMesh DugoutRoof()
    {
        const float height = 0.12f;
        var random = new System.Random(11);
        var sketch = new MeshSketch { Paint = Bark };
        for (var i = 0; i < 5; i++)
        {
            sketch.Paint = Bark.Lightened(random.NextSingle() * 0.12f);
            var x = -0.4f + i * 0.2f;
            sketch.Rod(new Vector3(x, height, -1.3f - random.NextSingle() * 0.2f), new Vector3(x + 0.02f, height, 1.3f + random.NextSingle() * 0.2f), 0.09f + random.NextSingle() * 0.012f, 8);
        }
        // The earth on them is one heap, highest over the middle of the trench. Along the trench its edges are even, so that one metre joins the next.
        const int across = 10, along = 4;
        const float half = 1.2f;
        var heights = new float[along + 1, across + 1];
        for (var i = 0; i <= along; i++)
            for (var j = 0; j <= across; j++)
            {
                var z = Mathf.Lerp(-1f, 1f, (float)j / across);
                var bump = i is 0 or along || j is 0 or across ? 0 : (random.NextSingle() - 0.5f) * 0.09f;
                // At the edges the cosine comes out a hair below zero, which has no such power.
                heights[i, j] = height + 0.05f + 0.4f * Mathf.Pow(Mathf.Max(0, Mathf.Cos(z * Mathf.Pi / 2)), 0.7f) + bump;
            }
        Vector3 At(int i, int j) => new(Mathf.Lerp(-0.5f, 0.5f, (float)i / along), heights[i, j], Mathf.Lerp(-half, half, (float)j / across));
        for (var i = 0; i < along; i++)
            for (var j = 0; j < across; j++)
            {
                sketch.Paint = Soil.Darkened(random.NextSingle() * 0.05f);
                sketch.Quad(At(i, j), At(i + 1, j), At(i + 1, j + 1), At(i, j + 1));
            }
        // The ends of the heap, which show where the roof stops.
        sketch.Paint = Soil.Darkened(0.2f);
        for (var j = 0; j < across; j++)
        {
            Vector3 Foot(int i, int k) => At(i, k) with { Y = height };
            sketch.Quad(At(0, j + 1), At(0, j), Foot(0, j), Foot(0, j + 1));
            sketch.Quad(At(along, j), At(along, j + 1), Foot(along, j + 1), Foot(along, j));
        }
        return sketch.Build(WorldMaterials.Surface(0.02f, 0.95f));
    }

    /// <summary>A net seven metres square on five poles, a little slack between them, with strips of cloth in it.</summary>
    public static ArrayMesh Net()
    {
        const int meshes = 14;
        const float half = 3.5f;
        const float height = 3.2f;
        var random = new System.Random(3);
        var sketch = new MeshSketch { Paint = Cord };
        for (var i = 0; i <= meshes; i++)
        {
            var line = Mathf.Lerp(-half, half, (float)i / meshes);
            Strand(at => Hung(line, at));
            Strand(at => Hung(at, line));
        }
        for (var i = 0; i < 150; i++)
        {
            sketch.Paint = i % 3 == 0 ? Olive : Cloth;
            var centre = Hung((random.NextSingle() * 2 - 1) * half, (random.NextSingle() * 2 - 1) * half);
            var turn = random.NextSingle() * Mathf.Tau;
            var along = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (0.12f + random.NextSingle() * 0.16f);
            var across = new Vector3(-along.Z, 0, along.X).Normalized() * 0.05f;
            var end = centre + along + Vector3.Down * 0.06f;
            sketch.Quad(centre - across, centre + across, end + across, end - across);
            sketch.Quad(end - across, end + across, centre + across, centre - across);
        }
        sketch.Paint = Bark;
        foreach (var (x, z) in new[] { (0f, 0f), (-half, -half), (half, -half), (half, half), (-half, half) })
            sketch.Rod(new Vector3(x, -0.3f, z), new Vector3(x, height + 0.05f, z), 0.045f, 6);
        return sketch.Build(WorldMaterials.Surface(0.1f, 0.6f));

        void Strand(System.Func<float, Vector3> hung)
        {
            var points = Enumerable.Range(0, meshes + 1).Select(i => hung(Mathf.Lerp(-half, half, (float)i / meshes))).ToArray();
            sketch.Tube(points, [.. points.Select(_ => 0.013f)], 3);
        }

        // Highest at the poles in the corners and in the middle.
        static Vector3 Hung(float x, float z)
        {
            var (a, b) = (Mathf.Abs(x) / half, Mathf.Abs(z) / half);
            var toMiddle = Mathf.Sqrt(a * a + b * b);
            var toCorner = Mathf.Sqrt((1 - a) * (1 - a) + (1 - b) * (1 - b));
            return new Vector3(x, height - 0.45f * Mathf.Min(1, Mathf.Min(toMiddle, toCorner)), z);
        }
    }

    private static ArrayMesh Disc(float radius, float height)
    {
        var sketch = new MeshSketch { Paint = Olive };
        sketch.Tube([new(0, 0, 0), new(0, height * 0.8f, 0), new(0, height, 0), new(0, height, 0), new(0, height * 1.25f, 0), new(0, height * 1.26f, 0)],
            [radius, radius, radius * 0.9f, radius * 0.4f, radius * 0.38f, 0.001f], 14);
        return sketch.Build(WorldMaterials.Surface(0.25f, 0.3f));
    }

    /// <summary>A bar with a rectangular section, given by the halves of its two sides.</summary>
    private static void Girder(MeshSketch sketch, Vector3 from, Vector3 to, Vector3 a, Vector3 b)
    {
        var middle = (from + to) / 2;
        void Side(Vector3 p, Vector3 q, Vector3 r, Vector3 s)
        {
            // Seen from outside whichever way round the corners came.
            var isOutward = (r - p).Cross(q - p).Dot((p + r) / 2 - middle) > 0;
            if (isOutward) sketch.Quad(p, q, r, s);
            else sketch.Quad(s, r, q, p);
        }
        Vector3[] near = [from - a - b, from + a - b, from + a + b, from - a + b];
        Vector3[] far = [.. near.Select(corner => corner + to - from)];
        for (var i = 0; i < 4; i++) Side(near[i], near[(i + 1) % 4], far[(i + 1) % 4], far[i]);
        Side(near[0], near[1], near[2], near[3]);
        Side(far[0], far[1], far[2], far[3]);
    }
}
