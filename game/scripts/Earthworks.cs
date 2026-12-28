using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Holes, trenches and sandbags, as far as the player knows of them. A trench is drawn cell by
/// cell: the bank of earth lies wherever no other piece of trench follows, so that pieces dug
/// next to each other grow into one.
/// </summary>
public partial class Earthworks(IGameSession session) : Node3D
{
    private const float BankHeight = 0.3f;
    private const float BankWidth = 0.45f;
    private const float BagHeight = 1;

    private static readonly Color Pit = new("3a3128");
    private static readonly Color Earth = new("7a6a52");
    private static readonly Color Cloth = new("a89a78");
    private static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    private WorkState[] _shown = [];
    private MultiMesh _pits = null!;
    private MultiMesh _banks = null!;
    private MultiMesh _bags = null!;

    public override void _Ready()
    {
        _pits = AddMany(Slab(), false);
        _banks = AddMany(Bank(), true);
        _bags = AddMany(Bags(), true);
        session.Ticked += Show;
        Show(session.Current);
    }

    public override void _ExitTree() => session.Ticked -= Show;

    private void Show(Snapshot snapshot)
    {
        if (snapshot.Works.AsSpan().SequenceEqual(_shown)) return;
        _shown = snapshot.Works;
        var trenches = new HashSet<(int, int)>();
        var bags = new HashSet<(int, int)>();
        foreach (var work in _shown)
        {
            if (work.Kind == WorkKind.Trench) trenches.Add((work.X, work.Z));
            if (work.Kind == WorkKind.Sandbags) bags.Add((work.X, work.Z));
        }

        int pits = 0, banks = 0, walls = 0;
        foreach (var work in _shown)
        {
            // Hardly begun, there is only a scratch in the ground to see.
            var done = Mathf.Clamp(work.Progress, 0.15f, 1);
            var middle = session.Map.ToWorld(new(work.X + 0.5f, work.Z + 0.5f));
            switch (work.Kind)
            {
                case WorkKind.Foxhole:
                    Put(_pits, ref pits, new Transform3D(Basis.FromScale(new Vector3(0.85f, 1, 0.85f) * (0.5f + 0.5f * done)), middle), Pit);
                    foreach (var (x, z) in Sides) PutBank(ref banks, middle, x, z, 0.75f, 0.55f * done);
                    break;
                case WorkKind.Trench:
                    Put(_pits, ref pits, new Transform3D(Basis.Identity, middle), Pit.Lerp(Earth, 1 - done));
                    foreach (var (x, z) in Sides)
                        if (!trenches.Contains((work.X + x, work.Z + z))) PutBank(ref banks, middle, x, z, 1, done);
                    break;
                default:
                    // A row runs along its neighbours.
                    var isAcross = !bags.Contains((work.X - 1, work.Z)) && !bags.Contains((work.X + 1, work.Z))
                        && (bags.Contains((work.X, work.Z - 1)) || bags.Contains((work.X, work.Z + 1)));
                    var basis = new Basis(Vector3.Up, isAcross ? Mathf.Pi / 2 : 0) * Basis.FromScale(new Vector3(1, done, 1));
                    Put(_bags, ref walls, new Transform3D(basis, middle), Colors.White);
                    break;
            }
        }
        _pits.VisibleInstanceCount = pits;
        _banks.VisibleInstanceCount = banks;
        _bags.VisibleInstanceCount = walls;
    }

    /// <summary>Thrown-up earth along one side of a cell.</summary>
    private void PutBank(ref int count, Vector3 middle, int x, int z, float length, float done)
    {
        var out_ = new Vector3(x, 0, z) * (0.5f + BankWidth / 2 - 0.05f) * (length < 1 ? 0.8f : 1);
        var place = middle + out_;
        place.Y = session.Map.ToWorld(new(place.X, place.Z)).Y;
        var basis = new Basis(Vector3.Up, x != 0 ? Mathf.Pi / 2 : 0) * Basis.FromScale(new Vector3(length, done, 1));
        Put(_banks, ref count, new Transform3D(basis, place), Colors.White);
    }

    private static void Put(MultiMesh many, ref int count, Transform3D place, Color color)
    {
        if (count == many.InstanceCount) return;
        many.SetInstanceTransform(count, place);
        many.SetInstanceColor(count++, color);
    }

    /// <summary>The dark floor of a hole, lying just above the ground. It takes the colour of its place.</summary>
    private static Mesh Slab() => new BoxMesh
    {
        Size = new Vector3(1.02f, 0.05f, 1.02f),
        Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1 },
    };

    /// <summary>A low heap along X, flat on top.</summary>
    private static Mesh Bank()
    {
        var sketch = new MeshSketch { Paint = Earth };
        sketch.Box(new Vector3(0, BankHeight / 2 - 0.03f, 0), new Vector3(1.04f, BankHeight + 0.06f, BankWidth), 0.45f);
        return sketch.Build(WorldMaterials.Surface(0.5f, 0.4f));
    }

    /// <summary>One metre of a wall of sandbags along X, three layers with the joints offset.</summary>
    private static Mesh Bags()
    {
        var sketch = new MeshSketch();
        var random = new Random(4);
        const int layers = 4;
        var height = BagHeight / layers;
        for (var layer = 0; layer < layers; layer++)
        {
            for (var i = 0; i < 2; i++)
            {
                sketch.Paint = Cloth.Darkened(random.NextSingle() * 0.18f);
                var x = -0.25f + i * 0.5f + (layer % 2 == 0 ? 0 : 0.25f) - 0.125f;
                sketch.Box(new Vector3(x, (layer + 0.5f) * height, (random.NextSingle() - 0.5f) * 0.05f), new Vector3(0.49f, height * 0.96f, 0.5f), 0.86f);
            }
        }
        return sketch.Build(WorldMaterials.Surface(0.4f, 0.3f));
    }

    private MultiMesh AddMany(Mesh mesh, bool castsShadow)
    {
        var many = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = 4096,
            VisibleInstanceCount = 0,
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many,
            CastShadow = castsShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-10, -50, -10), new Vector3(session.Map.Width + 20, 200, session.Map.Depth + 20)),
        });
        return many;
    }
}
