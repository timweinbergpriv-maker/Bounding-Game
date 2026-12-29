using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Giving up: who does, what becomes of him, and what the others make of it.</summary>
public class CaptiveTests
{
    private static (Simulation Simulation, Squad Own, Squad Enemy) Meadow(uint seed, float gap = 8)
    {
        var simulation = new Simulation(new GameMap(200, 120), seed);
        var own = simulation.AddSquad(0, SquadType.Rifle, new(100, 60), 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(100 + gap, 60), MathF.PI);
        return (simulation, own, enemy);
    }

    private static void Break(Soldier man) => man.Condition.ChangeMorale(-1000);

    /// <summary>The man of the squad nearest the enemy, alone: the others are dead.</summary>
    private static Soldier LastMan(Simulation simulation, Squad own, Squad enemy)
    {
        var man = own.Members.MinBy(member => enemy.Members.Min(other => Vector2.Distance(other.Position, member.Position)))!;
        foreach (var other in own.Members.Where(other => other != man)) simulation.World.Combat.Strike(other, Wound.Dead);
        return man;
    }

    private static void Run(Simulation simulation, float seconds, Func<bool>? until = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond && until?.Invoke() != true; i++) simulation.Step();
    }

    [Fact]
    public void A_broken_man_alone_in_front_of_the_enemy_gives_up_and_is_shot_at_no_more()
    {
        var (simulation, own, enemy) = Meadow(3);
        simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
        var man = LastMan(simulation, own, enemy);
        Break(man);
        Run(simulation, 5, () => man.Condition.IsCaptive);
        Assert.True(man.Condition.IsCaptive);
        Assert.Equal(1, man.Captor);
        Assert.False(man.Condition.IsConscious);
        Assert.Equal(1, Captives.TakenBy(simulation.World, 1));

        simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Free));
        var shots = 0;
        for (var tick = 0; tick < 20 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            shots += simulation.Events.OfType<ShotEvent>().Count();
        }
        Assert.Equal(0, shots);
        Assert.True(man.Condition.IsAlive);
    }

    [Fact]
    public void With_a_steady_man_of_his_own_beside_him_he_does_not()
    {
        var (simulation, own, enemy) = Meadow(3);
        simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
        simulation.Submit(0, new ConductCommand([own.Id], FireRule: FireRule.Hold));
        var man = own.Members.MinBy(member => enemy.Members.Min(other => Vector2.Distance(other.Position, member.Position)))!;
        Break(man);
        simulation.Step();
        Assert.False(man.Condition.IsCaptive);
        Assert.Equal(-1, man.Captor);
    }

    [Fact]
    public void A_man_who_can_run_gives_up_at_arms_length_only_and_one_who_is_pinned_from_further_off()
    {
        Assert.False(GivesUp(isPinned: false));
        Assert.True(GivesUp(isPinned: true));

        static bool GivesUp(bool isPinned)
        {
            var (simulation, own, enemy) = Meadow(3, gap: 22);
            simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
            var man = LastMan(simulation, own, enemy);
            Assert.InRange(enemy.Members.Min(other => Vector2.Distance(other.Position, man.Position)), 13, 24);
            Break(man);
            if (isPinned) man.Condition.Suppress(60, fromFlank: false);
            Run(simulation, 3, () => man.Condition.IsCaptive);
            return man.Condition.IsCaptive;
        }
    }

    [Fact]
    public void He_walks_to_where_his_captors_came_from_with_his_hands_up_and_is_gone_there()
    {
        var (simulation, own, enemy) = Meadow(3);
        simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
        var man = LastMan(simulation, own, enemy);
        Break(man);
        Run(simulation, 5, () => man.Condition.IsCaptive);
        var from = man.Position;
        var rear = Armies.Start(simulation.Map, 1);

        Run(simulation, 20);
        Assert.True(Vector2.Distance(man.Position, rear) < Vector2.Distance(from, rear) - 10, "he is on his way");
        // Both sides see him, and what he does with his hands.
        foreach (var player in new[] { 0, 1 })
            Assert.Equal(Gesture.GivenUp, simulation.TakeSnapshot(player).Soldiers.Single(soldier => soldier.Id == man.Id).Gesture);

        Run(simulation, 240, () => man.Condition.IsEvacuated);
        Assert.True(man.Condition.IsEvacuated);
        Assert.True(man.Condition.IsAlive);
        Assert.DoesNotContain(simulation.TakeSnapshot(1).Soldiers, soldier => soldier.Id == man.Id);
        Assert.Equal(1, Captives.TakenBy(simulation.World, 1));
    }

    [Fact]
    public void The_squad_goes_on_without_him()
    {
        var (simulation, own, enemy) = Meadow(3);
        simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
        // Everybody steady is far away: the whole squad is broken.
        foreach (var member in own.Members) Break(member);
        Run(simulation, 5, () => own.Members.Any(member => member.Condition.IsCaptive));
        var captives = own.Members.Where(member => member.Condition.IsCaptive).ToList();
        Assert.NotEmpty(captives);
        Assert.All(captives, captive =>
        {
            Assert.DoesNotContain(captive, own.Fit);
            Assert.False(Medical.NeedsCare(captive));
        });
        Run(simulation, 10);
        Assert.True(own.Leader is null || !own.Leader.Condition.IsCaptive);
    }
}
