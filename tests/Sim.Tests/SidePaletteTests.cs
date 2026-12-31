using Bounding.Game;
using Godot;

namespace Bounding.Sim.Tests;

/// <summary>Friend and foe have to be told apart at a glance, also by somebody who sees colours differently.</summary>
public class SidePaletteTests
{
    private const int Green = 2;

    /// <summary>Two colours with this distance in Oklab are clearly different, also as small signs.</summary>
    private const float Clear = 0.12f;

    private const float Readable = 4.5f;

    public static TheoryData<int, int> Pairs()
    {
        var pairs = new TheoryData<int, int>();
        for (var own = 0; own < SidePalette.Own.Length; own++)
            for (var enemy = 0; enemy < SidePalette.Enemy.Length; enemy++) pairs.Add(own, enemy);
        return pairs;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void TheSidesLookDifferent(int own, int enemy)
    {
        var (mine, theirs) = (SidePalette.Own[own], SidePalette.Enemy[enemy]);
        Assert.True(Distance(Linear(mine.Light), Linear(theirs.Light)) > Clear);
        Assert.True(Distance(Linear(mine.Ink), Linear(theirs.Ink)) > Clear);
    }

    /// <summary>The settings say of green that it does not suit everybody. All others have to.</summary>
    [Theory]
    [MemberData(nameof(Pairs))]
    public void TheyDoSoWithEveryKindOfColourVision(int own, int enemy)
    {
        if (own == Green) return;
        var (mine, theirs) = (Linear(SidePalette.Own[own].Light), Linear(SidePalette.Enemy[enemy].Light));
        foreach (var (name, sight) in Sights)
        {
            var distance = Distance(Through(sight, mine), Through(sight, theirs));
            Assert.True(distance > Clear, $"{name}: {distance:0.000}");
        }
    }

    [Fact]
    public void InkIsReadableOnPaperAndLightOnDark()
    {
        var (paper, night) = (Linear(new Color("eee9de")), Linear(new Color("0e1112")));
        foreach (var tone in SidePalette.Own.Concat(SidePalette.Enemy))
        {
            Assert.True(Contrast(Linear(tone.Ink), paper) > Readable);
            Assert.True(Contrast(Linear(tone.Light), night) > Readable);
        }
    }

    /// <summary>What is left of a colour without one kind of cone, for linear light (Machado, Oliveira and Fernandes 2009, full strength).</summary>
    private static readonly (string Name, float[] Matrix)[] Sights =
    [
        ("Without red cones", [0.152286f, 1.052583f, -0.204868f, 0.114503f, 0.786281f, 0.099216f, -0.003882f, -0.048116f, 1.051998f]),
        ("Without green cones", [0.367322f, 0.860646f, -0.227968f, 0.280085f, 0.672501f, 0.047413f, -0.011820f, 0.042940f, 0.968881f]),
        ("Without blue cones", [1.255528f, -0.076749f, -0.178779f, -0.078411f, 0.930809f, 0.147602f, 0.004733f, 0.691367f, 0.303900f]),
    ];

    private static float[] Linear(Color color) => [.. new[] { color.R, color.G, color.B }.Select(part => part <= 0.04045f ? part / 12.92f : MathF.Pow((part + 0.055f) / 1.055f, 2.4f))];

    private static float[] Through(float[] sight, float[] light) =>
        [.. Enumerable.Range(0, 3).Select(row => Math.Clamp(sight[row * 3] * light[0] + sight[row * 3 + 1] * light[1] + sight[row * 3 + 2] * light[2], 0, 1))];

    private static float Contrast(float[] a, float[] b)
    {
        float first = Brightness(a) + 0.05f, second = Brightness(b) + 0.05f;
        return MathF.Max(first, second) / MathF.Min(first, second);

        static float Brightness(float[] light) => 0.2126f * light[0] + 0.7152f * light[1] + 0.0722f * light[2];
    }

    private static float Distance(float[] a, float[] b)
    {
        var (first, second) = (Oklab(a), Oklab(b));
        return MathF.Sqrt(first.Zip(second, (x, y) => (x - y) * (x - y)).Sum());
    }

    private static float[] Oklab(float[] light)
    {
        var l = MathF.Cbrt(0.4122214708f * light[0] + 0.5363325363f * light[1] + 0.0514459929f * light[2]);
        var m = MathF.Cbrt(0.2119034982f * light[0] + 0.6806995451f * light[1] + 0.1073969566f * light[2]);
        var s = MathF.Cbrt(0.0883024619f * light[0] + 0.2817188376f * light[1] + 0.6299787005f * light[2]);
        return
        [
            0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
            1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
            0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s,
        ];
    }
}
