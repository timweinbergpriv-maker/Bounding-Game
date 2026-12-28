using System.Numerics;

namespace Bounding.Sim;

/// <summary>Everything that grows: woods, fields with their hedges and rows of trees, avenues and river banks.</summary>
internal sealed class Countryside(Draft draft)
{
    private const int TreeSpacing = 4;

    private readonly Dice _dice = new(draft.Seed, 3);
    private readonly Noise _woods = new(draft.Seed ^ 0x81u);
    private readonly Noise _thickets = new(draft.Seed ^ 0x82u);
    private readonly float[] _woodDepth = new float[draft.Size * draft.Size];

    public void Grow()
    {
        PlaceWoods();
        PlantFields();
        PlantWoods();
        PlantBanks();
        PlantAvenues();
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
                    ref var known = ref _woodDepth[z * draft.Size + x];
                    known = MathF.Max(known, depth);
                }
            }
        }
    }

    /// <summary>More than 0 in a wood, and growing towards its middle.</summary>
    private float WoodAt(int x, int z) => _woodDepth[z * draft.Size + x];

    /// <summary>Woods leave room around houses and gardens.</summary>
    private bool IsWood(int x, int z) => WoodAt(x, z) > 0 && IsOutside(x, z, 0.15f);

    /// <summary>True beyond the last gardens of a settlement, whose border is ragged.</summary>
    private bool IsOutside(int x, int z, float further = 0) =>
        draft.SettlementDistance(x, z) > 0.95f + further + 0.3f * _thickets.At(x / 17f + 60, z / 17f);

    private void PlantWoods()
    {
        for (var z = 1; z < draft.Size - TreeSpacing; z += TreeSpacing)
        {
            for (var x = 1; x < draft.Size - TreeSpacing; x += TreeSpacing)
            {
                int tx = x + _dice.Whole(0, 2), tz = z + _dice.Whole(0, 2);
                if (IsWood(tx, tz) && _dice.Chance(0.92f)) Plant(tx, tz, Terrain.Tree);
            }
        }
        for (var z = 0; z < draft.Size; z++)
        {
            for (var x = 0; x < draft.Size; x++)
            {
                if (!IsWood(x, z)) continue;
                // The edge of a wood gets light and is overgrown, inside there are thickets.
                var isEdge = WoodAt(x, z) < 0.12f;
                if (_thickets.At(x / 5f, z / 5f) > (isEdge ? 0.35f : 0.6f) && _dice.Chance(0.4f)) Plant(x, z, Terrain.Hedge);
                else if (draft[x, z] == Terrain.Field) draft[x, z] = Terrain.Grass;
            }
        }
    }

    /// <summary>Parcels as they are inherited: halved again and again, along lines that follow the lie of the land.</summary>
    private void PlantFields()
    {
        var cropShare = draft.Settings.Fields switch { Amount.None => 0, Amount.Little => 0.2f, Amount.Medium => 0.45f, _ => 0.75f };
        var borderShare = draft.Settings.Hedges switch { Amount.None => 0, Amount.Little => 0.25f, Amount.Medium => 0.55f, _ => 0.85f };
        var turn = _dice.SlightTurn();
        var middle = new Vector2(draft.Size / 2f);
        var reach = draft.Size * 0.75f;
        Divide(-reach, -reach, reach, reach);

        void Divide(float west, float north, float east, float south)
        {
            var isWide = east - west > south - north;
            var length = MathF.Max(east - west, south - north);
            if (length < _dice.Between(65, 120))
            {
                if (_dice.Chance(cropShare)) Sow(west, north, east, south);
                return;
            }
            var cut = _dice.Between(0.38f, 0.62f);
            if (isWide)
            {
                var x = west + length * cut;
                Divide(west, north, x, south);
                Divide(x, north, east, south);
                if (_dice.Chance(borderShare)) Border(new(x, north), new(x, south));
            }
            else
            {
                var z = north + length * cut;
                Divide(west, north, east, z);
                Divide(west, z, east, south);
                if (_dice.Chance(borderShare)) Border(new(west, z), new(east, z));
            }
        }

        void Sow(float west, float north, float east, float south)
        {
            const float margin = 2.5f;
            Vector2[] corners = [ToMap(new(west, north)), ToMap(new(east, north)), ToMap(new(west, south)), ToMap(new(east, south))];
            var least = corners.Aggregate(Vector2.Min);
            var most = corners.Aggregate(Vector2.Max);
            for (var z = Math.Max(0, (int)least.Y); z < Math.Min(draft.Size, most.Y); z++)
            {
                for (var x = Math.Max(0, (int)least.X); x < Math.Min(draft.Size, most.X); x++)
                {
                    var offset = new Vector2(x + 0.5f, z + 0.5f) - middle;
                    var inside = new Vector2(Vector2.Dot(offset, turn), offset.Y * turn.X - offset.X * turn.Y);
                    if (inside.X < west + margin || inside.X > east - margin || inside.Y < north + margin || inside.Y > south - margin) continue;
                    if (draft[x, z] != Terrain.Grass || draft.RoadDistance(x, z) < 1.5f || draft.WaterDistance(x, z) < 13) continue;
                    if (IsOutside(x, z)) draft[x, z] = Terrain.Field;
                }
            }
        }

        // A long border is not the same all along: hedge here, trees there, and open in places.
        void Border(Vector2 a, Vector2 b)
        {
            var length = Vector2.Distance(a, b);
            for (float at = 0; at < length;)
            {
                var stretch = MathF.Min(_dice.Between(30, 75), length - at);
                var kind = _dice.Next();
                if (kind < 0.4f) HedgeRow(at, at + stretch);
                else if (kind < 0.9f) TreeRow(at, at + stretch, hasBushes: kind < 0.7f);
                at += stretch;
            }

            void HedgeRow(float from, float to)
            {
                var gap = from + _dice.Between(10, 24);
                for (var at = from; at < to; at += 0.5f)
                {
                    if (at > gap + 3) gap = at + _dice.Between(12, 26);
                    if (at < gap) PlantOnBorder(at, 0, Terrain.Hedge);
                }
            }

            void TreeRow(float from, float to, bool hasBushes)
            {
                for (var at = from; at < to; at += _dice.Between(3.5f, 5.5f))
                {
                    PlantOnBorder(at, _dice.Between(-0.9f, 0.9f), Terrain.Tree);
                    if (!hasBushes || !_dice.Chance(0.6f)) continue;
                    for (var step = 1.5f; step < 3.2f; step += 0.8f) PlantOnBorder(at + step, _dice.Between(-0.7f, 0.7f), Terrain.Hedge);
                }
            }

            void PlantOnBorder(float at, float aside, Terrain plant)
            {
                var along = (b - a) / length;
                var place = ToMap(a + along * at + new Vector2(-along.Y, along.X) * aside);
                int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
                if (draft.Contains(x, z) && IsOutside(x, z)) Plant(x, z, plant);
            }
        }

        Vector2 ToMap(Vector2 p) => middle + new Vector2(p.X * turn.X - p.Y * turn.Y, p.X * turn.Y + p.Y * turn.X);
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
                    && !draft.IsNear(x, z, 6, Terrain.Tree) && IsOutside(x, z)) Plant(x, z, Terrain.Tree);
    }

    /// <summary>Plants on open ground, but keeps roads and doors clear and leaves room between the trunks.</summary>
    private void Plant(int x, int z, Terrain plant)
    {
        if (!draft.IsOpen(x, z) || draft.RoadDistance(x, z) < 1.2f || draft.IsNear(x, z, 2, Terrain.Building)) return;
        if (plant == Terrain.Tree && (draft.IsNear(x, z, 1, Terrain.Tree) || draft.IsNear(x, z, 1, Terrain.LowWall))) return;
        draft[x, z] = plant;
    }
}
