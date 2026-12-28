using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What the player is shown of the plans of his squads.</summary>
public class PlanTests
{
    private static SquadPlan PlanOf(Simulation simulation, Squad squad) =>
        simulation.TakeSnapshot(squad.Player).Squads.Single(state => state.Id == squad.Id).Plan!;

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    [Fact]
    public void The_way_leads_around_a_house_to_the_ordered_place_and_ends_with_the_march()
    {
        var map = new GameMap(120, 80);
        map.AddBuilding(new Building(50, 25, 10, 30, 5));
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
        Run(simulation, 1);
        Assert.Empty(PlanOf(simulation, squad).Way);
        Assert.Null(PlanOf(simulation, squad).Goal);

        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(95, 40), 0, Approach: Approach.Stealthy)));
        Run(simulation, 2);
        var plan = PlanOf(simulation, squad);
        Assert.Equal(new Vector2(95, 40), plan.Goal);
        Assert.Equal(new Vector2(95, 40), plan.Way[^1]);
        Assert.Equal(Approach.Stealthy, plan.Approach);
        Assert.True(plan.Way.Length > 1);
        for (var i = 1; i < plan.Way.Length; i++)
            for (var share = 0f; share < 1; share += 0.02f)
                Assert.True(map.IsPassable(Vector2.Lerp(plan.Way[i - 1], plan.Way[i], share)));

        // The way stays as it is while they walk along it, so that it travels to a client only once.
        Run(simulation, 10);
        Assert.Equal(plan.Way, PlanOf(simulation, squad).Way);

        Run(simulation, 200);
        Assert.Empty(PlanOf(simulation, squad).Way);
        Assert.Null(PlanOf(simulation, squad).Goal);
    }

    [Fact]
    public void A_halt_ends_the_plan()
    {
        var simulation = new Simulation(new GameMap(120, 80), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(95, 40))));
        Run(simulation, 3);
        simulation.Submit(0, new StopCommand([squad.Id]));
        Run(simulation, 3);
        Assert.Empty(PlanOf(simulation, squad).Way);
        Assert.Null(PlanOf(simulation, squad).Goal);
    }

    [Fact]
    public void Deeds_name_the_place_they_are_meant_for()
    {
        var simulation = new Simulation(new GameMap(160, 80), 1);
        var gunners = simulation.AddSquad(0, SquadType.MachineGun, new(20, 30), 0);
        var riflemen = simulation.AddSquad(0, SquadType.Rifle, new(20, 50), 0);
        simulation.Submit(0, new ActCommand([gunners.Id], Deed.Suppress, new(100, 30)));
        simulation.Submit(0, new ActCommand([riflemen.Id], Deed.Storm, new(100, 50)));
        Run(simulation, 2);
        var (fire, storm) = (PlanOf(simulation, gunners), PlanOf(simulation, riflemen));
        Assert.Equal((Deed.Suppress, new Vector2(100, 30)), (fire.Deed, fire.Aim));
        Assert.Empty(fire.Way);
        Assert.Equal((Deed.Storm, new Vector2(100, 50)), (storm.Deed, storm.Aim));
        Assert.Equal(new Vector2(100, 50), storm.Way[^1]);
    }

    [Fact]
    public void Nobody_sees_the_plans_of_the_enemy()
    {
        var simulation = new Simulation(new GameMap(120, 80), 1);
        simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(70, 40), MathF.PI);
        simulation.Submit(1, new MoveCommand([enemy.Id], new Order(new(40, 40))));
        var hasSeenHim = false;
        for (var i = 0; i < 10 * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            var seen = simulation.TakeSnapshot(0).Squads.Where(squad => squad.Player == 1).ToList();
            hasSeenHim |= seen.Count > 0;
            Assert.All(seen, squad => Assert.Null(squad.Plan));
        }
        Assert.True(hasSeenHim);
    }
}
