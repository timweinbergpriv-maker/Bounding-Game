using System.Collections.Generic;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>A small arrow on the ground for every man, where he is to stand and look.</summary>
public partial class PlaceMarks(GameMap map) : MultiMeshInstance3D
{
    public override void _Ready()
    {
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new PrismMesh { Size = new Vector3(1f, 1.4f, 0.08f), Material = WorldSpace.Marker(new Color("ffffff", 0.9f)) },
            InstanceCount = 256,
            VisibleInstanceCount = 0,
        };
        CastShadow = ShadowCastingSetting.Off;
        CustomAabb = new Aabb(Vector3.Zero, new Vector3(map.Width, 20, map.Depth));
    }

    public void Show(IEnumerable<(SimVector Place, float Facing)> places)
    {
        var count = 0;
        foreach (var (place, facing) in places)
        {
            if (count == Multimesh.InstanceCount) break;
            var basis = new Basis(Vector3.Up, WorldSpace.ToYaw(facing)) * new Basis(Vector3.Right, -Mathf.Pi / 2);
            Multimesh.SetInstanceTransform(count++, new Transform3D(basis, map.ToWorld(place) + Vector3.Up * 0.12f));
        }
        Multimesh.VisibleInstanceCount = count;
    }
}
