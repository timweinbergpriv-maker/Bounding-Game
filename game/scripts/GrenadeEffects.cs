using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Hand grenades in the air and on the ground, and what is seen when something goes off: a short
/// flash, earth thrown up in all directions, dust that drifts away and a burnt spot that stays.
/// </summary>
public partial class GrenadeEffects(IGameSession session) : Node3D
{
    private const float Gravity = 9.81f;
    /// <summary>A grenade that was seen landing but not going off is forgotten after this time.</summary>
    private const float LongestWait = 8;
    private const float FlashSeconds = 0.09f;
    private const float CloudSeconds = 6;
    private const float ShellSize = 3;
    private const float MiddleSize = 1.5f;
    /// <summary>What goes off so far above the ground throws up no earth.</summary>
    private const float InAir = 2.5f;
    private const float SmallSize = 0.45f;

    // Every blast keeps its own places in the lists of what is drawn. If they moved, each puff
    // would change its shape whenever another blast is over.
    private const int MostBlasts = 32;
    private const int Jets = 14;
    private const int Skirts = 10;
    private const int Drifts = 7;
    private const int Puffs = Jets + Skirts + Drifts;
    private const int Lumps = 26;
    private const int MostMarks = 48;
    /// <summary>What is thinner than this cannot be seen, but would cost the graphics card as much as thick smoke.</summary>
    private const float Thinnest = 0.02f;

    private static readonly Color Earth = new("6b5233");
    private static readonly Color Dust = new("c2a47a");
    private static readonly Color Smoke = new("a08f76");
    private static readonly Vector3 Wind = new(0.55f, 0.12f, 0.2f);

    private readonly List<Grenade> _grenades = [];
    private readonly Blast?[] _blasts = new Blast?[MostBlasts];
    private readonly Queue<Decal> _marks = [];
    private readonly Random _random = new(12);
    private MultiMesh _bodies = null!;
    private MultiMesh _flashes = null!;
    private MultiMesh _puffs = null!;
    private MultiMesh _lumps = null!;
    private OmniLight3D _light = null!;
    private GradientTexture2D _burnt = null!;

    private sealed record Grenade(Vector3 From, Vector3 To, float Seconds, Vector3 Spin)
    {
        public float Age { get; set; }
    }

    /// <summary>One puff or lump: which way it flies, how it is turned and how big it is.</summary>
    private readonly record struct Piece(Vector3 Way, Vector3 Turn, float Size);

    /// <summary>Size is that of a hand grenade times so much.</summary>
    private sealed record Blast(Vector3 Place, float Size, bool Flashes, Piece[] Puffs, Piece[] Lumps)
    {
        public float Age { get; set; }
        public float Seconds => CloudSeconds * Mathf.Sqrt(Size);
    }

    public override void _Ready()
    {
        _bodies = AddMany(Body(), 64, true);
        _flashes = AddMany(FireEffects.Puff(isGlowing: true), MostBlasts, false);
        var smoke = WorldMaterials.Smoke();
        smoke.SetShaderParameter("fade_metres", 0.5f);
        _puffs = AddMany(new QuadMesh { Size = Vector2.One, Material = smoke }, MostBlasts * Puffs, false);
        _lumps = AddMany(DugGround.Lump(), MostBlasts * Lumps, true);
        _puffs.VisibleInstanceCount = _lumps.VisibleInstanceCount = 0;
        _light = new OmniLight3D { LightColor = new Color("ffc88a"), Visible = false, OmniAttenuation = 1.4f };
        AddChild(_light);
        _burnt = new GradientTexture2D
        {
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0),
            Gradient = new Gradient { Offsets = [0, 0.3f, 0.65f, 1], Colors = [new("2b241ce6"), new("3a3126c0"), new("51453450"), new("51453400")] },
        };
        session.Ticked += Collect;
    }

    public override void _ExitTree() => session.Ticked -= Collect;

    /// <summary>The last blast close to a place, if one has just gone off there.</summary>
    public (Vector3 Place, float Size)? BlastNear(Vector3 place)
    {
        Blast? last = null;
        foreach (var blast in _blasts)
            if (blast is { Flashes: true, Age: < 1.5f } && blast.Place.DistanceTo(place) < 4 + 3 * blast.Size && (last is null || blast.Age < last.Age)) last = blast;
        return last is null ? null : (last.Place, last.Size);
    }

    /// <summary>How large a blast is, as so many times that of a hand grenade.</summary>
    public static float SizeOf(Explosive explosive) => explosive switch { Explosive.Shell => ShellSize, Explosive.Rocket or Explosive.MortarBomb or Explosive.TankMine or Explosive.TankShell => MiddleSize, Explosive.AutocannonShell => SmallSize, _ => 1 };

    /// <summary>A cloud of dust without fire, such as where a house falls in.</summary>
    public void RaiseDust(Vector3 place, float size) => Start(place, size, flashes: false);

    /// <summary>Shows a hand grenade that went off so many seconds ago, to look at one moment of it.</summary>
    public void ShowAt(Vector3 place, float age) => Start(place, 1, flashes: true).Age = age;

    /// <summary>One hand grenade that no soldier of the match threw, to look at.</summary>
    internal void ShowThrow(Vector3 from, Vector3 to, float seconds) => _grenades.Add(new Grenade(from, to, seconds, new Vector3(12, 2, -3)));

    /// <summary>What was thrown is gone.</summary>
    internal void ForgetThrown() => _grenades.Clear();

    public override void _Process(double delta)
    {
        var seconds = (float)delta;
        ShowGrenades(seconds);
        ShowBlasts(seconds);
    }

    private void ShowGrenades(float seconds)
    {
        var count = 0;
        foreach (var grenade in _grenades)
        {
            if (count == _bodies.InstanceCount) break;
            var share = Mathf.Clamp(grenade.Age / grenade.Seconds, 0, 1);
            // Thrown in a high arc: as high as something falls in half the time of the flight.
            var rise = Gravity * grenade.Seconds * grenade.Seconds / 8;
            var place = grenade.From.Lerp(grenade.To, share) + Vector3.Up * (4 * rise * share * (1 - share) + 0.05f);
            _bodies.SetInstanceTransform(count++, new Transform3D(Basis.FromEuler(grenade.Spin * Mathf.Min(grenade.Age, grenade.Seconds)), place));
            grenade.Age += seconds;
        }
        _bodies.VisibleInstanceCount = count;
        _grenades.RemoveAll(grenade => grenade.Age > grenade.Seconds + LongestWait);
    }

    private void ShowBlasts(float seconds)
    {
        int flashes = 0, used = 0;
        var brightest = 0f;
        for (var slot = 0; slot < MostBlasts; slot++)
        {
            if (_blasts[slot] is not { } blast) continue;
            var (age, size) = (blast.Age, blast.Size);
            if (blast.Flashes && age < FlashSeconds)
            {
                var share = 1 - age / FlashSeconds;
                _flashes.SetInstanceTransform(flashes, new Transform3D(Basis.FromScale(Vector3.One * (0.5f + 0.5f * share) * size), blast.Place + Vector3.Up * 0.75f * size));
                _flashes.SetInstanceColor(flashes++, new Color(3.4f, 1.6f, 0.5f) * share);
            }
            var glow = blast.Flashes ? Mathf.Exp(-age * 16) : 0;
            if (glow > Mathf.Max(0.02f, brightest))
            {
                brightest = glow;
                _light.Position = blast.Place + Vector3.Up * 0.8f * size;
                _light.LightEnergy = 9 * glow;
                _light.OmniRange = 9 * size;
            }
            for (var i = 0; i < Puffs; i++) ShowPuff(slot * Puffs + i, blast, blast.Puffs[i], i);
            for (var i = 0; i < Lumps; i++) ShowLump(slot * Lumps + i, blast, blast.Lumps[i]);

            blast.Age += seconds;
            if (blast.Age <= blast.Seconds) used = slot + 1;
            else Clear(slot);
        }
        _light.Visible = brightest > 0;
        _flashes.VisibleInstanceCount = flashes;
        _puffs.VisibleInstanceCount = used * Puffs;
        _lumps.VisibleInstanceCount = used * Lumps;
    }

    private void ShowPuff(int index, Blast blast, in Piece piece, int number)
    {
        var (age, scale) = (blast.Age / Mathf.Sqrt(blast.Size), blast.Size);
        // The air stops it soon, however hard it was thrown.
        var flown = piece.Way * (1 - Mathf.Exp(-5 * age));
        var (life, first, last, strength) = number switch
        {
            // Earth shoots up and falls back.
            < Jets => (1.5f, Earth, Dust, 0.9f),
            // Dust runs along the ground.
            < Jets + Skirts => (2.6f, Dust, Dust, 0.8f),
            // What is left drifts away with the wind.
            _ => (CloudSeconds, Smoke, Dust, 0.6f),
        };
        var share = age / life;
        // It takes a moment until the smoke stands: right away the earth hides it.
        var alpha = share < 1 ? strength * Mathf.Min(1, age * (number < Jets ? 40 : 8)) * Mathf.Pow(1 - share, 1.5f) : 0;
        if (alpha < Thinnest)
        {
            _puffs.SetInstanceTransform(index, new Transform3D(Basis.FromScale(Vector3.Zero), blast.Place));
            return;
        }
        var fall = number < Jets ? 1.5f * age * age : 0;
        var place = blast.Place + (flown + Wind * age + Vector3.Down * fall) * scale + Vector3.Up * 0.15f;
        var size = piece.Size * (0.45f + 1.1f * Mathf.Sqrt(share) + 0.4f * share) * scale;
        _puffs.SetInstanceTransform(index, new Transform3D(Basis.FromScale(Vector3.One * size), place));
        var color = first.Lerp(last, Mathf.Min(1, share * 2));
        // For a moment what is thrown up still glows from within.
        var heat = blast.Flashes && (number < Jets || number >= Jets + Skirts) ? Mathf.Exp(-age * 5) : 0;
        if (heat > 0.02f) color = color with { R = 1 + 3 * heat };
        _puffs.SetInstanceColor(index, new Color(color, Mathf.Min(1, alpha * (1 + heat))));
    }

    private void ShowLump(int index, Blast blast, in Piece piece)
    {
        var landing = 2 * piece.Way.Y / Gravity;
        var flying = Mathf.Min(blast.Age, landing);
        var place = blast.Place + piece.Way * flying + Vector3.Down * (Gravity / 2 * flying * flying - 0.03f);
        // In the end it is lost in the grass.
        var size = piece.Size * Mathf.Clamp((blast.Seconds - blast.Age) / 1.5f, 0, 1);
        _lumps.SetInstanceTransform(index, new Transform3D(Basis.FromEuler(piece.Turn * (1 + 3 * flying)).Scaled(Vector3.One * size), place));
        _lumps.SetInstanceColor(index, Colors.White);
    }

    private void Collect(Snapshot snapshot)
    {
        foreach (var simEvent in snapshot.Events)
        {
            if (simEvent is GrenadeEvent thrown)
            {
                _grenades.Add(new Grenade(new(thrown.From.X, thrown.From.Y, thrown.From.Z), new(thrown.To.X, thrown.To.Y, thrown.To.Z),
                    Mathf.Max(0.1f, thrown.Seconds), new Vector3(Some(9, 14), Some(-4, 4), Some(-4, 4))));
            }
            if (simEvent is not BlastEvent blast) continue;
            var place = new Vector3(blast.Position.X, blast.Position.Y, blast.Position.Z);
            Start(place, SizeOf(blast.Explosive), flashes: true, isInAir: place.Y > session.Map.SurfaceAt(new(place.X, place.Z)) + InAir);
            // The one that lay there is gone.
            var nearest = _grenades.FindIndex(grenade => grenade.To.DistanceTo(place) < 1.5f);
            if (nearest >= 0) _grenades.RemoveAt(nearest);
        }
    }

    private Blast Start(Vector3 place, float size, bool flashes, bool isInAir = false)
    {
        var slot = Array.FindIndex(_blasts, blast => blast is null);
        // When there is no room, the oldest cloud makes way.
        if (slot < 0) slot = Array.IndexOf(_blasts, Array.Find(_blasts, blast => blast!.Age == Oldest()));

        var puffs = new Piece[Puffs];
        // Pieces without a size are not seen.
        for (var i = isInAir ? Jets + Skirts : 0; i < Puffs; i++)
        {
            var around = i * 2.4f + Some(-0.3f, 0.3f);
            var flat = new Vector3(Mathf.Cos(around), 0, Mathf.Sin(around));
            puffs[i] = i switch
            {
                < Jets => new Piece(flat * Some(0.2f, 1.1f) + Vector3.Up * Some(0.2f, 2.8f), Vector3.Zero, Some(0.9f, 1.6f)),
                < Jets + Skirts => new Piece(flat * Some(1.6f, 3) + Vector3.Up * Some(0.2f, 0.5f), Vector3.Zero, Some(1.4f, 2.2f)),
                _ => new Piece(flat * Some(0.3f, 1.2f) + Vector3.Up * Some(0.8f, 2.1f), Vector3.Zero, Some(1.8f, 2.8f)),
            };
        }
        var lumps = new Piece[Lumps];
        for (var i = 0; i < Lumps && !isInAir; i++)
        {
            var around = Some(0, Mathf.Tau);
            var way = new Vector3(Mathf.Cos(around), 0, Mathf.Sin(around)) * Some(0.8f, 4.5f) + Vector3.Up * Some(2.5f, 7);
            lumps[i] = new Piece(way * Mathf.Sqrt(size), new Vector3(Some(0, 6), Some(0, 6), Some(0, 6)), Some(0.03f, 0.1f) * Mathf.Sqrt(size));
        }
        if (flashes && !isInAir) LeaveMark(place, size);
        return _blasts[slot] = new Blast(place, size, flashes, puffs, lumps);

        float Oldest()
        {
            var oldest = 0f;
            foreach (var blast in _blasts) oldest = Mathf.Max(oldest, blast?.Age ?? 0);
            return oldest;
        }
    }

    private void Clear(int slot)
    {
        _blasts[slot] = null;
        for (var i = 0; i < Puffs; i++) _puffs.SetInstanceTransform(slot * Puffs + i, new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero));
        for (var i = 0; i < Lumps; i++) _lumps.SetInstanceTransform(slot * Lumps + i, new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero));
    }

    private void LeaveMark(Vector3 place, float size)
    {
        // The oldest mark moves to the new place.
        var mark = _marks.Count == MostMarks ? _marks.Dequeue() : new Decal
        {
            TextureAlbedo = _burnt,
            UpperFade = 0.3f,
            LowerFade = 0.3f,
            NormalFade = 0.4f,
            DistanceFadeEnabled = true,
            DistanceFadeBegin = 90,
            DistanceFadeLength = 20,
        };
        if (mark.GetParent() is null) AddChild(mark);
        mark.Size = new Vector3(Some(1.9f, 2.6f), 0.8f, Some(1.9f, 2.6f)) * size;
        mark.Transform = new Transform3D(new Basis(Vector3.Up, Some(0, Mathf.Tau)), place);
        _marks.Enqueue(mark);
    }

    private float Some(float least, float most) => Mathf.Lerp(least, most, _random.NextSingle());

    /// <summary>A grenade in the hand of the man who throws it.</summary>
    public static Mesh Held { get; } = Body();

    private static ArrayMesh Body()
    {
        var sketch = new MeshSketch { Paint = new Color("4a5139") };
        sketch.Tube([new(0, -0.05f, 0), new(0, -0.03f, 0), new(0, 0.02f, 0), new(0, 0.045f, 0), new(0, 0.08f, 0)], [0.02f, 0.036f, 0.036f, 0.018f, 0.014f], 10);
        sketch.Paint = new Color("8a8772");
        sketch.Beam(new Vector3(0.016f, 0.075f, 0), new Vector3(0.042f, 0, 0), 0.012f, 0.006f);
        return sketch.Build(WorldMaterials.Surface(0.1f, 0.3f, 0.6f));
    }

    private MultiMesh AddMany(Mesh mesh, int most, bool castsShadow)
    {
        var many = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = most,
        };
        for (var i = 0; i < most; i++)
        {
            many.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero));
            many.SetInstanceColor(i, Colors.White);
        }
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many,
            CastShadow = castsShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-400, -50, -400), new Vector3(1000 + session.Map.Width, 200, 1000 + session.Map.Depth)),
        });
        return many;
    }
}
