using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

public class PathfinderTests
{
    [Fact]
    public void Walks_straight_across_open_ground()
    {
        var path = new Pathfinder(new GameMap(30, 30)).FindPath(new(2.5f, 2.5f), new(25.5f, 17.5f));
        Assert.Equal([new Vector2(25.5f, 17.5f)], path);
    }

    [Fact]
    public void Goes_around_a_building_without_touching_it()
    {
        var map = new GameMap(30, 30);
        map.AddBuilding(new Building(10, 0, 5, 25, 4));
        var start = new Vector2(5.5f, 5.5f);
        var path = new Pathfinder(map).FindPath(start, new(20.5f, 5.5f));

        Assert.NotNull(path);
        Assert.Contains(path, p => p.Y > 25);
        var from = start;
        foreach (var to in path)
        {
            for (var t = 0f; t <= 1; t += 0.01f) Assert.True(map.IsPassable(Vector2.Lerp(from, to, t)));
            from = to;
        }
    }

    [Fact]
    public void Finds_nothing_into_a_closed_yard()
    {
        var map = new GameMap(30, 30);
        map.Fill(10, 10, 7, 7, Terrain.Building);
        map.Fill(12, 12, 3, 3, Terrain.Grass);
        Assert.Null(new Pathfinder(map).FindPath(new(2.5f, 2.5f), new(13.5f, 13.5f)));
    }

    [Fact]
    public void Climbs_a_wall_only_when_the_gate_is_far()
    {
        var map = new GameMap(60, 20);
        map.Fill(0, 10, 60, 1, Terrain.LowWall);
        map.Set(5, 10, Terrain.Grass);
        var pathfinder = new Pathfinder(map);

        Assert.DoesNotContain(pathfinder.FindPath(new(6.5f, 8.5f), new(6.5f, 13.5f))!, IsOnWall);
        Assert.Contains(pathfinder.FindPath(new(50.5f, 8.5f), new(50.5f, 13.5f))!, IsOnWall);

        bool IsOnWall(Vector2 p) => map.TerrainAt(p) == Terrain.LowWall;
    }

    [Fact]
    public void Avoids_cells_that_are_made_expensive()
    {
        var map = new GameMap(40, 40);
        bool IsDangerous(int cell) => cell % 40 is >= 15 and < 25 && cell / 40 < 30;
        var pathfinder = new Pathfinder(map);

        var path = pathfinder.FindPath(new(5.5f, 10.5f), new(35.5f, 10.5f), cell => IsDangerous(cell) ? 100 : 0)!;
        Assert.DoesNotContain(path, p => IsDangerous(map.CellOf(p)));
        Assert.Single(pathfinder.FindPath(new(5.5f, 10.5f), new(35.5f, 10.5f))!);
    }

    [Fact]
    public void Notices_when_the_map_changes()
    {
        var map = new GameMap(20, 20);
        var pathfinder = new Pathfinder(map);
        Assert.Single(pathfinder.FindPath(new(2.5f, 5.5f), new(17.5f, 5.5f))!);
        map.Fill(10, 0, 1, 15, Terrain.Building);
        Assert.Contains(pathfinder.FindPath(new(2.5f, 5.5f), new(17.5f, 5.5f))!, p => p.Y > 15);
    }

    [Fact]
    public void A_vehicle_goes_as_near_as_it_can_without_searching_the_whole_map()
    {
        var map = new GameMap(600, 600);
        // A yard with a wall all around, and the goal in the middle of it.
        for (var i = 280; i <= 320; i++)
            foreach (var (x, z) in new[] { (i, 280), (i, 320), (280, i), (320, i) }) map.Set(x, z, Terrain.Building, 4);
        var pathfinder = new Pathfinder(map, clearance: 2);
        var path = pathfinder.FindPath(new(100.5f, 300.5f), new(285.5f, 300.5f));
        Assert.NotNull(path);
        // With its middle there its hull is right at the wall.
        Assert.Equal(new Vector2(278.5f, 300.5f), path[^1]);
        Assert.True(pathfinder.Effort < 20_000, $"{pathfinder.Effort} cells for a place that cannot be reached.");

        // Once the wall has a breach it gets in.
        for (var z = 295; z <= 305; z++) map.Set(280, z, Terrain.Grass, 0);
        Assert.Equal(new Vector2(285.5f, 300.5f), pathfinder.FindPath(new(100.5f, 300.5f), new(285.5f, 300.5f))![^1]);
    }

    [Fact]
    public void A_long_way_round_does_not_make_the_search_endless()
    {
        var map = new GameMap(800, 800);
        // Wide pockets, each open only on the side the search comes from.
        for (var x = 100; x <= 700; x += 100)
            for (var z = 0; z < 800; z++)
                if (x / 100 % 2 == 0 ? z > 20 : z < 780) map.Set(x, z, Terrain.Building, 4);
        var pathfinder = new Pathfinder(map);
        Vector2 start = new(50.5f, 400.5f), goal = new(750.5f, 400.5f);
        var path = pathfinder.FindPath(start, goal);
        Assert.NotNull(path);
        Assert.Equal(goal, path[^1]);
        Assert.True(pathfinder.Effort <= map.Width * map.Depth, $"{pathfinder.Effort} cells looked at, more than there are.");
    }
}
