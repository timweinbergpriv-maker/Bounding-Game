using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>The leaves of trees and bushes: cards with a drawn twig on them, set at the ends of the branches.</summary>
public static class Foliage
{
    private const int PictureSize = 128;

    private static ImageTexture? _twig;

    /// <summary>Gives the plant leaves at these ends of its branches. Each end has so many cards of the given size.</summary>
    public static ArrayMesh AddTo(ArrayMesh plant, IReadOnlyList<Vector3> ends, float size, int cards, Vector3 middle, int seed)
    {
        var random = new Random(seed);
        List<Vector3> places = [], normals = [];
        List<Vector2> pictures = [];
        List<Color> colors = [];
        List<int> corners = [];
        foreach (var end in ends)
        {
            for (var card = 0; card < cards; card++)
            {
                var turn = random.NextSingle() * Mathf.Tau;
                var along = new Vector3(Mathf.Cos(turn), 0.5f - random.NextSingle() * 0.8f, Mathf.Sin(turn)).Normalized();
                var aside = along.Cross(new Vector3(random.NextSingle() - 0.5f, 1, random.NextSingle() - 0.5f)).Normalized();
                var half = size * (0.75f + 0.5f * random.NextSingle()) / 2;
                var centre = end + along * half * 0.3f;
                // Lit like the round crown and not like a card, darker towards its inside.
                var outwards = (centre - middle).Normalized();
                var depth = Mathf.Clamp((centre - middle).Length() / 3, 0.35f, 1);
                var color = new Color("6c7f38").Lerp(new Color("8f9848"), random.NextSingle()).Darkened(0.25f * (1 - depth) + 0.12f * random.NextSingle());
                var first = places.Count;
                foreach (var (u, v) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    places.Add(centre + (aside * u + along * v) * half);
                    normals.Add((outwards + Vector3.Up * 0.4f).Normalized());
                    pictures.Add(new Vector2(u * 0.5f + 0.5f, 0.5f - v * 0.5f));
                    colors.Add(color);
                }
                corners.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            }
        }
        if (corners.Count == 0) return plant;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = places.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = pictures.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = corners.ToArray();
        plant.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        plant.SurfaceSetMaterial(plant.GetSurfaceCount() - 1, WorldMaterials.Leaves(_twig ??= DrawTwig()));
        return plant;
    }

    /// <summary>Pointed leaves on both sides of a few stalks. Red holds how light each is.</summary>
    private static ImageTexture DrawTwig()
    {
        var random = new Random(3);
        var image = Image.CreateEmpty(PictureSize, PictureSize, false, Image.Format.Rgba8);
        image.Fill(new Color(0.5f, 0.5f, 0.5f, 0));
        for (var i = 0; i < 46; i++)
        {
            // Denser in the middle, so that the card has no visible edge.
            var turn = random.NextSingle() * Mathf.Tau;
            var centre = new Vector2(0.5f, 0.5f) + new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * 0.38f * Mathf.Sqrt(random.NextSingle());
            var way = Vector2.FromAngle(turn + (random.NextSingle() - 0.5f) * 1.6f);
            var (length, width) = (0.085f + 0.04f * random.NextSingle(), 0.036f + 0.014f * random.NextSingle());
            var light = 0.35f + 0.65f * random.NextSingle();
            var reach = (int)(length * PictureSize) + 1;
            var (px, py) = ((int)(centre.X * PictureSize), (int)(centre.Y * PictureSize));
            for (var y = Math.Max(0, py - reach); y < Math.Min(PictureSize, py + reach); y++)
            {
                for (var x = Math.Max(0, px - reach); x < Math.Min(PictureSize, px + reach); x++)
                {
                    var from = new Vector2((x + 0.5f) / PictureSize, (y + 0.5f) / PictureSize) - centre;
                    float along = from.Dot(way) / length, across = from.Cross(way) / width;
                    if (Mathf.Abs(along) >= 1 || Mathf.Abs(across) >= 1 - along * along) continue;
                    var rib = Mathf.Abs(across) < 0.14f ? 1.25f : 1;
                    var value = Mathf.Min(1, light * rib);
                    image.SetPixel(x, y, new Color(value, value, value));
                }
            }
        }
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}

/// <summary>Remembers where men are that the player sees, so that the crowns of the trees open above them.</summary>
public sealed class Clearings
{
    private const int CellMetres = 2;
    private const float Reach = 3.6f;

    private readonly int _width, _depth;
    private readonly byte[] _picture;
    private readonly float[] _open;
    private readonly List<int> _notClosed = [];
    /// <summary>The number of the update in which somebody last stood below a cell.</summary>
    private readonly int[] _wanted;
    private int _update;
    private readonly ImageTexture _texture;

    public Clearings(int mapWidth, int mapDepth)
    {
        (_width, _depth) = ((mapWidth + CellMetres - 1) / CellMetres, (mapDepth + CellMetres - 1) / CellMetres);
        _picture = new byte[_width * _depth];
        _open = new float[_width * _depth];
        _wanted = new int[_width * _depth];
        _texture = ImageTexture.CreateFromImage(Picture());
        WorldMaterials.OpenAbove(_texture);
    }

    /// <summary>Opens and closes the crowns step by step for the men at these places.</summary>
    public void Update(IEnumerable<Vector3> men, float seconds)
    {
        _update++;
        foreach (var man in men)
        {
            int x = (int)(man.X / CellMetres), z = (int)(man.Z / CellMetres);
            for (var dz = -2; dz <= 2; dz++)
                for (var dx = -2; dx <= 2; dx++)
                {
                    if (x + dx < 0 || z + dz < 0 || x + dx >= _width || z + dz >= _depth) continue;
                    var middle = new Vector2((x + dx + 0.5f) * CellMetres, (z + dz + 0.5f) * CellMetres);
                    if (middle.DistanceTo(new Vector2(man.X, man.Z)) >= Reach) continue;
                    var cell = (z + dz) * _width + x + dx;
                    _wanted[cell] = _update;
                    if (_open[cell] > 0) continue;
                    _open[cell] = float.Epsilon;
                    _notClosed.Add(cell);
                }
        }
        var isChanged = false;
        for (var i = _notClosed.Count - 1; i >= 0; i--)
        {
            var cell = _notClosed[i];
            var next = Mathf.MoveToward(_open[cell], _wanted[cell] == _update ? 1 : 0, seconds * 2);
            _open[cell] = next;
            if (next <= 0)
            {
                _notClosed[i] = _notClosed[^1];
                _notClosed.RemoveAt(_notClosed.Count - 1);
            }
            var value = (byte)(next * 255);
            isChanged |= _picture[cell] != value;
            _picture[cell] = value;
        }
        if (isChanged) _texture.Update(Picture());
    }

    private Image Picture() => Image.CreateFromData(_width, _depth, false, Image.Format.R8, _picture);
}
