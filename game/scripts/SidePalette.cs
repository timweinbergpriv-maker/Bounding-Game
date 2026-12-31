using Godot;

namespace Bounding.Game;

/// <summary>A colour that a side can have, in the kinds that the game needs.</summary>
/// <param name="Light">For signs and for text on a dark ground.</param>
/// <param name="Ink">For the paper of the map.</param>
/// <param name="Cloth">For flags and rings in the landscape. Only for the enemy: those of the own side are white.</param>
public sealed record SideTone(Color Light, Color Ink, Color Cloth = default);

/// <summary>
/// The colours to choose from. The two sides have different ones, so that they can never look alike.
/// Red is also the colour of warnings, which stay red whatever colour the enemy has.
/// </summary>
public static class SidePalette
{
    /// <summary>In the order of the setting: blue, violet, green.</summary>
    public static readonly SideTone[] Own =
    [
        new(Color.Color8(128, 224, 255), new("0b4a7a")),
        new(new("bda6ff"), new("4d2f86")),
        new(new("7fe3a0"), new("1d5c34")),
    ];

    /// <summary>In the order of the setting: red, orange, yellow.</summary>
    public static readonly SideTone[] Enemy =
    [
        new(Color.Color8(255, 128, 128), new("a5342c"), new("b5483c")),
        new(new("ff9a3d"), new("a34a00"), new("cc6a1a")),
        new(new("f2dc4e"), new("7a6200"), new("cbb02c")),
    ];
}
