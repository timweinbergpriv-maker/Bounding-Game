using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A see-through box where a building is to stand: light when it may, red when it may not.</summary>
public partial class FootprintGhost : MeshInstance3D
{
    private static readonly Color Allowed = new(1, 1, 1, 0.38f);
    private static readonly Color Refused = new(0.9f, 0.3f, 0.22f, 0.45f);

    private readonly BoxMesh _box = new();
    private readonly StandardMaterial3D _paint = WorldSpace.Marker(Allowed);

    public FootprintGhost()
    {
        Mesh = _box;
        MaterialOverride = _paint;
        CastShadow = ShadowCastingSetting.Off;
    }

    public void Show(GameMap map, int x, int z, int width, int depth, float height, bool isAllowed)
    {
        _box.Size = new Vector3(width, height, depth);
        _paint.AlbedoColor = isAllowed ? Allowed : Refused;
        Position = StructureView.GroundOf(map, x, z, width, depth) + Vector3.Up * (height / 2 + 0.05f);
    }
}
