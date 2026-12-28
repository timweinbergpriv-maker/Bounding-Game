using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>Dry stone walls and wooden fences along a line on the ground.</summary>
public static class Barriers
{
    private const float WallThickness = 0.46f;

    /// <summary>A wall of single field stones, one metre high like in the simulation.</summary>
    public static Node3D StoneWall(Vector3 from, Vector3 to, Func<Vector3, float> ground, int seed, float height = 1)
    {
        var random = new Random(seed);
        var kinds = new List<Transform3D>[4];
        var tints = new List<Color>[4];
        for (var i = 0; i < kinds.Length; i++) (kinds[i], tints[i]) = ([], []);
        var way = (to - from) with { Y = 0 };
        var length = way.Length();
        way /= length;
        var across = way.Cross(Vector3.Up);

        const float course = 0.145f;
        for (var level = 0; level * course < height; level++)
        {
            var isTop = (level + 1) * course >= height;
            for (var at = random.NextSingle() * 0.1f; at < length;)
            {
                var long_ = isTop ? 0.24f + random.NextSingle() * 0.3f : 0.16f + random.NextSingle() * 0.3f;
                for (var side = -1; side <= 1; side += 2)
                {
                    if (isTop && side > 0) break;
                    var place = from + way * (at + long_ / 2) + across * (isTop ? 0 : side * WallThickness * 0.27f);
                    // Here and there the top has crumbled.
                    if (isTop && random.NextSingle() < 0.12f) continue;
                    var size = new Vector3(long_ * 1.06f, course * (isTop ? 0.9f + random.NextSingle() * 0.7f : 1.05f + random.NextSingle() * 0.4f), isTop ? WallThickness * 1.05f : WallThickness * 0.62f);
                    var turn = Basis.FromEuler(new Vector3(Spread(random) * 0.16f, Spread(random) * (isTop ? 0.3f : 0.12f), Spread(random) * 0.13f));
                    var basis = new Basis(way, Vector3.Up, way.Cross(Vector3.Up)) * turn * Basis.FromScale(size);
                    place.Y = ground(place) + (level + 0.5f) * course - 0.05f + Spread(random) * 0.02f;
                    var kind = random.Next(kinds.Length);
                    kinds[kind].Add(new Transform3D(basis, place));
                    tints[kind].Add(new Color("b5ae9d").Lerp(new Color("877f6f"), random.NextSingle()).Darkened(level == 0 ? 0.15f : 0));
                }
                at += long_;
            }
        }
        // Fallen stones at the foot.
        for (var i = 0; i < length * 0.8f; i++)
        {
            var place = from + way * random.NextSingle() * length + across * (random.Next(2) * 2 - 1) * (0.4f + random.NextSingle() * 0.4f);
            place.Y = ground(place) + 0.03f;
            var kind = random.Next(kinds.Length);
            kinds[kind].Add(new Transform3D(Basis.FromEuler(new Vector3(0, random.NextSingle() * 6, 0)) * Basis.FromScale(Vector3.One * (0.1f + random.NextSingle() * 0.14f)), place));
            tints[kind].Add(new Color("a49c8a"));
        }

        var wall = new Node3D();
        var material = WorldMaterials.Surface(0.4f, 0.8f);
        for (var i = 0; i < kinds.Length; i++)
        {
            var stone = new MeshSketch();
            stone.Stone(new Random(i + 1), 3);
            wall.AddChild(Scatter.Many(stone.Build(material), kinds[i], tints[i]));
        }
        return wall;
    }

    public static MeshInstance3D Fence(Vector3 from, Vector3 to, Func<Vector3, float> ground, int seed)
    {
        var random = new Random(seed);
        var sketch = new MeshSketch();
        var way = (to - from) with { Y = 0 };
        var length = way.Length();
        way /= length;
        for (var at = 0f; at <= length + 0.01f; at += 2)
        {
            var foot = OnGround(at);
            sketch.Paint = Wood();
            sketch.Beam(foot + Vector3.Down * 0.2f, foot + new Vector3(Spread(random) * 0.06f, 1.2f, Spread(random) * 0.06f), 0.11f, 0.11f);
            if (at + 2 > length + 0.01f) break;
            for (var rail = 0; rail < 3; rail++)
            {
                if (random.NextSingle() < 0.12f) continue;
                var height = 0.32f + rail * 0.33f;
                var droop = random.NextSingle() < 0.14f ? -height + 0.08f : Spread(random) * 0.04f;
                sketch.Paint = Wood();
                sketch.Beam(foot + Vector3.Up * height, OnGround(at + 2) + Vector3.Up * (height + droop), 0.035f, 0.13f);
            }
        }
        return new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Surface(0.45f, 0.6f)) };

        Vector3 OnGround(float at)
        {
            var place = from + way * at;
            return place with { Y = ground(place) };
        }

        Color Wood() => new Color("83715c").Lerp(new Color("68594a"), random.NextSingle());
    }

    private static float Spread(Random random) => random.NextSingle() * 2 - 1;
}
