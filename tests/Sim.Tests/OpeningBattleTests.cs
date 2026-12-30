using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The men and the camera of the intro go by places on this map.</summary>
public class OpeningBattleTests
{
    private const float RoadFrom = 97, RoadUntil = 102;

    [Fact]
    public void The_walls_stand_by_turns_beside_the_road_and_lead_to_the_house()
    {
        var map = OpeningBattle.Create().Map;
        for (var i = 0; i < OpeningBattle.Walls; i++)
        {
            var wall = OpeningBattle.WallAt(i);
            Assert.Equal(Terrain.LowWall, map[(int)wall.X, (int)wall.Y]);
            Assert.True(i % 2 == 0 ? wall.X < RoadFrom : wall.X > RoadUntil);
            if (i > 0) Assert.True(Vector2.Distance(wall, OpeningBattle.WindowAt) < Vector2.Distance(OpeningBattle.WallAt(i - 1), OpeningBattle.WindowAt));
        }
    }

    [Fact]
    public void The_window_is_in_the_front_of_a_house_with_an_upper_floor()
    {
        var behind = OpeningBattle.WindowAt - new Vector2(0, 1);
        var house = OpeningBattle.Create().Map.Buildings.Single(house => house.Contains(behind));
        Assert.False(house.Contains(OpeningBattle.WindowAt));
        Assert.True(house.Height > OpeningBattle.WindowHeight);
    }
}
