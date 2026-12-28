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
        foreach (var settlement in Enum.GetValues<Settlement>())
        {
            foreach (var waters in Enum.GetValues<Waters>())
            {
                foreach (var size in (MapSize[])[MapSize.Small, MapSize.Medium])
                {
                    seed++;
                    codes.Add(new MapSettings(size, settlement, waters, (Relief)(seed % 3), (Amount)(seed / 2 % 3), (Amount)(seed / 3 % 3), seed).ToCode());
                }
            }
        }
        codes.Add("gen1-600-villages-river-hilly-medium-much-7");
        codes.Add("gen1-800-town-river-steep-much-medium-8");
        return codes;
    }

    private static GameMap Make(string code) => MapGenerator.Create(MapSettings.FromCode(code)!);

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_map_can_be_played_and_is_fair(string code)
    {
        var map = Make(code);

        Assert.InRange(map.CapturePoints.Count, 3, 7);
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
                    Assert.True(isInside ? map[x, z] == Terrain.Building : map[x, z] is not (Terrain.Building or Terrain.Water or Terrain.Tree), $"{house} at {x}, {z}");
                    if (isInside) Assert.Equal(level, map.VertexHeight(x, z), 3);
                }
            }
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

    [Fact]
    public void A_code_gives_exactly_the_same_map_everywhere()
    {
        Assert.Equal(Fingerprint(Make("gen1-200-villages-river-hilly-medium-medium-42")), Fingerprint(Make("gen1-200-villages-river-hilly-medium-medium-42")));
        Assert.NotEqual(Fingerprint(Make("gen1-200-villages-river-hilly-medium-medium-42")), Fingerprint(Make("gen1-200-villages-river-hilly-medium-medium-43")));

        // Players of different versions and computers rely on this number. When the generator is changed
        // on purpose, raise the version in MapSettings and put the new number here.
        Assert.Equal(11289613098772071238UL, Fingerprint(Make("gen1-200-villages-river-hilly-medium-medium-42")));
    }

    [Fact]
    public void The_choices_show_on_the_map()
    {
        var plain = MapSettings.Default with { Waters = Waters.None, Settlement = Settlement.Farms, Woods = Amount.Little, Relief = Relief.Flat };
        var rich = plain with { Waters = Waters.River, Settlement = Settlement.Town, Woods = Amount.Much, Relief = Relief.Steep };
        GameMap few = MapGenerator.Create(plain), many = MapGenerator.Create(rich);

        Assert.Equal(0, Count(few, Terrain.Water) + Count(few, Terrain.Shallows));
        Assert.True(Count(many, Terrain.Water) > 1000);
        Assert.True(Count(many, Terrain.Shallows) > 0);
        Assert.True(many.Bridges.Count > 1);
        Assert.True(many.Buildings.Count > 2 * few.Buildings.Count);
        Assert.True(Count(many, Terrain.Tree) > 2 * Count(few, Terrain.Tree));
        Assert.True(HeightRange(many) > 2 * HeightRange(few));
    }

    [Fact]
    public void Codes_survive_the_way_there_and_back_and_nonsense_is_refused()
    {
        var settings = new MapSettings(MapSize.Huge, Settlement.Villages, Waters.Stream, Relief.Steep, Amount.Medium, Amount.Little, uint.MaxValue);
        Assert.Equal(settings, MapSettings.FromCode(settings.ToCode()));
        Assert.True(settings.ToCode().Length <= 64, "The host announces the map in a field of 64 characters.");

        foreach (var code in (string[])["", "village", "gen0-400-town-river-flat-much-much-1", "gen1-500-town-river-flat-much-much-1",
            "gen1-400-1-river-flat-much-much-1", "gen1-400-town-river-flat-much-much--1", "gen1-400-town-river-flat-much-much-99999999999"])
            Assert.Null(MapSettings.FromCode(code));
    }

    [Fact]
    public void An_army_crosses_the_river()
    {
        var map = Make("gen1-200-village-river-flat-little-little-5");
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

    private static int Count(GameMap map, Terrain terrain) =>
        Enumerable.Range(0, map.Width * map.Depth).Count(cell => map[cell % map.Width, cell / map.Width] == terrain);

    private static float HeightRange(GameMap map)
    {
        var heights = Enumerable.Range(0, (map.Width + 1) * (map.Depth + 1)).Select(i => map.VertexHeight(i % (map.Width + 1), i / (map.Width + 1))).ToList();
        return heights.Max() - heights.Min();
    }

    private static ulong Fingerprint(GameMap map)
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
