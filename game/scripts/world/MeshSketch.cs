using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>Collects simple shapes with vertex colours into one mesh.</summary>
public sealed class MeshSketch
{
    private readonly List<Vector3> _vertices = [];
    private readonly List<Vector3> _normals = [];
    private readonly List<Color> _colors = [];
    private readonly List<int> _indices = [];

    /// <summary>Where the next shapes go.</summary>
    public Transform3D Place { get; set; } = Transform3D.Identity;

    public Color Paint { get; set; } = Colors.White;

    /// <summary>What lies on everything near the ground, thick below the first height and gone above the second.</summary>
    public (Color Color, float Low, float High)? Dust { get; set; }

    public bool HasShapes => _indices.Count > 0;

    public ArrayMesh Build(Material material)
    {
        // Nothing drawn gives a mesh without a surface: Godot reports empty arrays as an error.
        if (!HasShapes) return new ArrayMesh();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    /// <summary>Takes over all shapes of another sketch as they lie.</summary>
    public void Append(MeshSketch other)
    {
        var first = _vertices.Count;
        _vertices.AddRange(other._vertices);
        _normals.AddRange(other._normals);
        _colors.AddRange(other._colors);
        foreach (var index in other._indices) _indices.Add(first + index);
    }

    public int Vertex(Vector3 position, Vector3 normal)
    {
        _vertices.Add(Place * position);
        _normals.Add((Place.Basis * normal).Normalized());
        _colors.Add(Dust is { } dust ? Paint.Lerp(dust.Color, 0.6f * (1 - Mathf.SmoothStep(dust.Low, dust.High, _vertices[^1].Y))) : Paint);
        return _vertices.Count - 1;
    }

    /// <summary>Corners run clockwise, seen from the visible side.</summary>
    public void Triangle(int a, int b, int c) => _indices.AddRange([a, b, c]);

    public void Triangle(Vector3 a, Vector3 b, Vector3 c)
    {
        var normal = (c - a).Cross(b - a).Normalized();
        Triangle(Vertex(a, normal), Vertex(b, normal), Vertex(c, normal));
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var normal = (c - a).Cross(b - a).Normalized();
        int first = Vertex(a, normal), second = Vertex(b, normal), third = Vertex(c, normal), fourth = Vertex(d, normal);
        _indices.AddRange([first, second, third, first, third, fourth]);
    }

    /// <summary>A box around a centre. The upper side can be narrower than the lower one.</summary>
    public void Box(Vector3 centre, Vector3 size, float topShare = 1)
    {
        var low = size / 2;
        var high = new Vector3(low.X * topShare, low.Y, low.Z * topShare);
        Vector3 A(float x, float z) => centre + new Vector3(x * low.X, -low.Y, z * low.Z);
        Vector3 B(float x, float z) => centre + new Vector3(x * high.X, high.Y, z * high.Z);
        Quad(B(-1, -1), B(1, -1), B(1, 1), B(-1, 1));
        Quad(A(-1, 1), A(1, 1), A(1, -1), A(-1, -1));
        Quad(B(-1, 1), B(1, 1), A(1, 1), A(-1, 1));
        Quad(B(1, -1), B(-1, -1), A(-1, -1), A(1, -1));
        Quad(B(1, 1), B(1, -1), A(1, -1), A(1, 1));
        Quad(B(-1, -1), B(-1, 1), A(-1, 1), A(-1, -1));
    }

    /// <summary>Everything that lies behind all of the planes. The edges are cut off by so much and shine a little, as on worn metal.</summary>
    /// <param name="open">The number of a plane that is left out, for something hollow.</param>
    public void Solid(IReadOnlyList<Plane> sides, float bevel = 0, int open = -1)
    {
        var cuts = new List<Plane>();
        for (var i = 0; bevel > 0 && i < sides.Count; i++)
        {
            if (i == open) continue;
            var face = Face(sides[i], sides);
            for (var j = i + 1; j < sides.Count; j++)
            {
                var dot = sides[i].Normal.Dot(sides[j].Normal);
                var shared = face.Where(point => Mathf.Abs(sides[j].DistanceTo(point)) < 0.001f).ToList();
                if (dot > 0.95f || shared.Count < 2 || j == open) continue;
                var normal = (sides[i].Normal + sides[j].Normal).Normalized();
                cuts.Add(new Plane(normal, normal.Dot(shared[0]) - bevel * Mathf.Sqrt((1 - dot) / 2)));
            }
        }
        List<Plane> all = [.. sides, .. cuts];
        var paint = Paint;
        for (var i = 0; i < all.Count; i++)
        {
            if (i == open) continue;
            Paint = i < sides.Count ? paint : paint.Lightened(0.07f);
            var face = Face(all[i], all);
            for (var corner = 2; corner < face.Count; corner++) Triangle(face[0], face[corner - 1], face[corner]);
        }
        Paint = paint;
    }

    /// <summary>
    /// A solid with this outline, seen from its right side, and sides that lean from the half width
    /// at its lowest to the one at its highest point. More planes can cut pieces off.
    /// </summary>
    public void Solid(Vector2[] outline, float lowHalf, float highHalf, float bevel, params Plane[] cuts) => Solid(outline, lowHalf, highHalf, bevel, -1, cuts);

    /// <summary>The same, with one of the cuts left open.</summary>
    public void Solid(Vector2[] outline, float lowHalf, float highHalf, float bevel, int open, params Plane[] cuts)
    {
        var centre = outline.Aggregate((a, b) => a + b) / outline.Length;
        var sides = new List<Plane>(cuts);
        for (var i = 0; i < outline.Length; i++)
        {
            Vector2 from = outline[i], way = outline[(i + 1) % outline.Length] - from;
            var normal = new Vector2(way.Y, -way.X).Normalized();
            if (normal.Dot(from - centre) < 0) normal = -normal;
            sides.Add(new Plane(new Vector3(normal.X, normal.Y, 0), normal.Dot(from)));
        }
        float low = outline.Min(point => point.Y), high = outline.Max(point => point.Y);
        foreach (var side in new[] { -1, 1 })
        {
            var normal = new Vector3(0, lowHalf - highHalf, side * (high - low)).Normalized();
            sides.Add(new Plane(normal, normal.Dot(new Vector3(0, low, side * lowHalf))));
        }
        Solid(sides, bevel, open);
    }

    /// <summary>A room seen from within, without its wall towards -X.</summary>
    public void Room(Vector3 low, Vector3 high)
    {
        Vector3 At(int x, int y, int z) => new(x == 0 ? low.X : high.X, y == 0 ? low.Y : high.Y, z == 0 ? low.Z : high.Z);
        void Wall(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var isSeen = (c - a).Cross(b - a).Dot((low + high) / 2 - a) > 0;
            if (isSeen) Quad(a, b, c, d);
            else Quad(d, c, b, a);
        }
        Wall(At(0, 0, 0), At(1, 0, 0), At(1, 0, 1), At(0, 0, 1));
        Wall(At(0, 1, 0), At(1, 1, 0), At(1, 1, 1), At(0, 1, 1));
        Wall(At(1, 0, 0), At(1, 1, 0), At(1, 1, 1), At(1, 0, 1));
        Wall(At(0, 0, 0), At(1, 0, 0), At(1, 1, 0), At(0, 1, 0));
        Wall(At(0, 0, 1), At(1, 0, 1), At(1, 1, 1), At(0, 1, 1));
    }

    /// <summary>A block with its edges cut off.</summary>
    public void Block(Vector3 centre, Vector3 size, float bevel = 0.012f)
    {
        var (low, high) = (centre - size / 2, centre + size / 2);
        Solid([new(Vector3.Right, high.X), new(Vector3.Left, -low.X), new(Vector3.Up, high.Y), new(Vector3.Down, -low.Y), new(Vector3.Back, high.Z), new(Vector3.Forward, -low.Z)], bevel);
    }

    /// <summary>What is left of a plane when all the others have cut off their share.</summary>
    private static List<Vector3> Face(Plane plane, IReadOnlyList<Plane> others)
    {
        var u = plane.Normal.Cross(Mathf.Abs(plane.Normal.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized() * 20;
        var v = plane.Normal.Cross(u);
        var middle = plane.Normal * plane.D;
        List<Vector3> face = [middle - u - v, middle - u + v, middle + u + v, middle + u - v];
        foreach (var other in others)
        {
            if (other.Normal.Dot(plane.Normal) > 0.9999f && Mathf.Abs(other.D - plane.D) < 0.0001f) continue;
            var left = new List<Vector3>();
            for (var i = 0; i < face.Count; i++)
            {
                Vector3 from = face[i], to = face[(i + 1) % face.Count];
                float a = other.DistanceTo(from), b = other.DistanceTo(to);
                if (a <= 0.00001f) left.Add(from);
                if ((a <= 0.00001f) != (b <= 0.00001f)) left.Add(from.Lerp(to, a / (a - b)));
            }
            face = left;
            if (face.Count < 3) return [];
        }
        return face;
    }

    /// <summary>A turned piece along +X. The points give the place along it and the radius there, and the corners between them stay sharp.</summary>
    public void Lathe(Vector2[] profile, int sides = 16)
    {
        for (var i = 1; i < profile.Length; i++)
        {
            Vector2 from = profile[i - 1], to = profile[i], way = (to - from).Normalized();
            var first = _vertices.Count;
            for (var s = 0; s <= sides; s++)
            {
                var (sin, cos) = Mathf.SinCos(Mathf.Tau * s / sides);
                var normal = new Vector3(-way.Y, way.X * cos, way.X * sin);
                Vertex(new Vector3(from.X, from.Y * cos, from.Y * sin), normal);
                Vertex(new Vector3(to.X, to.Y * cos, to.Y * sin), normal);
            }
            for (var s = 0; s < sides; s++)
            {
                var at = first + s * 2;
                _indices.AddRange([at, at + 1, at + 2, at + 2, at + 1, at + 3]);
            }
        }
    }

    /// <summary>A beam with a rectangular profile between two points.</summary>
    public void Beam(Vector3 from, Vector3 to, float width, float height, float roll = 0)
    {
        var before = Place;
        var way = to - from;
        var basis = Basis.LookingAt(way, Mathf.Abs(way.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
        Place = before * new Transform3D(basis * new Basis(Vector3.Back, roll), (from + to) / 2);
        Box(Vector3.Zero, new Vector3(width, height, way.Length()));
        Place = before;
    }

    /// <summary>A round, smooth tube along a line of points, closed at the end.</summary>
    public void Tube(IReadOnlyList<Vector3> points, IReadOnlyList<float> radii, int sides)
    {
        var side = Vector3.Zero;
        var previous = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var way = (points[Mathf.Min(i + 1, points.Count - 1)] - points[Mathf.Max(i - 1, 0)]).Normalized();
            // Carrying the side along keeps the tube from twisting.
            if (i == 0) side = way.Cross(Mathf.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up);
            side = (side - way * side.Dot(way)).Normalized();
            var other = way.Cross(side);
            var ring = _vertices.Count;
            for (var s = 0; s < sides; s++)
            {
                var angle = Mathf.Tau * s / sides;
                var normal = side * Mathf.Cos(angle) + other * Mathf.Sin(angle);
                Vertex(points[i] + normal * radii[i], normal);
            }
            for (var s = 0; i > 0 && s < sides; s++)
            {
                var next = (s + 1) % sides;
                _indices.AddRange([previous + s, ring + s, previous + next, previous + next, ring + s, ring + next]);
            }
            previous = ring;
        }
        for (var s = 1; s < sides - 1; s++) Triangle(previous, previous + s + 1, previous + s);
    }

    public void Rod(Vector3 from, Vector3 to, float radius, int sides = 8)
    {
        Tube([from, to], [radius, radius], sides);
        Tube([to, from], [radius, radius], sides);
    }

    /// <summary>
    /// A broken stone with flat sides and sharp edges, about one metre in each direction. Of the corners of the block so many have
    /// come off. The same random numbers give the same block, however many corners are missing.
    /// </summary>
    public void Rock(System.Random random, int corners)
    {
        var sides = new System.Collections.Generic.List<(Vector3 Out, float Far)>();
        foreach (var way in new[] { Vector3.Up, Vector3.Down, Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back })
            sides.Add(((way + new Vector3(Some(), Some(), Some()) * 0.13f).Normalized(), 0.49f + Some() * 0.05f));
        for (var i = 0; i < corners; i++)
        {
            var corner = new Vector3(i % 2 * 2 - 1, i / 2 % 2 * 2 - 1, i / 4 % 2 * 2 - 1);
            // Some have lost only an edge, others a whole corner.
            var way = (corner * new Vector3(0.35f + random.NextSingle(), 0.35f + random.NextSingle(), 0.35f + random.NextSingle())).Normalized();
            sides.Add((way, 0.5f * (Mathf.Abs(way.X) + Mathf.Abs(way.Y) + Mathf.Abs(way.Z)) * (0.78f + 0.14f * random.NextSingle())));
        }
        foreach (var (way, far) in sides)
        {
            var right = way.Cross(Mathf.Abs(way.Y) > 0.7f ? Vector3.Right : Vector3.Up).Normalized();
            var down = right.Cross(way);
            var middle = way * far;
            System.Collections.Generic.List<Vector3> face = [middle - right * 2 - down * 2, middle + right * 2 - down * 2, middle + right * 2 + down * 2, middle - right * 2 + down * 2];
            foreach (var other in sides)
            {
                if (other.Out == way) continue;
                var left = new System.Collections.Generic.List<Vector3>();
                for (var i = 0; i < face.Count; i++)
                {
                    var (from, to) = (face[i], face[(i + 1) % face.Count]);
                    var (before, after) = (from.Dot(other.Out) - other.Far, to.Dot(other.Out) - other.Far);
                    if (before <= 0) left.Add(from);
                    if (before <= 0 != after <= 0) left.Add(from.Lerp(to, before / (before - after)));
                }
                face = left;
                if (face.Count < 3) break;
            }
            if (face.Count < 3) continue;
            var first = _vertices.Count;
            // A little weathered: towards the edges the light turns.
            foreach (var point in face) Vertex(point, (way + point.Normalized() * 0.22f).Normalized());
            for (var i = 1; i < face.Count - 1; i++) _indices.AddRange([first, first + i, first + i + 1]);
        }

        float Some() => random.NextSingle() * 2 - 1;
    }

    /// <summary>A rounded lump, such as a field stone.</summary>
    public void Stone(System.Random random, int cuts = 2)
    {
        var bumps = new FastNoiseLite { Seed = random.Next(1000), Frequency = 0.9f };
        foreach (var up in new[] { Vector3.Up, Vector3.Down, Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back })
        {
            var right = Mathf.Abs(up.Y) > 0.5f ? Vector3.Right : Vector3.Up.Cross(up);
            var down = right.Cross(up);
            var first = _vertices.Count;
            for (var row = 0; row <= cuts; row++)
            {
                for (var column = 0; column <= cuts; column++)
                {
                    var cube = up + right * (2f * column / cuts - 1) + down * (2f * row / cuts - 1);
                    // Between a cube and a ball.
                    var round = cube.Lerp(cube.Normalized() * 1.25f, 0.42f);
                    var point = round * (0.5f + 0.13f * bumps.GetNoise3Dv(cube));
                    Vertex(point, cube.Normalized());
                }
            }
            for (var row = 0; row < cuts; row++)
            {
                for (var column = 0; column < cuts; column++)
                {
                    var corner = first + row * (cuts + 1) + column;
                    _indices.AddRange([corner, corner + 1, corner + cuts + 1, corner + 1, corner + cuts + 2, corner + cuts + 1]);
                }
            }
        }
    }
}
