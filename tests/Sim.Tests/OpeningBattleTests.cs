using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The camera of the intro goes by the clock, so the house it films must be down in time.</summary>
public class OpeningBattleTests
{
    [Fact]
    public void The_house_is_down_before_the_last_shell()
    {
        var battle = new OpeningBattle();
        var session = new LocalSession(battle.Simulation, player: 0, battle);
        Assert.Equal(HouseCondition.Intact, Condition());
        while (battle.Simulation.Tick < OpeningBattle.LastShellAt * Simulation.TicksPerSecond) session.Advance(Simulation.TickSeconds);
        Assert.Equal(HouseCondition.Ruin, Condition());

        HouseCondition Condition() => battle.Simulation.Map.Buildings.Single(house => house.Contains(OpeningBattle.ShelledHouse)).Condition;
    }
}
