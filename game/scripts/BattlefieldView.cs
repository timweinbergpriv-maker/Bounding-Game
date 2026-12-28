using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Builds the 3D battlefield from the map: ground, houses, walls, plants and light.</summary>
public partial class BattlefieldView(GameMap map) : Node3D
{
    /// <summary>Plants are drawn in squares of this size. On large maps they are larger, or there would be too many of them.</summary>
    private float PlantTile => map.Width <= 400 ? 20 : 32;

    private static readonly Color[] PlasterColors = [new("d8cfba"), new("d3c8ae"), new("cbbfa6")];

    private readonly Random _random = new(21);
    private readonly List<(Building Building, HouseModel Model)> _houses = [];

    /// <summary>The houses that can be entered, with what is drawn for them.</summary>
    public IReadOnlyList<(Building Building, HouseModel Model)> Houses => _houses;

    public override void _Ready()
    {
        AddChild(new WorldLight());
        AddChild(GroundModel.Create(map));
        for (var i = 0; i < map.Buildings.Count; i++) AddBuilding(map.Buildings[i], i);
        AddWalls();
        AddHedges();
        AddTrees();
        AddChild(new Undergrowth(map));
        if (WaterModel.Create(map) is { } water) AddChild(water);
        foreach (var bridge in map.Bridges) AddChild(BridgeModel.Create(map, bridge));
        foreach (var point in map.CapturePoints) AddFlag(map.ToWorld(point));
    }

    private void AddBuilding(Building building, int number)
    {
        var alongX = building.Width >= building.Depth;
        float length = Math.Max(building.Width, building.Depth), span = Math.Min(building.Width, building.Depth);
        // Bullets stop at the height of the building, which is a little above the eaves.
        var walls = Mathf.Max(2.7f, building.Height - HouseModel.RidgeOver(span) * 0.35f);
        var middle = new Vector3(building.X + building.Width / 2f, 0, building.Z + building.Depth / 2f);
        // The door looks to the middle of the map.
        var yaw = alongX
            ? middle.Z < map.Depth / 2f ? 0 : Mathf.Pi
            : middle.X < map.Width / 2f ? Mathf.Pi / 2 : -Mathf.Pi / 2;
        var turn = new Basis(Vector3.Up, yaw);
        // A house that can be entered stands on level ground, and its floor lies where the men stand.
        middle.Y = building.IsEnterable ? Ground(middle) - 0.08f : Ground(middle + turn * new Vector3(0, 0, span / 2 + 0.5f)) + 0.05f;
        var place = new Transform3D(turn, middle);
        var house = new HouseModel(length - 0.1f, span - 0.1f, walls, number + 1, PlasterColors[number % PlasterColors.Length],
            beside => Ground(place * beside) - middle.Y, building.IsEnterable ? LayoutOf(building, place) : null)
        { Transform = place };
        AddChild(house);
        if (building.IsEnterable) _houses.Add((building, house));
    }

    /// <summary>Doors, windows and inner walls of the simulation, as the model of the house sees them.</summary>
    private static HouseModel.Layout LayoutOf(Building building, Transform3D place)
    {
        var inwards = place.AffineInverse();
        Vector3 Local(int x, int z) => inwards * new Vector3(x + 0.5f, place.Origin.Y, z + 0.5f);
        var holes = new List<HouseModel.Hole>();
        foreach (var opening in building.Openings)
        {
            var isInside = Array.IndexOf(building.InnerWalls, (opening.X, opening.Z)) >= 0;
            holes.Add(new HouseModel.Hole(Local(opening.X, opening.Z), opening.Kind == OpeningKind.Door, opening.Storey > 0, isInside));
        }
        var innerWalls = new List<Vector3>();
        foreach (var (x, z) in building.InnerWalls) innerWalls.Add(Local(x, z));
        return new HouseModel.Layout(holes, innerWalls);
    }

    private void AddWalls()
    {
        // The parapet of a bridge stands on its deck, not on the bed below.
        var walls = new StoneWalls(place => map.HeightAt(place.ToSim()));
        for (var z = 0; z < map.Depth; z++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                if (!IsWall(x, z)) continue;
                var isAcross = IsWall(x, z - 1) || IsWall(x, z + 1);
                if (!IsWall(x - 1, z) && (IsWall(x + 1, z) || !isAcross)) Add(1, 0);
                if (!IsWall(x, z - 1) && IsWall(x, z + 1)) Add(0, 1);

                void Add(int stepX, int stepZ)
                {
                    var cells = 1;
                    while (IsWall(x + stepX * cells, z + stepZ * cells)) cells++;
                    var from = new Vector3(x + 0.5f * (1 - stepX), 0, z + 0.5f * (1 - stepZ));
                    walls.Add(from, from + new Vector3(stepX, 0, stepZ) * cells);
                }
            }
        }
        walls.BuildInto(this);

        bool IsWall(int x, int z) => Is(x, z, Terrain.LowWall);
    }

    private void AddHedges()
    {
        var bushes = new List<Transform3D>[3];
        for (var i = 0; i < bushes.Length; i++) bushes[i] = [];
        ForEach(Terrain.Hedge, cell =>
        {
            for (var i = 0; i < 2; i++) bushes[_random.Next(3)].Add(Upright(Within(cell, 0.35f), 1.2f, 1.6f));
        });
        for (var i = 0; i < bushes.Length; i++)
        {
            Scatter.InTiles(this, bushes[i], null, PlantTile, new Detail(Nature.Bush(i + 5), 42), new Detail(Nature.Bush(i + 5, Fineness.Coarse), 85),
                new Detail(Nature.Bush(i + 5, Fineness.Sparse), 160), new Detail(Nature.Bush(i + 5, Fineness.Outline), float.PositiveInfinity, false));
        }
    }

    private void AddTrees()
    {
        const float around = 170;
        var trees = new List<Transform3D>[4];
        for (var i = 0; i < trees.Length; i++) trees[i] = [];
        ForEach(Terrain.Tree, cell => trees[_random.Next(trees.Length)].Add(Upright(cell, 0.85f, 1.15f)));
        // Groups of trees outside of the map, so that it does not lie in a desert.
        for (var group = map.Width * map.Depth / 1200 / 4 + 26; group > 0; group--)
        {
            var middle = new Vector3(Mathf.Lerp(-around, map.Width + around, _random.NextSingle()), 0, Mathf.Lerp(-around, map.Depth + around, _random.NextSingle()));
            for (var i = _random.Next(3, 9); i > 0; i--)
            {
                var place = Within(middle, 14);
                var isOnMap = place.X > -8 && place.Z > -8 && place.X < map.Width + 8 && place.Z < map.Depth + 8;
                if (!isOnMap && !IsWayOut(place)) trees[_random.Next(trees.Length)].Add(Upright(place, 0.85f, 1.2f));
            }
        }
        for (var i = 0; i < trees.Length; i++)
        {
            Scatter.InTiles(this, trees[i], null, PlantTile, new Detail(Nature.Tree(i + 1), 55), new Detail(Nature.Tree(i + 1, Fineness.Coarse), 125),
                new Detail(Nature.Tree(i + 1, Fineness.Sparse), 260), new Detail(Nature.Tree(i + 1, Fineness.Outline), float.PositiveInfinity, false));
        }
    }

    /// <summary>Roads and rivers go on beyond the border of the map.</summary>
    private bool IsWayOut(Vector3 place)
    {
        int x = Math.Clamp((int)place.X, 0, map.Width - 1), z = Math.Clamp((int)place.Z, 0, map.Depth - 1);
        for (var dz = -4; dz <= 4; dz++)
            for (var dx = -4; dx <= 4; dx++)
                if (Is(x + dx, z + dz, Terrain.Road) || Is(x + dx, z + dz, Terrain.Water) || Is(x + dx, z + dz, Terrain.Shallows)) return true;
        return false;
    }

    private void AddFlag(Vector3 position)
    {
        var sketch = new MeshSketch { Paint = new Color("8c8374"), Place = new Transform3D(Basis.Identity, position) };
        sketch.Rod(Vector3.Down * 0.3f, Vector3.Up * 7, 0.05f);
        sketch.Paint = new Color("ddd6c4");
        // The cloth hangs in soft folds. It is seen from both sides.
        const int folds = 10;
        for (var i = 0; i < folds; i++)
        {
            Vector3 a = Cloth(i, 0), b = Cloth(i + 1, 0), c = Cloth(i + 1, 1), d = Cloth(i, 1);
            sketch.Quad(a, b, c, d);
            sketch.Quad(b, a, d, c);
        }
        AddChild(new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Surface(0.15f, 0.8f)) });

        static Vector3 Cloth(int fold, float down)
        {
            var share = (float)fold / folds;
            return new Vector3(0.05f + share * 1.7f, 6.9f - share * share * 0.35f - down * 1.1f, 0.13f * share * Mathf.Sin(share * 9 + down * 0.7f));
        }
    }

    private float Ground(Vector3 place) => GroundModel.Height(map, place.X, place.Z);

    private bool Is(int x, int z, Terrain terrain) => map.Contains(x, z) && map[x, z] == terrain;

    private Vector3 Within(Vector3 middle, float reach) =>
        middle + new Vector3(_random.NextSingle() * 2 - 1, 0, _random.NextSingle() * 2 - 1) * reach;

    private Transform3D Upright(Vector3 place, float smallest, float largest)
    {
        var size = Mathf.Lerp(smallest, largest, _random.NextSingle());
        var basis = new Basis(Vector3.Up, _random.NextSingle() * Mathf.Tau) * Basis.FromScale(Vector3.One * size);
        return new Transform3D(basis, place with { Y = Ground(place) - 0.02f });
    }

    /// <summary>Calls the action with the middle of every cell of that kind.</summary>
    private void ForEach(Terrain terrain, Action<Vector3> action)
    {
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                if (map[x, z] == terrain) action(new Vector3(x + 0.5f, 0, z + 0.5f));
    }
}