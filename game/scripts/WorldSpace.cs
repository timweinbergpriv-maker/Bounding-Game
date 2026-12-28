using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Translates between the flat simulation (X, Y) and the 3D world (X, height, Z).</summary>
public static class WorldSpace
{
    /// <summary>On the ground as it lies. Whoever stands in a hole is drawn that much lower by his view.</summary>
    public static Vector3 ToWorld(this GameMap map, SimVector p) => new(p.X, map.SurfaceAt(p), p.Y);
    public static SimVector ToSim(this Vector3 p) => new(p.X, p.Z);

    /// <summary>Soldiers are modelled looking along -Z, the simulation measures from +X.</summary>
    public static float ToYaw(float facing) => -facing - Mathf.Pi / 2;

    public static StandardMaterial3D Paint(Color color, float roughness = 0.95f) =>
        new() { AlbedoColor = color, Roughness = roughness };

    /// <summary>The size of a letter's pixel for text at its full size.</summary>
    public const float SignPixel = 0.00075f;

    /// <summary>Text that floats in the world and keeps its size on the screen.</summary>
    public static Label3D Sign(int fontSize) => new()
    {
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        FixedSize = true,
        NoDepthTest = true,
        PixelSize = SignPixel,
        Font = MenuStyle.Bold,
        FontSize = fontSize,
        OutlineSize = 8,
        OutlineModulate = new Color("0f120d", 0.7f),
    };

    /// <summary>The tone mapping of the battlefield dims plain colours; signs shall keep theirs.</summary>
    public static Color Bright(Color color) => new(color.R * 3, color.G * 3, color.B * 3, color.A);

    /// <summary>A marker with a dark edge, to be seen on bright and on dark ground.</summary>
    public static StandardMaterial3D OutlinedMarker(Color color) => new()
    {
        AlbedoColor = Bright(color),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        NextPass = new StandardMaterial3D
        {
            AlbedoColor = new Color("1b1e18"),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Front,
            Grow = true,
            GrowAmount = 0.045f,
        },
    };

    public static StandardMaterial3D Marker(Color color) => new()
    {
        AlbedoColor = color,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
    };
}
