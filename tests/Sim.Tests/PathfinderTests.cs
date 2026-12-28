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
}
