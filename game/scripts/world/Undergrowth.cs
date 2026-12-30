using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The grass of meadows and fields. There are millions of blades on a large map, so it grows only
/// around the camera: tile by tile, always the same at the same place, and is dropped far behind it.
/// </summary>
public partial class Undergrowth(GameMap map) : Node3D
{
    private const int TileSize = 20;
    private const float GrowWithin = 135;
    private const float DropBeyond = 175;
    private const int TilesPerFrame = 3;

    /// <summary>From higher up no blade is drawn any more, so none needs to grow.</summary>
    private const float HighestUse = 150;

    /// <summary>A tile whose place is at most this near is needed at once, wherever the camera has jumped to.</summary>
    private const float Close = 45;

    private readonly FastNoiseLite _meadow = new() { Seed = 5, Frequency = 0.12f, FractalOctaves = 2 };
    private readonly Dictionary<Vector2I, Node3D> _tiles = [];
    private readonly List<Vector2I> _dropped = [];
    private Detail[][] _tufts = [];
    private Detail[][] _straw = [];

    public override void _Ready()
    {
        _tufts = new Detail[3][];
        _straw = new Detail[3][];
        var isDry = map.Scenery != Scenery.Temperate;
        for (var i = 0; i < 3; i++)
        {
            _tufts[i] = [new Detail(Nature.Tuft(i + 1, isStraw: isDry), 36, false), new Detail(Nature.Tuft(i + 1, 7, thickness: 0.016f, isStraw: isDry), 75, false)];
            _straw[i] = [new Detail(Nature.Tuft(i + 11, 16, 0.5f, isStraw: true), 34, false), new Detail(Nature.Tuft(i + 11, 5, 0.5f, 0.022f, isStraw: true), 120, false)];
        }
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var eyes = camera.GlobalPosition;
        foreach (var (tile, node) in _tiles)
        {
            if (Distance(tile, eyes) < DropBeyond) continue;
            node.QueueFree();
            _dropped.Add(tile);
        }
        foreach (var tile in _dropped) _tiles.Remove(tile);
        _dropped.Clear();
        if (eyes.Y - map.HeightAt(eyes.ToSim()) > HighestUse) return;

        var reach = (int)(GrowWithin / TileSize) + 1;
        var here = new Vector2I(Mathf.FloorToInt(eyes.X / TileSize), Mathf.FloorToInt(eyes.Z / TileSize));
        var budget = _tiles.Count == 0 ? int.MaxValue : TilesPerFrame;
        // From the inside out, so that what is near grows first.
        for (var ring = 0; ring <= reach; ring++)
        {
            for (var z = -ring; z <= ring; z++)
            {
                for (var x = -ring; x <= ring; x += Math.Abs(z) == ring ? 1 : Math.Max(1, 2 * ring))
                {
                    var tile = here + new Vector2I(x, z);
                    if (tile.X < 0 || tile.Y < 0 || tile.X * TileSize >= map.Width || tile.Y * TileSize >= map.Depth || _tiles.ContainsKey(tile)) continue;
                    var distance = Distance(tile, eyes);
                    if (distance > GrowWithin || (budget <= 0 && distance > Close)) continue;
                    budget--;
                    AddChild(_tiles[tile] = Grow(tile));
                }
            }
        }
    }

    private static float Distance(Vector2I tile, Vector3 eyes) =>
        new Vector2((tile.X + 0.5f) * TileSize, (tile.Y + 0.5f) * TileSize).DistanceTo(new Vector2(eyes.X, eyes.Z));

    private Node3D Grow(Vector2I tile)
    {
        var random = new Random(tile.X * 7919 + tile.Y * 104729 + 1);
        List<Transform3D>[] tufts = [[], [], []], straw = [[], [], []];
        for (var z = tile.Y * TileSize; z < Math.Min(map.Depth, (tile.Y + 1) * TileSize); z++)
        {
            for (var x = tile.X * TileSize; x < Math.Min(map.Width, (tile.X + 1) * TileSize); x++)
            {
                if (map[x, z] == Terrain.Grass && !map.IsCovered(Covering.Cobbles, x, z) && !map.IsCovered(Covering.Ice, x, z))
                {
                    var isAtFoot = IsBarrier(x - 1, z) || IsBarrier(x + 1, z) || IsBarrier(x, z - 1) || IsBarrier(x, z + 1);
                    var share = map.Scenery == Scenery.Desert ? isAtFoot ? 0.25f : 0.02f : isAtFoot ? 0.7f : Mathf.SmoothStep(0.1f, 0.42f, _meadow.GetNoise2D(x + 0.5f, z + 0.5f)) * 0.6f;
                    // Low, loose tufts. They hide nobody, so they stay well below the grass of the fields.
                    for (var i = 0; i < 4; i++)
                        if (random.NextSingle() < share) tufts[random.Next(3)].Add(Stand(x, z, 0.55f, 1.2f));
                }
                else if (map[x, z] == Terrain.Field)
                {
                    // Dense and tall, it hides whoever lies in it.
                    for (var i = 0; i < 12; i++) straw[random.Next(3)].Add(Stand(x, z, 0.85f, 1.25f));
                }
            }
        }
        var node = new Node3D();
        for (var i = 0; i < 3; i++)
        {
            Scatter.InTiles(node, tufts[i], null, TileSize, _tufts[i]);
            Scatter.InTiles(node, straw[i], null, TileSize, _straw[i]);
        }
        return node;

        Transform3D Stand(int x, int z, float smallest, float largest)
        {
            float px = x + random.NextSingle(), pz = z + random.NextSingle();
            var basis = new Basis(Vector3.Up, random.NextSingle() * Mathf.Tau) * Basis.FromScale(Vector3.One * Mathf.Lerp(smallest, largest, random.NextSingle()));
            return new Transform3D(basis, new Vector3(px, map.HeightAt(new(px, pz)) - 0.02f, pz));
        }

        bool IsBarrier(int x, int z) => map.Contains(x, z) && map[x, z] is Terrain.LowWall or Terrain.Hedge or Terrain.Building or Terrain.Window or Terrain.Door;
    }
}
