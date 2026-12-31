using Godot;

namespace Bounding.Game;

/// <summary>
/// One choice for all that decides how good the picture is and how much work it makes. Whoever changes one of the parts has a
/// choice of his own, until the parts fit one of the levels again.
/// </summary>
public static class PictureQuality
{
    private const int Own = 3;

    /// <summary>From so many pixels on, twice as many as a common screen has, a graphics card needs some relief.</summary>
    private const int ManyPixels = 6_000_000;

    /// <summary>The parts and what each level chooses for them.</summary>
    private static (Setting Part, int[] Levels)[] Parts =>
    [
        (GameSettings.Resolution, [0, 1, 2]),
        (GameSettings.Smoothing, [0, 1, 2]),
        (GameSettings.Shadows, [0, 1, 2]),
        (GameSettings.CornerShade, [1, 0, 0]),
    ];

    /// <summary>The level that fits this computer, judged by the kind of its graphics card and by the screen. A guess, not a measurement.</summary>
    public static int Suggested { get; } = Suggest();

    private static int Suggest() => RenderingServer.GetVideoAdapterType() switch
    {
        RenderingDevice.DeviceType.IntegratedGpu or RenderingDevice.DeviceType.Cpu => 0,
        RenderingDevice.DeviceType.VirtualGpu => 1,
        _ => DisplayServer.ScreenGetSize() is var size && size.X * size.Y > ManyPixels ? 1 : 2,
    };

    /// <summary>What holds on this computer until the player chooses something else, and again after a reset.</summary>
    public static void SetStandards()
    {
        GameSettings.Quality.Standard = Suggested;
        foreach (var (part, levels) in Parts) part.Standard = levels[Suggested];
    }

    /// <summary>Hands the chosen level on to the parts.</summary>
    public static void Spread()
    {
        if (GameSettings.Quality.Choice == Own) return;
        foreach (var (part, levels) in Parts) part.Choice = levels[GameSettings.Quality.Choice];
    }

    /// <summary>Finds the level that the parts stand for.</summary>
    public static void Gather()
    {
        for (var level = 0; level < Own; level++)
        {
            if (!System.Array.TrueForAll(Parts, part => part.Part.Choice == part.Levels[level])) continue;
            GameSettings.Quality.Choice = level;
            return;
        }
        GameSettings.Quality.Choice = Own;
    }
}
