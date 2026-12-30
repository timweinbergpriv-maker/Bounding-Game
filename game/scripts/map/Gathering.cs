using System;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// The place where most of a number of men are together. When they are split the mere average would
/// lie between them, where nobody is; this stays with the larger part and leaves out stragglers.
/// </summary>
public sealed class Gathering
{
    /// <summary>Men so far apart still count well as being together.</summary>
    private const float NearMetres = 7;

    /// <summary>Another place must be that much better before the sign goes there, or it would jump back and forth.</summary>
    private const float ClearlyBetter = 1.25f;

    private const int Steps = 12;

    /// <summary>How fast the place shown follows, for each second.</summary>
    private const float Follow = 6;

    private SimVector? _middle;

    /// <summary>Where it is shown. It glides when the men gather somewhere else.</summary>
    public SimVector Place { get; private set; }

    /// <summary>This happens for every squad in every picture, so it takes no memory.</summary>
    public void Update(ReadOnlySpan<SimVector> men, float seconds)
    {
        if (men.Length == 0) return;
        var (best, most) = (SimVector.Zero, -1f);
        foreach (var man in men)
        {
            var place = Climb(man, men);
            var density = Density(place, men);
            if (density > most) (best, most) = (place, density);
        }
        // The place from before moves along with the men around it.
        if (_middle is { } before && Climb(before, men) is var present && Density(present, men) * ClearlyBetter >= Density(best, men)) best = present;
        Place = _middle is null ? best : SimVector.Lerp(Place, best, 1 - Mathf.Exp(-Follow * seconds));
        _middle = best;
    }

    private static float Weight(SimVector place, SimVector man) =>
        MathF.Exp(-SimVector.DistanceSquared(place, man) / (2 * NearMetres * NearMetres));

    private static float Density(SimVector place, ReadOnlySpan<SimVector> men)
    {
        var sum = 0f;
        foreach (var man in men) sum += Weight(place, man);
        return sum;
    }

    /// <summary>Goes from a place to where the men around it are closest together.</summary>
    private static SimVector Climb(SimVector place, ReadOnlySpan<SimVector> men)
    {
        for (var step = 0; step < Steps; step++)
        {
            var (sum, total) = (SimVector.Zero, 0f);
            foreach (var man in men)
            {
                var weight = Weight(place, man);
                sum += man * weight;
                total += weight;
            }
            if (total < 1e-6f) return place;
            var next = sum / total;
            if (SimVector.DistanceSquared(next, place) < 0.0004f) return next;
            place = next;
        }
        return place;
    }
}
