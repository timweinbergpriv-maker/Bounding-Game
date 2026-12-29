using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>Walls of filled sacks, laid in bond, one metre high and two sacks thick.</summary>
public static class Sandbags
{
    private const int Layers = 5;
    private const float Height = 1f / Layers;
    private const float Length = 0.53f;
    private const float Width = 0.31f;

    private static readonly Color Cloth = new("a3957a");

    /// <summary>
    /// The sacks of one metre of wall along X around the origin, from the bottom to the top. Where
    /// the wall ends, a sack laid across closes it.
    /// </summary>
    public static IEnumerable<Transform3D> Lay(bool goesOnLeft, bool goesOnRight, Random random)
    {
        for (var layer = 0; layer < Layers; layer++)
        {
            var height = (layer + 0.5f) * Height;
            // A little narrower towards the top.
            var row = 0.155f - layer * 0.008f;
            var isShifted = layer % 2 == 1;
            foreach (var side in new[] { -row, row })
            {
                yield return Sack(isShifted ? 0 : -0.25f, side, 0);
                if (!isShifted || goesOnRight) yield return Sack(isShifted ? 0.5f : 0.25f, side, 0);
            }
            if (!isShifted) continue;
            if (!goesOnLeft) yield return Sack(-0.38f, 0, Mathf.Pi / 2);
            if (!goesOnRight) yield return Sack(0.38f, 0, Mathf.Pi / 2);

            Transform3D Sack(float x, float z, float turn) => Loose(x, height, z, turn, random);
        }

        static Transform3D Loose(float x, float y, float z, float turn, Random random)
        {
            float Some(float most) => (random.NextSingle() - 0.5f) * 2 * most;
            var basis = Basis.FromEuler(new Vector3(Some(0.05f), turn + Some(0.09f), Some(0.05f))) * Basis.FromScale(new Vector3(1 + Some(0.05f), 1 + Some(0.06f), 1 + Some(0.06f)));
            return new Transform3D(basis, new Vector3(x + Some(0.018f), y + Some(0.01f), z + Some(0.02f)));
        }
    }

    public static Color ColorOf(Random random) => Cloth.Darkened(random.NextSingle() * 0.16f);

    /// <summary>A sack to carry in the hands.</summary>
    public static ArrayMesh Full { get; } = Sack(Cloth);

    /// <summary>One full sack, sagging between a box and a cushion.</summary>
    public static ArrayMesh Sack(Color? cloth = null)
    {
        const int around = 12;
        const int up = 6;
        var sketch = new MeshSketch { Paint = cloth ?? Colors.White };
        // The sacks press on each other, so each is a little higher than its layer.
        var size = new Vector3(Length, Height * 1.16f, Width) / 2;
        for (var i = 0; i <= up; i++)
        {
            var rise = Mathf.Pi * i / up - Mathf.Pi / 2;
            for (var j = 0; j < around; j++)
            {
                var turn = Mathf.Tau * j / around;
                float c = Mathf.Cos(rise), s = Mathf.Sin(rise);
                var place = new Vector3(Round(c, 0.6f) * Round(Mathf.Cos(turn), 0.45f), Round(s, 0.75f), Round(c, 0.6f) * Round(Mathf.Sin(turn), 0.6f));
                var normal = new Vector3(Round(c, 1.4f) * Round(Mathf.Cos(turn), 1.55f), Round(s, 1.25f), Round(c, 1.4f) * Round(Mathf.Sin(turn), 1.4f)) / size;
                sketch.Vertex(place * size, normal);
            }
        }
        for (var i = 0; i < up; i++)
        {
            for (var j = 0; j < around; j++)
            {
                int low = i * around + j, next = i * around + (j + 1) % around;
                sketch.Triangle(low, next, low + around);
                sketch.Triangle(next, next + around, low + around);
            }
        }
        return sketch.Build(WorldMaterials.Surface(0.45f, 0.35f, openToSky: 0.5f));

        static float Round(float value, float power) => Mathf.Sign(value) * Mathf.Pow(Mathf.Abs(value), power);
    }
}
