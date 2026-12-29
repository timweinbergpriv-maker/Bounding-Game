using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

public class MapGeneratorTests
{
    /// <summary>Every choice at least once, on the sizes that are quick to make.</summary>
    public static TheoryData<string> Codes()
    {
        var codes = new TheoryData<string>();
        uint seed = 100;
        foreach (var size in (MapSize[])[MapSize.Small, MapSize.Medium])
        {
            var limits = MapLimits.Of(size);
            foreach (var (towns, villages, farms) in ((int, int, int)[])[(0, 0, 1), (0, 1, 1), (0, 1, 2), (0, 3, 99), (1, 0, 99)])
            {
                for (var waters = 0; waters <= limits.Rivers + limits.Streams; waters += size == MapSize.Small ? 1 : 2)
                {
                    seed++;
                    var rivers = Math.Min(waters, limits.Rivers);
                    codes.Add(new MapSettings(size, (Relief)(seed % 3), towns, villages, farms, rivers, waters - rivers,
                        (int)(seed * 5 % (limits.Woods + 1)), (WoodSize)(seed / 2 % 3), (Amount)(seed / 3 % 4), (Amount)(seed / 4 % 4), seed).Fitted().ToCode());
                }
            }
        }
        codes.Add("gen7-600-hilly-0.5.4-2.4-20.medium-much-medium-7");
        codes.Add("gen7-800-steep-3.4.4-3.5-30.large-medium-much-8");
        return codes;
    }

    private static GameMap Make(string code) => MapGenerator.Create(MapSettings.FromCode(code)!);

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_map_can_be_played_and_is_fair(string code)
    {
        var map = Make(code);

        Assert.Equal(MapSettings.FromCode(code)!.Places, map.CapturePoints.Count);
        Assert.NotEmpty(map.Buildings);
        // Null would mean that a point or an army is cut off.
        Assert.InRange(Fairness.Difference(map) ?? 1, 0, 0.1f);
        Assert.Contains(Enumerable.Range(0, map.Width * map.Depth), cell => map[cell % map.Width, cell / map.Width] == Terrain.Road);
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Houses_stand_apart_on_level_and_dry_ground(string code)
    {
        var map = Make(code);
        foreach (var house in map.Buildings)
        {
            var level = map.VertexHeight(house.X, house.Z);
            Assert.True(house is { Width: >= 6, Depth: >= 6 });
            for (var z = house.Z - 2; z < house.Z + house.Depth + 2; z++)
            {
                for (var x = house.X - 2; x < house.X + house.Width + 2; x++)
                {
                    var isInside = x >= house.X && x < house.X + house.Width && z >= house.Z && z < house.Z + house.Depth;
                    Assert.True(isInside == map[x, z] is Terrain.Building or Terrain.Floor or Terrain.Door or Terrain.Window or Terrain.Stairs, $"{house} at {x}, {z}");
                    if (!isInside) Assert.True(map[x, z] is not (Terrain.Water or Terrain.Tree), $"{house} at {x}, {z}");
                    if (isInside) Assert.Equal(level, map.VertexHeight(x, z), 3);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Fields_woods_fences_and_houses_keep_out_of_each_other(string code) =>
        // Neighbours share their fences, so where four yards meet two lines may cross.
        Assert.Empty(MapFaults.Of(Make(code)).Where(fault => !fault.StartsWith("fences cross")));

    /// <summary>The bases of a map of 200 m lie so close that open land between them would mean fire from the first second.</summary>
    [Theory]
    [InlineData("gen7-200-flat-0.1.2-0.1-0.small-none-none-9", ForceSize.Large)]
    [InlineData("gen7-200-flat-0.1.2-1.1-2.medium-little-none-12", ForceSize.Small)]
    [InlineData("gen7-200-hilly-0.1.2-0.1-3.medium-medium-medium-7", ForceSize.Large)]
    [InlineData("gen7-200-hilly-0.1.2-1.1-1.large-much-none-4", ForceSize.Small)]
    [InlineData("gen7-200-steep-0.1.2-0.1-0.small-much-little-17", ForceSize.Large)]
    [InlineData("gen7-200-steep-0.1.2-1.1-5.medium-medium-medium-272", ForceSize.Small)]
    public void On_a_small_map_the_bases_do_not_see_each_other(string code, ForceSize size)
    {
        var map = Make(code);
        var sim = new Simulation(map, 3);
        sim.BeginOperation(size);

        foreach (var ours in sim.Soldiers.Where(soldier => soldier.Squad.Player == 0))
            foreach (var theirs in sim.Soldiers.Where(soldier => soldier.Squad.Player == 1))
                Assert.True(Trace.Visibility(map, Eyes(ours), Eyes(theirs)) <= 0.05f, $"{ours.Position} sees {theirs.Position}.");

        Vector3 Eyes(Soldier soldier) => new(soldier.Position.X, map.HeightAt(soldier.Position) + 1.65f, soldier.Position.Y);
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_house_can_be_entered_and_faces_a_street(string code)
    {
        var map = Make(code);
        var centre = map.CellOf(map.CapturePoints[0]);
        foreach (var house in map.Buildings)
        {
            var doors = house.Openings.Where(opening => opening.Kind == OpeningKind.Door && house.Outward(opening.X, opening.Z) != (0, 0)).ToList();
            Assert.True(doors.Count == 2 && house.Rooms.Length > 0, $"{house}");
            Assert.All(doors, door => Assert.True(map.AreConnected(centre, map.Index(door.X, door.Z)), $"{door} of {house}"));
            // The front door comes first in the plan.
            Assert.True(MetresToRoad(house, doors[0]) <= 12, $"{house} turns its back on the street.");
        }

        // Ahead of the door, as whoever built the house saw it.
        int MetresToRoad(Building house, Opening door)
        {
            var (stepX, stepZ) = house.Outward(door.X, door.Z);
            // A lane may end in front of the house or pass at an angle.
            for (var metres = 1; metres < 20; metres++)
            {
                for (var aside = -2; aside <= 2; aside++)
                {
                    int x = door.X + stepX * metres + stepZ * aside, z = door.Z + stepZ * metres + stepX * aside;
                    if (map.Contains(x, z) && map[x, z] == Terrain.Road) return metres;
                }
            }
            return 20;
        }
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void The_roads_are_one_network_that_reaches_every_point_and_the_border(string code)
    {
        var map = Make(code);
        var roads = RoadNetwork.Of(map);

        Assert.Equal(roads.Nodes.Count, roads.ReachableFrom(0).Count);
        Assert.True(roads.Nodes.Count(node => node.IsAtBorder && node.Position.X < 2) >= 1, "No road in the west.");
        Assert.True(roads.Nodes.Count(node => node.IsAtBorder && node.Position.X > map.Width - 2) >= 1, "No road in the east.");
        Assert.All(map.CapturePoints, point => Assert.True(
            roads.Links.SelectMany(link => link.Course).Min(place => Vector2.Distance(place, point)) < 15, $"{point} lies off the road."));
        // Supplies will drive along the middle of the road.
        Assert.All(roads.Links.SelectMany(link => link.Course), place => Assert.Equal(Terrain.Road, map.TerrainAt(place)));
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Rivers_are_crossed_on_bridges_only_and_nothing_is_cut_off(string code)
    {
        var (map, settings) = (Make(code), MapSettings.FromCode(code)!);

        // At least two each, since a single way over would decide the match.
        Assert.True(map.Bridges.Count >= settings.Rivers * 2, $"{map.Bridges.Count} bridges over {settings.Rivers} rivers.");
        if (settings.Streams == 0) Assert.Equal(0, Count(map, Terrain.Shallows));
        var centre = map.CellOf(map.CapturePoints[0]);
        var land = Enumerable.Range(0, map.Width * map.Depth).Where(cell => map.IsPassable(cell % map.Width, cell / map.Width)).ToList();
        Assert.True(land.Count(cell => !map.AreConnected(centre, cell)) < land.Count / 100);
    }

    [Fact]
    public void A_code_gives_exactly_the_same_map_everywhere()
    {
        Assert.Equal(Fingerprint(Make("gen7-200-hilly-0.3.0-1.1-4.medium-medium-medium-42")), Fingerprint(Make("gen7-200-hilly-0.3.0-1.1-4.medium-medium-medium-42")));
        Assert.NotEqual(Fingerprint(Make("gen7-200-hilly-0.3.0-1.1-4.medium-medium-medium-42")), Fingerprint(Make("gen7-200-hilly-0.3.0-1.1-4.medium-medium-medium-43")));

        // Players of different versions and computers rely on this number. When the generator is changed
        // on purpose, raise the version in MapSettings and put the new number here.
        Assert.Equal(10615053174239729199UL, Fingerprint(Make("gen7-200-hilly-0.3.0-1.1-4.medium-medium-medium-42")));
    }

    [Fact]
    public void The_choices_show_on_the_map()
    {
        var plain = MapSettings.Default with { Streams = 0, Villages = 0, Farms = 5, Woods = 2, Relief = Relief.Flat, Fields = Amount.None };
        var rich = plain with { Rivers = 1, Towns = 1, Farms = 4, Woods = 10, Relief = Relief.Steep, Fields = Amount.Much };
        GameMap few = MapGenerator.Create(plain), many = MapGenerator.Create(rich);

        Assert.Equal(0, Count(few, Terrain.Water) + Count(few, Terrain.Shallows));
        Assert.True(Count(many, Terrain.Water) > 1000);
        Assert.True(many.Bridges.Count > 1);
        Assert.True(many.Buildings.Count > 2 * few.Buildings.Count);
        Assert.Equal(0, Count(few, Terrain.Field));
        Assert.True(Count(many, Terrain.Field) > 10_000);
        Assert.True(Count(many, Terrain.Tree) > 2 * Count(few, Terrain.Tree));
        Assert.True(HeightRange(many) > 2 * HeightRange(few));
    }

    [Fact]
    public void Codes_survive_the_way_there_and_back_and_nonsense_is_refused()
    {
        var settings = new MapSettings(MapSize.Huge, Relief.Hilly, 1, 0, 10, 3, 5, 30, WoodSize.Medium, Amount.Medium, Amount.Medium, uint.MaxValue);
        Assert.Equal(settings, MapSettings.FromCode(settings.ToCode()));
        Assert.True(settings.ToCode().Length <= 64, "The host announces the map in a field of 64 characters.");

        foreach (var code in (string[])["", "village", "gen1-400-town-river-flat-much-much-1", "gen7-500-flat-0.1.4-0.1-8.medium-much-much-1",
            "gen7-400-1-0.1.4-0.1-8.medium-much-much-1", "gen7-400-flat-0.1-0.1-8.medium-much-much-1", "gen7-400-flat-0.1.4-0.1-8.medium-much-much--1",
            "gen7-400-flat-0.1.4-0.1-8.medium-much-much-99999999999", "gen7-400-flat-0.0.0-0.1-8.medium-much-much-1",
            "gen7-400-flat-0.9.4-0.1-8.medium-much-much-1", "gen7-400-flat-0.1.4-0.1-999.medium-much-much-1"])
            Assert.Null(MapSettings.FromCode(code));
    }

    [Fact]
    public void Every_further_water_and_wood_shows_on_the_map()
    {
        var dry = MapSettings.Default with { Size = MapSize.Large, Streams = 0, Woods = 0, Hedges = Amount.None, Seed = 3 };
        var (water, trees) = (-1, -1);
        for (var count = 0; count <= 2; count++)
        {
            var map = MapGenerator.Create(dry with { Rivers = count, Woods = count * 5 });
            Assert.True(Count(map, Terrain.Water) > water + count * 500, $"{count} rivers");
            Assert.True(Count(map, Terrain.Tree) > trees + count * 100, $"{count * 5} woods");
            (water, trees) = (Count(map, Terrain.Water), Count(map, Terrain.Tree));
        }
    }

    [Fact]
    public void Wishes_are_cut_to_the_room_and_grow_with_the_map()
    {
        var greedy = (MapSettings.Default with { Towns = 9, Villages = 4, Farms = 9, Rivers = 9, Streams = 9, Woods = 99 }).Fitted();
        Assert.Equal((1, 4, 2, 2, 3, 12), (greedy.Towns, greedy.Villages, greedy.Farms, greedy.Rivers, greedy.Streams, greedy.Woods));
        Assert.Equal(1, (MapSettings.Default with { Villages = 0, Farms = 0 }).Fitted().Farms);

        Assert.Equal(20, MapSettings.Default.On(MapSize.Huge).Woods);
        Assert.Equal((0, 1, 2), (MapSettings.Default.On(MapSize.Small).Towns, MapSettings.Default.On(MapSize.Small).Villages, MapSettings.Default.On(MapSize.Small).Farms));
        foreach (var size in Enum.GetValues<MapSize>()) Assert.NotNull(MapSettings.FromCode(MapSettings.Default.On(size).ToCode()));
    }

    [Fact]
    public void An_army_crosses_the_river()
    {
        var map = Make("gen7-200-flat-0.1.2-1.0-2.medium-little-little-5");
        var simulation = new Simulation(map, 1);
        Armies.Deploy(simulation);
        var target = Armies.Start(map, 1) - new Vector2(20, 0);
        int[] squads = [.. simulation.Squads.Where(squad => squad.Player == 0).Select(squad => squad.Id)];
        foreach (var player in (int[])[0, 1])
        {
            int[] own = [.. simulation.Squads.Where(squad => squad.Player == player).Select(squad => squad.Id)];
            simulation.Submit(player, new MoveCommand(own, new Order(player == 0 ? target : Armies.Start(map, 1), null, Formation.Column, Approach.Fast, FireRule: FireRule.Hold)));
        }
        for (var tick = 0; tick < 200 * Simulation.TicksPerSecond; tick++) simulation.Step();

        Assert.All(simulation.Soldiers, soldier => Assert.True(map.IsPassable(soldier.Position)));
        var arrived = simulation.Soldiers.Count(soldier => squads.Contains(soldier.Squad.Id) && Vector2.Distance(soldier.Position, soldier.Destination) < 1);
        Assert.Equal(simulation.Soldiers.Count / 2, arrived);
    }

    [Fact]
    public void A_squad_sent_to_the_river_gathers_on_one_bank()
    {
        var map = Make("gen7-200-flat-0.1.2-1.0-2.medium-little-little-5");
        var water = Enumerable.Range(0, map.Width * map.Depth).Select(map.Centre)
            .Where(place => map.TerrainAt(place) == Terrain.Water && place is { X: > 20, Y: > 20 } && place.X < map.Width - 20 && place.Y < map.Depth - 20)
            .Where(place => map.Bridges.All(bridge => Vector2.Distance(bridge.Centre, place) > 30)).ToList();
        foreach (var goal in (Vector2[])[water[0], water[water.Count / 2], water[^1]])
        {
            var simulation = new Simulation(map, 1);
            var squad = simulation.AddSquad(0, SquadType.Rifle, Armies.Start(map, 0), 0);
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(goal, 0, Formation.Line, Approach.Fast)));
            for (var tick = 0; tick < 150 * Simulation.TicksPerSecond; tick++) simulation.Step();

            Assert.All(squad.Members, man => Assert.True(Vector2.Distance(man.Position, goal) < 25, $"{man.Position} instead of {goal}"));
            Assert.All(squad.Members, man => Assert.True(map.AreOnOneSide(map.CellOf(squad.Members[0].Position), map.CellOf(man.Position)), $"{goal}"));
        }
    }

    private static int Count(GameMap map, Terrain terrain) =>
        Enumerable.Range(0, map.Width * map.Depth).Count(cell => map[cell % map.Width, cell / map.Width] == terrain);

    private static float HeightRange(GameMap map)
    {
        var heights = Enumerable.Range(0, (map.Width + 1) * (map.Depth + 1)).Select(i => map.VertexHeight(i % (map.Width + 1), i / (map.Width + 1))).ToList();
        return heights.Max() - heights.Min();
    }

    internal static ulong Fingerprint(GameMap map)
    {
        var hash = 14695981039346656037UL;
        for (var z = 0; z <= map.Depth; z++)
        {
            for (var x = 0; x <= map.Width; x++)
            {
                hash = (hash ^ BitConverter.SingleToUInt32Bits(map.VertexHeight(x, z))) * 1099511628211UL;
                if (map.Contains(x, z)) hash = (hash ^ (byte)map[x, z]) * 1099511628211UL;
            }
        }
        return hash;
    }
}
