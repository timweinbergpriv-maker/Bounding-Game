using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The tools to lay out a map by hand. Places are metres from the north-western corner. What is drawn
/// <see cref="Twice"/> also appears on the other half, turned by 180 degrees: so both sides find the same
/// roads, hills and woods, while houses, gardens and trees differ. <see cref="Mirror"/> at the end makes them equal as well. Like the generator it uses no sines or
/// powers, or the map would not be the same on every computer.
/// The order matters: heights, waters, bridges, roads, houses, walls, fields, woods, single trees.
/// </summary>
internal sealed class LandPlan
{
    /// <summary>Free ground around every house, for doors, windows and men who pass.</summary>
    private const int Gap = 2;

    private readonly Draft _draft;
    private readonly Dice _dice;
    private readonly Noise _ragged;
    private readonly List<Bridge> _crossings = [];
    private readonly List<Vector2> _points = [];
    private readonly List<string> _problems = [];
    private Roads? _roads;
    private bool _isTurned;

    public LandPlan(int size, uint seed, Scenery scenery = Scenery.Temperate)
    {
        _draft = new Draft(size, seed) { Scenery = scenery };
        _dice = new Dice(seed, 5);
        _ragged = new Noise(seed ^ 0x91u);
    }

    public Dice Dice => _dice;

    /// <summary>The houses that are drawn from now on look like one of these.</summary>
    public HouseLook[] Looks { get; set; } = [HouseLook.Farmhouse];

    /// <summary>Lays cobbles on the streets around this place, or ice on a lake.</summary>
    public void Cover(Covering covering, float x, float z, float radius) => _draft.Covers.Add(new CoveredArea(At(new(x, z)), radius, covering));

    private Roads Roads => _roads ??= new Roads(_draft, _crossings);

    /// <summary>Draws on both halves.</summary>
    public void Twice(Action draw)
    {
        draw();
        _isTurned = true;
        draw();
        _isTurned = false;
    }

    /// <summary>The height of the land everywhere, before any water has cut into it.</summary>
    public void Shape(Func<Vector2, float> height)
    {
        for (var z = 0; z <= _draft.Size; z++)
            for (var x = 0; x <= _draft.Size; x++)
                _draft.Height(x, z) = height(new Vector2(x, z));
    }

    /// <summary>A river or stream for <see cref="Fill"/>. Its points follow each other from north to south or from west to east.</summary>
    public Watercourse Water(bool isRiver, bool runsSouth, float width, params Vector2[] points) => new(_draft, isRiver, runsSouth, width, points);

    public void Fill(float level, params Watercourse[] waters)
    {
        _draft.WaterLevel = level;
        Landform.Fill(_draft, waters);
        foreach (var water in waters)
            if (water.IsRiver) _crossings.AddRange(water.Crossings(_draft));
    }

    /// <summary>Builds the bridge that is possible closest to the place, and returns its two ends in the order in which one comes to them.</summary>
    public (Vector2 First, Vector2 Second) Bridge(float x, float z)
    {
        var wish = At(new Vector2(x, z));
        var bridge = _crossings.MinBy(site => Vector2.Distance(site.Centre, wish));
        if (Vector2.Distance(bridge.Centre, wish) > 12) throw new InvalidOperationException($"No bridge fits at {wish}.");
        Roads.Build(bridge);
        var along = bridge.RunsAlongX ? new Vector2(bridge.Width / 2f + 1, 0) : new Vector2(0, bridge.Depth / 2f + 1);
        if (_isTurned) along = -along;
        // Whoever draws thinks in the first half, so he gets the ends as they would lie there.
        return (At(bridge.Centre - along), At(bridge.Centre + along));
    }

    /// <summary>A road through the points in gentle bends. It lies evenly in the land: cut into a rise, banked up over a dip.</summary>
    public void Road(float width, params Vector2[] points)
    {
        var course = Bend([.. points.Select(At)]);
        Grade(course, width);
        for (var i = 1; i < course.Count; i++) Roads.Pave(course[i - 1], course[i], width);
    }

    /// <summary>A paved place, such as a market.</summary>
    public void Square(float x, float z, float width, float depth)
    {
        var middle = At(new Vector2(x + width / 2, z + depth / 2));
        for (var line = -depth / 2 + 2; line <= depth / 2 - 2; line += 2)
            Roads.Pave(middle + new Vector2(-width / 2 + 2, line), middle + new Vector2(width / 2 - 2, line), 4);
    }

    /// <summary>Makes the ground in a circle perfectly level, as rows of houses need it. To be called after the roads.</summary>
    public void Flatten(float x, float z, float radius, float height)
    {
        var middle = At(new Vector2(x, z));
        for (var cz = 0; cz <= _draft.Size; cz++)
            for (var cx = 0; cx <= _draft.Size; cx++)
                if (Vector2.Distance(middle, new Vector2(cx, cz)) <= radius) _draft.Height(cx, cz) = height;
    }

    /// <summary>A place to capture. It lies on a road.</summary>
    public void Point(float x, float z) => _points.Add(At(new Vector2(x, z)));

    /// <summary>A house at an exact place, its front door looking along (frontX, frontZ).</summary>
    public void House(int x, int z, int width, int depth, float height, int frontX, int frontZ)
    {
        if (!TryHouse(x, z, width, depth, height, frontX, frontZ)) _problems.Add($"No room for the house at {x}, {z}{(_isTurned ? " on the turned half" : "")}.");
    }

    /// <summary>
    /// Houses on both sides of a street that runs along an axis, each a little different. What finds no room, because
    /// something stands there already, is left out.
    /// </summary>
    /// <param name="gap">Metres between two neighbours, at least and at most.</param>
    /// <param name="setback">Metres from the middle of the street to the front, at least and at most.</param>
    /// <param name="tall">How many of the houses have two storeys, from 0 to 1.</param>
    /// <param name="sides">Both, or only the one in the north or west (-1), or the south or east (1).</param>
    public void Houses(Vector2 from, Vector2 to, (int, int) gap, (int, int) setback, float tall, int sides = 0)
    {
        var runsSouth = MathF.Abs(to.Y - from.Y) > MathF.Abs(to.X - from.X);
        var length = (int)(runsSouth ? to.Y - from.Y : to.X - from.X);
        foreach (var side in (int[])[-1, 1])
        {
            if (sides == -side) continue;
            for (var along = _dice.Whole(0, 3); ;)
            {
                int front = _dice.Whole(8, 13), deep = _dice.Whole(7, 10);
                if (along + front > length) break;
                var height = _dice.Chance(tall) ? 6 : _dice.Chance(0.5f) ? 4 : 4.5f;
                var middle = Vector2.Lerp(from, to, (along + front / 2f) / length);
                // Where something is in the way right at the street, the next metre back may do.
                var first = _dice.Whole(setback.Item1, setback.Item2);
                var isBuilt = false;
                for (var back = first; back <= first + 3 && !isBuilt; back++)
                {
                    var across = (int)(runsSouth ? middle.X : middle.Y) + (side < 0 ? -back - deep : back);
                    var start = (int)(runsSouth ? middle.Y : middle.X) - front / 2;
                    isBuilt = runsSouth ? TryHouse(across, start, deep, front, height, -side, 0) : TryHouse(start, across, front, deep, height, 0, -side);
                }
                along += isBuilt ? front + _dice.Whole(gap.Item1, gap.Item2) : 3;
            }
        }
    }

    /// <summary>
    /// Houses wall to wall along one side of a street, as in an old town. The street may bend, then each house stands a
    /// little further forward or back than the one before. Now and then an alley leads through to the yards. The ground
    /// has to be level there.
    /// </summary>
    /// <param name="street">The middle of the street, from north to south or from west to east.</param>
    /// <param name="from">Where along the street the first house begins, in metres from the northern or western border.</param>
    /// <param name="to">Where the last one ends.</param>
    /// <param name="side">The side of the street: -1 in the north or west, 1 in the south or east.</param>
    /// <param name="setback">Metres from the middle of the street to the fronts.</param>
    /// <param name="deep">Metres from front to back, at least and at most.</param>
    /// <param name="together">How many houses stand between two alleys, at least and at most.</param>
    public void Terrace(Vector2[] street, int from, int to, int side, int setback, (int, int) deep, (int, int) together)
    {
        const int alley = 3;
        var runsSouth = MathF.Abs(street[^1].Y - street[0].Y) > MathF.Abs(street[^1].X - street[0].X);
        var left = _dice.Whole(together.Item1, together.Item2);
        for (var at = from; at + 6 <= to;)
        {
            var front = Math.Min(_dice.Whole(7, 10), to - at);
            var depth = _dice.Whole(deep.Item1, deep.Item2);
            var height = _dice.Chance(0.3f) ? 7.2f : _dice.Chance(0.5f) ? 6.6f : 6;
            // Where the street comes closest to this front.
            var line = side * MathF.Max(side * Across(at), side * Across(at + front));
            var isBuilt = false;
            for (var back = setback; back <= setback + 3 && !isBuilt; back++)
            {
                var across = (int)MathF.Round(line) + (side < 0 ? -back - depth : back);
                isBuilt = runsSouth ? TryHouse(across, at, depth, front, height, -side, 0, isInRow: true) : TryHouse(at, across, front, depth, height, 0, -side, isInRow: true);
            }
            at += isBuilt ? front : 1;
            if (!isBuilt || --left > 0) continue;
            at += alley;
            left = _dice.Whole(together.Item1, together.Item2);
        }

        float Across(float along)
        {
            for (var i = 1; i < street.Length; i++)
            {
                var (a, b) = runsSouth ? (street[i - 1], street[i]) : (new Vector2(street[i - 1].Y, street[i - 1].X), new Vector2(street[i].Y, street[i].X));
                if (along <= b.Y || i == street.Length - 1) return a.X + (b.X - a.X) * Math.Clamp((along - a.Y) / (b.Y - a.Y), 0, 1);
            }
            return 0;
        }
    }

    private bool TryHouse(int x, int z, int width, int depth, float height, int frontX, int frontZ, bool isInRow = false)
    {
        if (_isTurned) (x, z, frontX, frontZ) = (_draft.Size - x - width, _draft.Size - z - depth, -frontX, -frontZ);
        for (var cz = z - Gap; cz < z + depth + Gap; cz++)
        {
            for (var cx = x - Gap; cx < x + width + Gap; cx++)
            {
                var isInside = cx >= x && cx < x + width && cz >= z && cz < z + depth;
                // Neighbours in a row share the line between them.
                if (isInRow && !isInside && (frontZ != 0 ? cz >= z && cz < z + depth : cx >= x && cx < x + width)) continue;
                if (isInRow && !isInside && (cx < x || cx >= x + width) && (cz < z || cz >= z + depth)) continue;
                // The pavement in front may be part of the street.
                if (!_draft.Contains(cx, cz) || _draft[cx, cz] != Terrain.Grass && (isInside || _draft[cx, cz] != Terrain.Road)) return false;
                if (_draft.IsNear(cx, cz, 1, Terrain.Water)) return false;
            }
        }
        var look = Looks.Length == 1 ? Looks[0] : Looks[_dice.Whole(0, Looks.Length - 1)];
        _draft.Put(Sim.Houses.Plan(x, z, width, depth, height, frontX, frontZ, isInRow, hasFlatRoof: look == HouseLook.Adobe) with { Look = look });
        return true;
    }

    /// <summary>To be called after the last house: makes the ground level under all of them.</summary>
    public void Settle() => _draft.LevelBuildings();

    /// <summary>A wall or hedge along the points, with a gate every now and then. It leaves roads and doors free.</summary>
    public void Fence(Terrain kind, params Vector2[] points)
    {
        var passed = 0f;
        for (var i = 1; i < points.Length; i++)
        {
            Vector2 from = At(points[i - 1]), to = At(points[i]);
            var length = Vector2.Distance(from, to);
            for (var at = 0f; at < length; at += 0.5f)
            {
                if ((passed + at) % 14 is > 7 and < 9.5f) continue;
                var place = Vector2.Lerp(from, to, at / length);
                int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
                if (!_draft.IsOpen(x, z) || _draft.IsNear(x, z, 1, Terrain.Building) || _draft.IsNear(x, z, 1, Terrain.Road)) continue;
                _draft[x, z] = kind;
            }
            passed += length;
        }
    }

    /// <summary>A low wall around a basin, also in the middle of a market. It is as good a cover as any.</summary>
    public void Basin(int x, int z, int size)
    {
        for (var row = 0; row < size; row++)
            for (var column = 0; column < size; column++)
                if ((row == 0 || column == 0 || row == size - 1 || column == size - 1) && Cell(new Vector2(x + column, z + row)) is var (cx, cz)) _draft[cx, cz] = Terrain.LowWall;
    }

    /// <summary>Gives some of the houses that stand so far a yard or garden, up to so many metres deep.</summary>
    public void Gardens(float share, int deepest)
    {
        foreach (var house in _draft.Buildings.ToList())
        {
            if (!_dice.Chance(share)) continue;
            int left = house.X - _dice.Whole(3, deepest), top = house.Z - _dice.Whole(3, deepest);
            int right = house.X + house.Width + _dice.Whole(2, deepest - 1), bottom = house.Z + house.Depth + _dice.Whole(2, deepest - 1);
            var kind = _dice.Chance(0.6f) ? Terrain.LowWall : Terrain.Hedge;
            var hasTrees = _dice.Chance(0.45f);
            // The house is already where it belongs, whichever half is being drawn.
            var isTurned = _isTurned;
            _isTurned = false;
            Fence(kind, new(left, top), new(right, top), new(right, bottom), new(left, bottom), new(left, top));
            _isTurned = isTurned;
            if (!hasTrees) continue;
            for (var z = top + 3; z < bottom - 1; z += 5)
                for (var x = left + 3; x < right - 1; x += 5)
                    if (_dice.Chance(0.6f)) _draft.Plant(x, z, Terrain.Tree);
        }
    }

    /// <summary>A field of corn inside the outline. Roads, houses and water stay free.</summary>
    public void Field(params Vector2[] outline) => Inside(outline, (x, z, depth) =>
    {
        if (depth > 0 && _draft[x, z] == Terrain.Grass && _draft.RoadDistance(x, z) >= 1.5f && _draft.WaterDistance(x, z) >= 13
            && !_draft.IsNear(x, z, 3, Terrain.Building)) _draft[x, z] = Terrain.Field;
    });

    /// <summary>A wood with a ragged edge, overgrown at its border and with thickets inside.</summary>
    /// <param name="density">1 for a dense wood, less for one that lets more light in.</param>
    public void Wood(float density, params Vector2[] outline)
    {
        Inside(outline, (x, z, depth) =>
        {
            if (depth + 7 * _ragged.Layered(x / 22f, z / 22f, 2) <= 0) return;
            // One tree at most in every square of four metres, somewhere in it.
            if (x % 4 == 1 && z % 4 == 1 && _dice.Chance(0.92f * density)) _draft.Plant(x + _dice.Whole(0, 2), z + _dice.Whole(0, 2), Terrain.Tree);
            var isEdge = depth < 5;
            if (_ragged.At(x / 5f + 50, z / 5f) > (isEdge ? 0.35f : 0.6f) && _dice.Chance(0.4f * density)) _draft.Plant(x, z, Terrain.Hedge);
            else if (_draft[x, z] == Terrain.Field) _draft[x, z] = Terrain.Grass;
        });
    }

    /// <summary>Fruit trees in rows.</summary>
    public void Orchard(int x, int z, int width, int depth)
    {
        for (var row = 0; row <= depth; row += 7)
            for (var column = 0; column <= width; column += 7)
                if (_dice.Chance(0.9f) && Cell(new Vector2(x + column, z + row)) is var (cx, cz)) _draft.Plant(cx, cz, Terrain.Tree);
    }

    /// <summary>Trees along the points, with bushes between some of them if wanted.</summary>
    public void Trees(float apart, bool hasBushes, params Vector2[] points)
    {
        for (var i = 1; i < points.Length; i++)
        {
            Vector2 from = At(points[i - 1]), to = At(points[i]);
            var length = Vector2.Distance(from, to);
            for (var at = 0f; at < length; at += apart * _dice.Between(0.85f, 1.2f))
            {
                Set(at, Terrain.Tree);
                if (!hasBushes || !_dice.Chance(0.6f)) continue;
                for (var step = 1.5f; step < apart - 1; step += 0.8f) Set(at + step, Terrain.Hedge);
            }

            void Set(float at, Terrain plant)
            {
                var place = Vector2.Lerp(from, to, MathF.Min(1, at / length)) + new Vector2(_dice.Between(-0.9f, 0.9f), _dice.Between(-0.9f, 0.9f));
                int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
                if (_draft.Contains(x, z)) _draft.Plant(x, z, plant);
            }
        }
    }

    /// <summary>Alders and bushes along all waters, thick in some places and missing in others.</summary>
    /// <param name="keepsClear">Where nothing grows, such as a quay.</param>
    public void Banks(Func<Vector2, bool>? keepsClear = null)
    {
        for (var z = 0; z < _draft.Size; z++)
        {
            for (var x = 0; x < _draft.Size; x++)
            {
                if (_draft.WaterDistance(x, z) > 18 || !_draft.IsNear(x, z, 4, Terrain.Water) && !_draft.IsNear(x, z, 3, Terrain.Shallows)) continue;
                if (_ragged.At(x / 9f + 40, z / 9f) < 0.1f || keepsClear?.Invoke(new Vector2(x, z)) == true) continue;
                if (_dice.Chance(0.05f)) _draft.Plant(x, z, Terrain.Tree);
                else if (_dice.Chance(0.1f)) _draft.Plant(x, z, Terrain.Hedge);
            }
        }
    }

    /// <summary>
    /// Clears away what nobody would leave like that: corn right at a tree, a wall or a hedge, fences that cross
    /// and fences that go on behind a house as if it were not there.
    /// To be called when all is drawn, before the halves are made the same.
    /// </summary>
    public void Tidy()
    {
        for (var z = 0; z < _draft.Size; z++)
        {
            for (var x = 0; x < _draft.Size; x++)
            {
                if (IsFence(x, z) && (IsFence(x - 1, z) || IsFence(x + 1, z)) && (IsFence(x, z - 1) || IsFence(x, z + 1))
                    && Around(x, z) > 2) _draft[x, z] = Terrain.Grass;
                if (_draft[x, z] != Terrain.Field) continue;
                if (_draft.IsNear(x, z, 2, Terrain.Tree) || _draft.IsNear(x, z, 1, Terrain.Hedge) || _draft.IsNear(x, z, 1, Terrain.LowWall)) _draft[x, z] = Terrain.Grass;
            }
        }

        foreach (var house in _draft.Buildings)
        {
            int right = house.X + house.Width, bottom = house.Z + house.Depth;
            for (var z = house.Z; z < bottom; z++)
                if (Runs(house.X - 1, z, -1, 0) && Runs(right, z, 1, 0)) Clear(right, z, 1, 0);
            for (var x = house.X; x < right; x++)
                if (Runs(x, house.Z - 1, 0, -1) && Runs(x, bottom, 0, 1)) Clear(x, bottom, 0, 1);
        }

        // Whether a single fence leads straight away from the wall, a gap of two metres does not count.
        bool Runs(int x, int z, int stepX, int stepZ)
        {
            for (var i = 1; i <= 4; i++)
            {
                if (i >= 2 && !IsFence(x + stepX * i, z + stepZ * i)) return false;
                if (i <= 3 && (IsFence(x + stepX * i + stepZ, z + stepZ * i + stepX) || IsFence(x + stepX * i - stepZ, z + stepZ * i - stepX))) return false;
            }
            return true;
        }

        void Clear(int x, int z, int stepX, int stepZ)
        {
            for (var i = 0; i < 2 || IsFence(x + stepX * i, z + stepZ * i); i++)
                if (IsFence(x + stepX * i, z + stepZ * i)) _draft[x + stepX * i, z + stepZ * i] = Terrain.Grass;
        }

        int Around(int x, int z) => (IsFence(x - 1, z) ? 1 : 0) + (IsFence(x + 1, z) ? 1 : 0) + (IsFence(x, z - 1) ? 1 : 0) + (IsFence(x, z + 1) ? 1 : 0);
        bool IsFence(int x, int z) => _draft.Contains(x, z) && _draft[x, z] is Terrain.LowWall or Terrain.Hedge;
    }

    /// <summary>
    /// Makes one half the same as the other, turned around the middle: ground, heights, bridges and houses to the last cell.
    /// Even a hedge or a house that stands better on one side shows in who wins. To be called when all is drawn.
    /// </summary>
    /// <param name="fromWest">Whether the western half is taken over instead of the northern one. A house may only stand across the line between them if another one faces it.</param>
    public void Mirror(bool fromWest = false)
    {
        var size = _draft.Size;
        var half = size / 2f;
        bool IsFirst(float x, float z) => fromWest ? x < half || x == half && z < half : z < half || z == half && x < half;

        var houses = new List<Building>();
        foreach (var house in _draft.Buildings)
        {
            float x = house.X + house.Width / 2f, z = house.Z + house.Depth / 2f;
            if ((fromWest ? house.X < half && house.X + house.Width > half : house.Z < half && house.Z + house.Depth > half)
                && !_draft.Buildings.Exists(other => (other.X, other.Z, other.Width, other.Depth) == (size - house.X - house.Width, size - house.Z - house.Depth, house.Width, house.Depth)))
                _problems.Add($"The house at {house.X}, {house.Z} stands across the middle.");
            if (IsFirst(x, z))
            {
                var twin = Sim.Houses.Turned(house, size, size);
                // What faces each other across the middle may look different, such as a church and a town hall.
                var before = _draft.Buildings.Find(other => (other.X, other.Z, other.Width, other.Depth) == (twin.X, twin.Z, twin.Width, twin.Depth));
                houses.AddRange([house, before is null ? twin : twin with { Look = before.Look }]);
            }
        }
        _draft.Buildings.Clear();
        _draft.Buildings.AddRange(houses);

        var bridges = _draft.Bridges.Where(bridge => IsFirst(bridge.Centre.X, bridge.Centre.Y)).ToList();
        _draft.Bridges.Clear();
        foreach (var bridge in bridges)
            _draft.Bridges.AddRange([bridge, new Bridge(size - bridge.X - bridge.Width, size - bridge.Z - bridge.Depth, bridge.Width, bridge.Depth)]);

        for (var z = 0; z < size; z++)
            for (var x = 0; x < size; x++)
                if (IsFirst(x + 0.5f, z + 0.5f)) _draft[size - 1 - x, size - 1 - z] = _draft[x, z];
        for (var z = 0; z <= size; z++)
            for (var x = 0; x <= size; x++)
                if (IsFirst(x, z)) _draft.Height(size - x, size - z) = _draft.Height(x, z);
    }

    /// <summary>The finished map. Throws when something that was to stand at an exact place found no room there.</summary>
    public GameMap ToMap()
    {
        if (_problems.Count > 0) throw new InvalidOperationException(string.Join('\n', _problems));
        var map = _draft.ToMap();
        map.CapturePoints.AddRange(_points);
        return map;
    }

    /// <summary>Rises from 0 to 1 while the value goes from the first to the second limit.</summary>
    public static float Ease(float value, float from, float to)
    {
        var share = Math.Clamp((value - from) / (to - from), 0, 1);
        return share * share * (3 - 2 * share);
    }

    /// <summary>Metres from the place to the line through the points.</summary>
    public static float Distance(Vector2 p, params ReadOnlySpan<Vector2> points)
    {
        var least = float.MaxValue;
        for (var i = 1; i < points.Length; i++)
        {
            var along = points[i] - points[i - 1];
            var share = Math.Clamp(Vector2.Dot(p - points[i - 1], along) / along.LengthSquared(), 0, 1);
            least = MathF.Min(least, Vector2.Distance(p, points[i - 1] + along * share));
        }
        return least;
    }

    private Vector2 At(Vector2 p) => _isTurned ? new Vector2(_draft.Size, _draft.Size) - p : p;

    private (int X, int Z)? Cell(Vector2 place)
    {
        var p = At(place);
        int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Y);
        return _draft.Contains(x, z) ? (x, z) : null;
    }

    /// <summary>Visits the cells in the outline and up to ten metres around it, with the metres to its edge, below 0 outside.</summary>
    private void Inside(Vector2[] outline, Action<int, int, float> visit)
    {
        const int around = 10;
        Vector2[] corners = [.. outline.Select(At)];
        Vector2[] ring = [.. corners, corners[0]];
        Vector2 least = corners.Aggregate(Vector2.Min), most = corners.Aggregate(Vector2.Max);
        for (var z = Math.Max(1, (int)least.Y - around); z < Math.Min(_draft.Size - 3, most.Y + around); z++)
        {
            for (var x = Math.Max(1, (int)least.X - around); x < Math.Min(_draft.Size - 3, most.X + around); x++)
            {
                var place = new Vector2(x + 0.5f, z + 0.5f);
                var isInside = false;
                for (var i = 1; i < ring.Length; i++)
                {
                    Vector2 a = ring[i - 1], b = ring[i];
                    if (a.Y > place.Y != b.Y > place.Y && place.X < a.X + (b.X - a.X) * (place.Y - a.Y) / (b.Y - a.Y)) isInside = !isInside;
                }
                var toEdge = Distance(place, ring);
                if (isInside || toEdge < around) visit(x, z, isInside ? toEdge : -toEdge);
            }
        }
    }

    /// <summary>Points about two metres apart on a smooth line through the given ones.</summary>
    private static List<Vector2> Bend(Vector2[] points)
    {
        var course = new List<Vector2> { points[0] };
        for (var i = 1; i < points.Length; i++)
        {
            Vector2 a = points[i - 1], b = points[i], before = i > 1 ? points[i - 2] : a, after = i + 1 < points.Length ? points[i + 1] : b;
            var length = Vector2.Distance(a, b);
            // Bends keep to the length of their own stretch, or a short one next to a long one would swing out.
            Vector2 leaving = Direction(b - before) * length, arriving = Direction(after - a) * length;
            var steps = Math.Max(1, (int)(length / 2));
            for (var step = 1; step <= steps; step++)
            {
                float t = step / (float)steps, u = 1 - t;
                course.Add(a * (u * u * (1 + 2 * t)) + b * (t * t * (1 + 2 * u)) + leaving * (t * u * u) - arriving * (t * t * u));
            }
        }
        return course;

        static Vector2 Direction(Vector2 v) => v == Vector2.Zero ? v : v / v.Length();
    }

    private void Grade(List<Vector2> course, float width)
    {
        const float verge = 7;
        const int reach = 8;
        float[] before = [.. course.Select(_draft.HeightAt)];
        var level = new float[before.Length];
        for (var i = 0; i < level.Length; i++)
        {
            // The ends stay as they are, so that the next road joins on.
            var span = Math.Min(reach, Math.Min(i, level.Length - 1 - i));
            for (var other = i - span; other <= i + span; other++) level[i] += before[other] / (2 * span + 1);
        }
        var nearest = new Dictionary<(int X, int Z), (float Distance, float Level)>();
        var far = width / 2 + verge;
        for (var i = 0; i < course.Count; i++)
        {
            var p = course[i];
            for (var z = Math.Max(0, (int)(p.Y - far)); z <= Math.Min(_draft.Size, (int)(p.Y + far) + 1); z++)
            {
                for (var x = Math.Max(0, (int)(p.X - far)); x <= Math.Min(_draft.Size, (int)(p.X + far) + 1); x++)
                {
                    var distance = Vector2.Distance(p, new Vector2(x, z));
                    if (distance < far && (!nearest.TryGetValue((x, z), out var known) || distance < known.Distance)) nearest[(x, z)] = (distance, level[i]);
                }
            }
        }
        foreach (var ((x, z), (distance, wanted)) in nearest)
        {
            // Banks and bridges stay as the water has made them, and older roads as they lie.
            var share = (1 - Ease(distance, width / 2 + 1, far)) * Ease(_draft.WaterDistance(x, z), 14, 26);
            if (x < _draft.Size && z < _draft.Size && _draft.RoadDistance(x, z) <= 0) continue;
            _draft.Height(x, z) += (wanted - _draft.Height(x, z)) * share;
        }
    }
}
