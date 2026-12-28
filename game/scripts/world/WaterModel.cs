using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The surface of rivers and streams. The colour of a vertex says how deep it is there.</summary>
public static class WaterModel
{
    private const float DeepAt = 0.9f;

    public static MeshInstance3D? Create(GameMap map)
    {
        var sketch = new MeshSketch();
        var corners = new Dictionary<Vector2, int>();
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                if (IsNearWater(x, z)) Fill(x, z, x + 1, z + 1);
        if (corners.Count == 0) return null;

        // Beyond the border the water goes on like the ground does.
        var (columns, rows) = (GroundModel.Lines(map.Width), GroundModel.Lines(map.Depth));
        for (var i = 1; i < columns.Count; i++)
        {
            if (columns[i - 1] >= 0 && columns[i] <= map.Width) continue;
            var border = columns[i] <= 0 ? 0 : map.Width - 1;
            for (var z = 0; z < map.Depth; z++)
                if (IsNearWater(border, z)) Fill(columns[i - 1], z, columns[i], z + 1);
        }
        for (var i = 1; i < rows.Count; i++)
        {
            if (rows[i - 1] >= 0 && rows[i] <= map.Depth) continue;
            var border = rows[i] <= 0 ? 0 : map.Depth - 1;
            for (var x = 0; x < map.Width; x++)
                if (IsNearWater(x, border)) Fill(x, rows[i - 1], x + 1, rows[i]);
        }
        return new MeshInstance3D
        {
            Mesh = sketch.Build(WorldMaterials.Water()),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };

        void Fill(float west, float north, float east, float south)
        {
            int a = Corner(west, north), b = Corner(east, north), c = Corner(east, south), d = Corner(west, south);
            sketch.Triangle(a, b, d);
            sketch.Triangle(b, c, d);
        }

        int Corner(float x, float z)
        {
            if (corners.TryGetValue(new Vector2(x, z), out var known)) return known;
            var level = map.WaterLevel + GroundModel.Rise(map, x, z);
            var depth = Mathf.Clamp((level - GroundModel.Height(map, x, z)) / DeepAt, 0, 1);
            sketch.Paint = new Color(depth, depth, depth);
            return corners[new Vector2(x, z)] = sketch.Vertex(new Vector3(x, level, z), Vector3.Up);
        }

        // One cell more than in the simulation: the bank cuts the surface off where it rises.
        bool IsNearWater(int x, int z)
        {
            for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                    if (map.Contains(x + dx, z + dz) && map[x + dx, z + dz] is Terrain.Water or Terrain.Shallows) return true;
            foreach (var bridge in map.Bridges)
                if (x >= bridge.X && z >= bridge.Z && x < bridge.X + bridge.Width && z < bridge.Z + bridge.Depth) return true;
            return false;
        }
    }
}
