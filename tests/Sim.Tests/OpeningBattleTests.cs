using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>
/// The camera of the intro goes by the clock, so what it films must happen in time, however the behaviour of the men changes.
/// </summary>
public class OpeningBattleTests
{
    [Fact]
    public void Everything_the_camera_films_happens_in_time()
    {
        var battle = new OpeningBattle();
        var session = new LocalSession(battle.Simulation, player: 0, battle);
        var start = MiddleOf(battle, battle.Riflemen);
        int shotsBefore = 0, shotsOfGunners = 0;
        var gunners = battle.Simulation.Soldiers.Where(man => man.Squad.Id == battle.Gunners).Select(man => man.Id).ToHashSet();
        session.Ticked += snapshot =>
        {
            foreach (var shot in snapshot.Events.OfType<ShotEvent>())
            {
                if (snapshot.Tick < OpeningBattle.FireAt * Simulation.TicksPerSecond) shotsBefore++;
                else if (snapshot.Tick < (OpeningBattle.FireAt + 2) * Simulation.TicksPerSecond && gunners.Contains(shot.SoldierId)) shotsOfGunners++;
            }
        };

        PlayUntil(OpeningBattle.ShellAt);
        Assert.Equal(0, shotsBefore);
        Assert.True(shotsOfGunners > 5, $"The gunners fired only {shotsOfGunners} times.");
        var way = Vector2.Distance(start, MiddleOf(battle, battle.Riflemen));
        Assert.True(way > 8, $"The riflemen have come only {way:0.0} m.");
        Assert.True(battle.Simulation.Soldiers.Count(man => man.Squad.Id == battle.Riflemen && man.Condition.IsConscious) >= 5);

        PlayUntil(OpeningBattle.LastShellAt);
        var middle = OpeningBattle.ShelledHouse;
        Assert.Equal(HouseCondition.Ruin, battle.Simulation.Map.Buildings.Single(house => house.Contains(middle)).Condition);

        void PlayUntil(float second)
        {
            while (battle.Simulation.Tick < second * Simulation.TicksPerSecond) session.Advance(Simulation.TickSeconds);
        }
    }

    private static Vector2 MiddleOf(OpeningBattle battle, int squad)
    {
        var men = battle.Simulation.Soldiers.Where(man => man.Squad.Id == squad).Select(man => man.Position).ToArray();
        return men.Aggregate(Vector2.Zero, (sum, place) => sum + place) / men.Length;
    }
}
