using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Everything that grows. What the streets, waters and settlements leave free is divided into parcels, and
/// each of them is one thing as a whole: a wood, a field, a meadow, an orchard or land that lies fallow. Hedges
/// and rows of trees stand on the lines between them. So nothing ends up in the middle of something else.
/// </summary>
internal sealed class Countryside(Draft draft)
{
    private const int TreeSpacing = 4;

    /// <summary>Metres that stay free around houses and their yards.</summary>
    private const float HomeRoom = 5;

    /// <summary>Cells that are worth working. Whatever is smaller stays grass.</summary>
    private const int LeastParcel = 350;

    private readonly Dice _dice = new(draft.Seed, 3);
    private readonly Noise _woods = new(draft.Seed ^ 0x81u);
    private readonly Noise _thickets = new(draft.Seed ^ 0x82u);
    private readonly float[] _woodDepth = new float[draft.Size * draft.Size];

    /// <summary>Metres to the nearest house or yard.</summary>
    private readonly float[] _homeDistance = new float[draft.Size * draft.Size];

    /// <summary>The number of the parcel a cell belongs to, counted from 1. 0 for land that belongs to none.</summary>
    private readonly int[] _parcelOf = new int[draft.Size * draft.Size];

    private readonly List<Parcel> _parcels = [new([], Use.Meadow, Vector2.UnitX)];
    private readonly List<Line> _lines = [];

    private enum Use
    {
        Meadow,
        Field,
        Wood,
        Orchard,
        Fallow,
    }

    /// <param name="Turn">The direction its longer or shorter side follows.</param>
    private sealed record Parcel(List<int> Cells, Use Use, Vector2 Turn);

    /// <summary>A line between parcels, of land that belongs to the block with the given number.</summary>
    private sealed record Line(Vector2 A, Vector2 B, int Block);

    public void Grow()
    {
        MeasureHomes();
        PlaceWoods();
        var blocks = FindBlocks();
        PlantWoods();
        PlantFields();
        PlantLines(blocks);
        PlantOrchards();
        PlantMeadows();
        PlantBanks();
        PlantAvenues();
        ClearFieldEdges();
    }

    private void MeasureHomes()
    {
        for (var z = 0; z < draft.Size; z++)
        {
            for (var x = 0; x < draft.Size; x++)
            {
                var isHome = draft.IsYard(x, z) || draft[x, z] == Terrain.Building || draft[x, z] is Terrain.LowWall or Terrain.Hedge && !draft.IsNear(x, z, 1, Terrain.Road);
                _homeDistance[Index(x, z)] = isHome ? 0 : float.MaxValue;
            }
        }
        Spread(_homeDistance);
    }

    /// <summary>
    /// Spreads the woods over the map, as many on one half as on the other. Each looks for the place
    /// with the most room between the woods and settlements that are already there.
    /// </summary>
    private void PlaceWoods()
    {
        var usual = draft.Settings.WoodSize switch { WoodSize.Small => 19f, WoodSize.Medium => 34f, _ => 58f };
        // A small map has no room for a large wood.
        usual = MathF.Min(usual, draft.Size * 0.17f);
        var woods = new List<(Vector2 Centre, float Radius)>();
        var isWest = _dice.Chance(0.5f);
        for (var i = 0; i < draft.Settings.Woods; i++, isWest = !isWest)
        {
            var radius = usual * _dice.Between(0.75f, 1.25f);
            var best = Vector2.Zero;
            var most = float.MinValue;
            for (var attempt = 0; attempt < 24; attempt++)
            {
                var place = new Vector2(_dice.Between(0.02f, 0.5f), _dice.Between(0.02f, 0.98f)) * draft.Size;
                if (!isWest) place.X = draft.Size - place.X;
                var room = MathF.Min(1.5f * usual, draft.WaterDistanceAt(place));
                foreach (var site in draft.Sites) room = MathF.Min(room, Vector2.Distance(site.Centre, place) - site.Radius - radius * 0.7f);
                foreach (var wood in woods) room = MathF.Min(room, Vector2.Distance(wood.Centre, place) - wood.Radius - radius);
                if (room <= most) continue;
                (best, most) = (place, room);
            }
            woods.Add((best, radius));
        }
        foreach (var (centre, radius) in woods)
        {
            var reach = radius * 1.5f;
            for (var z = Math.Max(0, (int)(centre.Y - reach)); z < Math.Min(draft.Size, centre.Y + reach); z++)
            {
                for (var x = Math.Max(0, (int)(centre.X - reach)); x < Math.Min(draft.Size, centre.X + reach); x++)
                {
                    var depth = 1 - Vector2.Distance(centre, new Vector2(x, z)) / radius + 0.55f * _woods.Layered(x / 30f, z / 30f, 3);
                    ref var known = ref _woodDepth[Index(x, z)];
                    known = MathF.Max(known, depth);
                }
            }
        }
    }

    /// <summary>
    /// Finds the land between the streets, waters and settlements and divides each block of it by itself, along
    /// lines that follow its streets. Returns the number of the block for every cell, 0 for what belongs to none.
    /// </summary>
    private int[] FindBlocks()
    {
        var blocks = new int[_parcelOf.Length];
        var number = 0;
        for (var start = 0; start < blocks.Length; start++)
        {
            if (blocks[start] != 0 || !IsLand(start)) continue;
            var cells = Flood(start, blocks, ++number, IsLand);
            if (cells.Count < LeastParcel) continue;
            Divide(cells, DirectionOf(cells), number);
        }
        return blocks;

        bool IsLand(int cell)
        {
            int x = cell % draft.Size, z = cell / draft.Size;
            return draft[x, z] == Terrain.Grass && draft.RoadDistance(x, z) >= 2 && draft.WaterDistance(x, z) >= 13 && _homeDistance[cell] >= HomeRoom;
        }
    }

    /// <summary>The direction of the streets around a block, or any where there are none. At most 45 degrees away from the axes.</summary>
    private Vector2 DirectionOf(List<int> cells)
    {
        var sum = Vector2.Zero;
        foreach (var cell in cells)
        {
            int x = cell % draft.Size, z = cell / draft.Size;
            if (draft.RoadDistance(x, z) > 4 || x == 0 || z == 0 || x == draft.Size - 1 || z == draft.Size - 1) continue;
            var away = new Vector2(draft.RoadDistance(x + 1, z) - draft.RoadDistance(x - 1, z), draft.RoadDistance(x, z + 1) - draft.RoadDistance(x, z - 1));
            if (away.LengthSquared() < 0.1f) continue;
            // Four times the angle is the same for all four sides of a rectangle.
            sum += Double(Double(Vector2.Normalize(away)));
        }
        return sum.LengthSquared() < 100 ? _dice.SlightTurn() : Halve(Halve(Vector2.Normalize(sum)));

        static Vector2 Double(Vector2 v) => new(v.X * v.X - v.Y * v.Y, 2 * v.X * v.Y);
        static Vector2 Halve(Vector2 v) => new(MathF.Sqrt(MathF.Max(0, 1 + v.X) / 2), MathF.Sqrt(MathF.Max(0, 1 - v.X) / 2) * (v.Y < 0 ? -1 : 1));
    }

    /// <summary>Parcels as they are inherited: halved again and again. Along the edge of a wood they are smaller.</summary>
    private void Divide(List<int> cells, Vector2 turn, int block)
    {
        Vector2 least = new(float.MaxValue), most = new(float.MinValue);
        var wooded = 0;
        foreach (var cell in cells)
        {
            var place = Inside(cell);
            least = Vector2.Min(least, place);
            most = Vector2.Max(most, place);
            if (IsWooded(cell)) wooded++;
        }
        var extent = most - least;
        var isWide = extent.X > extent.Y;
        var length = MathF.Max(extent.X, extent.Y);
        var isMixed = wooded > cells.Count * 0.12f && wooded < cells.Count * 0.88f;
        if (length < (isMixed ? 30 : _dice.Between(65, 120)) || cells.Count < 2 * LeastParcel)
        {
            Settle(cells, wooded, turn);
            return;
        }
        var cut = (isWide ? least.X : least.Y) + length * _dice.Between(0.38f, 0.62f);
        List<int> first = [], second = [];
        foreach (var cell in cells)
        {
            var place = Inside(cell);
            ((isWide ? place.X : place.Y) < cut ? first : second).Add(cell);
        }
        if (first.Count > 0) Divide(first, turn, block);
        if (second.Count > 0) Divide(second, turn, block);
        _lines.Add(isWide
            ? new(ToMap(new(cut, least.Y), turn), ToMap(new(cut, most.Y), turn), block)
            : new(ToMap(new(least.X, cut), turn), ToMap(new(most.X, cut), turn), block));

        Vector2 Inside(int cell)
        {
            var place = new Vector2(cell % draft.Size + 0.5f, cell / draft.Size + 0.5f);
            return new Vector2(Vector2.Dot(place, turn), place.Y * turn.X - place.X * turn.Y);
        }
    }

    private bool IsWooded(int cell) => _woodDepth[cell] > 0 && draft.SettlementDistance(cell % draft.Size, cell / draft.Size) > 1.05f;

    private static Vector2 ToMap(Vector2 p, Vector2 turn) => new(p.X * turn.X - p.Y * turn.Y, p.X * turn.Y + p.Y * turn.X);

    /// <summary>Decides what becomes of a parcel.</summary>
    private void Settle(List<int> cells, int wooded, Vector2 turn)
    {
        var cropShare = draft.Settings.Fields switch { Amount.None => 0, Amount.Little => 0.2f, Amount.Medium => 0.5f, _ => 0.8f };
        var isAtHome = cells.Exists(cell => _homeDistance[cell] < 12);
        Use use;
        if (wooded * 2 > cells.Count) use = Use.Wood;
        else if (cells.Count < LeastParcel) use = Use.Meadow;
        else if (isAtHome && cells.Count < 2200 && _dice.Chance(0.4f)) use = Use.Orchard;
        else if (_dice.Chance(cropShare)) use = Use.Field;
        else use = _dice.Chance(0.2f) ? Use.Fallow : Use.Meadow;
        foreach (var cell in cells) _parcelOf[cell] = _parcels.Count;
        _parcels.Add(new(cells, use, turn));
    }

    private Use UseOf(int cell) => _parcels[_parcelOf[cell]].Use;

    private void PlantWoods()
    {
        // Metres from the edge, where woods that touch are one.
        var depth = new float[_parcelOf.Length];
        for (var cell = 0; cell < depth.Length; cell++) depth[cell] = UseOf(cell) == Use.Wood ? float.MaxValue : 0;
        Spread(depth);
        for (var z = 1; z < draft.Size - TreeSpacing; z += TreeSpacing)
        {
            for (var x = 1; x < draft.Size - TreeSpacing; x += TreeSpacing)
            {
                int tx = x + _dice.Whole(0, 2), tz = z + _dice.Whole(0, 2);
                if (IsInside(tx, tz) && _dice.Chance(0.92f)) Plant(tx, tz, Terrain.Tree);
            }
        }
        for (var z = 0; z < draft.Size; z++)
        {
            for (var x = 0; x < draft.Size; x++)
            {
                if (!IsInside(x, z)) continue;
                // The edge of a wood gets light and is overgrown, inside there are thickets.
                var isEdge = depth[Index(x, z)] < 5;
                if (_thickets.At(x / 5f, z / 5f) > (isEdge ? 0.3f : 0.6f) && _dice.Chance(0.4f)) Plant(x, z, Terrain.Hedge);
            }
        }

        // Nobody mows right up to the trunks: the edge moves in and out by a few metres.
        bool IsInside(int x, int z) => depth[Index(x, z)] is > 0 and var metres && metres > 2.5f + 3 * _woods.At(x / 9f + 30, z / 9f);
    }

    /// <summary>Sows the fields. Their corners are round and they have no narrow tips, since a plough has to turn.</summary>
    private void PlantFields()
    {
        const float margin = 2;
        const float turning = 6;
        var depth = new float[_parcelOf.Length];
        for (var z = 0; z < draft.Size; z++)
        {
            for (var x = 0; x < draft.Size; x++)
            {
                var parcel = _parcelOf[Index(x, z)];
                var isInner = _parcels[parcel].Use == Use.Field && parcel != 0 && Is(x - 1, z) && Is(x + 1, z) && Is(x, z - 1) && Is(x, z + 1);
                depth[Index(x, z)] = isInner ? float.MaxValue : 0;

                // A field at the border of the map goes on beyond it.
                bool Is(int nx, int nz) => !draft.Contains(nx, nz) || _parcelOf[Index(nx, nz)] == parcel;
            }
        }
        Spread(depth);
        var fromCore = new float[depth.Length];
        for (var cell = 0; cell < depth.Length; cell++) fromCore[cell] = depth[cell] >= turning ? 0 : float.MaxValue;
        Spread(fromCore);

        var seen = new int[depth.Length];
        for (var start = 0; start < depth.Length; start++)
        {
            if (seen[start] != 0 || !IsSown(start)) continue;
            var cells = Flood(start, seen, 1, IsSown);
            if (cells.Count < LeastParcel) continue;
            foreach (var cell in cells) draft[cell % draft.Size, cell / draft.Size] = Terrain.Field;
        }

        bool IsSown(int cell) => depth[cell] >= margin && fromCore[cell] <= turning - margin;
    }

    /// <summary>Hedges and rows of trees on many of the lines between the parcels, with gaps to drive through.</summary>
    private void PlantLines(int[] blocks)
    {
        var share = draft.Settings.Hedges switch { Amount.None => 0, Amount.Little => 0.25f, Amount.Medium => 0.55f, _ => 0.85f };
        foreach (var line in _lines)
        {
            if (!_dice.Chance(share)) continue;
            var length = Vector2.Distance(line.A, line.B);
            var along = (line.B - line.A) / length;
            var kind = _dice.Next();
            var gap = _dice.Between(12, 40);
            for (float at = 0; at < length;)
            {
                if (at > gap)
                {
                    // Now and then a longer piece is missing.
                    at += _dice.Chance(0.2f) ? _dice.Between(12, 30) : 4;
                    gap = at + _dice.Between(25, 60);
                    continue;
                }
                if (kind < 0.4f)
                {
                    PlantAt(at, 0, Terrain.Hedge);
                    at += 0.5f;
                    continue;
                }
                PlantAt(at, _dice.Between(-0.9f, 0.9f), Terrain.Tree);
                if (kind < 0.75f && _dice.Chance(0.6f))
                    for (var step = 1.5f; step < 3.2f; step += 0.8f) PlantAt(at + step, _dice.Between(-0.7f, 0.7f), Terrain.Hedge);
                at += _dice.Between(3.5f, 5.5f);
            }

            void PlantAt(float at, float aside, Terrain plant)
            {
                var side = new Vector2(-along.Y, along.X);
                var place = line.A + along * at;
                // A wood has its own edge.
                if (IsWood(place + side * 3) || IsWood(place - side * 3)) return;
                place += side * aside;
                int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
                if (draft.Contains(x, z) && blocks[Index(x, z)] == line.Block) Plant(x, z, plant);
            }
        }

        bool IsWood(Vector2 p)
        {
            int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Y);
            return draft.Contains(x, z) && UseOf(Index(x, z)) == Use.Wood;
        }
    }

    /// <summary>Fruit trees in rows on parcels close to the houses.</summary>
    private void PlantOrchards()
    {
        const float apart = 7;
        foreach (var parcel in _parcels)
        {
            if (parcel.Use != Use.Orchard) continue;
            foreach (var cell in parcel.Cells)
            {
                int x = cell % draft.Size, z = cell / draft.Size;
                var place = new Vector2(x + 0.5f, z + 0.5f);
                float row = Vector2.Dot(place, parcel.Turn) / apart, column = (place.Y * parcel.Turn.X - place.X * parcel.Turn.Y) / apart;
                var knot = ToMap(new Vector2(MathF.Floor(row) + 0.5f, MathF.Floor(column) + 0.5f) * apart, parcel.Turn);
                if ((int)MathF.Floor(knot.X) != x || (int)MathF.Floor(knot.Y) != z || !_dice.Chance(0.88f)) continue;
                if (!draft.IsNear(x, z, 2, Terrain.Hedge) && !draft.IsNear(x, z, 3, Terrain.Tree)) Plant(x, z, Terrain.Tree);
            }
        }
    }

    /// <summary>Single trees and bushes on meadows and commons, and scrub where nobody has worked for years.</summary>
    private void PlantMeadows()
    {
        for (var z = 1; z < draft.Size - 1; z++)
        {
            for (var x = 1; x < draft.Size - 1; x++)
            {
                var cell = Index(x, z);
                if (draft.WaterDistance(x, z) < 13) continue;
                if (UseOf(cell) == Use.Fallow)
                {
                    var growth = _thickets.At(x / 8f + 20, z / 8f + 70);
                    if (growth > 0.38f && _dice.Chance(0.5f)) Plant(x, z, Terrain.Hedge);
                    else if (growth > 0.1f && _dice.Chance(0.012f)) Plant(x, z, Terrain.Tree);
                }
                else if (UseOf(cell) == Use.Meadow && _dice.Chance(0.0011f) && !draft.IsNear(x, z, 4, Terrain.Field))
                {
                    Plant(x, z, Terrain.Tree);
                    for (var bushes = _dice.Whole(0, 4); bushes > 0; bushes--) Plant(x + _dice.Whole(-2, 2), z + _dice.Whole(-2, 2), Terrain.Hedge);
                }
            }
        }
    }

    private void PlantBanks()
    {
        if (draft.Settings.Rivers + draft.Settings.Streams == 0) return;
        for (var z = 0; z < draft.Size; z++)
        {
            for (var x = 0; x < draft.Size; x++)
            {
                if (draft.WaterDistance(x, z) > 13 || !draft.IsNear(x, z, 4, Terrain.Water) && !draft.IsNear(x, z, 3, Terrain.Shallows)) continue;
                if (_thickets.At(x / 9f + 40, z / 9f) < 0.1f) continue;
                if (_dice.Chance(0.05f)) Plant(x, z, Terrain.Tree);
                else if (_dice.Chance(0.1f)) Plant(x, z, Terrain.Hedge);
            }
        }
    }

    /// <summary>Single trees along the roads, on some stretches only.</summary>
    private void PlantAvenues()
    {
        for (var z = 2; z < draft.Size - 2; z++)
            for (var x = 2; x < draft.Size - 2; x++)
                if (draft.RoadDistance(x, z) is > 1.5f and < 2.5f && _thickets.At(x / 70f, z / 70f + 90) > 0.15f
                    && _homeDistance[Index(x, z)] > 8 && !draft.IsNear(x, z, 6, Terrain.Tree)) Plant(x, z, Terrain.Tree);
    }

    /// <summary>Nothing is sown under trees or against a hedge.</summary>
    private void ClearFieldEdges()
    {
        for (var z = 0; z < draft.Size; z++)
            for (var x = 0; x < draft.Size; x++)
                if (draft[x, z] == Terrain.Field && (draft.IsNear(x, z, 2, Terrain.Tree) || draft.IsNear(x, z, 1, Terrain.Hedge) || draft.IsNear(x, z, 1, Terrain.LowWall))) draft[x, z] = Terrain.Grass;
    }

    /// <summary>Plants on open ground, but not in a yard, on a street, close to a house or against a wall.</summary>
    private void Plant(int x, int z, Terrain plant)
    {
        if (!draft.IsOpen(x, z) || draft.IsYard(x, z) || draft.IsNear(x, z, 1, Terrain.LowWall)) return;
        if (plant == Terrain.Tree && draft.IsNear(x, z, 3, Terrain.Building)) return;
        draft.Plant(x, z, plant);
    }

    private int Index(int x, int z) => z * draft.Size + x;

    /// <summary>Gives the cell and all that hang together with it the number, and returns them.</summary>
    private List<int> Flood(int start, int[] numbers, int number, Func<int, bool> belongs)
    {
        var cells = new List<int> { start };
        numbers[start] = number;
        for (var next = 0; next < cells.Count; next++)
        {
            int x = cells[next] % draft.Size, z = cells[next] / draft.Size;
            Visit(x - 1, z);
            Visit(x + 1, z);
            Visit(x, z - 1);
            Visit(x, z + 1);
        }
        return cells;

        void Visit(int x, int z)
        {
            if (!draft.Contains(x, z) || numbers[Index(x, z)] != 0 || !belongs(Index(x, z))) return;
            numbers[Index(x, z)] = number;
            cells.Add(Index(x, z));
        }
    }

    /// <summary>Fills in the metres to the nearest cell that has 0, a little too long in some directions.</summary>
    private void Spread(float[] metres)
    {
        var size = draft.Size;
        for (var z = 0; z < size; z++)
            for (var x = 0; x < size; x++) Pull(x, z, -1);
        for (var z = size - 1; z >= 0; z--)
            for (var x = size - 1; x >= 0; x--) Pull(x, z, 1);

        void Pull(int x, int z, int step)
        {
            ref var here = ref metres[z * size + x];
            if (here == 0) return;
            if (x + step >= 0 && x + step < size) here = MathF.Min(here, metres[z * size + x + step] + 1);
            if (z + step < 0 || z + step >= size) return;
            for (var side = -1; side <= 1; side++)
                if (x + side >= 0 && x + side < size) here = MathF.Min(here, metres[(z + step) * size + x + side] + (side == 0 ? 1 : 1.414f));
        }
    }
}
