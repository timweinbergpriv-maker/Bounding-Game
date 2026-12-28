using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>What is drawn of a thing until the camera is that many metres away.</summary>
public readonly record struct Detail(Mesh Mesh, float Until, bool CastsShadow = true);

/// <summary>Draws one mesh at many places at once.</summary>
public static class Scatter
{
    /// <summary>
    /// Splits the places into square tiles. What is out of the picture is then skipped, and tiles far
    /// away take a simpler mesh or none. The details run from near to far.
    /// </summary>
    public static void InTiles(
        Node3D parent, IReadOnlyList<Transform3D> places, IReadOnlyList<Color>? colors, float tileSize, params Detail[] details)
    {
        var tiles = new Dictionary<(int, int), List<int>>();
        for (var i = 0; i < places.Count; i++)
        {
            var key = (Mathf.FloorToInt(places[i].Origin.X / tileSize), Mathf.FloorToInt(places[i].Origin.Z / tileSize));
            if (!tiles.TryGetValue(key, out var tile)) tiles[key] = tile = [];
            tile.Add(i);
        }
        foreach (var tile in tiles.Values)
        {
            var buffer = Write(tile, places, colors);
            var from = 0f;
            foreach (var detail in details)
            {
                var many = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    UseColors = colors is not null,
                    Mesh = detail.Mesh,
                    InstanceCount = tile.Count,
                    Buffer = buffer,
                };
                parent.AddChild(new MultiMeshInstance3D
                {
                    Multimesh = many,
                    VisibilityRangeBegin = from,
                    VisibilityRangeEnd = float.IsFinite(detail.Until) ? detail.Until : 0,
                    CastShadow = detail.CastsShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                });
                from = detail.Until;
            }
        }
    }

    /// <summary>Takes away everything below the parent that stands inside the area, seen from above. Returns how many there were.</summary>
    public static int Remove(Node3D parent, Rect2 area)
    {
        var removed = 0;
        foreach (var child in parent.GetChildren())
        {
            if (child is not MultiMeshInstance3D { Multimesh: { } many }) continue;
            var buffer = many.Buffer;
            var size = many.UseColors ? 16 : 12;
            var isChanged = false;
            for (var i = 0; i < buffer.Length; i += size)
            {
                // The origin is the last value of each row. Without a size there is nothing to see.
                if (buffer[i + 5] == 0 || !area.HasPoint(new Vector2(buffer[i + 3], buffer[i + 11]))) continue;
                for (var row = 0; row < 3; row++) buffer.AsSpan(i + row * 4, 3).Clear();
                isChanged = true;
                removed++;
            }
            if (isChanged) many.Buffer = buffer;
        }
        return removed;
    }

    /// <summary>The memory layout of a MultiMesh: three rows of the transform, then the colour.</summary>
    private static float[] Write(IReadOnlyList<int> tile, IReadOnlyList<Transform3D> places, IReadOnlyList<Color>? colors)
    {
        var size = colors is null ? 12 : 16;
        var buffer = new float[tile.Count * size];
        for (var i = 0; i < tile.Count; i++)
        {
            var (basis, origin) = (places[tile[i]].Basis, places[tile[i]].Origin);
            var slot = buffer.AsSpan(i * size, size);
            for (var row = 0; row < 3; row++)
            {
                slot[row * 4] = basis.X[row];
                slot[row * 4 + 1] = basis.Y[row];
                slot[row * 4 + 2] = basis.Z[row];
                slot[row * 4 + 3] = origin[row];
            }
            if (colors is null) continue;
            var color = colors[tile[i]];
            (slot[12], slot[13], slot[14], slot[15]) = (color.R, color.G, color.B, color.A);
        }
        return buffer;
    }
}