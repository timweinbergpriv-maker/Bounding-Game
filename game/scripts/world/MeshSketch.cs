using System.Collections.Generic;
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

    public int Vertex(Vector3 position, Vector3 normal)
    {
        _vertices.Add(Place * position);
        _normals.Add((Place.Basis * normal).Normalized());
        _colors.Add(Paint);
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
