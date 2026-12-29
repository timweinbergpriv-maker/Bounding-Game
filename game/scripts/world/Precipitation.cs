using Godot;

namespace Bounding.Game;

/// <summary>Rain or snow falling between the camera and the land. One draw call, whatever the size of the map.</summary>
public partial class Precipitation(bool isSnow) : Node3D
{
    private const int Drops = 5000;

    private readonly ShaderMaterial _material = WorldMaterials.Precipitation();

    public override void _Ready()
    {
        _material.SetShaderParameter("fall", isSnow ? new Vector3(0.7f, -1.3f, 0.35f) : new Vector3(1.6f, -11, 0.7f));
        _material.SetShaderParameter("drift", isSnow ? 0.5f : 0);
        _material.SetShaderParameter("color", isSnow ? new Color("f2f5f8") : new Color("c3ccd3"));
        _material.SetShaderParameter("strength", isSnow ? 0.85f : 0.34f);
        var drops = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new QuadMesh { Size = Vector2.One, Material = _material },
            InstanceCount = Drops,
        };
        for (var i = 0; i < Drops; i++) drops.SetInstanceTransform(i, Transform3D.Identity);
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = drops,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-2000, -500, -2000), new Vector3(5000, 2000, 5000)),
        });
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        // From high up single drops would be too small to see, so the box and the drops grow with the height.
        var box = Mathf.Clamp(camera.GlobalPosition.Y * 1.1f, 24, 160);
        var scale = box / 40;
        _material.SetShaderParameter("box", box);
        _material.SetShaderParameter("middle", camera.GlobalPosition - camera.GlobalBasis.Z * box * 0.5f);
        _material.SetShaderParameter("size", isSnow ? Vector2.One * 0.075f * scale : new Vector2(0.022f, 0.9f) * scale);
    }
}
