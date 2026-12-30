using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>Dry stone walls of single field stones, one metre high like in the simulation.</summary>
public sealed class StoneWalls(Func<Vector3, float> ground)
{
    private const float Height = 1;
    private const float Thickness = 0.46f;
    private const float Course = 0.145f;
    private const int Shapes = 4;

    private readonly Random _random = new(1);
    private readonly List<Transform3D>[] _stones = [[], [], [], []];
    private readonly List<Color>[] _tints = [[], [], [], []];

    public void Add(Vector3 from, Vector3 to)
    {
        var way = (to - from) with { Y = 0 };
        var length = way.Length();
        way /= length;
        var across = way.Cross(Vector3.Up);
        for (var level = 0; level * Course < Height; level++)
        {
            var isTop = (level + 1) * Course >= Height;
            for (var at = _random.NextSingle() * 0.1f; at < length;)
            {
                var stone = (isTop ? 0.24f : 0.16f) + _random.NextSingle() * 0.3f;
                for (var side = -1; side <= (isTop ? -1 : 1); side += 2)
                {
                    // Here and there the top has crumbled.
                    if (isTop && _random.NextSingle() < 0.12f) continue;
                    var place = from + way * (at + stone / 2) + across * (isTop ? 0 : side * (Thickness * 0.27f + Spread() * 0.035f));
                    var size = new Vector3(stone * 0.99f, Course * (isTop ? 0.9f + _random.NextSingle() * 0.7f : 0.93f + _random.NextSingle() * 0.3f), Thickness * (isTop ? 1.05f : 0.62f));
                    var turn = Basis.FromEuler(new Vector3(Spread() * 0.16f, Spread() * (isTop ? 0.3f : 0.12f), Spread() * 0.13f));
                    place.Y = ground(place) + (level + 0.5f) * Course - 0.05f + Spread() * 0.02f;
                    var tint = new Color("b5ae9d").Lerp(new Color("7d7566"), _random.NextSingle()).Darkened(level == 0 ? 0.15f : 0);
                    Put(new Transform3D(new Basis(way, Vector3.Up, across) * turn * Basis.FromScale(size), place), tint);
                }
                at += stone;
            }
        }
        // Fallen stones at the foot.
        for (var i = 0; i < length * 0.8f; i++)
        {
            var place = from + way * _random.NextSingle() * length + across * (_random.Next(2) * 2 - 1) * (0.4f + _random.NextSingle() * 0.4f);
            place.Y = ground(place) + 0.03f;
            var basis = new Basis(Vector3.Up, _random.NextSingle() * 6) * Basis.FromScale(Vector3.One * (0.1f + _random.NextSingle() * 0.14f));
            Put(new Transform3D(basis, place), new Color("a49c8a"));
        }
    }

    public void BuildInto(Node3D parent, Standing standing)
    {
        var material = WorldMaterials.Surface(0.4f, 0.8f, openToSky: 1);
        for (var i = 0; i < Shapes; i++)
            standing.Add(Scatter.InTiles(parent, _stones[i], _tints[i], standing.TileSize, new Detail(Stone(i, 8), 45), new Detail(Stone(i, 0), float.PositiveInfinity)));

        Mesh Stone(int shape, int corners)
        {
            var sketch = new MeshSketch();
            sketch.Rock(new Random(shape + 1), corners);
            return sketch.Build(material);
        }
    }

    private void Put(Transform3D place, Color tint)
    {
        var shape = _random.Next(Shapes);
        _stones[shape].Add(place);
        _tints[shape].Add(tint);
    }

    private float Spread() => _random.NextSingle() * 2 - 1;
}