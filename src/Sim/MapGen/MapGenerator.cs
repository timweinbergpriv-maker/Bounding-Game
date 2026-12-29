using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Makes a map from its settings. The steps follow the way a landscape comes about: hills, water,
/// places to live, roads between them, houses along the roads and what grows on the rest.
/// </summary>
public static class MapGenerator
{
    private const int MostAttempts = 6;
    private const float MainRoad = 5;
    private const float Track = 3.2f;

    /// <summary>Below this difference between the two sides a map is taken without looking further.</summary>
    private const float FairEnough = 0.035f;

    /// <summary>As long as the bases can see each other or one side is far better off, it looks further than for the fairest map alone.</summary>
    private const int MostForGood = 24;

    /// <summary>A map with a greater difference between the two sides is only taken when nothing better turns up.</summary>
    private const float TooUnfair = 0.08f;

    /// <summary>To be seen from the other base weighs more than a longer way.</summary>
    private const float OpenViewCounts = 3;

    /// <summary>Share of the land that may lie out of reach, such as a corner behind a bend of a river.</summary>
    private const float MostCutOff = 0.005f;

    /// <summary>
    /// Tries a few maps when the first gives one side a clear advantage or lets the bases see each other, and returns the best.
    /// </summary>
    public static GameMap Create(MapSettings settings)
    {
        GameMap? best = null;
        var least = float.MaxValue;
        var isPoor = false;
        for (var attempt = 0; attempt < MostAttempts || best is null || isPoor && attempt < MostForGood; attempt++)
        {
            if (attempt > 50) throw new InvalidOperationException($"No playable map for {settings.ToCode()}.");
            var map = Try(settings, settings.Seed + (uint)attempt * 0x6C8E9CF5u, out var open);
            if (map is null || !IsWhole(map) || Fairness.Difference(map) is not { } difference || (difference += OpenViewCounts * open) >= least) continue;
            (best, least, isPoor) = (map, difference, open > 0.002f || difference > TooUnfair);
            if (least < FairEnough) break;
        }
        return best;
    }

    /// <param name="open">Share of the views from one base to the other that nothing blocks.</param>
    private static GameMap? Try(MapSettings settings, uint seed, out float open)
    {
        var draft = new Draft(settings, seed);
        Landform.RaiseHills(draft);
        var crossings = Landform.CutWaters(draft);
        var settlements = new Settlements(draft);
        settlements.ChooseSites();
        settlements.LevelGround();
        open = Landform.HideBases(draft);
        var roads = new Roads(draft, crossings.SelectMany(river => river));
        if (!LayRoads(draft, roads, crossings)) return null;
        settlements.LayStreets(roads);
        settlements.BuildHouses();
        new Countryside(draft).Grow();

        var map = draft.ToMap();
        foreach (var site in draft.Sites) map.CapturePoints.Add(NearestRoad(draft, site.Centre));
        return map;
    }

    private static bool LayRoads(Draft draft, Roads roads, List<List<Bridge>> crossings)
    {
        var dice = new Dice(draft.Seed, 4);
        var size = draft.Size;
        var centre = draft.Sites[0].Centre;
        // Two roads cross the map and meet in the middle; the first places lie north and south.
        Vector2[] borders =
        [
            new(0, size * dice.Between(0.38f, 0.62f)), new(size - 0.1f, size * dice.Between(0.38f, 0.62f)),
            new(size * dice.Between(0.4f, 0.6f), 0), new(size * dice.Between(0.4f, 0.6f), size - 0.1f),
        ];
        roads.Connect(borders[0], centre, MainRoad);
        roads.Connect(centre, borders[1], MainRoad);
        foreach (var (direction, border) in new[] { (PlaceSide.North, borders[2]), (PlaceSide.South, borders[3]) })
        {
            // Through the place on the way, if there is one.
            var place = draft.Sites.Find(site => site.Side == direction)?.Centre ?? centre;
            if (place != centre) roads.Connect(place, centre, MainRoad);
            roads.Connect(place, border, MainRoad);
        }
        foreach (var site in draft.Sites.Skip(1).Where(site => site.Side == PlaceSide.Elsewhere)) roads.Connect(site.Centre, centre, Track);
        // Rivers can only be crossed on bridges, and a single one would decide the whole match.
        var isTown = draft.Settings.Towns > 0;
        Vector2[] places = [.. borders, .. draft.Sites.Select(site => site.Centre)];
        Vector2[] ways = [.. Enumerable.Range(1, 9).Select(i => size * i / 10f).SelectMany(at => (Vector2[])[new(at, 0), new(at, size - 0.1f), new(0, at), new(size - 0.1f, at)])];
        for (var river = 0; river < crossings.Count; river++)
        {
            // The first one is as long as the map, the others about half of that.
            var wanted = river == 0 ? 1 + size / 200 : 1 + size / 400;
            // A town has a second bridge close to the first.
            Vector2? wish = null;
            if (isTown && river == 0)
            {
                wanted++;
                wish = centre + new Vector2(1, 1) * (draft.Sites[0].Radius * (dice.Chance(0.5f) ? 0.65f : -0.65f));
            }
            if (!roads.AddBridges(crossings[river], wanted, wish, places, ways, isTown && river == 0 ? MainRoad : Track)) return false;
        }
        return true;
    }

    /// <summary>True when nearly all of the open land can be reached from the first point.</summary>
    private static bool IsWhole(GameMap map)
    {
        var centre = map.CellOf(map.CapturePoints[0]);
        var cutOff = 0;
        for (var cell = 0; cell < map.Width * map.Depth; cell++)
            if (map.IsPassable(cell % map.Width, cell / map.Width) && !map.AreConnected(centre, cell)) cutOff++;
        return cutOff < map.Width * map.Depth * MostCutOff;
    }

    private static Vector2 NearestRoad(Draft draft, Vector2 wish)
    {
        var best = wish;
        var nearest = float.MaxValue;
        for (var z = 0; z < draft.Size; z++)
        {
            for (var x = 0; x < draft.Size; x++)
            {
                var place = new Vector2(x + 0.5f, z + 0.5f);
                if (draft[x, z] != Terrain.Road || Vector2.DistanceSquared(place, wish) >= nearest) continue;
                (best, nearest) = (place, Vector2.DistanceSquared(place, wish));
            }
        }
        return best;
    }
}
