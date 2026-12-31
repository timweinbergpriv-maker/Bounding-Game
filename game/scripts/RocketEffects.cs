using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Rockets on their way: the flash at the launcher, the burning tail and the thin trail of smoke that
/// hangs in the air. Of a mortar bomb only the flash and the puff above the tube are seen.
/// </summary>
public partial class RocketEffects(IGameSession session, ArmyView army) : Node3D
{
    private const float FlashSeconds = 0.1f;
    private const float TrailSeconds = 2.2f;
    private const float MetresPerPuff = 1.2f;
    private const int MostPuffs = 512;

    private static readonly Color SmokeColor = new("a5a196");
    private static Color DustColor => FireEffects.Dimmed(new Color("b9a27c"));

    private readonly List<Flight> _flights = [];
    private MultiMesh _rockets = null!;
    private MultiMesh _shells = null!;
    private MultiMesh _glow = null!;
    private MultiMesh _smoke = null!;

    /// <summary>Whoever fired out of sight shows no flash.</summary>
    private sealed record Flight(Vector3 From, Vector3 To, float Seconds, bool HasFlash)
    {
        public float Age { get; set; }
        public bool HasJet { get; init; } = true;

        /// <summary>The shell of a tank burns no fuel: only a bright streak is seen of it.</summary>
        public bool IsShell { get; init; }

        /// <summary>How large the streak of a shell is, as a share of that of a tank.</summary>
        public float Size { get; init; } = 1;
    }

    public override void _Ready()
    {
        _rockets = AddMany(new BoxMesh { Size = new Vector3(0.09f, 0.09f, 0.7f), Material = WorldSpace.Paint(new Color("4b5236"), 0.6f) }, 16);
        _shells = AddMany(new BoxMesh { Size = new Vector3(0.1f, 0.1f, 6), Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(3, 1.9f, 0.9f) } }, 16);
        _glow = AddMany(FireEffects.Puff(isGlowing: true), 64);
        _smoke = AddMany(FireEffects.Puff(isGlowing: false), MostPuffs);
        session.Ticked += Collect;
    }

    public override void _ExitTree() => session.Ticked -= Collect;

    public override void _Process(double delta)
    {
        int rockets = 0, shells = 0, glow = 0, smoke = 0;
        foreach (var flight in _flights)
        {
            var way = flight.To - flight.From;
            var ahead = way.Normalized();
            var share = Mathf.Min(1, flight.Age / flight.Seconds);
            if (flight.IsShell)
            {
                if (share < 1) Put(_shells, ref shells, new Transform3D(Basis.LookingAt(way, Mathf.Abs(ahead.Y) > 0.99f ? Vector3.Right : Vector3.Up).ScaledLocal(Vector3.One * flight.Size), flight.From + way * share), Colors.White);
                if (flight.HasFlash && flight.Age < FlashSeconds) Put(_glow, ref glow, new Transform3D(Basis.FromScale(Vector3.One * 0.9f), flight.From + ahead * 0.3f), new Color(4, 2.8f, 1.4f));
                continue;
            }
            if (share < 1)
            {
                var place = flight.From + way * share;
                Put(_rockets, ref rockets, new Transform3D(Basis.LookingAt(way, Mathf.Abs(ahead.Y) > 0.99f ? Vector3.Right : Vector3.Up), place), Colors.White);
                Put(_glow, ref glow, new Transform3D(Basis.FromScale(Vector3.One * 0.7f), place - ahead * 0.5f), new Color(4, 2.4f, 1));
            }
            if (flight.HasFlash && flight.Age < FlashSeconds)
            {
                Put(_glow, ref glow, new Transform3D(Basis.FromScale(Vector3.One * 1.1f), flight.From + ahead * (flight.HasJet ? 0.8f : 0.2f)), new Color(4, 2.8f, 1.4f));
                if (flight.HasJet) Put(_glow, ref glow, new Transform3D(Basis.FromScale(Vector3.One * 1.8f), flight.From - ahead * 1.4f), new Color(4, 2.8f, 1.4f));
            }
            if (flight is { HasFlash: true, HasJet: true }) ShowJet(flight, ahead, ref smoke);

            for (var along = 1f; along < way.Length() * share; along += MetresPerPuff)
            {
                var age = (flight.Age - along / way.Length() * flight.Seconds) / TrailSeconds;
                if (age is < 0 or > 1) continue;
                Put(_smoke, ref smoke, new Transform3D(Basis.FromScale(Vector3.One * (0.35f + 0.9f * Mathf.Sqrt(age))), flight.From + ahead * along + Vector3.Up * 0.4f * age),
                    new Color(SmokeColor, 0.7f * (1 - age) * (1 - age)));
            }
        }
        foreach (var flight in _flights) flight.Age += (float)delta;
        _flights.RemoveAll(flight => flight.Age > flight.Seconds + TrailSeconds);
        _rockets.VisibleInstanceCount = rockets;
        _shells.VisibleInstanceCount = shells;
        _glow.VisibleInstanceCount = glow;
        _smoke.VisibleInstanceCount = smoke;
    }

    /// <summary>The jet out of the back of the tube whirls up dust behind the man.</summary>
    private void ShowJet(Flight flight, Vector3 ahead, ref int smoke)
    {
        var age = flight.Age / TrailSeconds;
        if (age > 1) return;
        for (var i = 1; i <= 4; i++)
            Put(_smoke, ref smoke, new Transform3D(Basis.FromScale(Vector3.One * (0.6f + 0.4f * i) * (0.6f + Mathf.Sqrt(age))), flight.From - ahead * i * (0.6f + 0.7f * Mathf.Sqrt(age))),
                new Color(DustColor, 0.6f * (1 - age) * (1 - age)));
    }

    /// <summary>Shows a flight that began so many seconds ago, for pictures.</summary>
    public void ShowAt(Vector3 from, Vector3 to, float seconds, float age) => _flights.Add(new Flight(from, to, seconds, true) { Age = age });

    private void Collect(Snapshot snapshot)
    {
        foreach (var simEvent in snapshot.Events)
        {
            if (simEvent is MortarEvent bomb)
            {
                // Out of the tube it is too fast to be followed, so it ends a few metres above it.
                var level = new Vector3(bomb.To.X - bomb.From.X, 0, bomb.To.Z - bomb.From.Z).Normalized();
                var tube = new Vector3(bomb.From.X, bomb.From.Y - 0.1f, bomb.From.Z) + level * 0.7f;
                _flights.Add(new Flight(tube, tube + Vector3.Up * 7 + level * 2, 0.08f, true) { HasJet = false });
            }
            if (simEvent is CannonEvent shell && shell.From != shell.To)
                _flights.Add(new Flight(army.MuzzleOf(shell.SoldierId) ?? new(shell.From.X, shell.From.Y, shell.From.Z), new(shell.To.X, shell.To.Y, shell.To.Z), Mathf.Max(0.05f, shell.Seconds), shell is { IsAutomatic: true, SoldierId: >= 0 }) { IsShell = true, Size = shell.IsAutomatic ? 0.5f : 1 });
            if (simEvent is RocketEvent rocket && rocket.From != rocket.To)
                _flights.Add(new Flight(new(rocket.From.X, rocket.From.Y, rocket.From.Z), new(rocket.To.X, rocket.To.Y, rocket.To.Z), Mathf.Max(0.05f, rocket.Seconds), rocket.SoldierId >= 0));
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
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = most, VisibleInstanceCount = 0 };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-400, -50, -400), new Vector3(1000 + session.Map.Width, 200, 1000 + session.Map.Depth)),
        });
        return many;
    }
}
