using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A store of limp bodies for those who fall, and the ground and walls around them that they strike.</summary>
public partial class Ragdolls(GameMap map, Earthworks earthworks, Edges edges) : Node3D
{
    /// <summary>With more at once the others fall in a ready-made way.</summary>
    private const int Most = 12;
    private const int Tile = 8;
    private const int CutsPerMetre = 2;
    private const int MostTiles = 40;

    private readonly List<Ragdoll> _dolls = [];
    private readonly Dictionary<(int X, int Z), StaticBody3D> _tiles = [];
    private readonly HashSet<(int X, int Z)> _changed = [];
    private readonly Random _random = new(77);

    public override void _Ready() => map.Changed += NoticeChange;

    public override void _ExitTree() => map.Changed -= NoticeChange;

    private void NoticeChange(int x, int z)
    {
        // A hole raises a bank around it.
        for (var dz = -2; dz <= 2; dz += 2)
            for (var dx = -2; dx <= 2; dx += 2) _changed.Add((Mathf.FloorToInt((x + dx) / (float)Tile), Mathf.FloorToInt((z + dz) / (float)Tile)));
    }

    /// <summary>Makes all the bodies ahead, since that takes longer than there is time for in the middle of a fight.</summary>
    public void Stock(SoldierRig rig)
    {
        while (_dolls.Count < Most) _dolls.Add(new Ragdoll(this, rig.Measures(), _dolls.Count));
        // The very first square takes several times as long as any later one.
        Prepare(0, 0);
    }

    /// <summary>Lets a man go limp, or returns null when too many are falling already.</summary>
    public Ragdoll? Begin(SoldierRig rig, Transform3D[]? before, float seconds, Vector3 speed, Vector3 spin, Vector3 goal)
    {
        var doll = _dolls.Find(one => !one.IsBusy);
        if (doll is null) return null;
        var place = rig.GlobalPosition;
        for (var z = -1; z <= 1; z++)
            for (var x = -1; x <= 1; x++) Prepare(Mathf.FloorToInt((place.X + x * 5) / Tile), Mathf.FloorToInt((place.Z + z * 5) / Tile));
        doll.Begin(rig, before, seconds, speed, spin, goal, _random);
        return doll;
    }

    public override void _PhysicsProcess(double delta)
    {
        foreach (var doll in _dolls)
            if (doll.IsBusy) doll.Step((float)delta, HeightAt);
    }

    private float HeightAt(Vector3 place) => map.SurfaceAt(place.ToSim()) + earthworks.OffsetAt(place);

    /// <summary>Builds the ground and the walls of a square, if they are not there yet or no longer the same.</summary>
    private void Prepare(int x, int z)
    {
        if (_tiles.TryGetValue((x, z), out var known))
        {
            if (!_changed.Remove((x, z))) return;
            known.QueueFree();
        }
        else if (_tiles.Count >= MostTiles)
        {
            var oldest = _tiles.First();
            oldest.Value.QueueFree();
            _tiles.Remove(oldest.Key);
        }
        _changed.Remove((x, z));
        var tile = new StaticBody3D { CollisionLayer = Ragdoll.GroundLayer, CollisionMask = 0, PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.9f } };
        const int wide = Tile * CutsPerMetre + 1;
        var heights = new Vector3[wide * wide];
        for (var row = 0; row < wide; row++)
            for (var column = 0; column < wide; column++)
            {
                var place = new Vector3(x * Tile + column / (float)CutsPerMetre, 0, z * Tile + row / (float)CutsPerMetre);
                heights[row * wide + column] = place with { Y = HeightAt(place) };
            }
        var faces = new List<Vector3>(Tile * Tile * CutsPerMetre * CutsPerMetre * 6);
        for (var row = 0; row < wide - 1; row++)
            for (var column = 0; column < wide - 1; column++)
            {
                Vector3 a = heights[row * wide + column], b = heights[row * wide + column + 1], c = heights[(row + 1) * wide + column], d = heights[(row + 1) * wide + column + 1];
                faces.AddRange([a, b, c, b, d, c]);
            }
        tile.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = [.. faces], BackfaceCollision = true } });
        for (var cz = z * Tile; cz < (z + 1) * Tile; cz++)
            for (var cx = x * Tile; cx < (x + 1) * Tile; cx++)
                foreach (var box in edges.Solids(cx, cz))
                    tile.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size }, Position = box.GetCenter() });
        AddChild(tile);
        _tiles[(x, z)] = tile;
    }
}
