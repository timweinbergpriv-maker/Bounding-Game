using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Hand grenades in the air and on the ground, what is seen when something goes off, and the dust of a falling house.</summary>
public partial class GrenadeEffects(IGameSession session) : Node3D
{
    private const float Gravity = 9.81f;
    /// <summary>A grenade that was seen landing but not going off is forgotten after this time.</summary>
    private const float LongestWait = 8;
    private const float FlashSeconds = 0.12f;
    private const float DustSeconds = 2.4f;
    private const float ShellSize = 3;

    private static readonly Color DustColor = new("9c8a6a");
    private static readonly Color SmokeColor = new("4a4640");

    private readonly List<Grenade> _grenades = [];
    private readonly List<Blast> _blasts = [];
    private MultiMesh _bodies = null!;
    private MultiMesh _flashes = null!;
    private MultiMesh _dust = null!;

    private sealed record Grenade(Vector3 From, Vector3 To, float Seconds)
    {
        public float Age { get; set; }
    }

    /// <summary>Size is that of a hand grenade times so much.</summary>
    private sealed record Blast(Vector3 Place, float Size = 1, bool Flashes = true)
    {
        public float Age { get; set; }
        public float Seconds => DustSeconds * Mathf.Sqrt(Size);
    }

    /// <summary>A cloud of dust that rises where a house falls in.</summary>
    public void RaiseDust(Vector3 place, float size) => _blasts.Add(new Blast(place, size, Flashes: false));

    public override void _Ready()
    {
        _bodies = AddMany(new SphereMesh { Radius = 0.06f, Height = 0.14f, RadialSegments = 8, Rings = 4, Material = WorldSpace.Paint(new Color("39402f"), 0.6f) }, 64);
        _flashes = AddMany(FireEffects.Puff(isGlowing: true), 32);
        _dust = AddMany(FireEffects.Puff(isGlowing: false), 256);
        session.Ticked += Collect;
    }

    public override void _ExitTree() => session.Ticked -= Collect;

    public override void _Process(double delta)
    {
        int bodies = 0, flashes = 0, dust = 0;
        foreach (var grenade in _grenades)
        {
            var share = Mathf.Clamp(grenade.Age / grenade.Seconds, 0, 1);
            // Thrown in a high arc: as high as something falls in half the time of the flight.
            var rise = Gravity * grenade.Seconds * grenade.Seconds / 8;
            var place = grenade.From.Lerp(grenade.To, share) + Vector3.Up * (4 * rise * share * (1 - share) + 0.06f);
            Put(_bodies, ref bodies, new Transform3D(Basis.Identity, place), Colors.White);
        }
        foreach (var blast in _blasts)
        {
            if (blast.Flashes && blast.Age < FlashSeconds)
                Put(_flashes, ref flashes, new Transform3D(Basis.FromScale(Vector3.One * 5 * blast.Size), blast.Place + Vector3.Up * 0.5f), new Color(4, 3, 1.6f));
            var age = blast.Age / blast.Seconds;
            // Earth is thrown up fast, then a darker cloud rises and thins out.
            var puffs = blast.Size > 1 ? 11 : 5;
            for (var i = 0; i < puffs; i++)
            {
                var angle = i * Mathf.Tau / puffs + blast.Place.X;
                var spread = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (0.4f + 2.2f * Mathf.Sqrt(age)) * blast.Size * (0.6f + 0.4f * (i * 7 % 5) / 4);
                var height = Vector3.Up * (0.3f + 1.6f * Mathf.Sqrt(age) - 0.8f * age * age) * blast.Size * (0.5f + 0.5f * (i * 3 % 4) / 3);
                Put(_dust, ref dust, new Transform3D(Basis.FromScale(Vector3.One * (0.9f + 2.2f * Mathf.Sqrt(age)) * blast.Size), blast.Place + spread + height),
                    new Color(DustColor, 0.7f * (1 - age) * (1 - age)));
            }
            Put(_dust, ref dust, new Transform3D(Basis.FromScale(Vector3.One * (1.4f + 3.5f * Mathf.Sqrt(age)) * blast.Size), blast.Place + Vector3.Up * (0.6f + 3 * age) * blast.Size),
                new Color(blast.Flashes ? SmokeColor : DustColor, 0.6f * (1 - age)));
        }

        foreach (var grenade in _grenades) grenade.Age += (float)delta;
        foreach (var blast in _blasts) blast.Age += (float)delta;
        _grenades.RemoveAll(grenade => grenade.Age > grenade.Seconds + LongestWait);
        _blasts.RemoveAll(blast => blast.Age > blast.Seconds);
        _bodies.VisibleInstanceCount = bodies;
        _flashes.VisibleInstanceCount = flashes;
        _dust.VisibleInstanceCount = dust;
    }

    private void Collect(Snapshot snapshot)
    {
        foreach (var simEvent in snapshot.Events)
        {
            if (simEvent is GrenadeEvent thrown)
                _grenades.Add(new Grenade(new(thrown.From.X, thrown.From.Y, thrown.From.Z), new(thrown.To.X, thrown.To.Y, thrown.To.Z), Mathf.Max(0.1f, thrown.Seconds)));
            if (simEvent is not BlastEvent blast) continue;
            var place = new Vector3(blast.Position.X, blast.Position.Y, blast.Position.Z);
            _blasts.Add(new Blast(place, blast.Explosive == Explosive.Shell ? ShellSize : 1));
            // The one that lay there is gone.
            var nearest = _grenades.FindIndex(grenade => grenade.To.DistanceTo(place) < 1.5f);
            if (nearest >= 0) _grenades.RemoveAt(nearest);
        }
    }

    private static void Put(MultiMesh many, ref int count, Transform3D place, Color color)
    {
        if (count == many.InstanceCount) return;
        many.SetInstanceTransform(count, place);
        many.SetInstanceColor(count++, color);
    }

    private MultiMesh AddMany(PrimitiveMesh mesh, int most)
    {
        var many = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = most,
            VisibleInstanceCount = 0,
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-400, -50, -400), new Vector3(1000 + session.Map.Width, 200, 1000 + session.Map.Depth)),
        });
        return many;
    }
}
