using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The ground of a map, with empty land around it so that the world does not end at its border.</summary>
public static class GroundModel
{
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
        // Nothing has been dug yet.
        WorldMaterials.LeaveOut(ImageTexture.CreateFromImage(Image.CreateEmpty(4, 4, false, Image.Format.R8)));
        return new MeshInstance3D
        {
            Mesh = sketch.Build(WorldMaterials.Ground(map.Scenery, PaintCover(map), PaintPaving(map), new Vector2(map.Width, map.Depth))),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>Height of the ground, also outside of the map. Below a bridge it is the bed of the river.</summary>
    public static float Height(GameMap map, float x, float z)
    {
        foreach (var bridge in map.Bridges)
        {
            float alongX = x - bridge.X, alongZ = z - bridge.Z;
            if (alongX < 0 || alongZ < 0 || alongX > bridge.Width || alongZ > bridge.Depth) continue;
            // The ends of the bridge rest on the bank.
            var (along, length, across, width) = bridge.RunsAlongX ? (alongX, bridge.Width, alongZ, bridge.Depth) : (alongZ, bridge.Depth, alongX, bridge.Width);
            if (along < 1 || along > length - 1) break;
            System.Numerics.Vector2 side = bridge.RunsAlongX ? new(0, 1) : new(1, 0), place = new(x, z);
            return Mathf.Lerp(map.SurfaceAt(place - side * (across + 1)), map.SurfaceAt(place + side * (width - across + 1)), across / width);
        }
        return map.SurfaceAt(new(x, z)) + Rise(map, x, z);
    }

    /// <summary>How much the land outside of the map lies higher than its border.</summary>
    public static float Rise(GameMap map, float x, float z)
    {
        var beyond = new Vector2(Mathf.Max(Mathf.Max(-x, x - map.Width), 0), Mathf.Max(Mathf.Max(-z, z - map.Depth), 0)).Length();
        return beyond == 0 ? 0 : Mathf.SmoothStep(0, 90, beyond) * 4 * Mathf.Sin(x * 0.019f + 1) * Mathf.Cos(z * 0.023f);
    }

    /// <summary>One line per metre on the map, ever fewer towards the horizon.</summary>
    public static List<float> Lines(int size)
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

    /// <summary>Red where cobbles lie, on the streets of a paved town and in front of its houses. Green where there is ice.</summary>
    private static ImageTexture? PaintPaving(GameMap map)
    {
        if (map.Covers.Length == 0) return null;
        var pixels = new byte[map.Width * map.Depth * 2];
        for (var z = 0; z < map.Depth; z++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                var i = (z * map.Width + x) * 2;
                if (map.IsCovered(Covering.Cobbles, x, z) && map[x, z] is not (Terrain.Field or Terrain.Tree or Terrain.Hedge) && IsStreet(x, z)) pixels[i] = 255;
                if (map.IsCovered(Covering.Ice, x, z) && map[x, z] == Terrain.Grass) pixels[i + 1] = 255;
            }
        }
        var image = Image.CreateFromData(map.Width, map.Depth, false, Image.Format.Rg8, pixels);
        return ImageTexture.CreateFromImage(image);

        bool IsStreet(int x, int z)
        {
            const int kerb = 4;
            for (var dz = -kerb; dz <= kerb; dz++)
                for (var dx = -kerb; dx <= kerb; dx++)
                    if (dx * dx + dz * dz <= kerb * kerb && map.Contains(x + dx, z + dz) && map[x + dx, z + dz] == Terrain.Road) return true;
            return false;
        }
    }

    /// <summary>What the ground is made of, for its shader: earth, track, ruts and field.</summary>
    private static ImageTexture PaintCover(GameMap map)
    {
        // Large maps make do with less detail, or the picture would take up too much memory.
        var perMetre = Math.Max(map.Width, map.Depth) <= 400 ? 4 : 2;
        int width = map.Width * perMetre, depth = map.Depth * perMetre;
        var track = new float[width * depth];
        var field = new float[width * depth];
        var ruts = new float[width * depth];
        var yard = new float[width * depth];
        for (var py = 0; py < depth; py++)
        {
            for (var px = 0; px < width; px++)
            {
                var i = py * width + px;
                int x = px / perMetre, z = py / perMetre;
                field[i] = map[x, z] == Terrain.Field ? 1 : 0;
                // The bed and the bank of a river are bare.
                if (map[x, z] is Terrain.Water or Terrain.Shallows) yard[i] = 1;
                if (map[x, z] != Terrain.Road) continue;
                track[i] = 1;
                var edge = FromRoadside(map, (px + 0.5f) / perMetre, (py + 0.5f) / perMetre);
                ruts[i] = Mathf.Exp(-(edge - 1.65f) * (edge - 1.65f) / 0.05f);
            }
        }
        Soften(track, width, perMetre);
        Soften(field, width, perMetre * 3 / 4);
        Soften(yard, width, perMetre * 3 / 2);
        foreach (var building in map.Buildings) TreadYard(building);

        var pixels = new byte[width * depth * 4];
        for (var i = 0; i < track.Length; i++)
        {
            pixels[i * 4] = Byte(Mathf.Max(track[i], yard[i] * 0.8f));
            pixels[i * 4 + 1] = Byte(track[i]);
            pixels[i * 4 + 2] = Byte(ruts[i]);
            pixels[i * 4 + 3] = Byte(field[i]);
        }
        var image = Image.CreateFromData(width, depth, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);

        void TreadYard(Building building)
        {
            const int reach = 5;
            for (var py = Math.Max(0, (building.Z - reach) * perMetre); py < Math.Min(depth, (building.Z + building.Depth + reach) * perMetre); py++)
            {
                for (var px = Math.Max(0, (building.X - reach) * perMetre); px < Math.Min(width, (building.X + building.Width + reach) * perMetre); px++)
                {
                    ref var trodden = ref yard[py * width + px];
                    trodden = Mathf.Max(trodden, 1 - Mathf.SmoothStep(0.4f, reach, Outside(building, (px + 0.5f) / perMetre, (py + 0.5f) / perMetre)));
                }
            }
        }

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