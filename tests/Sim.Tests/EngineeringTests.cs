using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Nests for machine guns and nets against drones: who builds them and what they are good for.</summary>
public class EngineeringTests
{
    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static void RaiseNest(Simulation simulation, int player, Vector2 middle)
    {
        for (var z = -1; z <= 1; z++) simulation.World.Works.Raise(player, WorkKind.GunNest, middle + new Vector2(0, z));
    }

    [Fact]
    public void Engineers_build_a_nest_and_a_machine_gun_squad_moves_in()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(40, 30), 0);
        var gun = simulation.AddSquad(0, SquadType.MachineGun, new(30, 30), 0);
        simulation.Submit(0, new FortifyCommand([engineers.Id], WorkKind.GunNest, new(60, 30), new(60, 30)));
        Run(simulation, 120);
        Assert.Equal(3, simulation.TakeSnapshot(0).Works.Count(work => work is { Kind: WorkKind.GunNest, Progress: >= 1 }));

        var now = simulation.TakeSnapshot(0);
        var target = TargetOrders.At(simulation.Map, now, new(60.5f, 30.5f))!.Value;
        Assert.Equal(TargetKind.Works, target.Kind);
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(new(30, 45))));
        foreach (var command in TargetOrders.For(simulation.Map, now, 0, [gun.Id], target, new Order(target.Place))) simulation.Submit(0, command);
        Run(simulation, 60);
        Assert.All(gun.Members, man => Assert.True(simulation.World.Works.IsNest(simulation.Map.CellOf(man.Position)), $"{man.Position}"));
    }

    [Fact]
    public void Riflemen_build_neither()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.GunNest, new(50, 30), new(50, 30)));
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.DroneNet, new(50, 30), new(50, 30)));
        Run(simulation, 60);
        Assert.Empty(simulation.TakeSnapshot(0).Works);
    }

    [Fact]
    public void A_nest_keeps_splinters_away_until_a_heavy_shell_hits_it()
    {
        int Hit(WorkKind kind)
        {
            var hit = 0;
            for (var seed = 1u; seed <= 60; seed++)
            {
                var simulation = new Simulation(new GameMap(120, 60), seed);
                for (var z = -1; z <= 1; z++) simulation.World.Works.Raise(1, kind, new(60.5f, 30.5f + z));
                var gun = simulation.AddSquad(1, SquadType.MachineGun, new(60.5f, 30.5f), MathF.PI);
                for (var i = 0; i < gun.Members.Count; i++) gun.Members[i].Position = new(60.5f, 29.5f + i);
                simulation.World.Grenades.Burst(new(60.5f, 27.5f), Explosive.MortarBomb, 0);
                hit += gun.Members.Count(man => man.Condition.Wound != Wound.None);
            }
            return hit;
        }

        var (hole, nest) = (Hit(WorkKind.Foxhole), Hit(WorkKind.GunNest));
        Assert.True(nest < hole * 0.6f, $"hole {hole}, nest {nest}");

        var broken = new Simulation(new GameMap(120, 60), 1);
        RaiseNest(broken, 1, new(60.5f, 30.5f));
        broken.World.Grenades.Burst(new(60.5f, 30.5f), Explosive.Shell, 0);
        Assert.Equal(0, broken.World.Works.Count(WorkKind.GunNest, new(60.5f, 30.5f), 5));
        Assert.True(broken.Map.DugAt(60, 30) > 0);
    }

    [Fact]
    public void A_net_stops_most_strike_drones()
    {
        (int Hit, int Caught) Strike(bool hasNet)
        {
            int hit = 0, caught = 0;
            Parallel.For(1, 101, seed =>
            {
                var simulation = new Simulation(new GameMap(220, 80), (uint)seed);
                var team = simulation.AddSquad(0, SquadType.Drone, new(40, 40), 0);
                var squad = simulation.AddSquad(1, SquadType.Rifle, new(150, 40), MathF.PI);
                simulation.Submit(1, new MoveCommand([squad.Id], new Order(new(150, 40), MathF.PI, FireRule: FireRule.Hold, Freedom: Freedom.Tight)));
                if (hasNet)
                    for (var z = 25; z <= 55; z += 5)
                        for (var x = 140; x <= 160; x += 5) simulation.World.Works.Raise(1, WorkKind.DroneNet, new(x + 0.5f, z + 0.5f));
                simulation.Submit(0, new ActCommand([team.Id], Deed.DroneStrike, new(150, 40)));
                for (var tick = 0; tick < 600; tick++)
                {
                    simulation.Step();
                    if (simulation.Events.OfType<RadioEvent>().Any(call => call.Text.Contains("im Netz"))) Interlocked.Increment(ref caught);
                }
                Interlocked.Add(ref hit, squad.Members.Count(man => man.Condition.Wound != Wound.None));
            });
            return (hit, caught);
        }

        var (open, covered) = (Strike(false), Strike(true));
        Assert.True(covered.Hit < open.Hit * 0.5f && covered.Caught > 20 && open.Caught == 0, $"open {open}, covered {covered}");
    }
}
