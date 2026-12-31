using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The maps that were laid out by hand have to keep every promise that the generated ones keep.</summary>
public class MapCatalogTests
{
    /// <summary>Those drawn with <see cref="LandPlan"/>. The village is older and has tests of its own.</summary>
    public static TheoryData<string> Drawn() => [.. MapCatalog.All.Select(map => map.Code).Where(code => code != "village-2")];

    /// <summary>A map must stay as it is, because saved replays and players on other computers rely on its code.
    /// A map that is laid out anew gets another code, such as a higher number at its end.</summary>
    private static readonly Dictionary<string, ulong> Fingerprints = new()
    {
        ["river-town-3"] = 10627851854910509133,
        ["ridge-3"] = 4781607932219614265,
        ["forest-3"] = 12861474361243662046,
        ["old-town-1"] = 2209983361872537125,
        ["winter-1"] = 3237515231221158268,
        ["desert-2"] = 17575127965986854357,
    };

    private static GameMap Make(string code) => MapCatalog.Find(code)!.Create();

    [Fact]
    public void In_the_village_nothing_stands_in_the_way_of_anything_else() => Assert.Empty(MapFaults.Of(VillageMatch.CreateMap()));

    [Fact]
    public void Every_map_has_a_code_of_its_own_that_a_match_can_pass_on()
    {
        Assert.Equal(MapCatalog.All.Count, MapCatalog.All.Select(map => map.Code).Distinct().Count());
        Assert.All(MapCatalog.All, map => Assert.True(map.Code.Length <= 64 && MapSettings.FromCode(map.Code) is null));
        Assert.Null(MapCatalog.Find("nowhere"));
    }

    [Theory]
    [MemberData(nameof(Drawn))]
    public void It_is_the_same_everywhere_and_stays_as_it_is(string code) =>
        Assert.Equal(Fingerprints[code], MapGeneratorTests.Fingerprint(Make(code)));

    [Fact]
    public void The_weather_suits_the_land()
    {
        Assert.Equal(Weather.Clear, Scenery.Desert.Fit(new Conditions(Daylight.Dusk, Weather.Snow)).Weather);
        Assert.Equal(Daylight.Dusk, Scenery.Desert.Fit(new Conditions(Daylight.Dusk, Weather.Snow)).Daylight);
        Assert.Equal(Weather.Snow, Scenery.Winter.Fit(new Conditions(Daylight.Day, Weather.Rain)).Weather);
        Assert.Equal(Weather.Clear, Scenery.Temperate.Fit(new Conditions(Daylight.Day, Weather.Sandstorm)).Weather);
        Assert.Equal(Weather.Sandstorm, Scenery.Desert.Fit(new Conditions(Daylight.Day, Weather.Sandstorm)).Weather);
        Assert.Equal(Weather.Rain, Scenery.Temperate.Fit(new Conditions(Daylight.Day, Weather.Rain)).Weather);
    }

    /// <summary>Houses may stand wall to wall there.</summary>
    [Theory]
    [MemberData(nameof(Drawn))]
    public void Nothing_grows_or_runs_where_it_should_not(string code) => Assert.DoesNotContain(MapFaults.Of(Make(code)), fault => !fault.StartsWith("houses"));

    [Theory]
    [MemberData(nameof(Drawn))]
    public void It_is_fair_and_nothing_is_cut_off(string code)
    {
        var map = Make(code);
        Assert.InRange(Fairness.Difference(map) ?? 1, 0, 0.02f);
        // The places to capture lie opposite each other, one may lie in the middle.
        Assert.All(map.CapturePoints, point => Assert.Contains(map.CapturePoints, other => Vector2.Distance(other, new Vector2(map.Width, map.Depth) - point) < 6));

        var centre = map.CellOf(map.CapturePoints[0]);
        var land = Enumerable.Range(0, map.Width * map.Depth).Where(cell => map.IsPassable(cell % map.Width, cell / map.Width)).ToList();
        Assert.True(land.Count(cell => !map.AreConnected(centre, cell)) < land.Count / 200);
    }

    [Theory]
    [MemberData(nameof(Drawn))]
    public void Its_roads_reach_every_point_and_both_sides(string code)
    {
        var map = Make(code);
        var roads = RoadNetwork.Of(map);
        Assert.Equal(roads.Nodes.Count, roads.ReachableFrom(0).Count);
        Assert.Contains(roads.Nodes, node => node.IsAtBorder && node.Position.X < 2);
        Assert.Contains(roads.Nodes, node => node.IsAtBorder && node.Position.X > map.Width - 2);
        Assert.All(map.CapturePoints, point => Assert.True(roads.Links.SelectMany(link => link.Course).Min(place => Vector2.Distance(place, point)) < 15, $"{point} lies off the road."));
    }

    [Theory]
    [MemberData(nameof(Drawn))]
    public void Every_house_can_be_entered_and_stands_level(string code)
    {
        var map = Make(code);
        var centre = map.CellOf(map.CapturePoints[0]);
        foreach (var house in map.Buildings)
        {
            var doors = house.Openings.Where(opening => opening is { Kind: OpeningKind.Door, Storey: 0 } && house.Outward(opening.X, opening.Z) != (0, 0)).ToList();
            Assert.True(doors.Count == 2, $"{house}");
            Assert.All(doors, door => Assert.True(map.AreConnected(centre, map.Index(door.X, door.Z)), $"{door} of {house}"));
            var level = map.VertexHeight(house.X, house.Z);
            for (var z = house.Z; z <= house.Z + house.Depth; z++)
                for (var x = house.X; x <= house.X + house.Width; x++) Assert.Equal(level, map.VertexHeight(x, z), 3);
        }
    }

    [Theory]
    [MemberData(nameof(Drawn))]
    public void An_operation_and_a_defence_can_begin_on_it(string code)
    {
        var operation = new Simulation(Make(code), 1);
        operation.BeginOperation(ForceSize.Large);
        for (var i = 0; i < 40; i++) operation.Step();
        var state = operation.TakeSnapshot(0).Operation!;
        Assert.True(state.IsBaseLinked);
        var bases = Enumerable.Range(0, 2).Select(player => operation.TakeSnapshot(player).Operation!.Structures.Single(structure => structure.Player == player && structure.Kind == StructureKind.Base)).ToList();
        // Both bases lie the same way off the middle.
        Assert.InRange(MathF.Abs(bases[0].X + bases[0].Width / 2f + bases[1].X + bases[1].Width / 2f - operation.Map.Width), 0, 30);

        var defence = new Simulation(Make(code), 1);
        defence.BeginDefence();
        for (var i = 0; i < 40; i++) defence.Step();
        Assert.NotNull(defence.TakeSnapshot(0).Operation!.Defence);
    }

    /// <summary>A few houses more on one side, or eleven metres of difference between the bases, once let one side come out ahead in three matches out of four.</summary>
    [Theory]
    [MemberData(nameof(Drawn))]
    public void Both_halves_are_the_same_and_both_bases_lie_alike(string code)
    {
        var map = Make(code);
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++) Assert.Equal(map[x, z], map[map.Width - 1 - x, map.Depth - 1 - z]);

        var match = new Simulation(map, 1);
        match.BeginOperation(ForceSize.Medium);
        var bases = Enumerable.Range(0, 2).Select(player => match.TakeSnapshot(player).Operation!.Structures.Single(structure => structure.Player == player && structure.Kind == StructureKind.Base)).ToList();
        Assert.InRange(MathF.Abs(bases[0].X + bases[0].Width + bases[1].X - map.Width), 0, 3);
        Assert.InRange(MathF.Abs(bases[0].Z + bases[0].Depth + bases[1].Z - map.Depth), 0, 3);
    }
}
