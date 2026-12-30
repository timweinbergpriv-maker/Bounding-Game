using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// What is left of a house that has fallen in: a low field of rubble, beams and tiles, with
/// stumps of the outer wall wherever the simulation has them. The stumps are as high as they protect.
/// </summary>
public partial class RuinModel(Building building, int seed, Color plaster, Func<Vector3, float> ground) : Node3D
{
    private const int CutsPerMetre = 3;
    private const float Thickness = 0.36f;
    private const float StumpHeight = 1.1f;

    private readonly Random _random = new(seed);
    private readonly FastNoiseLite _bumps = new() { Seed = seed, Frequency = 0.32f, FractalOctaves = 3 };

    private bool _isBuilt;

    public override void _Ready() => Build();

    /// <summary>Does all the work ahead. As long as it is not in the picture yet, that may happen beside the game.</summary>
    public void Build()
    {
        if (_isBuilt) return;
        _isBuilt = true;
        AddHeap();
        AddStumps();
        AddBeams();
        AddPieces();
    }

    /// <summary>Low at the edges, uneven in the middle, never so high that a man standing in it disappears.</summary>
    private float HeapAt(float x, float z)
    {
        var edge = Mathf.Min(Mathf.Min(x - building.X, building.X + building.Width - x), Mathf.Min(z - building.Z, building.Z + building.Depth - z));
        var rise = Mathf.SmoothStep(-0.7f, 0.8f, edge);
        return rise * (0.24f + 0.3f * _bumps.GetNoise2D(x * 3, z * 3)) - (1 - rise) * 0.08f;
    }

    private Vector3 OnHeap(float x, float z, float above = 0)
    {
        var place = new Vector3(x, 0, z);
        return place with { Y = ground(place) + Mathf.Max(0, HeapAt(x, z)) + above };
    }

    private void AddHeap()
    {
        var sketch = new MeshSketch();
        var (dust, brick) = (new Color("9a8b76"), new Color("85604c"));
        int columns = (building.Width + 2) * CutsPerMetre, rows = (building.Depth + 2) * CutsPerMetre;
        for (var row = 0; row <= rows; row++)
        {
            for (var column = 0; column <= columns; column++)
            {
                float x = building.X - 1 + (float)column / CutsPerMetre, z = building.Z - 1 + (float)row / CutsPerMetre;
                const float step = 0.2f;
                var normal = new Vector3(HeapAt(x - step, z) - HeapAt(x + step, z), 2 * step, HeapAt(x, z - step) - HeapAt(x, z + step));
                sketch.Paint = dust.Lerp(brick, Mathf.Clamp(0.4f + _bumps.GetNoise2D(x * 9, z * 9), 0, 1)).Darkened(_random.NextSingle() * 0.12f);
                var place = new Vector3(x, 0, z);
                sketch.Vertex(place with { Y = ground(place) + HeapAt(x, z) }, normal);
            }
        }
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var corner = row * (columns + 1) + column;
                sketch.Triangle(corner, corner + 1, corner + columns + 1);
                sketch.Triangle(corner + 1, corner + columns + 2, corner + columns + 1);
            }
        }
        AddChild(new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Surface(0.6f, 0.35f, openToSky: 0.6f)) });
    }

    private void AddStumps()
    {
        var walls = new MeshSketch { Paint = plaster };
        const int pieces = 4;
        for (var z = building.Z; z < building.Z + building.Depth; z++)
        {
            for (var x = building.X; x < building.X + building.Width; x++)
            {
                if (building.RemainsAt(x, z) != Terrain.Stump) continue;
                var isInAcross = z == building.Z || z == building.Z + building.Depth - 1;
                var isInAlong = x == building.X || x == building.X + building.Width - 1;
                if (isInAcross) Piece(new Vector3(x, 0, z == building.Z ? z + Thickness / 2 : z + 1 - Thickness / 2), Vector3.Right);
                if (isInAlong) Piece(new Vector3(x == building.X ? x + Thickness / 2 : x + 1 - Thickness / 2, 0, z), Vector3.Back);
            }
        }
        if (walls.HasShapes) AddChild(new MeshInstance3D { Mesh = walls.Build(WorldMaterials.Plaster(0.85f, seed * 1.7f)) });

        // Broken off like steps.
        void Piece(Vector3 from, Vector3 along)
        {
            for (var i = 0; i < pieces; i++)
            {
                var height = StumpHeight * (0.78f + _random.NextSingle() * 0.45f);
                var middle = from + along * (i + 0.5f) / pieces;
                middle.Y = ground(middle) + height / 2 - 0.15f;
                var size = new Vector3(Thickness, height + 0.3f, Thickness);
                walls.Box(middle, along.X > 0 ? size with { X = 1f / pieces } : size with { Z = 1f / pieces });
            }
        }
    }

    /// <summary>Rafters stick out of the rubble, all lying more or less across the house.</summary>
    private void AddBeams()
    {
        var wood = new MeshSketch();
        var isWide = building.Width >= building.Depth;
        for (var i = building.Width * building.Depth / 5; i > 0; i--)
        {
            var x = building.X + 0.8f + _random.NextSingle() * (building.Width - 1.6f);
            var z = building.Z + 0.8f + _random.NextSingle() * (building.Depth - 1.6f);
            var turn = (isWide ? Mathf.Pi / 2 : 0) + (_random.NextSingle() - 0.5f) * 1.7f;
            var reach = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (0.6f + _random.NextSingle() * 1.1f);
            var (from, to) = (OnHeap(x - reach.X, z - reach.Z, -0.05f), OnHeap(x + reach.X, z + reach.Z, _random.NextSingle() * 0.4f));
            wood.Paint = new Color("51443a").Lerp(new Color("6d5a45"), _random.NextSingle());
            wood.Beam(from, to, 0.1f, 0.14f, _random.NextSingle());
        }
        AddChild(new MeshInstance3D { Mesh = wood.Build(WorldMaterials.Surface(0.45f, 0.7f)) });
    }

    private void AddPieces()
    {
        var area = building.Width * building.Depth;
        var brick = new MeshSketch();
        brick.Box(Vector3.Zero, new Vector3(0.25f, 0.11f, 0.13f), 0.92f);
        Strew(area * 9, brick.Build(WorldMaterials.Surface(0.5f, 0.3f)), 0.7f, 1.7f, [new("8f5a42"), new("a56e52"), new("9d9180"), new("c9bfa9")]);
        Strew(area * 5, HouseModel.Tile(2), 0.5f, 1, [new("a75f43"), new("b7775a"), new("8d4f38")]);
    }

    private void Strew(int count, Mesh mesh, float smallest, float largest, Color[] paints)
    {
        var places = new List<Transform3D>();
        var colors = new List<Color>();
        for (var i = 0; i < count; i++)
        {
            // Some of it has rolled out onto the street.
            var x = building.X - 0.9f + _random.NextSingle() * (building.Width + 1.8f);
            var z = building.Z - 0.9f + _random.NextSingle() * (building.Depth + 1.8f);
            var turn = Basis.FromEuler(new Vector3((_random.NextSingle() - 0.5f) * 1.1f, _random.NextSingle() * Mathf.Tau, (_random.NextSingle() - 0.5f) * 1.1f));
            places.Add(new Transform3D(turn.Scaled(Vector3.One * Mathf.Lerp(smallest, largest, _random.NextSingle())), OnHeap(x, z, 0.03f)));
            colors.Add(paints[_random.Next(paints.Length)].Darkened(_random.NextSingle() * 0.25f));
        }
        Scatter.InTiles(this, places, colors, 100, new Detail(mesh, float.PositiveInfinity));
    }
}
