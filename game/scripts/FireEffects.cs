using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Muzzle flashes, tracers and the dust of impacts.</summary>
public partial class FireEffects(IGameSession session) : Node3D
{
    private const float BulletSpeed = 240;
    private const float StreakLength = 7;
    private const float FlashSeconds = 0.06f;
    private const float DustSeconds = 0.7f;

    private readonly List<Shot> _shots = [];
    private MultiMesh _streaks = null!;
    private MultiMesh _flashes = null!;
    private MultiMesh _dust = null!;

    private sealed record Shot(Vector3 From, Vector3 To, bool HasFlash)
    {
        public float Age { get; set; }
        public float FlightSeconds { get; } = From.DistanceTo(To) / BulletSpeed;
    }

    public override void _Ready()
    {
        _streaks = AddMany(new BoxMesh { Size = Vector3.One }, new Color("ff9a2e"));
        _flashes = AddMany(new SphereMesh { Radius = 0.24f, Height = 0.48f, RadialSegments = 8, Rings = 4 }, new Color("ffb640"));
        _dust = AddMany(new SphereMesh { Radius = 0.5f, Height = 1, RadialSegments = 10, Rings = 5 }, new Color("8f7d5e", 0.45f));
        session.Ticked += Collect;
    }

    public override void _ExitTree() => session.Ticked -= Collect;

    public override void _Process(double delta)
    {
        int streaks = 0, flashes = 0, dust = 0;
        foreach (var shot in _shots)
        {
            var way = shot.To - shot.From;
            if (shot.HasFlash && shot.Age < FlashSeconds) Put(_flashes, ref flashes, new Transform3D(Basis.Identity, shot.From + way.Normalized() * 0.9f));
            if (shot.Age < shot.FlightSeconds)
            {
                var head = shot.Age * BulletSpeed;
                var tail = Mathf.Max(0, head - StreakLength);
                var basis = Basis.LookingAt(way, Mathf.Abs(way.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up)
                    * Basis.FromScale(new Vector3(0.07f, 0.07f, head - tail + 0.01f));
                Put(_streaks, ref streaks, new Transform3D(basis, shot.From + way.Normalized() * (head + tail) / 2));
            }
            else
            {
                var age = (shot.Age - shot.FlightSeconds) / DustSeconds;
                var size = 0.7f * Mathf.Sin(Mathf.Pi * Mathf.Sqrt(age));
                Put(_dust, ref dust, new Transform3D(Basis.FromScale(Vector3.One * Mathf.Max(size, 0.01f)), shot.To + Vector3.Up * age * 0.6f));
            }
        }
        // Afterwards, so that every flash is seen for at least one frame.
        foreach (var shot in _shots) shot.Age += (float)delta;
        _shots.RemoveAll(shot => shot.Age > shot.FlightSeconds + DustSeconds);
        _streaks.VisibleInstanceCount = streaks;
        _flashes.VisibleInstanceCount = flashes;
        _dust.VisibleInstanceCount = dust;
    }

    private void Collect(Snapshot snapshot)
    {
        foreach (var simEvent in snapshot.Events)
        {
            if (simEvent is not ShotEvent shot) continue;
            // Without a number the shooter is out of sight, so his flash is not shown either.
            _shots.Add(new Shot(new(shot.From.X, shot.From.Y, shot.From.Z), new(shot.To.X, shot.To.Y, shot.To.Z), shot.SoldierId >= 0));
        }
    }

    private static void Put(MultiMesh many, ref int count, Transform3D place)
    {
        if (count < many.InstanceCount) many.SetInstanceTransform(count++, place);
    }

    private MultiMesh AddMany(PrimitiveMesh mesh, Color color)
    {
        mesh.Material = WorldSpace.Marker(color);
        var many = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = 512,
            VisibleInstanceCount = 0,
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-400, -50, -400), new Vector3(1000, 200, 1000)),
        });
        return many;
    }
}
