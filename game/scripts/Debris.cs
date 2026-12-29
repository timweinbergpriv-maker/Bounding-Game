using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Pieces of whatever an explosion tears apart: stones, bricks, splinters and twigs. They fly, bounce once or twice and vanish in the grass.</summary>
public partial class Debris(GameMap map) : Node3D
{
    private const int Most = 420;
    private const float Gravity = 9.81f;
    private const float RestSeconds = 7;

    private readonly Piece[] _pieces = new Piece[Most];
    private readonly Random _random = new(31);
    private MultiMesh _shown = null!;
    private int _next;
    private int _flying;

    private struct Piece
    {
        public Vector3 Place, Speed, Turn, Spin, Size;
        public float Left;
    }

    public override void _Ready()
    {
        var sketch = new MeshSketch { Paint = Colors.White };
        sketch.Stone(new Random(9), 1);
        _shown = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = sketch.Build(WorldMaterials.Surface(0.4f, 0.4f)),
            InstanceCount = Most,
        };
        for (var i = 0; i < Most; i++) _shown.SetInstanceTransform(i, Nowhere);
        AddChild(new MultiMeshInstance3D { Multimesh = _shown, CustomAabb = new Aabb(new Vector3(-50, -50, -50), new Vector3(map.Width + 100, 200, map.Depth + 100)) });
    }

    private static Transform3D Nowhere => new(Basis.FromScale(Vector3.Zero), Vector3.Zero);

    /// <summary>Throws pieces from a place away from the blast. Size is that of one piece, a long one is stretched so many times.</summary>
    public void Throw(Vector3 place, Vector3 blast, float force, int count, Color color, float size, float stretch = 1, float spread = 0.5f)
    {
        var away = (place - blast) with { Y = 0 };
        away = away.Length() < 0.2f ? Vector3.Zero : away.Normalized();
        for (var i = 0; i < count; i++)
        {
            // When there is no room, the oldest piece makes way.
            var slot = _next;
            _next = (_next + 1) % Most;
            var around = Some(0, Mathf.Tau);
            var aside = new Vector3(Mathf.Cos(around), 0, Mathf.Sin(around));
            var thickness = size * Some(0.5f, 1.4f);
            _pieces[slot] = new Piece
            {
                Place = place + aside * spread * Some(0, 1) + Vector3.Up * Some(0.2f, 0.9f),
                Speed = (away * Some(1.5f, 5.5f) + aside * Some(0.3f, 2) + Vector3.Up * Some(2.2f, 6.5f)) * force,
                Turn = new Vector3(Some(0, 6), Some(0, 6), Some(0, 6)),
                Spin = new Vector3(Some(-11, 11), Some(-11, 11), Some(-11, 11)),
                Size = new Vector3(thickness, thickness, thickness * stretch),
                Left = RestSeconds + Some(0, 2),
            };
            _shown.SetInstanceColor(slot, color.Darkened(Some(0, 0.3f)));
        }
        _flying = Most;
    }

    public override void _Process(double delta)
    {
        if (_flying == 0) return;
        var seconds = Mathf.Min((float)delta, 0.05f);
        _flying = 0;
        for (var i = 0; i < Most; i++)
        {
            ref var piece = ref _pieces[i];
            if (piece.Left <= 0) continue;
            _flying++;
            piece.Left -= seconds;
            if (piece.Left <= 0)
            {
                _shown.SetInstanceTransform(i, Nowhere);
                continue;
            }
            var rests = piece.Speed == Vector3.Zero;
            if (rests && piece.Left > 1) continue;
            if (!rests)
            {
                piece.Speed += Vector3.Down * Gravity * seconds;
                piece.Place += piece.Speed * seconds;
                piece.Turn += piece.Spin * seconds;
                var ground = map.HeightAt(piece.Place.ToSim()) + piece.Size.X * 0.4f;
                if (piece.Place.Y < ground && piece.Speed.Y < 0)
                {
                    piece.Place.Y = ground;
                    piece.Speed = piece.Speed.Y < -1.6f ? new Vector3(piece.Speed.X * 0.45f, -piece.Speed.Y * 0.28f, piece.Speed.Z * 0.45f) : Vector3.Zero;
                    piece.Spin *= 0.4f;
                }
            }
            var size = piece.Size * Mathf.Min(1, piece.Left);
            _shown.SetInstanceTransform(i, new Transform3D(Basis.FromEuler(piece.Turn) * Basis.FromScale(size), piece.Place));
        }
    }

    private float Some(float least, float most) => Mathf.Lerp(least, most, _random.NextSingle());
}
