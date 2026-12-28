using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>Draws one mesh at many places at once.</summary>
public static class Scatter
{
    public static MultiMeshInstance3D Many(Mesh mesh, IReadOnlyList<Transform3D> places, IReadOnlyList<Color>? colors = null)
    {
        var many = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = colors is not null,
            Mesh = mesh,
            InstanceCount = places.Count,
        };
        for (var i = 0; i < places.Count; i++)
        {
            many.SetInstanceTransform(i, places[i]);
            if (colors is not null) many.SetInstanceColor(i, colors[i]);
        }
        return new MultiMeshInstance3D { Multimesh = many };
    }
}
