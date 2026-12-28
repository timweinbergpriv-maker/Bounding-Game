using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Translates between the flat simulation (X, Y) and the 3D world (X, height, Z).</summary>
public static class WorldSpace
{
    public static Vector3 ToWorld(this GameMap map, SimVector p) => new(p.X, map.HeightAt(p), p.Y);
    public static SimVector ToSim(this Vector3 p) => new(p.X, p.Z);

    /// <summary>Soldiers are modelled looking along -Z, the simulation measures from +X.</summary>
    public static float ToYaw(float facing) => -facing - Mathf.Pi / 2;

    public static StandardMaterial3D Paint(Color color, float roughness = 0.95f) =>
        new() { AlbedoColor = color, Roughness = roughness };

    /// <summary>Text that floats in the world and keeps its size on the screen.</summary>
    public static Label3D Sign(int fontSize) => new()
    {
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        FixedSize = true,
        NoDepthTest = true,
        PixelSize = 0.00075f,
        FontSize = fontSize,
        OutlineSize = 8,
        OutlineModulate = new Color("f1ede3", 0.85f),
    };

    public static StandardMaterial3D Marker(Color color) => new()
    {
        AlbedoColor = color,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
    };
}
