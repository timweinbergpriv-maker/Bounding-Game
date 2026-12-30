using System;
using Godot;

namespace Bounding.Game;

/// <summary>
/// An explosion inside a room, seen from outside through its window: the flash in the room, the glass and splinters of the frame
/// that fly out, the dust that is pushed out behind them and the thin smoke that comes out long afterwards. It begins as soon as
/// it is added and is always the same for one seed.
/// </summary>
/// <param name="window">The middle of the window, in the plane of the wall.</param>
/// <param name="outwards">Away from the house.</param>
/// <param name="width">How wide the window is.</param>
/// <param name="height">How high the window is.</param>
/// <param name="ground">How high the ground lies in front of the house. There the glass stays.</param>
public partial class WindowBlast(Vector3 window, Vector3 outwards, float width, float height, float ground, int seed = 1) : Node3D
{
    private const float Gravity = 9.81f;
    private const int Shards = 170, Splinters = 34, Jets = 60, Wisps = 54, Flames = 5;

    /// <summary>So long there is smoke in the room, and so long one puff of it can be seen.</summary>
    private const float SmokeSeconds = 9, WispSeconds = 5;
    private const float FlashSeconds = 0.11f;

    private readonly record struct Piece(Vector3 From, Vector3 Way, Vector3 Turn, Vector3 Size, float After, float Drag);

    private readonly Random _random = new(seed);
    private readonly Piece[] _shards = new Piece[Shards], _splinters = new Piece[Splinters], _jets = new Piece[Jets], _wisps = new Piece[Wisps];
    private MultiMesh _glass = null!, _wood = null!, _puffs = null!, _flames = null!;
    private OmniLight3D _inside = null!, _outside = null!;
    private Decal _soot = null!;
    private Vector3 _out, _side, _wind;

    /// <summary>The seconds since the explosion.</summary>
    public float Age { get; private set; }

    /// <summary>All is over then, only the glass on the ground stays.</summary>
    public static float Seconds => SmokeSeconds + WispSeconds;

    public override void _Ready()
    {
        _out = (outwards with { Y = 0 }).Normalized();
        _side = Vector3.Up.Cross(_out);
        // The air moves along the wall, never into it.
        _wind = _side * 0.3f + _out * 0.12f;
        for (var i = 0; i < Shards; i++)
        {
            // Large pieces are few, and what is small is stopped by the air.
            var size = Mathf.Lerp(0.02f, 0.13f, Mathf.Pow(_random.NextSingle(), 2.6f));
            _shards[i] = new(InWindow(1), Thrown(2.5f, 11, 0.42f), Spin(16), new Vector3(size, size * Some(0.7f, 1.8f), 1), Some(0, 0.02f), Mathf.Lerp(2.4f, 0.5f, size / 0.13f));
        }
        for (var i = 0; i < Splinters; i++)
            _splinters[i] = new(InWindow(1), Thrown(2, 8, 0.45f), Spin(11), new Vector3(Some(0.012f, 0.035f), Some(0.08f, 0.42f), Some(0.012f, 0.03f)), Some(0, 0.03f), 0.6f);
        for (var i = 0; i < Jets; i++)
        {
            // First a hard jet from the middle, then the rest wells out over the sill and along the wall.
            var isHard = i < Jets / 2;
            _jets[i] = new(InWindow(0.6f) - _out * 0.35f, isHard ? Thrown(3, 15, 0.3f) : Thrown(1.2f, 5, 0.85f), Vector3.Zero, Vector3.One * (isHard ? Some(0.8f, 1.6f) : Some(1.1f, 2)), isHard ? Some(0, 0.05f) : Some(0.03f, 0.35f), isHard ? 3.6f : 2.6f);
        }
        for (var i = 0; i < Wisps; i++)
        {
            var after = 0.4f + SmokeSeconds * Mathf.Pow((float)i / Wisps, 1.35f);
            _wisps[i] = new(InWindow(0.7f) + Vector3.Up * height * 0.22f + _out * 0.5f, _out * Some(0.8f, 1.4f) + _side * Some(-0.18f, 0.18f) + Vector3.Up * Some(0.5f, 0.85f), Vector3.Zero, Vector3.One * Some(1.1f, 1.8f), after, 0.9f);
        }

        _glass = AddMany(Shard(), Shards, castsShadow: false);
        _wood = AddMany(new BoxMesh { Size = Vector3.One, Material = new StandardMaterial3D { AlbedoColor = new Color("77705f"), Roughness = 0.9f } }, Splinters, castsShadow: true);
        _flames = AddMany(FireEffects.Puff(isGlowing: true), Flames, castsShadow: false);
        var smoke = WorldMaterials.Smoke();
        smoke.SetShaderParameter("fade_metres", 0.3f);
        _puffs = AddMany(new QuadMesh { Size = Vector2.One, Material = smoke }, Jets + Wisps, castsShadow: false);
        AddChild(_inside = Light(window - _out * 0.7f, 6));
        AddChild(_outside = Light(window + _out * 0.7f, 9));
        // Soot over the lintel, laid on from the front.
        AddChild(_soot = new Decal
        {
            TextureAlbedo = Soot(),
            Size = new Vector3(width * 2.1f, 0.7f, height * 2.1f),
            Transform = new Transform3D(new Basis(_side, _out, _side.Cross(_out)), window + Vector3.Up * height * 0.5f),
            UpperFade = 0.2f,
            LowerFade = 0.2f,
        });
        Draw();
    }

    public override void _Process(double delta)
    {
        Age += (float)delta;
        Draw();
    }

    private void Draw()
    {
        var glow = Mathf.Exp(-Age * 17);
        _inside.LightEnergy = 22 * glow;
        _outside.LightEnergy = 7 * glow;
        _inside.Visible = _outside.Visible = glow > 0.01f;
        _soot.AlbedoMix = Mathf.Clamp(Age * 4, 0, 1);
        for (var i = 0; i < Flames; i++)
        {
            var share = 1 - Age / FlashSeconds;
            var size = share <= 0 ? 0 : (0.5f + 0.5f * share) * height * (0.35f + 0.07f * i);
            var place = window + _side * ((i % 3 - 1) * width * 0.22f) + Vector3.Up * ((i % 2 - 0.5f) * height * 0.3f) + _out * (0.5f - i * 0.22f);
            _flames.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * size), place));
            _flames.SetInstanceColor(i, new Color(3.6f, 1.9f, 0.7f) * Mathf.Max(0, share));
        }
        for (var i = 0; i < Shards; i++) ShowThrown(_glass, i, _shards[i]);
        for (var i = 0; i < Splinters; i++) ShowThrown(_wood, i, _splinters[i]);
        for (var i = 0; i < Jets; i++) ShowJet(i, _jets[i]);
        for (var i = 0; i < Wisps; i++) ShowWisp(Jets + i, _wisps[i]);
    }

    private void ShowThrown(MultiMesh many, int index, in Piece piece)
    {
        var age = Age - piece.After;
        if (age < 0)
        {
            Hide(many, index);
            return;
        }
        // Falling through air that slows it down, until it reaches the ground.
        var least = ground + 0.012f;
        var place = At(age, piece);
        var lies = place.Y <= least;
        if (lies)
        {
            var (early, late) = (0f, age);
            for (var i = 0; i < 14; i++)
            {
                var middle = (early + late) / 2;
                if (At(middle, piece).Y > least) early = middle;
                else late = middle;
            }
            age = late;
            place = At(late, piece) with { Y = least };
        }
        var turn = lies ? new Basis(Vector3.Up, piece.Turn.Y) * new Basis(Vector3.Right, Mathf.Pi / 2) : Basis.FromEuler(piece.Turn * (0.3f + age));
        many.SetInstanceTransform(index, new Transform3D(turn * Basis.FromScale(piece.Size), place));
        many.SetInstanceColor(index, Colors.White);
    }

    private static Vector3 At(float age, in Piece piece)
    {
        var slowed = (1 - Mathf.Exp(-piece.Drag * age)) / piece.Drag;
        return piece.From + piece.Way * slowed + Vector3.Down * (Gravity / piece.Drag * (age - slowed));
    }

    private void ShowJet(int index, in Piece piece)
    {
        var age = Age - piece.After;
        var life = piece.Drag > 3 ? 2.6f : 4.2f;
        var share = age / life;
        if (share is < 0 or >= 1)
        {
            Hide(_puffs, index);
            return;
        }
        var place = piece.From + piece.Way * ((1 - Mathf.Exp(-piece.Drag * age)) / piece.Drag) + _wind * age * 0.6f + Vector3.Down * 0.12f * age * age;
        var heat = piece.Drag > 3 ? Mathf.Exp(-age * 15) : 0;
        var color = new Color("b0957a").Lerp(new Color("c8af92"), share);
        if (heat > 0.02f) color = color with { R = 1 + 2.2f * heat };
        ShowPuff(index, place, piece.Size.X * (0.35f + 1.5f * Mathf.Sqrt(share)), new Color(color, 0.95f * Mathf.Min(1, age * 30) * Mathf.Pow(1 - share, 1.15f)));
    }

    private void ShowWisp(int index, in Piece piece)
    {
        var age = Age - piece.After;
        var share = age / WispSeconds;
        if (share is < 0 or >= 1)
        {
            Hide(_puffs, index);
            return;
        }
        // It comes out under the lintel and climbs up the wall.
        var place = piece.From + piece.Way with { Y = 0 } * ((1 - Mathf.Exp(-piece.Drag * age)) / piece.Drag) + Vector3.Up * piece.Way.Y * age * Mathf.Min(1, 0.35f + age) + _wind * age * share;
        var thin = 1 - piece.After / (SmokeSeconds + 1);
        ShowPuff(index, place, piece.Size.X * (0.7f + 2.1f * share), new Color(new Color("6e6055").Lerp(new Color("94877a"), share), 0.42f * thin * Mathf.Min(1, age * 2.5f) * Mathf.Pow(1 - share, 1.2f)));
    }

    private void ShowPuff(int index, Vector3 place, float size, Color color)
    {
        _puffs.SetInstanceTransform(index, new Transform3D(Basis.FromScale(Vector3.One * size), place));
        _puffs.SetInstanceColor(index, color);
    }

    private void Hide(MultiMesh many, int index) => many.SetInstanceTransform(index, new Transform3D(Basis.FromScale(Vector3.Zero), window));

    private Vector3 InWindow(float share) => window + _side * Some(-0.5f, 0.5f) * width * share + Vector3.Up * Some(-0.5f, 0.5f) * height * share;

    /// <summary>Outwards, and so much to the sides.</summary>
    private Vector3 Thrown(float least, float most, float spread) => (_out + _side * Some(-spread, spread) + Vector3.Up * Some(-spread * 0.5f, spread)).Normalized() * Some(least, most);

    private Vector3 Spin(float most) => new(Some(-most, most), Some(-most, most), Some(-most, most));

    private float Some(float least, float most) => Mathf.Lerp(least, most, _random.NextSingle());

    private static OmniLight3D Light(Vector3 place, float range) => new() { Position = place, LightColor = new Color("ffc88a"), OmniRange = range, OmniAttenuation = 1.3f, ShadowEnabled = true };

    private static GradientTexture2D Soot() => new()
    {
        Width = 64,
        Height = 64,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.6f),
        FillTo = new Vector2(0.5f, 0.08f),
        Gradient = new Gradient { Offsets = [0, 0.45f, 0.75f, 1], Colors = [new("1d1915e0"), new("26211bb0"), new("39322a48"), new("39322a00")] },
    };

    /// <summary>A piece of broken window glass: four corners, none like the other.</summary>
    private static ArrayMesh Shard()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { new(-0.5f, -0.32f, 0), new(0.1f, 0.62f, 0), new(0.52f, 0.12f, 0), new(0.18f, -0.5f, 0) };
        arrays[(int)Mesh.ArrayType.Normal] = new Vector3[] { Vector3.Back, Vector3.Back, Vector3.Back, Vector3.Back };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            AlbedoColor = new Color(0.72f, 0.8f, 0.8f, 0.5f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.05f,
            MetallicSpecular = 0.9f,
        });
        return mesh;
    }

    private MultiMesh AddMany(Mesh mesh, int count, bool castsShadow)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = count };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = many,
            CastShadow = castsShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(window - Vector3.One * 16, Vector3.One * 32),
        });
        return many;
    }
}
