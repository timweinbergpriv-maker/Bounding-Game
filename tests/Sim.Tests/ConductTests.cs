using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What the player sets for a squad stays with it.</summary>
public class ConductTests
{
    private static readonly Order Open = new(new Vector2(60, 40), 0, null, null, null, null);

    private static (Simulation Simulation, Squad First, Squad Second) TwoSquads()
    {
        var simulation = new Simulation(new GameMap(100, 100), 1);
        return (simulation, simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0), simulation.AddSquad(0, SquadType.Rifle, new(20, 60), 0));
    }

    [Fact]
    public void Each_squad_goes_about_a_common_order_in_its_own_way()
    {
        var (simulation, first, second) = TwoSquads();
        simulation.Submit(0, new ConductCommand([first.Id], Formation.Column, Approach.Stealthy, null, FireRule.Hold));
        simulation.Submit(0, new MoveCommand([first.Id, second.Id], Open));
        simulation.Step();

        Assert.Equal(new Conduct(Formation.Column, Approach.Stealthy, Freedom.Normal, FireRule.Hold), first.Conduct);
        Assert.Equal((Formation.Column, Approach.Stealthy, FireRule.Hold), (first.Order!.Formation, first.Order.Approach, first.Order.FireRule));
        Assert.Equal((Formation.Wedge, Approach.Careful, FireRule.Free), (second.Order!.Formation, second.Order.Approach, second.Order.FireRule));
    }

    [Fact]
    public void A_change_counts_at_once_but_an_order_may_make_an_exception()
    {
        var (simulation, first, _) = TwoSquads();
        simulation.Submit(0, new MoveCommand([first.Id], Open with { Approach = Approach.Fast }));
        simulation.Submit(0, new ConductCommand([first.Id], FireRule: FireRule.ReturnFire));
        simulation.Step();
        Assert.Equal((Approach.Fast, FireRule.ReturnFire), (first.Order!.Approach, first.Order.FireRule));
        Assert.Equal(Approach.Careful, first.Conduct.Approach);

        simulation.Submit(0, new MoveCommand([first.Id], Open));
        simulation.Step();
        Assert.Equal((Approach.Careful, FireRule.ReturnFire), (first.Order.Approach, first.Order.FireRule));
    }

    [Fact]
    public void Nobody_sets_or_sees_the_conduct_of_another_players_squad()
    {
        var (simulation, first, _) = TwoSquads();
        simulation.AddSquad(1, SquadType.Rifle, new(45, 30), MathF.PI);
        simulation.Submit(1, new ConductCommand([first.Id], FireRule: FireRule.Hold));
        simulation.Submit(0, new ConductCommand([first.Id], Approach: (Approach)9));
        for (var i = 0; i < 3 * Simulation.TicksPerSecond; i++) simulation.Step();

        Assert.Equal(Conduct.Standard, first.Conduct);
        Assert.Contains(simulation.TakeSnapshot(0).Squads, squad => squad.Player == 1);
        Assert.All(simulation.TakeSnapshot(0).Squads, squad => Assert.Equal(squad.Player == 0, squad.Conduct is not null));
    }
}
