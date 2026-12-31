using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Builds the 3D battlefield from the map: ground, houses, walls, plants and light.</summary>
/// <param name="hasFlags">Puts a plain flag on every place worth holding. An operation shows by its own flags whose they are.</param>
public partial class BattlefieldView(GameMap map, bool hasFlags = true) : Node3D
{
    /// <summary>Plants are drawn in squares of this size. On large maps they are larger, or there would be too many of them.</summary>
    private static float PlantTileOn(GameMap map) => map.Width <= 400 ? 20 : 32;

    private readonly Random _random = new(21);
    private readonly List<House> _houses = [];
    private readonly Node3D _walls = new();
    private readonly Node3D _hedges = new();
    private readonly Node3D _trees = new();
    private readonly Standing _standingWalls = new(20);
    private readonly Standing _standingHedges = new(PlantTileOn(map));
    private readonly Standing _standingTrees = new(PlantTileOn(map));

    // What lies about is made of a few shapes only, and its materials are shared.
    private readonly Dictionary<int, ArrayMesh> _fallenTrees = [];
    private readonly Dictionary<Bridge, (Node3D Model, BridgeCondition Condition)> _bridges = [];
    private Material? _stone;
    private Material? _wood;

    /// <summary>A house of the map. The model is null once it has fallen in.</summary>
    public sealed record House(Building Building, int Number, Transform3D Place, HouseModel.Layout? Layout)
    {
        public HouseModel? Model { get; internal set; }
        internal Node3D? Drawn { get; set; }
    }

    public IReadOnlyList<House> Houses => _houses;

    public override void _Ready()
    {
        AddChild(new WorldLight(map));
        AddChild(GroundModel.Create(map));
        if (map.Conditions.Weather is Weather.Rain or Weather.Snow) AddChild(new Precipitation(map.Conditions.Weather == Weather.Snow));
        for (var i = 0; i < map.Buildings.Count; i++) AddBuilding(map.Buildings[i], i);
        AddChild(_walls);
        AddChild(_hedges);
        AddChild(_trees);
        AddWalls();
        AddHedges();
        AddTrees();
        AddChild(new Undergrowth(map));
        if (WaterModel.Create(map) is { } water) AddChild(water);
        foreach (var bridge in map.Bridges) ShowBridge(bridge, BridgeCondition.Whole);
        if (!hasFlags) return;
        foreach (var point in map.CapturePoints)
        {
            var flag = FlagModel.Create(FlagModel.PlainCloth);
            flag.Position = map.ToWorld(point);
            AddChild(flag);
        }
    }

    /// <summary>Shows a bridge the way the player knows it. The parapets that fall with it do not come back: a mended one has frames of steel.</summary>
    public void ShowBridge(Bridge bridge, BridgeCondition condition)
    {
        if (_bridges.TryGetValue(bridge, out var shown))
        {
            if (shown.Condition == condition) return;
            shown.Model.QueueFree();
        }
        if (condition != BridgeCondition.Whole)
            for (var z = bridge.Z; z < bridge.Z + bridge.Depth; z++)
                for (var x = bridge.X; x < bridge.X + bridge.Width; x++)
                    if (GameMap.IsSpan(bridge, x, z)) _standingWalls.Remove(x, z);
        var model = BridgeModel.Create(map, bridge, condition);
        AddChild(model);
        _bridges[bridge] = (model, condition);
    }

    private void AddBuilding(Building building, int number)
    {
        var alongX = building.Width >= building.Depth;
        var middle = new Vector3(building.X + building.Width / 2f, 0, building.Z + building.Depth / 2f);
        // The door looks to the middle of the map.
        var yaw = alongX
            ? middle.Z < map.Depth / 2f ? 0 : Mathf.Pi
            : middle.X < map.Width / 2f ? Mathf.Pi / 2 : -Mathf.Pi / 2;
        var turn = new Basis(Vector3.Up, yaw);
        // A house that can be entered stands on level ground, and its floor lies where the men stand.
        var hasRooms = building.IsEnterable;
        middle.Y = hasRooms ? Ground(middle) - 0.03f : Ground(middle + turn * new Vector3(0, 0, SpanOf(building) / 2 + 0.5f)) + 0.05f;
        var place = new Transform3D(turn, middle);
        var house = new House(building, number, place, hasRooms ? LayoutOf(building, place) : null);
        _houses.Add(house);
        Put(house, ModelOf(house, 0));
    }

    /// <summary>
    /// Shows a house as it is now: how much it has suffered, from 0 to 1, and the cells of its
    /// walls that have been blown open.
    /// </summary>
    /// <param name="isBeside">
    /// Building it takes longer than a picture has, so it goes on beside the game and the house changes as soon as it is done.
    /// Until then <see cref="IsBeingBuilt"/> is true and nothing else can be shown of it.
    /// </param>
    public void ShowDamage(House house, float damage, IReadOnlyCollection<(int X, int Z)> breaches, bool isBeside)
    {
        var model = ModelOf(house, damage, breaches);
        if (!isBeside) Put(house, model);
        else _building.Add((house, model, Task.Run(model is RuinModel ruin ? ruin.Build : ((HouseModel)model).Build)));
    }

    /// <summary>Shows a sound house with one window blown out, as soon as that is built. The place is the middle of the window.</summary>
    public void ShowBlownWindow(House house, Vector3 window)
    {
        var model = (HouseModel)ModelOf(house, 0, blownWindow: house.Place.AffineInverse() * window);
        _building.Add((house, model, Task.Run(model.Build)));
    }

    public bool IsBeingBuilt(House house) => _building.Exists(work => work.House == house);

    private readonly List<(House House, Node3D Model, Task Work)> _building = [];

    /// <summary>Shows a house that is done, one in a picture.</summary>
    private void PutNext()
    {
        var done = _building.FindIndex(work => work.Work.IsCompleted);
        if (done < 0) return;
        var (house, model, work) = _building[done];
        _building.RemoveAt(done);
        // An error in there is one of the game like any other.
        work.GetAwaiter().GetResult();
        Put(house, model);
    }

    public override void _ExitTree()
    {
        foreach (var (_, model, work) in _building)
        {
            ((IAsyncResult)work).AsyncWaitHandle.WaitOne();
            model.Free();
        }
        _building.Clear();
    }

    private void Put(House house, Node3D model)
    {
        if (model is HouseModel next && house.Model is { } last) next.Open = last.Open;
        house.Drawn?.QueueFree();
        house.Model = model as HouseModel;
        house.Drawn = model;
        AddChild(model);
    }

    private Node3D ModelOf(House house, float damage, IReadOnlyCollection<(int X, int Z)>? breaches = null, Vector3? blownWindow = null)
    {
        var (building, place) = (house.Building, house.Place);
        var style = HouseStyle.Of(building.Look, house.Number);
        if (damage >= 1) return new RuinModel(building, house.Number + 1, style.Plaster, Ground);
        float length = Math.Max(building.Width, building.Depth), span = SpanOf(building);
        var walls = style.WallHeight(building, span);
        var layout = house.Layout is { } sound && breaches is { Count: > 0 } ? WithBreaches(sound, building, place, breaches) : house.Layout;
        return new HouseModel(length - 0.1f, span - 0.1f, walls, house.Number + 1, style,
            beside => Ground(place * beside) - place.Origin.Y, layout, damage) { Transform = place, BlownWindow = blownWindow };
    }

    private static float SpanOf(Building building) => Math.Min(building.Width, building.Depth);

    private static HouseModel.Layout WithBreaches(
        HouseModel.Layout sound, Building building, Transform3D place, IReadOnlyCollection<(int X, int Z)> breaches)
    {
        var holes = new List<HouseModel.Hole>(sound.Holes);
        foreach (var (x, z) in breaches)
        {
            var centre = LocalTo(place, x, z);
            var isInside = building.Outward(x, z) == (0, 0);
            holes.RemoveAll(hole => !hole.IsUpstairs && hole.Centre.DistanceTo(centre) < 0.5f);
            holes.Add(new HouseModel.Hole(centre, false, false, isInside, IsBreach: true));
        }
        return sound with { Holes = holes };
    }

    private static Vector3 LocalTo(Transform3D place, int x, int z) => place.AffineInverse() * new Vector3(x + 0.5f, place.Origin.Y, z + 0.5f);

    /// <summary>Takes away what was drawn on a cell and shows what an explosion has left of it. Returns what stood there.</summary>
    /// <param name="blast">Where it has just gone off. A tree then topples away from it, else it lies there already.</param>
    /// <param name="onLanding">Called with the place where the crown of a tree comes down.</param>
    public Terrain? ShowWreck(int x, int z, Vector3? blast = null, Action<Vector3>? onLanding = null)
    {
        var isTree = _standingTrees.Remove(x, z) > 0;
        if (isTree || Is(x, z, Terrain.FallenTree)) AddFallenTree(x, z, blast, onLanding);
        var isHedge = _standingHedges.Remove(x, z) > 0;
        if (_standingWalls.Remove(x, z) == 0 && !Is(x, z, Terrain.Rubble)) return isTree ? Terrain.Tree : isHedge ? Terrain.Hedge : null;
        var sketch = new MeshSketch();
        var random = new Random(x * 1009 + z);
        for (var i = 0; i < 26; i++)
        {
            var at = new Vector3(x + 0.5f + (random.NextSingle() + random.NextSingle() - 1) * 0.9f, 0, z + 0.5f + (random.NextSingle() + random.NextSingle() - 1) * 0.9f);
            at.Y = Ground(at) + random.NextSingle() * 0.16f;
            sketch.Paint = new Color("b5ae9d").Lerp(new Color("877f6f"), random.NextSingle());
            sketch.Place = new Transform3D(new Basis(Vector3.Up, random.NextSingle() * 6) * Basis.FromScale(Vector3.One * (0.14f + random.NextSingle() * 0.2f)), at);
            sketch.Stone(random, 1);
        }
        AddChild(new MeshInstance3D { Mesh = sketch.Build(_stone ??= WorldMaterials.Surface(0.4f, 0.8f)) });
        return Terrain.LowWall;
    }

    /// <summary>A tree on its way to the ground.</summary>
    private sealed class Toppling(Node3D tree, Vector3 foot, float yaw, Action<Vector3>? onLanding)
    {
        private const float Seconds = 1.9f;
        private const float Lying = 84;

        private float _age;
        private bool _hasLanded;

        public bool Step(float seconds)
        {
            _age += seconds;
            // It hesitates, falls faster and faster, and springs back once from its branches.
            var share = Mathf.Min(1, _age / Seconds);
            var after = _age - Seconds;
            var angle = Lying * Mathf.Pow(share, 2.6f) - (after > 0 ? 5 * Mathf.Exp(-after * 3) * Mathf.Abs(Mathf.Sin(after * 6)) : 0);
            tree.Transform = At(foot, yaw, angle);
            if (after > 0 && !_hasLanded)
            {
                _hasLanded = true;
                onLanding?.Invoke(foot + new Basis(Vector3.Up, yaw) * new Vector3(0, 0.3f, 4));
            }
            return after < 1.5f;
        }

        public static Transform3D At(Vector3 foot, float yaw, float angle = Lying) =>
            new(new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, Mathf.DegToRad(angle)), foot + Vector3.Up * 0.35f * angle / Lying);
    }

    private readonly List<Toppling> _toppling = [];

    public override void _Process(double delta)
    {
        PutNext();
        for (var i = _toppling.Count - 1; i >= 0; i--)
            if (!_toppling[i].Step((float)delta)) _toppling.RemoveAt(i);
    }

    /// <summary>The trunk lies beside its splintered stump.</summary>
    private void AddFallenTree(int x, int z, Vector3? blast, Action<Vector3>? onLanding)
    {
        var random = new Random(x * 1009 + z);
        var foot = new Vector3(x + 0.5f, 0, z + 0.5f);
        foot.Y = Ground(foot);
        var yaw = random.NextSingle() * Mathf.Tau;
        if (blast is { } burst && new Vector2(foot.X - burst.X, foot.Z - burst.Z) is var away && away.Length() > 0.3f) yaw = Mathf.Atan2(away.X, away.Y) + (random.NextSingle() - 0.5f) * 0.6f;
        var shape = random.Next(1, 5);
        if (!_fallenTrees.TryGetValue(shape, out var tree)) _fallenTrees[shape] = tree = Tree(shape, Fineness.Coarse);
        var trunk = new MeshInstance3D { Mesh = tree, Transform = Toppling.At(foot, yaw, blast is null ? 84 : 0) };
        AddChild(trunk);
        if (blast is not null) _toppling.Add(new Toppling(trunk, foot, yaw, onLanding));
        var sketch = new MeshSketch { Paint = new Color("6b5d4e"), Place = new Transform3D(Basis.Identity, foot) };
        sketch.Rod(Vector3.Down * 0.2f, Vector3.Up * 0.4f, 0.24f, 9);
        sketch.Paint = new Color("b39a74");
        for (var i = 0; i < 9; i++)
        {
            var angle = i * Mathf.Tau / 9;
            var at = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 0.16f;
            sketch.Beam(at + Vector3.Up * 0.35f, at * 1.15f + Vector3.Up * (0.5f + random.NextSingle() * 0.3f), 0.07f, 0.05f);
        }
        AddChild(new MeshInstance3D { Mesh = sketch.Build(_wood ??= WorldMaterials.Surface(0.5f, 0.5f)) });
    }

    /// <summary>Doors, windows and inner walls of the simulation, as the model of the house sees them.</summary>
    private static HouseModel.Layout LayoutOf(Building building, Transform3D place)
    {
        var holes = new List<HouseModel.Hole>();
        foreach (var opening in building.Openings)
        {
            // Holes are only shown once the player knows of them.
            if (opening.Kind == OpeningKind.Breach) continue;
            // Over the parapet of a roof men look out anywhere: there is no window in it.
            if (building.HasTerrace && opening.Storey > 0) continue;
            var isInside = Array.IndexOf(building.InnerWalls, (opening.X, opening.Z)) >= 0;
            holes.Add(new HouseModel.Hole(LocalTo(place, opening.X, opening.Z), opening.Kind == OpeningKind.Door, opening.Storey > 0, isInside));
        }
        var innerWalls = new List<Vector3>();
        foreach (var (x, z) in building.InnerWalls) innerWalls.Add(LocalTo(place, x, z));
        return new HouseModel.Layout(holes, innerWalls, building.Stairs is { } stairs ? FlightOf(building, stairs, place) : null, building.HasTerrace);
    }

    private static HouseModel.Flight FlightOf(Building building, Stairs stairs, Transform3D place)
    {
        var cells = new List<Vector3>();
        var rails = new List<(Vector3 From, Vector3 To)>();
        for (var i = 0; i < Stairs.Cells; i++)
        {
            int x = stairs.X + stairs.StepX * i, z = stairs.Z + stairs.StepZ * i;
            var middle = LocalTo(place, x, z);
            cells.Add(middle);
            // A rail wherever somebody upstairs could fall into the hole.
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var isHead = i == Stairs.Cells - 1 && (x + dx, z + dz) == (stairs.HeadX, stairs.HeadZ);
                if (isHead || stairs.Covers(x + dx, z + dz) || building.IsWall(x + dx, z + dz)) continue;
                var (out_, along) = (new Vector3(dx, 0, dz) * 0.5f, new Vector3(dz, 0, dx) * 0.5f);
                var basis = place.Basis.Inverse();
                rails.Add((middle + basis * (out_ - along), middle + basis * (out_ + along)));
            }
        }
        return new HouseModel.Flight(Local(stairs.Bottom), Local(stairs.Top), cells, rails);

        Vector3 Local(System.Numerics.Vector2 point) => place.AffineInverse() * new Vector3(point.X, place.Origin.Y, point.Y);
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
        walls.BuildInto(_walls, _standingWalls);

        bool IsWall(int x, int z) => Is(x, z, Terrain.LowWall);
    }

    /// <summary>Under snow it is winter, and everything is bare.</summary>
    private bool HasLeaves => map.Conditions.Weather != Weather.Snow && map.Scenery != Scenery.Winter;

    private ArrayMesh Tree(int seed, Fineness fineness) => map.Scenery switch
    {
        Scenery.Winter => Evergreens.Spruce(seed, fineness),
        Scenery.Desert => Evergreens.Palm(seed, fineness),
        _ => Nature.Tree(seed, fineness, HasLeaves),
    };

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
            _standingHedges.Add(Scatter.InTiles(_hedges, bushes[i], null, _standingHedges.TileSize, new Detail(Nature.Bush(i + 5, hasLeaves: HasLeaves), 42), new Detail(Nature.Bush(i + 5, Fineness.Coarse, HasLeaves), 85),
                new Detail(Nature.Bush(i + 5, Fineness.Sparse, HasLeaves), 160), new Detail(Nature.Bush(i + 5, Fineness.Outline, HasLeaves), float.PositiveInfinity, false)));
        }
    }

    private void AddTrees()
    {
        const float around = 170;
        var trees = new List<Transform3D>[4];
        for (var i = 0; i < trees.Length; i++) trees[i] = [];
        ForEach(Terrain.Tree, cell => trees[_random.Next(trees.Length)].Add(Upright(cell, 0.85f, 1.15f)));
        // Groups of trees outside of the map, so that the land does not look empty. In a desert it does.
        for (var group = map.Scenery == Scenery.Desert ? 3 : map.Width * map.Depth / 1200 / 4 + 26; group > 0; group--)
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
            _standingTrees.Add(Scatter.InTiles(_trees, trees[i], null, _standingTrees.TileSize, new Detail(Tree(i + 1, Fineness.Fine), HasLeaves || map.Scenery != Scenery.Temperate ? 34 : 55), new Detail(Tree(i + 1, Fineness.Coarse), 125),
                new Detail(Tree(i + 1, Fineness.Sparse), 260), new Detail(Tree(i + 1, Fineness.Outline), float.PositiveInfinity, false)));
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