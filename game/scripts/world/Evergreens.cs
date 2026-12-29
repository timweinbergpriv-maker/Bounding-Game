using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>Trees that keep their leaves: spruces for the mountains and palms for the desert.</summary>
public static class Evergreens
{
    private const int PictureSize = 128;

    private static ImageTexture? _spray, _frond;

    /// <summary>A spruce: boughs in whorls, long and hanging at the foot, short and rising at the top.</summary>
    public static ArrayMesh Spruce(int seed, Fineness fineness)
    {
        var random = new Random(seed);
        var tall = 8.2f + seed % 4 * 0.9f;
        var trunk = new MeshSketch { Paint = new Color("5a4638") };
        trunk.Tube([Vector3.Down * 0.2f, Vector3.Up * tall * 0.5f, Vector3.Up * (tall - 0.4f)], [0.19f, 0.11f, 0.02f], fineness == Fineness.Fine ? 7 : 3);
        var (step, boughs, isBent) = fineness switch { Fineness.Fine => (0.42f, 8, true), Fineness.Coarse => (0.6f, 6, true), Fineness.Sparse => (0.95f, 5, false), _ => (1.45f, 4, false) };
        var cards = new Cards();
        for (var y = 0.9f; y < tall - 0.2f; y += step)
        {
            var share = y / tall;
            var reach = (1 - share) * (2.1f + 0.35f * (seed % 3)) * (0.88f + 0.24f * random.NextSingle()) + 0.18f;
            // Fewer boughs from afar, and wider ones instead.
            var wide = Mathf.Max(0.42f, reach * 2.6f / boughs + 0.25f);
            var turn = random.NextSingle() * Mathf.Tau;
            for (var i = 0; i < boughs; i++)
            {
                turn += Mathf.Tau / boughs + (random.NextSingle() - 0.5f) * 0.35f;
                var out_ = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
                var length = reach * (0.8f + 0.3f * random.NextSingle());
                var hang = Mathf.Lerp(-0.42f, 0.5f, share) + (random.NextSingle() - 0.5f) * 0.15f;
                var foot = Vector3.Up * (y + 0.15f);
                var middle = foot + (out_ + Vector3.Up * hang * 0.7f) * length * 0.55f;
                var tip = foot + (out_ + Vector3.Up * hang) * length + Vector3.Up * 0.08f;
                var color = new Color("3f5638").Lerp(new Color("55693f"), random.NextSingle()).Darkened(0.12f * random.NextSingle());
                cards.Strip(isBent ? [foot, middle, tip] : [foot, tip], wide, out_ * 0.8f + Vector3.Up * 0.8f, color);
            }
        }
        return cards.AddTo(trunk.Build(WorldMaterials.Branches()), WorldMaterials.Leaves(_spray ??= DrawSpray()));
    }

    /// <summary>A date palm: a bent, ringed trunk with a crown of long feathers, and dry ones hanging below it.</summary>
    public static ArrayMesh Palm(int seed, Fineness fineness)
    {
        var random = new Random(seed * 31);
        var tall = 5.4f + seed % 4 * 0.8f;
        var lean = new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * 1.3f;
        var trunk = new MeshSketch { Paint = new Color("7d6a52") };
        var (points, radii) = (new List<Vector3>(), new List<float>());
        var rings = fineness == Fineness.Fine ? 14 : fineness == Fineness.Coarse ? 5 : 2;
        for (var i = 0; i <= rings; i++)
        {
            var share = (float)i / rings;
            points.Add(new Vector3(lean.X * share * share, -0.2f + (tall + 0.2f) * share, lean.Z * share * share));
            radii.Add(Mathf.Lerp(0.24f, 0.15f, share) * (fineness == Fineness.Fine && i % 2 == 1 ? 1.12f : 1));
        }
        trunk.Tube(points, radii, fineness == Fineness.Fine ? 9 : 5);
        var head = points[^1];
        var cards = new Cards();
        var (fronds, bends) = fineness switch { Fineness.Fine => (26, 5), Fineness.Coarse => (20, 3), Fineness.Sparse => (14, 2), _ => (9, 2) };
        for (var i = 0; i < fronds; i++)
        {
            var turn = i * 2.4f + random.NextSingle() * 0.3f;
            var out_ = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            // From standing upright in the middle to hanging down dry.
            var age = (i + 0.5f) / fronds;
            var rise = Mathf.Lerp(1.35f, -0.9f, age);
            var length = Mathf.Lerp(2.3f, 3.1f, Mathf.Sin(age * Mathf.Pi)) * (0.9f + 0.2f * random.NextSingle());
            var line = new Vector3[bends + 1];
            var (at, way) = (head, (out_ + Vector3.Up * rise).Normalized());
            for (var j = 0; j <= bends; j++)
            {
                line[j] = at;
                at += way * length / bends;
                way = (way + Vector3.Down * 1.5f / bends).Normalized();
            }
            var color = age > 0.86f ? new Color("93805a") : new Color("66763f").Lerp(new Color("83904f"), random.NextSingle()).Darkened(0.2f * random.NextSingle());
            cards.Strip(line, fineness == Fineness.Outline ? 1.2f : 0.85f, out_ * 0.5f + Vector3.Up, color);
        }
        return cards.AddTo(trunk.Build(WorldMaterials.Branches()), WorldMaterials.Leaves(_frond ??= DrawFrond()));
    }

    /// <summary>Twigs with needles to both sides of a bough, wide at its foot and pointed at its end.</summary>
    private static ImageTexture DrawSpray() => Draw((image, random) =>
    {
        for (var i = 0; i < 30; i++)
        {
            var along = 0.02f + i / 30f * 0.93f;
            foreach (var side in new[] { -1, 1 })
            {
                var from = new Vector2(0.5f, 1 - along);
                var reach = 0.5f * (1 - along * 0.85f) * (0.75f + 0.25f * random.NextSingle());
                Stroke(image, from, from + new Vector2(side * reach, -reach * 0.55f), 0.036f, 0.014f, 0.45f + 0.5f * random.NextSingle());
            }
        }
        Stroke(image, new(0.5f, 1), new(0.5f, 0.02f), 0.03f, 0.015f, 0.4f);
    });

    private static ImageTexture DrawFrond() => Draw((image, random) =>
    {
        for (var i = 0; i < 34; i++)
        {
            var along = 0.08f + i / 34f * 0.9f;
            var reach = 0.48f * Mathf.Sqrt(Mathf.Sin(Mathf.Clamp(along * 0.93f + 0.07f, 0, 1) * Mathf.Pi));
            foreach (var side in new[] { -1, 1 })
            {
                var from = new Vector2(0.5f, 1 - along);
                Stroke(image, from, from + new Vector2(side * reach, -0.1f - 0.04f * random.NextSingle()), 0.017f, 0.006f, 0.5f + 0.5f * random.NextSingle());
            }
        }
        Stroke(image, new(0.5f, 1), new(0.5f, 0.03f), 0.022f, 0.01f, 0.95f);
    });

    private static ImageTexture Draw(Action<Image, Random> strokes)
    {
        var image = Image.CreateEmpty(PictureSize, PictureSize, false, Image.Format.Rgba8);
        image.Fill(new Color(0.5f, 0.5f, 0.5f, 0));
        strokes(image, new Random(3));
        image.GenerateMipmaps();
        // Thin leaves would vanish in the smaller pictures.
        return ImageTexture.CreateFromImage(image);
    }

    private static void Stroke(Image image, Vector2 from, Vector2 to, float thick, float thin, float light)
    {
        var steps = (int)(from.DistanceTo(to) * PictureSize * 1.5f) + 1;
        for (var i = 0; i <= steps; i++)
        {
            var share = (float)i / steps;
            var (middle, radius) = (from.Lerp(to, share) * PictureSize, Mathf.Lerp(thick, thin, share) * PictureSize / 2 + 0.35f);
            for (var y = Math.Max(0, (int)(middle.Y - radius)); y <= Math.Min(PictureSize - 1, (int)(middle.Y + radius)); y++)
                for (var x = Math.Max(0, (int)(middle.X - radius)); x <= Math.Min(PictureSize - 1, (int)(middle.X + radius)); x++)
                    if (new Vector2(x + 0.5f, y + 0.5f).DistanceTo(middle) <= radius) image.SetPixel(x, y, new Color(light, light, light));
        }
    }

    /// <summary>Collects bent cards with a picture on them.</summary>
    private sealed class Cards
    {
        private readonly List<Vector3> _places = [], _normals = [];
        private readonly List<Vector2> _pictures = [];
        private readonly List<Color> _colors = [];
        private readonly List<int> _corners = [];

        public void Strip(Vector3[] line, float wide, Vector3 normal, Color color)
        {
            var aside = (line[^1] - line[0]).Cross(Vector3.Up);
            aside = (aside.LengthSquared() < 0.001f ? Vector3.Right : aside.Normalized()) * wide / 2;
            for (var i = 0; i < line.Length; i++)
            {
                var share = i / (line.Length - 1f);
                foreach (var side in new[] { -1, 1 })
                {
                    _places.Add(line[i] + aside * side);
                    _normals.Add((normal + aside * side * 0.3f).Normalized());
                    _pictures.Add(new Vector2(0.5f + side * 0.5f, 1 - share));
                    _colors.Add(color.Darkened(0.3f * (1 - share)));
                }
                if (i == 0) continue;
                var last = _places.Count - 1;
                _corners.AddRange([last - 3, last - 2, last, last - 3, last, last - 1]);
            }
        }

        public ArrayMesh AddTo(ArrayMesh trunk, Material material)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _places.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _pictures.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _corners.ToArray();
            trunk.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            trunk.SurfaceSetMaterial(trunk.GetSurfaceCount() - 1, material);
            return trunk;
        }
    }
}
