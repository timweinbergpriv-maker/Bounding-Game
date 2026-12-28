using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The ground of a map, with empty land around it so that the world does not end at its border.</summary>
public static class GroundModel
{
    private const int PixelsPerMetre = 4;
    private const float LandAround = 320;

    public static MeshInstance3D Create(GameMap map)
    {
        var columns = Lines(map.Width);
        var rows = Lines(map.Depth);
        var sketch = new MeshSketch();
        foreach (var z in rows)
        {
            foreach (var x in columns)
            {
                const float near = 0.5f;
                var normal = new Vector3(Height(map, x - near, z) - Height(map, x + near, z), 2 * near, Height(map, x, z - near) - Height(map, x, z + near));
                var corner = sketch.Vertex(new Vector3(x, Height(map, x, z), z), normal);
                if (z == rows[0] || x == columns[0]) continue;
                sketch.Triangle(corner - columns.Count - 1, corner - columns.Count, corner - 1);
                sketch.Triangle(corner - columns.Count, corner, corner - 1);
            }
        }
        return new MeshInstance3D
        {
            Mesh = sketch.Build(WorldMaterials.Ground(PaintCover(map), new Vector2(map.Width, map.Depth))),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>Height of the ground, also outside of the map.</summary>
    public static float Height(GameMap map, float x, float z)
    {
        var inside = map.HeightAt(new(x, z));
        var beyond = new Vector2(Mathf.Max(Mathf.Max(-x, x - map.Width), 0), Mathf.Max(Mathf.Max(-z, z - map.Depth), 0)).Length();
        return beyond == 0 ? inside
            : inside + Mathf.SmoothStep(0, 90, beyond) * 4 * Mathf.Sin(x * 0.019f + 1) * Mathf.Cos(z * 0.023f);
    }

    /// <summary>One line per metre on the map, ever fewer towards the horizon.</summary>
    private static List<float> Lines(int size)
    {
        var lines = new List<float>();
        for (var at = 0; at <= size; at++) lines.Add(at);
        for (float beyond = 0, step = 2; beyond < LandAround; step *= 1.3f)
        {
            beyond += step;
            lines.Add(size + beyond);
            lines.Insert(0, -beyond);
        }
        return lines;
    }

    /// <summary>What the ground is made of, for its shader: earth, track, ruts and field.</summary>
    private static ImageTexture PaintCover(GameMap map)
    {
        int width = map.Width * PixelsPerMetre, depth = map.Depth * PixelsPerMetre;
        var track = new float[width * depth];
        var field = new float[width * depth];
        var ruts = new float[width * depth];
        for (var py = 0; py < depth; py++)
        {
            for (var px = 0; px < width; px++)
            {
                var i = py * width + px;
                int x = px / PixelsPerMetre, z = py / PixelsPerMetre;
                field[i] = map[x, z] == Terrain.Field ? 1 : 0;
                if (map[x, z] != Terrain.Road) continue;
                track[i] = 1;
                var edge = FromRoadside(map, (px + 0.5f) / PixelsPerMetre, (py + 0.5f) / PixelsPerMetre);
                ruts[i] = Mathf.Exp(-(edge - 1.65f) * (edge - 1.65f) / 0.05f);
            }
        }
        Soften(track, width, 4);
        Soften(field, width, 3);

        var pixels = new byte[width * depth * 4];
        for (var py = 0; py < depth; py++)
        {
            for (var px = 0; px < width; px++)
            {
                var i = py * width + px;
                var yard = 0f;
                foreach (var building in map.Buildings)
                    yard = Mathf.Max(yard, 1 - Mathf.SmoothStep(0.4f, 5, Outside(building, (px + 0.5f) / PixelsPerMetre, (py + 0.5f) / PixelsPerMetre)));
                pixels[i * 4] = Byte(Mathf.Max(track[i], yard * 0.8f));
                pixels[i * 4 + 1] = Byte(track[i]);
                pixels[i * 4 + 2] = Byte(ruts[i]);
                pixels[i * 4 + 3] = Byte(field[i]);
            }
        }
        var image = Image.CreateFromData(width, depth, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);

        static byte Byte(float share) => (byte)(Mathf.Clamp(share, 0, 1) * 255);
    }

    private static float Outside(Building building, float x, float z)
    {
        var dx = Mathf.Max(Mathf.Max(building.X - x, x - building.X - building.Width), 0);
        var dz = Mathf.Max(Mathf.Max(building.Z - z, z - building.Z - building.Depth), 0);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Metres to the nearest side of the road, but no more than three.</summary>
    private static float FromRoadside(GameMap map, float x, float z)
    {
        const int reach = 3;
        int cx = (int)x, cz = (int)z;
        var nearest = (float)reach;
        for (var step = 1; step <= reach; step++)
        {
            if (IsAside(cx - step, cz)) nearest = Mathf.Min(nearest, x - cx + step - 1);
            if (IsAside(cx + step, cz)) nearest = Mathf.Min(nearest, cx + step - x);
            if (IsAside(cx, cz - step)) nearest = Mathf.Min(nearest, z - cz + step - 1);
            if (IsAside(cx, cz + step)) nearest = Mathf.Min(nearest, cz + step - z);
        }
        return nearest;

        bool IsAside(int ox, int oz) => map.Contains(ox, oz) && map[ox, oz] != Terrain.Road;
    }

    /// <summary>Averages every value with its neighbours, first along the rows and then along the columns.</summary>
    private static void Soften(float[] values, int width, int radius)
    {
        var depth = values.Length / width;
        var before = new float[values.Length];
        foreach (var isAcross in new[] { true, false })
        {
            Array.Copy(values, before, values.Length);
            for (var y = 0; y < depth; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var sum = 0f;
                    for (var step = -radius; step <= radius; step++)
                    {
                        sum += isAcross
                            ? before[y * width + Math.Clamp(x + step, 0, width - 1)]
                            : before[Math.Clamp(y + step, 0, depth - 1) * width + x];
                    }
                    values[y * width + x] = sum / (2 * radius + 1);
                }
            }
        }
    }
}