using System.Numerics;

namespace Bounding.Sim;

/// <summary>Directions in the words of a radio message. North is where the second coordinate gets smaller.</summary>
public static class Compass
{
    private static readonly string[] Names = ["Ost", "Südost", "Süd", "Südwest", "West", "Nordwest", "Nord", "Nordost"];

    public static string NameOf(Vector2 direction)
    {
        var eighth = (int)MathF.Round(Formations.Facing(direction) / (MathF.Tau / 8));
        return Names[(eighth + 8) % 8];
    }
}
