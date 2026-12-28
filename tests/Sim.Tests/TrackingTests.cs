using System.Numerics;
using Bounding.Sim;
using Bounding.Tests.Lab;

namespace Bounding.Tests;

/// <summary>How soldiers keep track of an enemy who has dropped out of view.</summary>
public class TrackingTests
{
    private static (Simulation Simulation, Soldier Watcher, Soldier Enemy) FacingEachOther()
    {
        var simulation = new Simulation(new GameMap(160, 40), 1);
        var watcher = simulation.AddSquad(0, SquadType.Rifle, new(20, 20), 0).Leader!;
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(120, 20), MathF.PI).Leader!;
        return (simulation, watcher, enemy);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_enemy_last_seen_settled_is_remembered_in_his_place_for_longer(bool isSettled)
    {
        var (_, watcher, enemy) = FacingEachOther();
        // Seen once, then never again.
        watcher.Knowledge.Learn(enemy.Id, ContactKind.Infantry, enemy.Position, 0, 0);
        var contact = watcher.Knowledge.About(enemy.Id)!;
        contact.Drift = isSettled ? Balance.Default.Tracking.SettledGrowth : Balance.Default.Perception.UncertaintyGrowth;

        for (var second = 0; second < 20; second++) watcher.Knowledge.Age(second * Simulation.TicksPerSecond, 1);

        Assert.Equal(isSettled, contact.Uncertainty <= Balance.Default.Tactics.CertainContact);
    }

    [Fact]
    public void Seeing_an_enemy_notes_whether_he_is_settled()
    {
        var (simulation, watcher, enemy) = FacingEachOther();
        var settled = Balance.Default.Tracking.SettledGrowth;
        var wasSeenUpright = false;
        for (var i = 0; i < 30 * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            if (watcher.Knowledge.About(enemy.Id) is not { IsVisible: true } contact) continue;
            wasSeenUpright |= contact.Drift > settled;
            if (enemy.Stance != Stance.Standing && enemy.Activity == Activity.Idle && i % Simulation.TicksPerSecond == 0 && contact.Drift == settled) return;
        }
        Assert.Fail(wasSeenUpright ? "He never counted as settled." : "He was never seen.");
    }

    [Fact]
    public void A_shot_from_the_remembered_place_confirms_the_enemy_there()
    {
        var (simulation, watcher, enemy) = FacingEachOther();
        watcher.Knowledge.Learn(enemy.Id, ContactKind.Infantry, enemy.Position + new Vector2(3, 0), 11, 0);
        simulation.World.Tick = 200;

        simulation.World.Perception.HearShot(enemy);

        var contact = watcher.Knowledge.About(enemy.Id)!;
        Assert.Equal(Balance.Default.Tracking.ShotConfirmsWithin, contact.Uncertainty);
        Assert.Equal(200, contact.Tick);
        Assert.Equal(enemy.Position + new Vector2(3, 0), contact.Position);
    }

    [Fact]
    public void A_shot_from_somewhere_else_confirms_nothing()
    {
        var (simulation, watcher, enemy) = FacingEachOther();
        var remembered = enemy.Position + new Vector2(0, 15);
        watcher.Knowledge.Learn(enemy.Id, ContactKind.Infantry, remembered, 11, 0);
        simulation.World.Tick = 200;

        simulation.World.Perception.HearShot(enemy);

        var contact = watcher.Knowledge.About(enemy.Id)!;
        Assert.Equal(11, contact.Uncertainty);
        Assert.Equal(0, contact.Tick);
        Assert.Equal(remembered, contact.Position);
    }

    [Fact]
    public void A_squad_behind_a_wall_keeps_fighting_an_enemy_who_ducks_out_of_view()
    {
        const int runs = 40;
        var logs = new BattleLog[runs];
        Parallel.For(0, runs, i => logs[i] = Scenarios.NeighbourInContact((uint)i + 1).Play());

        var idle = logs.Sum(l => l.Idle[0]) / logs.Sum(l => l.InCombat[0]);
        Assert.True(idle < 0.25f, $"The men only watched for {idle:P0} of the fight.");
    }
}
