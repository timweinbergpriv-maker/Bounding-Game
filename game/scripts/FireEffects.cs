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
    private const float DustSeconds = 1.1f;

    private static readonly Color DustColor = new("b9a27c");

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
        _streaks = AddMany(new BoxMesh { Size = Vector3.One, Material = WorldSpace.Marker(new Color("ffc27a")) });
        _flashes = AddMany(Puff(isGlowing: true));
        _dust = AddMany(Puff(isGlowing: false));
        session.Ticked += Collect;
    }

    public override void _ExitTree() => session.Ticked -= Collect;

    public override void _Process(double delta)
    {
        int streaks = 0, flashes = 0, dust = 0;
        foreach (var shot in _shots)
        {
            var way = shot.To - shot.From;
            if (shot.HasFlash && shot.Age < FlashSeconds) 
                Put(_flashes, ref flashes, new Transform3D(Basis.FromScale(Vector3.One * 0.55f), shot.From + way.Normalized() * 0.9f), new Color(3, 2.1f, 1));
            if (shot.Age < shot.FlightSeconds)
            {
                var head = shot.Age * BulletSpeed;
                var tail = Mathf.Max(0, head - StreakLength);
                var basis = Basis.LookingAt(way, Mathf.Abs(way.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up)
                    * Basis.FromScale(new Vector3(0.035f, 0.035f, head - tail + 0.01f));
                Put(_streaks, ref streaks, new Transform3D(basis, shot.From + way.Normalized() * (head + tail) / 2), Colors.White);
            }
            else
            {
                var age = (shot.Age - shot.FlightSeconds) / DustSeconds;
                // It bursts up quickly, spreads and thins out.
                var size = 0.25f + 1.1f * Mathf.Sqrt(age);
                Put(_dust, ref dust, new Transform3D(Basis.FromScale(Vector3.One * size), shot.To + Vector3.Up * (0.1f + 0.5f * Mathf.Sqrt(age))),
                    new Color(DustColor, 0.75f * (1 - age) * (1 - age)));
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

    private static void Put(MultiMesh many, ref int count, Transform3D place, Color color)
    {
        if (count == many.InstanceCount) return;
        many.SetInstanceTransform(count, place);
        many.SetInstanceColor(count++, color);
    }

    /// <summary>A soft round spot that always faces the camera.</summary>
    private static QuadMesh Puff(bool isGlowing) => new()
    {
        Size = Vector2.One,
        Material = new StandardMaterial3D
        {
            AlbedoTexture = new GradientTexture2D
            {
                Width = 64,
                Height = 64,
                Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(0.5f, 0.5f),
                FillTo = new Vector2(0.5f, 0),
                Gradient = new Gradient { Offsets = [0, 0.35f, 1], Colors = [Colors.White, new Color(1, 1, 1, 0.6f), new Color(1, 1, 1, 0)] },
            },
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = isGlowing ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            BillboardKeepScale = true,
        },
    };

    private MultiMesh AddMany(PrimitiveMesh mesh)
    {
        var many = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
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
