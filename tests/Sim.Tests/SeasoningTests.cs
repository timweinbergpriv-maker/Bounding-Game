using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Experience grows with the time a man spends in fights.</summary>
public class SeasoningTests
{
    private static void Run(Simulation simulation, float seconds, Func<bool>? until = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond && until?.Invoke() != true; i++) simulation.Step();
    }

    [Fact]
    public void Nobody_grows_more_experienced_by_standing_around()
    {
        var simulation = new Simulation(new GameMap(200, 120), 5);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(60, 60), 0);
        Run(simulation, 120);
        Assert.All(squad.Members, man =>
        {
            Assert.Equal(Experience.Settled, man.Experience);
            Assert.Equal(0, man.FightSeconds);
        });
    }

    [Fact]
    public void Time_under_fire_counts_and_so_does_the_squad_firing()
    {
        var simulation = new Simulation(new GameMap(300, 120), 5);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(60, 60), 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(220, 60), MathF.PI);
        // The enemy holds his fire: what counts for the squad is that it shoots, and for the enemy that he is shot at.
        simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
        Run(simulation, 60);
        Assert.Contains(squad.Members, man => man.FightSeconds > 20);
        Assert.Contains(enemy.Members, man => man.FightSeconds > 10);
    }

    [Fact]
    public void After_enough_of_it_a_man_is_one_step_further_and_steadier_for_it()
    {
        var simulation = new Simulation(new GameMap(200, 120), 5);
        var man = simulation.AddSquad(0, SquadType.Rifle, new(60, 60), 0).Members[0];
        var needed = Balance.Default.Experience[Experience.Settled].FightSeconds;
        Assert.True(needed > 0);
        var before = Shaken(man);

        Assert.False(man.Fight(needed - 1));
        Assert.Equal(Experience.Settled, man.Experience);
        Assert.True(man.Fight(1));
        Assert.Equal(Experience.Seasoned, man.Experience);
        Assert.Equal(0, man.FightSeconds);
        Assert.Equal(Experience.Seasoned, simulation.TakeSnapshot(0).Soldiers.Single(soldier => soldier.Id == man.Id).Details!.Experience);
        // The same near shot shakes him less than it did.
        Assert.True(Shaken(man) < before, $"{Shaken(man)} after, {before} before");

        Assert.True(man.Fight(Balance.Default.Experience[Experience.Seasoned].FightSeconds));
        Assert.Equal(Experience.Veteran, man.Experience);
        // There is nothing beyond a veteran.
        Assert.False(man.Fight(100_000));
        Assert.Equal(Experience.Veteran, man.Experience);

        static float Shaken(Soldier man)
        {
            var calm = man.Condition.Suppression;
            man.Condition.Suppress(10, fromFlank: false);
            return man.Condition.Suppression - calm;
        }
    }

    [Fact]
    public void A_replacement_starts_as_a_new_man_and_settles_in()
    {
        Assert.Equal(90, Balance.Default.Experience[Experience.New].FightSeconds);
        Assert.Equal(0, Balance.Default.Experience[Experience.Veteran].FightSeconds);
    }
}
