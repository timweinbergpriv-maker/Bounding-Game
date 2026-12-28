using System.Collections.Generic;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Dashed white lines that lie on the ground. They are given anew whenever they change.</summary>
public partial class DashedLines(GameMap map) : MultiMeshInstance3D
{
    private const float Spacing = 2.5f;

    public override void _Ready()
    {
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new BoxMesh { Size = new Vector3(0.22f, 0.04f, 1.2f), Material = WorldSpace.OutlinedMarker(Colors.White) },
            InstanceCount = 1024,
            VisibleInstanceCount = 0,
        };
        CastShadow = ShadowCastingSetting.Off;
        CustomAabb = new Aabb(new Vector3(-50, -50, -50), new Vector3(map.Width + 100, 200, map.Depth + 100));
    }

    public void Show(IEnumerable<IReadOnlyList<SimVector>> lines)
    {
        var count = 0;
        foreach (var line in lines)
        {
            var left = Spacing / 2;
            for (var i = 1; i < line.Count; i++)
            {
                Vector3 from = map.ToWorld(line[i - 1]), to = map.ToWorld(line[i]);
                var length = from.DistanceTo(to);
                for (; left < length && count < Multimesh.InstanceCount; left += Spacing)
                {
                    var place = from.Lerp(to, left / length);
                    place.Y = map.HeightAt(place.ToSim()) + 0.15f;
                    Multimesh.SetInstanceTransform(count++, new Transform3D(Basis.LookingAt(to - from, Vector3.Up), place));
                }
                left -= length;
            }
        }
        Multimesh.VisibleInstanceCount = count;
    }
}
