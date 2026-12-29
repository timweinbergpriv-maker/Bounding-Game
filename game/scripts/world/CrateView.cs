using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The crates of ammunition a script has put down. The stack shrinks as the men take magazines from it.</summary>
public partial class CrateView(IGameSession session, Earthworks earthworks) : Node3D
{
    private const int Crates = 6;

    private static readonly Color Paint = new("4b5238");
    private static readonly Color Edge = new("33382a");
    private static readonly Color Rope = new("8a7a58");
    private static readonly Color Brass = new("a8894a");

    private static readonly Mesh Closed = CreateCrate(isOpen: false);
    private static readonly Mesh Open = CreateCrate(isOpen: true);

    /// <summary>Three below, two on top of them, and the open one beside them, from which they take.</summary>
    private static readonly (Vector3 Place, float Turn)[] Stack =
    [
        (new(0.3f, 0, 1.0f), 0.35f), (new(-0.75f, 0, 0), 0.03f), (new(0.2f, 0, 0.02f), -0.05f), (new(1.15f, 0, -0.03f), 0.06f),
        (new(-0.25f, 0.36f, 0), -0.08f), (new(0.7f, 0.36f, 0), 0.1f),
    ];

    private readonly List<MeshInstance3D[]> _stacks = [];

    public override void _Process(double delta)
    {
        var dumps = session.Current.Dumps;
        for (var i = 0; i < dumps.Length; i++)
        {
            if (i == _stacks.Count) _stacks.Add(PutUp(dumps[i]));
            // The open crate stays, empty in the end.
            var left = 1 + Mathf.CeilToInt((Crates - 1) * dumps[i].Magazines / (float)Mathf.Max(1, dumps[i].Capacity));
            for (var crate = 0; crate < Crates; crate++) _stacks[i][crate].Visible = crate < left;
        }
    }

    private MeshInstance3D[] PutUp(AmmunitionDump dump)
    {
        var place = session.Map.ToWorld(dump.Position);
        var stack = new Node3D { Position = place + Vector3.Up * earthworks.OffsetAt(place), Rotation = new Vector3(0, dump.Position.X, 0) };
        AddChild(stack);
        return [.. Stack.Select((crate, number) =>
        {
            var model = new MeshInstance3D { Mesh = number == 0 ? Open : Closed, Position = crate.Place, Rotation = new Vector3(0, crate.Turn, 0) };
            stack.AddChild(model);
            return model;
        })];
    }

    private static ArrayMesh CreateCrate(bool isOpen)
    {
        const float length = 0.86f, height = 0.34f, depth = 0.46f;
        var sketch = new MeshSketch();
        sketch.Paint = Paint;
        sketch.Box(new Vector3(0, height / 2, 0), new Vector3(length, height, depth));
        sketch.Paint = Edge;
        foreach (var x in new[] { -0.3f, 0.3f }) sketch.Box(new Vector3(x, height / 2, 0), new Vector3(0.06f, height + 0.015f, depth + 0.03f));
        sketch.Paint = Rope;
        foreach (var end in new[] { -1, 1 }) sketch.Box(new Vector3(end * (length / 2 + 0.015f), height * 0.62f, 0), new Vector3(0.03f, 0.03f, 0.2f));
        if (isOpen)
        {
            // The lid leans against the back, and the magazines lie in rows.
            sketch.Paint = Edge;
            sketch.Box(new Vector3(0, height + 0.004f, 0), new Vector3(length - 0.08f, 0.012f, depth - 0.08f));
            sketch.Paint = Brass;
            for (var row = 0; row < 7; row++) sketch.Box(new Vector3(-0.33f + row * 0.11f, height + 0.02f, 0), new Vector3(0.05f, 0.03f, depth - 0.14f));
            sketch.Paint = Paint;
            sketch.Box(new Vector3(0, 0.24f, depth / 2 + 0.05f), new Vector3(length, 0.46f, 0.03f));
        }
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f));
    }
}
