using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Builds the 3D battlefield from the map: ground, houses, walls, trees and light.</summary>
public partial class BattlefieldView(GameMap map) : Node3D
{
    private const int PixelsPerCell = 6;

    private static readonly Color[] RoofColors = [new("a5593f"), new("985240"), new("8d6350")];
    private static readonly Color[] PlasterColors = [new("cfc6b2"), new("c4bcaa"), new("d3c7a8")];

    public override void _Ready()
    {
        AddLight();
        AddGround();
        for (var i = 0; i < map.Buildings.Count; i++) AddBuilding(map.Buildings[i], i / 2);
        AddWalls();
        AddHedges();
        AddTrees();
        AddTallGrass();
        foreach (var point in map.CapturePoints) AddCapturePoint(map.ToWorld(point));
    }

    private void AddLight()
    {
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-42, -125, 0),
            LightColor = new Color("fff0d8"),
            LightEnergy = 0.8f,
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 220,
        });
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("6f8aa3"),
            SkyHorizonColor = new Color("c3c8c6"),
            GroundHorizonColor = new Color("c3c8c6"),
            GroundBottomColor = new Color("5a5c50"),
        };
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = sky },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightEnergy = 0.35f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
                SsaoEnabled = true,
                FogEnabled = true,
                FogLightColor = new Color("c3c8c6"),
                FogDensity = 0.0012f,
            },
        });
    }

    private void AddGround()
    {
        int columns = map.Width + 1, rows = map.Depth + 1;
        var vertices = new Vector3[columns * rows];
        var normals = new Vector3[columns * rows];
        var uvs = new Vector2[columns * rows];
        var indices = new List<int>(map.Width * map.Depth * 6);
        for (var z = 0; z < rows; z++)
        {
            for (var x = 0; x < columns; x++)
            {
                var i = z * columns + x;
                vertices[i] = new Vector3(x, map.VertexHeight(x, z), z);
                var slopeX = map.VertexHeight(Math.Max(x - 1, 0), z) - map.VertexHeight(Math.Min(x + 1, map.Width), z);
                var slopeZ = map.VertexHeight(x, Math.Max(z - 1, 0)) - map.VertexHeight(x, Math.Min(z + 1, map.Depth));
                normals[i] = new Vector3(slopeX, 2, slopeZ).Normalized();
                uvs[i] = new Vector2((float)x / map.Width, (float)z / map.Depth);
                if (x == map.Width || z == map.Depth) continue;
                indices.AddRange([i, i + 1, i + columns, i + 1, i + columns + 1, i + columns]);
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = PaintGround(),
                Roughness = 1,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            },
        });
    }

    private ImageTexture PaintGround()
    {
        int width = map.Width * PixelsPerCell, height = map.Depth * PixelsPerCell;
        var patches = new FastNoiseLite { Seed = 3, Frequency = 0.05f };
        var grain = new FastNoiseLite { Seed = 5, Frequency = 0.9f };
        var pixels = new byte[width * height * 3];
        for (var py = 0; py < height; py++)
        {
            for (var px = 0; px < width; px++)
            {
                float x = (px + 0.5f) / PixelsPerCell, z = (py + 0.5f) / PixelsPerCell;
                var patch = patches.GetNoise2D(x, z);
                var fine = grain.GetNoise2D(x, z);
                // Frayed borders hide the 1 m grid.
                var cx = Math.Clamp((int)(x + fine * 0.6f), 0, map.Width - 1);
                var cz = Math.Clamp((int)(z + patch * 0.6f), 0, map.Depth - 1);
                var color = map[cx, cz] switch
                {
                    Terrain.Road => new Color("b39a78"),
                    Terrain.Field => new Color("b3a066").Lerp(new Color("a08c58"), Mathf.PosMod(z, 1.5f) < 0.6f ? 0.8f : 0),
                    Terrain.Building => new Color("a08e74"),
                    _ => new Color("98a06a").Lerp(new Color("b8a078"), Mathf.Clamp(patch * 1.6f + 0.35f, 0, 1)),
                };
                color *= 1 + fine * 0.06f + patch * 0.05f;
                var i = (py * width + px) * 3;
                pixels[i] = (byte)Mathf.Clamp(color.R * 255, 0, 255);
                pixels[i + 1] = (byte)Mathf.Clamp(color.G * 255, 0, 255);
                pixels[i + 2] = (byte)Mathf.Clamp(color.B * 255, 0, 255);
            }
        }
        var image = Image.CreateFromData(width, height, false, Image.Format.Rgb8, pixels);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    private void AddBuilding(Building building, int style)
    {
        const float foundation = 3;
        var centre = map.ToWorld(new(building.X + building.Width / 2f, building.Z + building.Depth / 2f));
        AddMesh(new BoxMesh { Size = new Vector3(building.Width - 0.2f, building.Height + foundation, building.Depth - 0.2f) },
            centre + Vector3.Up * (building.Height - foundation) / 2, PlasterColors[style % PlasterColors.Length]);

        var alongX = building.Width >= building.Depth;
        float length = Math.Max(building.Width, building.Depth), span = Math.Min(building.Width, building.Depth);
        var roof = AddMesh(new PrismMesh { Size = new Vector3(span + 0.6f, span * 0.42f, length + 0.6f) },
            centre + Vector3.Up * (building.Height + span * 0.21f), RoofColors[style % RoofColors.Length]);
        roof.RotationDegrees = new Vector3(0, alongX ? 90 : 0, 0);

        var glass = WorldSpace.Paint(new Color("22272b"), 0.3f);
        for (var floor = 1.7f; floor + 0.6f < building.Height; floor += 2.6f)
        {
            for (var x = 1.6f; x < building.Width - 1; x += 2.4f)
                AddWindow(new Vector3(x - building.Width / 2f, floor, 0), new Vector3(0.9f, 1.1f, building.Depth - 0.1f));
            for (var z = 1.6f; z < building.Depth - 1; z += 2.4f)
                AddWindow(new Vector3(0, floor, z - building.Depth / 2f), new Vector3(building.Width - 0.1f, 1.1f, 0.9f));
        }

        void AddWindow(Vector3 offset, Vector3 size) => AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = glass },
            Position = centre + offset,
        });
    }

    private void AddWalls()
    {
        var places = new List<Transform3D>();
        ForEach(Terrain.LowWall, (x, z) => places.Add(new Transform3D(Basis.Identity, Ground(x, z) + Vector3.Up * 0.35f)));
        AddMany(new BoxMesh { Size = new Vector3(1, 1.3f, 1) * new Vector3(1.01f, 1, 0.5f) }, new Color("aaa598"),
            places.FindAll(place => RunsAlongX(place.Origin)));
        AddMany(new BoxMesh { Size = new Vector3(0.5f, 1.3f, 1.01f) }, new Color("aaa598"),
            places.FindAll(place => !RunsAlongX(place.Origin)));

        bool RunsAlongX(Vector3 p) => IsWall((int)p.X - 1, (int)p.Z) || IsWall((int)p.X + 1, (int)p.Z);
        bool IsWall(int x, int z) => map.Contains(x, z) && map[x, z] == Terrain.LowWall;
    }

    private void AddTrees()
    {
        var random = new Random(4);
        var branches = new List<Transform3D>();
        ForEach(Terrain.Tree, (x, z) =>
            Grow(Ground(x, z) + Vector3.Down * 0.1f, Vector3.Up, 2.2f + random.NextSingle() * 0.7f, 0.17f, 5));
        AddMany(new CylinderMesh { TopRadius = 0.75f, BottomRadius = 1, Height = 1, RadialSegments = 6, Rings = 1 }, new Color("6a5644"), branches);

        void Grow(Vector3 foot, Vector3 direction, float length, float radius, int levels)
        {
            branches.Add(Branch(foot, direction, length, radius));
            if (levels == 0) return;
            var tip = foot + direction * length;
            var count = levels > 3 ? 3 : 2;
            for (var i = 0; i < count; i++)
            {
                var bend = new Vector3(random.NextSingle() - 0.5f, random.NextSingle() * 0.35f, random.NextSingle() - 0.5f) * 2;
                Grow(tip, (direction + bend).Normalized(), length * (0.62f + random.NextSingle() * 0.2f), radius * 0.62f, levels - 1);
            }
        }
    }

    private void AddHedges()
    {
        var random = new Random(9);
        var twigs = new List<Transform3D>();
        ForEach(Terrain.Hedge, (x, z) =>
        {
            for (var i = 0; i < 45; i++)
            {
                var foot = Ground(x, z) + new Vector3(random.NextSingle() - 0.5f, random.NextSingle() * 0.8f, random.NextSingle() - 0.5f);
                var direction = new Vector3(random.NextSingle() - 0.5f, 0.35f + random.NextSingle() * 0.5f, random.NextSingle() - 0.5f).Normalized();
                twigs.Add(Branch(foot, direction, 0.7f + random.NextSingle() * 0.5f, 0.025f));
            }
        });
        AddMany(new CylinderMesh { TopRadius = 0.5f, BottomRadius = 1, Height = 1, RadialSegments = 4, Rings = 1 }, new Color("6f5a3e"), twigs);
    }

    /// <summary>Stands on the fields, where it hides whoever lies in it.</summary>
    private void AddTallGrass()
    {
        var random = new Random(2);
        var blades = new List<Transform3D>();
        ForEach(Terrain.Field, (x, z) =>
        {
            for (var i = 0; i < 9; i++)
            {
                var foot = Ground(x, z) + new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f);
                var direction = new Vector3(random.NextSingle() - 0.5f, 1.6f, random.NextSingle() - 0.5f).Normalized();
                blades.Add(Branch(foot, direction, 0.25f + random.NextSingle() * 0.2f, 0.025f));
            }
        });
        AddMany(new CylinderMesh { TopRadius = 0, BottomRadius = 1, Height = 1, RadialSegments = 3, Rings = 1 }, new Color("b9a767"), blades)
            .CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    /// <summary>Places a cylinder of unit size as a branch.</summary>
    private static Transform3D Branch(Vector3 foot, Vector3 direction, float length, float radius)
    {
        var side = direction.Cross(Mathf.Abs(direction.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
        return new Transform3D(
            new Basis(side * radius, direction * length, side.Cross(direction) * radius), foot + direction * length / 2);
    }

    private void AddCapturePoint(Vector3 position)
    {
        AddMesh(new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 7 }, position + Vector3.Up * 3.5f, new Color("d8d4c8"));
        AddMesh(new BoxMesh { Size = new Vector3(1.8f, 1.1f, 0.04f) }, position + new Vector3(0.95f, 6.3f, 0), new Color("e8e4d8"));
    }

    private Vector3 Ground(int x, int z) => map.ToWorld(new(x + 0.5f, z + 0.5f));

    private void ForEach(Terrain terrain, Action<int, int> action)
    {
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                if (map[x, z] == terrain) action(x, z);
    }

    private MeshInstance3D AddMesh(PrimitiveMesh mesh, Vector3 position, Color color)
    {
        mesh.Material = WorldSpace.Paint(color);
        var instance = new MeshInstance3D { Mesh = mesh, Position = position };
        AddChild(instance);
        return instance;
    }

    private MultiMeshInstance3D AddMany(PrimitiveMesh mesh, Color color, List<Transform3D> places)
    {
        mesh.Material = WorldSpace.Paint(color);
        var many = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = places.Count,
        };
        for (var i = 0; i < places.Count; i++) many.SetInstanceTransform(i, places[i]);
        var instance = new MultiMeshInstance3D { Multimesh = many };
        AddChild(instance);
        return instance;
    }
}
