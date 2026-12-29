using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>How much of a plant is drawn, from close up to the horizon.</summary>
public enum Fineness
{
    Fine,
    Coarse,

    /// <summary>Only the boughs, a little thicker to make up for the missing twigs.</summary>
    Sparse,
    Outline,
}

/// <summary>Trees and bushes, bare or with leaves, and grass, grown from a seed. The coarse shapes are for afar.</summary>
public static class Nature
{
    private static readonly Color Bark = new("6b5d4e");
    private static readonly Color Twig = new("7b6a57");
    private static readonly Color DryLeaf = new("74553a");

    public static ArrayMesh Tree(int seed, Fineness fineness = Fineness.Fine, bool hasLeaves = false)
    {
        var ends = new List<Vector3>();
        var ripe = fineness switch { Fineness.Fine => 1, Fineness.Coarse => 2, _ => 3 };
        var random = new Random(seed);
        var sketch = new MeshSketch();
        Grow(Vector3.Down * 0.2f, new Vector3(Spread(random) * 0.1f, 1, Spread(random) * 0.1f).Normalized(), 2.6f + random.NextSingle() * 0.7f, 0.2f, 5);
        var tree = sketch.Build(WorldMaterials.Branches());
        if (!hasLeaves) return tree;
        var (size, cards) = fineness switch { Fineness.Fine => (0.95f, 2), Fineness.Coarse => (1.7f, 3), Fineness.Sparse => (2.6f, 4), _ => (3, 2) };
        return Foliage.AddTo(tree, ends, size, cards, new Vector3(0, 4.6f, 0), seed);

        void Grow(Vector3 foot, Vector3 direction, float length, float radius, int levels)
        {
            var steps = levels > 3 ? 5 : levels > 0 ? 3 : 2;
            var points = new List<Vector3> { foot };
            var radii = new List<float> { levels == 5 ? radius * 1.5f : radius };
            var way = direction;
            for (var i = 1; i <= steps; i++)
            {
                // Branches wind a little and turn back up to the light.
                way = (way + new Vector3(Spread(random), Spread(random) * 0.5f + 0.12f, Spread(random)) * (levels == 5 ? 0.13f : 0.32f)).Normalized();
                points.Add(points[^1] + way * length / steps);
                radii.Add(Mathf.Lerp(radius, radius * 0.55f, (float)i / steps));
            }
            sketch.Paint = Bark.Lerp(Twig, 1 - levels / 5f).Darkened(random.NextSingle() * 0.1f);
            // Whatever is left out still takes its random numbers, so the boughs are the same from near and far.
            var (least, thicker) = fineness switch { Fineness.Coarse => (1, 1f), Fineness.Sparse => (2, 1.35f), _ => (3, 1.8f) };
            // From afar the leaves hide one order of boughs more.
            if (hasLeaves && least is 1 or 2) least++;
            // Among leaves nobody sees the last twigs, and they are more than half of the tree.
            if (hasLeaves && levels == 0) return;
            if (fineness == Fineness.Fine) sketch.Tube(points, radii, levels switch { 5 => 9, 4 => 7, 3 => 5, _ => 3 });
            else if (levels >= least) sketch.Tube([points[0], points[^1]], [radii[0] * thicker, radii[^1] * thicker], fineness == Fineness.Coarse && levels > 3 ? 5 : 3);
            if (levels == ripe) ends.Add(points[^1]);
            if (levels == 0) return;

            var turn = random.NextSingle() * Mathf.Tau;
            var children = levels switch { 5 => 4, 4 => 4, 3 => 4, _ => 3 };
            for (var i = 0; i < children; i++)
            {
                var isLeader = i == 0;
                var at = isLeader ? steps : random.Next(levels == 5 ? 3 : 1, steps + 1);
                turn += 2.4f;
                var aside = way.Cross(Mathf.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized().Rotated(way, turn);
                var bend = isLeader ? 0.25f : 0.65f + random.NextSingle() * 0.5f;
                Grow(points[at], (way + aside * bend).Normalized(), length * (0.62f + random.NextSingle() * 0.18f), radii[at] * (isLeader ? 0.95f : 0.7f), levels - 1);
            }
        }
    }

    public static ArrayMesh Bush(int seed, Fineness fineness = Fineness.Fine, bool hasLeaves = false)
    {
        var ends = new List<Vector3>();
        var random = new Random(seed);
        var sketch = new MeshSketch();
        var (stems, forks, thicker) = fineness switch { Fineness.Sparse => (16, 1, 1.9f), Fineness.Outline => (13, 0, 3.2f), _ => (34, 2, 1f) };
        for (var i = 0; i < stems; i++)
        {
            var foot = new Vector3(Spread(random) * 0.35f, 0, Spread(random) * 0.3f);
            Grow(foot, new Vector3(Spread(random) * 0.8f, 0.9f, Spread(random) * 0.7f).Normalized(), 0.85f + random.NextSingle() * 0.4f, 0.017f * thicker, forks);
        }
        var bush = sketch.Build(WorldMaterials.Surface(0.3f, 0.5f, openToSky: 0.75f));
        if (!hasLeaves) return bush;
        var (size, cards) = fineness switch { Fineness.Fine => (0.42f, 1), Fineness.Coarse => (0.5f, 1), Fineness.Sparse => (0.8f, 2), _ => (0.95f, 2) };
        return Foliage.AddTo(bush, ends, size, cards, new Vector3(0, 0.3f, 0), seed);

        void Grow(Vector3 foot, Vector3 direction, float length, float radius, int levels)
        {
            var bend = (direction + new Vector3(Spread(random), Spread(random) * 0.4f, Spread(random)) * 0.5f).Normalized();
            var middle = foot + direction * length / 2;
            var tip = middle + bend * length / 2;
            sketch.Paint = Twig.Darkened(random.NextSingle() * 0.35f);
            if (fineness == Fineness.Fine) sketch.Tube([foot, middle, tip], [radius, radius * 0.75f, radius * 0.3f], 3);
            else if (levels > 0 || fineness != Fineness.Coarse || random.Next(3) == 0) sketch.Tube([foot, tip], [radius * 1.3f, radius * 0.8f], 3);
            if (levels == Math.Min(1, forks)) ends.Add(tip);
            if (levels == 0)
            {
                if (fineness == Fineness.Fine && random.NextSingle() < 0.35f) Leaf(tip);
                return;
            }
            for (var i = 0; i < 3; i++)
            {
                var side = new Vector3(Spread(random), Spread(random) * 0.6f + 0.2f, Spread(random)) * 1.1f;
                Grow(i == 0 ? tip : middle, (bend + side).Normalized(), length * 0.55f, radius * 0.6f, levels - 1);
            }
        }

        void Leaf(Vector3 at)
        {
            sketch.Paint = DryLeaf.Lerp(new Color("8c7048"), random.NextSingle()).Darkened(random.NextSingle() * 0.2f);
            var along = new Vector3(Spread(random), Spread(random), Spread(random)).Normalized() * 0.045f;
            var across = along.Cross(Vector3.Up).Normalized() * 0.016f;
            sketch.Quad(at, at + along / 2 + across, at + along, at + along / 2 - across);
            sketch.Quad(at, at + along / 2 - across, at + along, at + along / 2 + across);
        }
    }

    /// <summary>A tuft of bent blades, dark at the root and pale at the tip.</summary>
    public static ArrayMesh Tuft(int seed, int blades = 22, float height = 0.42f, float thickness = 0.008f, bool isStraw = false)
    {
        var random = new Random(seed);
        var sketch = new MeshSketch();
        var root = new Color(isStraw ? "8f7a44" : "4f5a2e");
        var tip = new Color(isStraw ? "cfb676" : "99994f");
        for (var i = 0; i < blades; i++)
        {
            var turn = random.NextSingle() * Mathf.Tau;
            var outwards = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            var across = new Vector3(-outwards.Z, 0, outwards.X);
            var length = height * (0.55f + random.NextSingle() * 0.6f);
            var lean = 0.15f + random.NextSingle() * 0.75f;
            var foot = outwards * random.NextSingle() * 0.09f;
            var shade = random.NextSingle() * 0.2f;
            const int cuts = 3;
            var previous = 0;
            for (var cut = 0; cut <= cuts; cut++)
            {
                var share = (float)cut / cuts;
                var point = foot + Vector3.Up * length * share * (1 - 0.25f * lean * share) + outwards * length * lean * share * share;
                sketch.Paint = root.Lerp(tip, share).Darkened(shade);
                var width = thickness * (1 - share * 0.85f);
                var left = sketch.Vertex(point - across * width, outwards);
                var right = sketch.Vertex(point + across * width, outwards);
                if (cut > 0)
                {
                    sketch.Triangle(previous, left, previous + 1);
                    sketch.Triangle(previous + 1, left, right);
                }
                previous = left;
            }
        }
        return sketch.Build(WorldMaterials.Grass());
    }

    private static float Spread(Random random) => random.NextSingle() * 2 - 1;
}
