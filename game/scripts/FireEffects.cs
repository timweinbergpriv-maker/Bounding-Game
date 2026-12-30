using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Muzzle flashes, tracers and the dust of impacts.</summary>
public partial class FireEffects(IGameSession session, ArmyView army) : Node3D
{
    public const float BulletSpeed = 240;
    private const float StreakLength = 7;
    private const float FlashSeconds = 0.06f;
    private const float DustSeconds = 1.1f;

    /// <summary>Every so many rounds one burns brightly. The others are only just to be seen.</summary>
    private const int TracerEvery = 4;

    private const int MostGlows = 6;
    private const float ShortestFlight = 0.1f;

    private static Color DustColor => Dimmed(new Color("b9a27c"));

    /// <summary>The colour of something without light of its own, such as dust, in the light of this match.</summary>
    internal static Color Dimmed(Color color)
    {
        // Colours are given as the screen shows them, brightness is that of the light itself.
        var share = Mathf.Pow(WorldMaterials.Brightness, 1 / 2.2f);
        return new Color(color.R * share, color.G * share, color.B * share, color.A);
    }

    private readonly List<Shot> _shots = [];
    private int _fired;
    private MultiMesh _streaks = null!;
    private MultiMesh _flashes = null!;
    private MultiMesh _dust = null!;

    /// <summary>In the dark a muzzle flash lights up what is around the man. By day nobody would see it, so there are none.</summary>
    private OmniLight3D[] _glows = [];

    private sealed record Shot(Vector3 From, Vector3 To, bool HasFlash, bool IsTracer)
    {
        public float Age { get; set; }
        public bool HasDust { get; init; } = true;

        /// <summary>How large the flash is, as so many times that of a rifle.</summary>
        public float Size { get; init; } = 1;

        /// <summary>How brightly the flash lights what is around it.</summary>
        public float Glow { get; init; } = 1;

        // No two flashes look alike.
        public float Roll { get; } = GD.Randf() * Mathf.Tau;
        public float Girth { get; } = 0.16f + 0.12f * GD.Randf();
        public float Reach { get; } = 0.3f + 0.35f * GD.Randf();
        public float FlightSeconds { get; } = From.DistanceTo(To) / BulletSpeed;
    }

    public override void _Ready()
    {
        _streaks = AddMany(Trail());
        _flashes = AddMany(Flame());
        _dust = AddMany(Puff(isGlowing: false));
        if (session.Map.Conditions.Daylight != Daylight.Day)
        {
            _glows = [.. Enumerable.Range(0, MostGlows).Select(_ => new OmniLight3D { LightColor = new Color("ffc88a"), OmniRange = 7, OmniAttenuation = 1.4f, Visible = false })];
            foreach (var glow in _glows) AddChild(glow);
        }
        session.Ticked += Collect;
    }

    public override void _ExitTree() => session.Ticked -= Collect;

    public override void _Process(double delta)
    {
        int streaks = 0, flashes = 0, dust = 0, glows = 0;
        foreach (var shot in _shots)
        {
            var way = shot.To - shot.From;
            if (shot.HasFlash && shot.Age < FlashSeconds) 
            {
                var along = Basis.LookingAt(-way, Mathf.Abs(way.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
                var fade = 1 - 0.6f * shot.Age / FlashSeconds;
                Put(_flashes, ref flashes, new Transform3D(along * new Basis(Vector3.Back, shot.Roll) * Basis.FromScale(new Vector3(shot.Girth, shot.Girth, shot.Reach) * shot.Size),
                    shot.From), new Color(2.4f, 1.5f, 0.7f) * fade);
                if (glows < _glows.Length)
                {
                    var glow = _glows[glows++];
                    (glow.Visible, glow.Position, glow.LightEnergy) = (true, shot.From + Vector3.Up * 0.2f, 2.2f * fade * shot.Glow);
                }
            }
            if (shot.Age < shot.FlightSeconds)
            {
                var head = shot.Age * BulletSpeed;
                var tail = Mathf.Max(0, head - StreakLength);
                var girth = shot.IsTracer ? 0.07f : 0.045f;
                var basis = Basis.LookingAt(-way, Mathf.Abs(way.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up)
                    * Basis.FromScale(new Vector3(girth, girth, head - tail + 0.01f));
                Put(_streaks, ref streaks, new Transform3D(basis, shot.From + way.Normalized() * tail), shot.IsTracer ? new Color(2.2f, 1.15f, 0.45f) : new Color(0.5f, 0.42f, 0.3f));
            }
            else if (shot.HasDust)
            {
                var age = (shot.Age - shot.FlightSeconds) / DustSeconds;
                // It bursts up quickly, spreads and thins out.
                var size = 0.25f + 1.1f * Mathf.Sqrt(age);
                Put(_dust, ref dust, new Transform3D(Basis.FromScale(Vector3.One * size), shot.To + Vector3.Up * (0.1f + 0.5f * Mathf.Sqrt(age))),
                    new Color(DustColor, 0.75f * (1 - age) * (1 - age)));
            }
        }
        for (var i = glows; i < _glows.Length; i++) _glows[i].Visible = false;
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
            var eye = new Vector3(shot.From.X, shot.From.Y, shot.From.Z);
            Vector3 from = army.MuzzleOf(shot.SoldierId) ?? eye, to = new(shot.To.X, shot.To.Y, shot.To.Z);
            // Stopped right at the muzzle, such as by the wreck he stands against, it flies nowhere.
            if (from.DistanceTo(to) < ShortestFlight) continue;
            _shots.Add(new Shot(from, to, shot.SoldierId >= 0, _fired++ % TracerEvery == 0));
        }
    }

    /// <summary>One shot that nobody fired, to look at.</summary>
    internal void ShowShot(Vector3 from, Vector3 to, float size = 1, float glow = 1, bool hasDust = true) => _shots.Add(new Shot(from, to, true, _fired++ % TracerEvery == 0) { Size = size, Glow = glow, HasDust = hasDust });

    private static void Put(MultiMesh many, ref int count, Transform3D place, Color color)
    {
        if (count == many.InstanceCount) return;
        many.SetInstanceTransform(count, place);
        many.SetInstanceColor(count++, color);
    }

    /// <summary>A tongue of fire along +Z with a small star around the muzzle. It is 1 m long and 1 m wide.</summary>
    private static ArrayMesh Flame()
    {
        List<(Vector3 Side, Vector3 Way)> sheets = [(Vector3.Right, Vector3.Back), (Vector3.Up, Vector3.Back)];
        for (var i = 0; i < 5; i++)
        {
            var angle = i * Mathf.Tau / 5 + 0.3f * (i % 2);
            var ray = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0.25f) * (0.5f + 0.2f * (i % 2));
            sheets.Add((new Vector3(-ray.Y, ray.X, 0) * 0.55f, ray));
        }
        return Glowing(sheets, (along, across) =>
        {
            // Broad just before the muzzle and drawn out into frayed points.
            var width = 0.75f * Mathf.Pow(along, 0.35f) * Mathf.Pow(1 - along, 1.2f) * (1 + 0.35f * Mathf.Sin(along * 23 + across * 8));
            var strength = Mathf.Clamp(1 - Mathf.Abs(across) / Mathf.Max(width, 0.001f), 0, 1);
            return new Color(1, 0.75f + 0.25f * strength, 0.5f + 0.5f * strength, Mathf.Sqrt(strength) * (1 - 0.5f * along));
        });
    }

    /// <summary>The trail of a bullet along +Z, 1 m long and 1 m wide: hot at its head, fading behind.</summary>
    private static ArrayMesh Trail() => Glowing([(Vector3.Right, Vector3.Back), (Vector3.Up, Vector3.Back)],
        (along, across) => new Color(1, 1, 1, along * along * (1 - across * across)));

    /// <summary>Sheets of light, painted by a function of the way along (0 to 1) and across (-1 to 1).</summary>
    private static ArrayMesh Glowing(IEnumerable<(Vector3 Side, Vector3 Way)> sheets, Func<float, float, Color> paint)
    {
        const int Size = 48;
        var picture = Image.CreateEmpty(Size, Size, false, Image.Format.Rgba8);
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++) picture.SetPixel(x, y, paint((y + 0.5f) / Size, (x + 0.5f) / Size * 2 - 1));
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (side, way) in sheets)
        {
            foreach (var (u, v) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
            {
                tool.SetUV(new Vector2(u, v));
                tool.AddVertex(side * (u - 0.5f) + way * v);
            }
        }
        tool.SetMaterial(new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(picture),
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        });
        return tool.Commit();
    }

    /// <summary>A soft round spot that always faces the camera.</summary>
    internal static QuadMesh Puff(bool isGlowing) => new()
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

    private MultiMesh AddMany(Mesh mesh)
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
