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

    /// <summary>
    /// Tries a few maps when the first gives one side a clear advantage, and returns the fairest.
    /// </summary>
    public static GameMap Create(MapSettings settings)
    {
        GameMap? best = null;
        var least = float.MaxValue;
        for (var attempt = 0; attempt < MostAttempts || best is null; attempt++)
        {
            if (attempt > 50) throw new InvalidOperationException($"No playable map for {settings.ToCode()}.");
            var map = Try(settings, settings.Seed + (uint)attempt * 0x6C8E9CF5u);
            if (Fairness.Difference(map) is not { } difference || difference >= least) continue;
            (best, least) = (map, difference);
            if (least < FairEnough) break;
        }
        return best;
    }

    private static GameMap Try(MapSettings settings, uint seed)
    {
        var draft = new Draft(settings, seed);
        Landform.RaiseHills(draft);
        var crossings = Landform.CutWaters(draft);
        var settlements = new Settlements(draft);
        settlements.ChooseSites();
        settlements.LevelGround();
        var roads = new Roads(draft, crossings);
        LayRoads(draft, roads);
        settlements.LayStreets(roads);
        settlements.BuildHouses();
        new Countryside(draft).Grow();

        var map = draft.ToMap();
        foreach (var site in draft.Sites) map.CapturePoints.Add(NearestRoad(draft, site.Centre));
        return map;
    }

    private static void LayRoads(Draft draft, Roads roads)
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
        if (draft.Settings.Rivers == 0) return;

        // A single bridge would decide the whole match. A town has more of them, close together.
        var isTown = draft.Settings.Towns > 0;
        var further = size switch { <= 200 => 0, <= 400 => 1, _ => 2 } + (isTown && size > 200 ? 1 : 0) + draft.Settings.Rivers - 1;
        var side = dice.Chance(0.5f) ? 1 : -1;
        for (var i = 0; i < further; i++, side = -side)
        {
            var along = isTown && i < 2 ? draft.Sites[0].Radius * 0.65f : size * dice.Between(0.22f, 0.32f);
            roads.AddBridge(centre + new Vector2(along * side, along * side), borders, isTown ? MainRoad : Track);
        }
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
